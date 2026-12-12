using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.XPath;

namespace FDK;

/// <summary>
/// The LoudnessMetadataScanner plays two roles:
/// 1. Scanning of song audio files with EBU R128. The preferred scanner runs in-process through
///    the FFmpeg libraries bundled with the game; an installed ffmpeg CLI (Linux/Windows) or
///    BS1770GAIN (Windows and other desktop platforms) is used as a fallback
///    to determine their perceived loudness. Running on a background thread while not
///    in song gameplay, songs without existing loudness metadata files (e.g. *.bs1770gain.xml)
///    have their perceived loudness determined and saved into an associated metadata file
///    without modifying the original audio file. This scanning process begins running
///    with scanning jobs ordered based on the order in which songs are enumerated when
///    the application starts, but shifts to prioritize songs which are browsed and previewed
///    while on the song select screen.
/// 2. Loading of loudness metadata from the BS1770GAIN metadata file alongside each audio file.
///    This occurs when parsing .tja files, when song preview begins, and when song playback
///    begins. When no file is available on disk, a scanning job is passed to the background
///    scanning thread for processing. The loaded metadata is then passed into the
///    SongGainController for combination with a configured target loudness, resulting in a
///    gain value assigned to the sound object just before playback begins.
/// </summary>
public static class LoudnessMetadataScanner {
	internal const string BuiltInScannerName = "bundled FFmpeg libraries";
	private const string Bs1770GainExeFileName = "bs1770gain.exe";
	private const string FfmpegExeFileName = "ffmpeg";
	private static readonly Regex IntegratedLoudness = new(@"Integrated loudness:\s*I:\s*(-?\d+(?:\.\d+)?)\s*LUFS", RegexOptions.Compiled | RegexOptions.CultureInvariant);
	private static readonly Regex TruePeak = new(@"True peak:\s*Peak:\s*(-?\d+(?:\.\d+)?)\s*dBFS", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Stack<string> Jobs = new Stack<string>();
	private static readonly HashSet<string> QueuedFiles = new(StringComparer.Ordinal);
	private static readonly HashSet<string> SupportedAudioExtensions = new(StringComparer.OrdinalIgnoreCase) {
		".aac", ".aif", ".aiff", ".flac", ".m4a", ".mp2", ".mp3", ".ogg", ".opus", ".wav", ".wma"
	};
	private static readonly object LockObject = new object();
	private static readonly Queue<double> RecentFileScanDurations = new Queue<double>();
	private static readonly object ScanStatsLock = new();

	private static Thread[]? ScanningThreads;
	private static string? SelectedScanner;
	private static int ActiveScans;
	private static Semaphore? Semaphore;
	public static event EventHandler? BackgroundScanCompleted;

	// Limit scanning to about a quarter of available logical CPUs, with a small cap.
	internal static int CalculateWorkerCount(int logicalProcessorCount)
		=> Math.Clamp(logicalProcessorCount / 4, 1, 3);

	public static void StartBackgroundScanning() {
		var tracePrefix = $"{nameof(LoudnessMetadataScanner)}.{nameof(StartBackgroundScanning)}";

		string? scanner = GetAvailableScanner();
		if (scanner == null) {
			Trace.TraceInformation($"{tracePrefix}: no loudness scanner is available (the bundled FFmpeg libraries could not be loaded, and no ffmpeg or bs1770gain.exe was found). A background scanning thread will not be started.");
			return;
		}

		Trace.TraceInformation($"{tracePrefix}: {scanner} is available. Starting background scanning thread...");

		lock (LockObject) {
			if (ScanningThreads != null) return;
			SelectedScanner = scanner;
			var workerSemaphore = new Semaphore(Jobs.Count, int.MaxValue);
			Semaphore = workerSemaphore;
			int workerCount = CalculateWorkerCount(Environment.ProcessorCount);
			ScanningThreads = Enumerable.Range(0, workerCount).Select(index => new Thread(() => Scan(workerSemaphore)) {
				IsBackground = true,
				Name = $"LoudnessMetadataScanner worker {index + 1}/{workerCount}",
				Priority = ThreadPriority.Lowest
			}).ToArray();
			foreach (Thread worker in ScanningThreads) worker.Start();
			Trace.TraceInformation($"{tracePrefix}: started {workerCount} low-priority worker(s).");
		}
	}

	public static void StopBackgroundScanning(bool joinImmediately) {
		var tracePrefix = $"{nameof(LoudnessMetadataScanner)}.{nameof(StopBackgroundScanning)}";
		Trace.TraceInformation($"{tracePrefix}: Stopping background scanning thread...");
		Thread[]? workers;
		Semaphore? semaphore;
		lock (LockObject) {
			workers = ScanningThreads;
			if (workers == null) return;
			ScanningThreads = null;
			semaphore = Semaphore;
			Semaphore = null;
			for (int i = 0; i < workers.Length; i++) semaphore?.Release();
		}

		if (joinImmediately)
			foreach (Thread worker in workers) worker.Join();

		Trace.TraceInformation($"{tracePrefix}: Background scanning workers stopped.");
	}

	public static LoudnessMetadata? LoadForAudioPath(string absoluteBgmPath) {
		try {
			var loudnessMetadataPath = GetLoudnessMetadataPath(absoluteBgmPath);

			if (File.Exists(loudnessMetadataPath)) {
				return LoadFromMetadataPath(loudnessMetadataPath);
			}

			SubmitForBackgroundScanning(absoluteBgmPath);
		} catch (Exception e) {
			var tracePrefix = $"{nameof(LoudnessMetadataScanner)}.{nameof(LoadForAudioPath)}";
			Trace.TraceError($"{tracePrefix}: Encountered an exception while attempting to load {absoluteBgmPath}");
			Trace.TraceError(e.ToString());
		}

		return null;
	}

	public static int QueueDirectory(string rootPath) {
		return QueueDirectories(new[] { rootPath });
	}

	public static int QueueDirectories(IEnumerable<string> rootPaths) {
		var candidates = new HashSet<string>(StringComparer.Ordinal);
		foreach (string rootPath in rootPaths) {
			if (string.IsNullOrWhiteSpace(rootPath) || !Directory.Exists(rootPath)) continue;
			foreach (string audioPath in EnumerateAudioFiles(rootPath))
				if (!File.Exists(GetLoudnessMetadataPath(audioPath))) candidates.Add(audioPath);
		}

		lock (LockObject) {
			var semaphore = Semaphore;
			if (semaphore == null) return 0;
			int queued = 0;
			foreach (string audioPath in candidates) {
				if (!QueuedFiles.Add(audioPath)) continue;
				Jobs.Push(audioPath);
				queued++;
			}
			for (int i = 0; i < queued; i++) semaphore.Release();
			return queued;
		}
	}

	public static double RecommendTargetLoudness(IEnumerable<string> rootPaths, double fallback = -14.0) {
		var measurements = new List<double>();
		var visitedMetadata = new HashSet<string>(StringComparer.Ordinal);
		foreach (string rootPath in rootPaths) {
			if (string.IsNullOrWhiteSpace(rootPath) || !Directory.Exists(rootPath)) continue;
			foreach (string audioPath in EnumerateAudioFiles(rootPath)) {
				string metadataPath = GetLoudnessMetadataPath(audioPath);
				if (!visitedMetadata.Add(metadataPath) || !File.Exists(metadataPath)) continue;
				try {
					LoudnessMetadata? metadata = LoadFromMetadataPath(metadataPath);
					if (metadata.HasValue && double.IsFinite(metadata.Value.Integrated.ToDouble()))
						measurements.Add(metadata.Value.Integrated.ToDouble());
				} catch (Exception e) {
					Trace.TraceWarning($"{nameof(LoudnessMetadataScanner)}: could not use {metadataPath} for automatic target calculation: {e.Message}");
				}
			}
		}
		if (measurements.Count == 0) return Math.Min(fallback, -14.0);
		measurements.Sort();
		double median = measurements.Count % 2 == 0
			? (measurements[measurements.Count / 2 - 1] + measurements[measurements.Count / 2]) / 2
			: measurements[measurements.Count / 2];
		return Math.Min(median, -14.0);
	}

	internal static IReadOnlyList<string> EnumerateAudioFiles(string rootPath) {
		var found = new List<string>();
		var pending = new Stack<string>();
		pending.Push(Path.GetFullPath(rootPath));
		while (pending.Count > 0) {
			string directory = pending.Pop();
			try {
				foreach (string file in Directory.EnumerateFiles(directory)) {
					if (SupportedAudioExtensions.Contains(Path.GetExtension(file)))
						found.Add(Path.GetFullPath(file));
				}
				foreach (string child in Directory.EnumerateDirectories(directory)) {
					try {
						if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0)
							pending.Push(child);
					} catch (IOException) { } catch (UnauthorizedAccessException) { }
				}
			} catch (IOException) { } catch (UnauthorizedAccessException) { }
		}
		return found;
	}

	public static IReadOnlyList<string> GetConfiguredSongRoots(string configuredPaths, string executableDirectory) {
		return configuredPaths.Split(';', StringSplitOptions.RemoveEmptyEntries)
			.Select(path => Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(executableDirectory, path)))
			.Distinct(StringComparer.Ordinal)
			.ToArray();
	}

	private static string GetLoudnessMetadataPath(string absoluteBgmPath) {
		return Path.Combine(
			Path.GetDirectoryName(absoluteBgmPath)!,
			Path.GetFileNameWithoutExtension(absoluteBgmPath) + ".bs1770gain.xml");
	}

	private static LoudnessMetadata? LoadFromMetadataPath(string loudnessMetadataPath) {
		XPathDocument xPathDocument;
		try {
			xPathDocument = new XPathDocument(loudnessMetadataPath);
		} catch (IOException) {
			var tracePrefix = $"{nameof(LoudnessMetadataScanner)}.{nameof(LoadFromMetadataPath)}";
			Trace.TraceWarning($"{tracePrefix}: Encountered IOException while attempting to read {loudnessMetadataPath}. This can occur when attempting to load while scanning the same file. Returning null...");
			return null;
		}

		var trackNavigator = xPathDocument.CreateNavigator()
			.SelectSingleNode(@"//bs1770gain/track[@ToTal=""1"" and @Number=""1""]");

		var integratedLufsNode = trackNavigator?.SelectSingleNode(@"integrated/@lufs");
		var truePeakTpfsNode = trackNavigator?.SelectSingleNode(@"true-peak/@tpfs");

		if (trackNavigator == null || integratedLufsNode == null || truePeakTpfsNode == null) {
			var tracePrefix = $"{nameof(LoudnessMetadataScanner)}.{nameof(LoadFromMetadataPath)}";
			Trace.TraceWarning($"{tracePrefix}: Encountered incorrect xml element structure while parsing {loudnessMetadataPath}. Returning null...");
			return null;
		}

		var integrated = integratedLufsNode.ValueAsDouble;
		var truePeak = truePeakTpfsNode.ValueAsDouble;

		if (integrated <= -70.0 || truePeak >= 12.04) {
			var tracePrefix = $"{nameof(LoudnessMetadataScanner)}.{nameof(LoadFromMetadataPath)}";
			Trace.TraceWarning($"{tracePrefix}: Encountered evidence of extreme clipping while parsing {loudnessMetadataPath}. Returning null...");
			return null;
		}

		return new LoudnessMetadata(new Lufs(integrated), new Lufs(truePeak));
	}

	private static bool SubmitForBackgroundScanning(string absoluteBgmPath) {
		lock (LockObject) {
			// Quite often, the loading process will cause the same job to be submitted many times.
			// As such, we'll do a quick check as when this happens an equivalent job will often
			// already be at the top of the stack and we need not add it again.
			//
			// Note that we will not scan the whole stack as that is an O(n) operation on the main
			// thread, whereas redundant file existence checks on the background thread are not harmful.
			//
			// We also do not want to scan the whole stack, for example to skip pushing a new item onto it,
			// because we want to re-submit jobs as the user interacts with their data, usually by
			// scrolling through songs and previewing them. Their current interests should drive
			// scanning priorities, and it is for this reason that a stack is used instead of a queue.
			var semaphore = Semaphore;
			if (semaphore == null) return false;
			string fullPath = Path.GetFullPath(absoluteBgmPath);
			if (!QueuedFiles.Add(fullPath)) return false;
			Jobs.Push(fullPath);
			semaphore.Release();
			return true;
		}
	}

	private static void Scan(Semaphore workerSemaphore) {
		try {
			while (true) {
				workerSemaphore.WaitOne();
				if (!ReferenceEquals(Semaphore, workerSemaphore)) return;

				int jobCount;
				string absoluteBgmPath;
				bool firstActive;
				lock (LockObject) {
					if (!ReferenceEquals(Semaphore, workerSemaphore)) return;
					if (Jobs.Count == 0) continue;
					jobCount = Jobs.Count;
					absoluteBgmPath = Jobs.Pop();
					firstActive = ActiveScans++ == 0;
				}
				if (firstActive) RaiseScanningStateChanged(true);

				var tracePrefix = $"{nameof(LoudnessMetadataScanner)}.{nameof(Scan)}";

				try {
					if (!File.Exists(absoluteBgmPath)) {
						Trace.TraceWarning($"{tracePrefix}: Scanning jobs outstanding: {jobCount - 1}. Missing audio file. Skipping {absoluteBgmPath}...");
						continue;
					}

					var loudnessMetadataPath = GetLoudnessMetadataPath(absoluteBgmPath);

					if (File.Exists(loudnessMetadataPath)) {
						Trace.TraceWarning($"{tracePrefix}: Scanning jobs outstanding: {jobCount - 1}. Pre-existing metadata. Skipping {absoluteBgmPath}...");
						continue;
					}

					Trace.TraceInformation($"{tracePrefix}: Scanning jobs outstanding: {jobCount}. Scanning {absoluteBgmPath}...");
					var stopwatch = Stopwatch.StartNew();

					if (SelectedScanner == BuiltInScannerName) {
						var (integrated, truePeak) = FfmpegLoudnessAnalyzer.Measure(absoluteBgmPath);
						WriteMeasuredMetadata(loudnessMetadataPath, integrated, truePeak);
					} else if (SelectedScanner == FfmpegExeFileName)
						ScanWithFfmpeg(absoluteBgmPath, loudnessMetadataPath);
					else {
						File.Delete(loudnessMetadataPath);
						var arguments = $"-it --xml -f \"{Path.GetFileName(loudnessMetadataPath)}\" \"{Path.GetFileName(absoluteBgmPath)}\"";
						Execute(Path.GetDirectoryName(absoluteBgmPath), Bs1770GainExeFileName, arguments, true);
					}

					var seconds = stopwatch.Elapsed.TotalSeconds;
					double averageSeconds;
					lock (ScanStatsLock) {
						RecentFileScanDurations.Enqueue(seconds);
						while (RecentFileScanDurations.Count > 20) {
							RecentFileScanDurations.Dequeue();
						}
						averageSeconds = RecentFileScanDurations.Average();
					}
					Trace.TraceInformation($"{tracePrefix}: Scanned in {seconds}s. Estimated remaining: {(int)(averageSeconds * (jobCount - 1))}s.");
				} catch (Exception e) {
					Trace.TraceError($"{tracePrefix}: Encountered an exception while attempting to scan {absoluteBgmPath}");
					Trace.TraceError(e.ToString());
				} finally {
					bool noActiveScans;
					bool scanDrained;
					lock (LockObject) {
						QueuedFiles.Remove(absoluteBgmPath);
						ActiveScans--;
						noActiveScans = ActiveScans == 0;
						scanDrained = noActiveScans && Jobs.Count == 0 && ScanningThreads != null;
					}
					if (noActiveScans) RaiseScanningStateChanged(false);
					if (scanDrained) BackgroundScanCompleted?.Invoke(null, EventArgs.Empty);
				}
			}
		} catch (Exception e) {
			var tracePrefix = $"{nameof(LoudnessMetadataScanner)}.{nameof(Scan)}";
			Trace.TraceError($"{tracePrefix}: caught an exception at the level of the thread method. The background scanning thread will now terminate.");
			Trace.TraceError(e.ToString());
		}
	}

	private static string? GetAvailableScanner()
		=> SelectScanner(FfmpegLoudnessAnalyzer.IsAvailable(), OperatingSystem.IsLinux(), OperatingSystem.IsWindows(), IsExecutableAvailable);

	// The in-process scan through the game's bundled FFmpeg libraries is preferred everywhere
	// (same libavfilter ebur128 measurement as the CLI, no external tool needed). Failing that,
	// Linux falls back to an installed ffmpeg; Windows to ffmpeg then bs1770gain.exe; other
	// desktop platforms keep the historical bs1770gain.exe requirement.
	internal static string? SelectScanner(bool builtInAvailable, bool isLinux, bool isWindows, Func<string, bool> isExecutableAvailable) {
		if (builtInAvailable) return BuiltInScannerName;
		if (isLinux || isWindows) {
			if (isExecutableAvailable(FfmpegExeFileName)) return FfmpegExeFileName;
			if (isLinux) return null;
		}
		return isExecutableAvailable(Bs1770GainExeFileName) ? Bs1770GainExeFileName : null;
	}

	private static bool IsExecutableAvailable(string executable) {
		try {
			Execute(null, executable, executable == FfmpegExeFileName ? "-version" : "-h");
			return true;
		} catch (Win32Exception) {
			return false;
		} catch (Exception e) {
			var tracePrefix = $"{nameof(LoudnessMetadataScanner)}.{nameof(IsExecutableAvailable)}";
			Trace.TraceError($"{tracePrefix}: Encountered an exception. Returning false...");
			Trace.TraceError(e.ToString());

			return false;
		}
	}

	internal static (double IntegratedLufs, double TruePeakDbfs) ParseFfmpegEbur128(string output) {
		Match integratedMatch = IntegratedLoudness.Match(output);
		Match truePeakMatch = TruePeak.Match(output);
		if (!integratedMatch.Success || !truePeakMatch.Success ||
			!double.TryParse(integratedMatch.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double integrated) ||
			!double.TryParse(truePeakMatch.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double truePeak) ||
			integrated <= -70 || truePeak >= 12.04)
			throw new FormatException("FFmpeg did not report valid integrated loudness and true-peak values.");
		return (integrated, truePeak);
	}

	internal static void ScanWithFfmpeg(string audioPath, string metadataPath) {
		var startInfo = new ProcessStartInfo(FfmpegExeFileName) {
			CreateNoWindow = true,
			RedirectStandardError = true,
			RedirectStandardOutput = true,
			UseShellExecute = false
		};
		startInfo.ArgumentList.Add("-hide_banner");
		startInfo.ArgumentList.Add("-nostats");
		startInfo.ArgumentList.Add("-i");
		startInfo.ArgumentList.Add(audioPath);
		startInfo.ArgumentList.Add("-af");
		startInfo.ArgumentList.Add("ebur128=peak=true");
		startInfo.ArgumentList.Add("-f");
		startInfo.ArgumentList.Add("null");
		startInfo.ArgumentList.Add("-");

		using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start ffmpeg.");
		try { process.PriorityClass = ProcessPriorityClass.BelowNormal; }
		catch (Exception e) when (e is Win32Exception or InvalidOperationException or PlatformNotSupportedException) { }
		string errorOutput = process.StandardError.ReadToEnd();
		process.StandardOutput.ReadToEnd();
		process.WaitForExit();
		if (process.ExitCode != 0)
			throw new InvalidOperationException($"ffmpeg loudness scan failed with exit code {process.ExitCode}: {errorOutput}");

		WriteFfmpegMetadata(metadataPath, errorOutput);
	}

	internal static void WriteFfmpegMetadata(string metadataPath, string ffmpegOutput) {
		var (integrated, truePeak) = ParseFfmpegEbur128(ffmpegOutput);
		WriteMeasuredMetadata(metadataPath, integrated, truePeak);
	}

	internal static void WriteMeasuredMetadata(string metadataPath, double integrated, double truePeak) {
		if (!double.IsFinite(integrated) || !double.IsFinite(truePeak) || integrated <= -70 || truePeak >= 12.04)
			throw new FormatException("The loudness measurement did not produce valid integrated loudness and true-peak values.");
		string temporaryPath = metadataPath + ".tmp";
		try {
			using (XmlWriter writer = XmlWriter.Create(temporaryPath, new XmlWriterSettings { Indent = true, Encoding = new System.Text.UTF8Encoding(false) })) {
				writer.WriteStartDocument();
				writer.WriteStartElement("bs1770gain");
				writer.WriteStartElement("track");
				writer.WriteAttributeString("ToTal", "1");
				writer.WriteAttributeString("Number", "1");
				writer.WriteStartElement("integrated");
				writer.WriteAttributeString("lufs", integrated.ToString("F2", CultureInfo.InvariantCulture));
				writer.WriteEndElement();
				writer.WriteStartElement("true-peak");
				writer.WriteAttributeString("tpfs", truePeak.ToString("F2", CultureInfo.InvariantCulture));
				writer.WriteEndElement();
				writer.WriteEndElement();
				writer.WriteEndElement();
				writer.WriteEndDocument();
			}
			File.Move(temporaryPath, metadataPath, overwrite: true);
		} finally {
			if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
		}
	}

	private static string Execute(
		string? workingDirectory, string fileName, string arguments, bool shouldFailOnStdErrDataReceived = false) {
		var processStartInfo = new ProcessStartInfo(fileName, arguments) {
			CreateNoWindow = true,
			RedirectStandardError = true,
			RedirectStandardOutput = true,
			UseShellExecute = false,
			WorkingDirectory = workingDirectory ?? ""
		};

		var stdoutWriter = new StringWriter();
		var stderrWriter = new StringWriter();
		using (var process = Process.Start(processStartInfo)!) {
			process.OutputDataReceived += (s, e) => {
				if (e.Data != null) {
					stdoutWriter.Write(e.Data);
					stdoutWriter.Write(Environment.NewLine);
				}
			};

			var errorDataReceived = false;
			process.ErrorDataReceived += (s, e) => {
				if (e.Data != null) {
					errorDataReceived = true;
					stderrWriter.Write(e.Data);
					stderrWriter.Write(Environment.NewLine);
				}
			};

			process.BeginOutputReadLine();
			process.BeginErrorReadLine();
			process.WaitForExit();

			if ((shouldFailOnStdErrDataReceived && errorDataReceived) || process.ExitCode != 0) {
				var stderr = stderrWriter.ToString();
				if (string.IsNullOrEmpty(stderr)) {
					stderr = stdoutWriter.ToString();
				}

				throw new Exception(
					$"Execution of {processStartInfo.FileName} with arguments {processStartInfo.Arguments} failed with exit code {process.ExitCode}: {stderr}");
			}

			return stdoutWriter.ToString();
		}
	}

	private static void RaiseScanningStateChanged(bool isActivelyScanning) {
		ScanningStateChanged?.Invoke(null, new ScanningStateChangedEventArgs(isActivelyScanning));
	}

	public class ScanningStateChangedEventArgs : EventArgs {
		public ScanningStateChangedEventArgs(bool isActivelyScanning) {
			IsActivelyScanning = isActivelyScanning;
		}

		public bool IsActivelyScanning { get; private set; }
	}

	public static event EventHandler<ScanningStateChangedEventArgs>? ScanningStateChanged;
}
