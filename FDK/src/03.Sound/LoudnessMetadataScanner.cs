using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Xml;
using System.Xml.XPath;

namespace FDK;

/// <summary>
/// The LoudnessMetadataScanner plays two roles:
/// 1. Scanning of song audio files using the FFmpeg libraries that come with the game
///    (when <see cref="UseBundledFfmpeg"/> is on) or BS1770GAIN (http://bs1770gain.sourceforge.net/,
///    when installed) to determine their perceived loudness. Running on a background thread while not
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
	private const string Bs1770GainExeFileName = "bs1770gain.exe";

	private static readonly Stack<string> Jobs = new Stack<string>();
	private static readonly object LockObject = new object();

	// one run of the scanning threads; scanning that is stopped and started again gets a new one
	private sealed class Session {
		public required Semaphore Semaphore;
		public required Thread[] Threads;
		public int Scanning;   // threads with a file at hand
		public bool Scanned;   // something since the queue was last empty
	}
	private static Session? Current;
	private static readonly HashSet<string> InProgress = [];   // the metadata files being made

	/// <summary>How many songs wait for their measurement, with those being measured.</summary>
	public static int Remaining {
		get { lock (LockObject) return Jobs.Count + (Current?.Scanning ?? 0); }
	}

	// the FFmpeg libraries can measure several files at a time; a quarter of the CPU leaves the menus smooth
	private static int ThreadCount(bool bundled) => bundled ? Math.Clamp(Environment.ProcessorCount / 4, 1, 8) : 1;

	/// <summary>Scan with the FFmpeg libraries that come with the game. Takes effect at the next <see cref="StartBackgroundScanning"/>.</summary>
	public static bool UseBundledFfmpeg { get; set; }

	public static void StartBackgroundScanning() {
		var tracePrefix = $"{nameof(LoudnessMetadataScanner)}.{nameof(StartBackgroundScanning)}";

		bool bundled = UseBundledFfmpeg && FfmpegLoudnessAnalyzer.IsAvailable();
		if (!bundled && !IsBs1770GainAvailable()) {
			Trace.TraceInformation($"{tracePrefix}: No loudness scanner is in use. A background scanning thread will not be started.");
			return;
		}

		Trace.TraceInformation($"{tracePrefix}: Scanning with {(bundled ? "the bundled FFmpeg libraries" : "BS1770GAIN")}. Starting background scanning thread...");

		lock (LockObject) {
			if (Current != null) return;
			var session = new Session {
				Semaphore = new Semaphore(Jobs.Count, int.MaxValue),
				Threads = new Thread[ThreadCount(bundled)],
			};
			for (int i = 0; i < session.Threads.Length; i++)
				session.Threads[i] = new Thread(() => Scan(session, bundled)) {
					IsBackground = true,
					Name = "LoudnessMetadataScanner background scanning thread.",
					Priority = ThreadPriority.Lowest
				};
			Current = session;
			foreach (Thread thread in session.Threads) thread.Start();
		}

		Trace.TraceInformation($"{tracePrefix}: Background scanning thread started.");
	}

	public static void StopBackgroundScanning(bool joinImmediately) {
		var session = Volatile.Read(ref Current);
		if (session == null) return;

		var tracePrefix = $"{nameof(LoudnessMetadataScanner)}.{nameof(StopBackgroundScanning)}";

		Trace.TraceInformation($"{tracePrefix}: Stopping background scanning thread...");

		lock (LockObject) {
			if (Current != session) return;
			Current = null;
			session.Semaphore.Release(session.Threads.Length);
		}

		if (joinImmediately) {
			foreach (Thread thread in session.Threads) thread.Join();
		}

		Trace.TraceInformation($"{tracePrefix}: Background scanning thread stopped.");
	}

	public static LoudnessMetadata? LoadForAudioPath(string absoluteBgmPath) {
		try {
			var loudnessMetadataPath = GetLoudnessMetadataPath(absoluteBgmPath);

			if (HasMetadata(absoluteBgmPath)) {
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

		if (xPathDocument.CreateNavigator().SelectSingleNode(UnusableMark) != null) return null;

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

	private const string UnusableMark = "/bs1770gain[@unusable]";

	/// <summary>Whether the song was measured. That holds for one that could not be, until its audio file changes.</summary>
	public static bool HasMetadata(string absoluteBgmPath) {
		string path = GetLoudnessMetadataPath(absoluteBgmPath);
		if (!File.Exists(path)) return false;
		if (File.GetLastWriteTimeUtc(absoluteBgmPath) <= File.GetLastWriteTimeUtc(path)) return true;
		try {
			return new XPathDocument(path).CreateNavigator().SelectSingleNode(UnusableMark) == null;
		} catch (Exception e) when (e is IOException or XmlException) {
			return true;
		}
	}

	/// <summary>Scan many files. Songs that are loaded meanwhile come first.</summary>
	public static void Queue(IReadOnlyCollection<string> absoluteBgmPaths) {
		lock (LockObject) {
			foreach (string path in absoluteBgmPaths) Jobs.Push(path);
			if (absoluteBgmPaths.Count > 0) Current?.Semaphore.Release(absoluteBgmPaths.Count);
		}
	}

	public static void ClearQueue() {
		lock (LockObject) Jobs.Clear();
	}

	/// <summary>Raised on the scanning thread when nothing is left to scan.</summary>
	public static event EventHandler? QueueFinished;

	private static void SubmitForBackgroundScanning(string absoluteBgmPath) {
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
			var semaphore = Current?.Semaphore;
			if (semaphore != null && (Jobs.Count == 0 || Jobs.Peek() != absoluteBgmPath)) {
				Jobs.Push(absoluteBgmPath);
				semaphore.Release();
			}
		}
	}

	private static void Scan(Session session, bool bundled) {
		bool IsStopped() => !ReferenceEquals(Volatile.Read(ref Current), session);
		var tracePrefix = $"{nameof(LoudnessMetadataScanner)}.{nameof(Scan)}";
		try {
			while (true) {
				session.Semaphore.WaitOne();

				int jobCount;
				string absoluteBgmPath, loudnessMetadataPath;
				lock (LockObject) {
					if (IsStopped()) return;
					if (Jobs.Count == 0) continue;
					jobCount = Jobs.Count;
					absoluteBgmPath = Jobs.Pop();
					loudnessMetadataPath = GetLoudnessMetadataPath(absoluteBgmPath);
					if (!InProgress.Add(loudnessMetadataPath)) continue;   // submitted twice
					session.Scanning++;
					session.Scanned = true;
				}
				RaiseScanningStateChanged(true);

				bool stopped = false, finished;
				try {
					ScanFile(absoluteBgmPath, loudnessMetadataPath, jobCount, bundled, IsStopped);
				} catch (OperationCanceledException) {
					stopped = true;   // a song starts, or the game closes: this file is scanned first when scanning goes on
				} catch (Exception e) {
					Trace.TraceError($"{tracePrefix}: Encountered an exception while attempting to scan {absoluteBgmPath}");
					Trace.TraceError(e.ToString());
				}

				bool idle;
				lock (LockObject) {
					InProgress.Remove(loudnessMetadataPath);
					session.Scanning--;
					if (stopped) {
						Jobs.Push(absoluteBgmPath);
						Current?.Semaphore.Release();
					}
					idle = Jobs.Count == 0 && session.Scanning == 0 || IsStopped() && (Current?.Scanning ?? 0) == 0;
					finished = idle && !IsStopped() && session.Scanned;
					if (finished) session.Scanned = false;
				}
				if (idle) RaiseScanningStateChanged(false);
				if (finished) QueueFinished?.Invoke(null, EventArgs.Empty);
				if (stopped) return;
			}
		} catch (Exception e) {
			Trace.TraceError($"{tracePrefix}: caught an exception at the level of the thread method. The background scanning thread will now terminate.");
			Trace.TraceError(e.ToString());
		}
	}

	private static void ScanFile(string absoluteBgmPath, string loudnessMetadataPath, int jobCount, bool bundled, Func<bool> isStopped) {
		var tracePrefix = $"{nameof(LoudnessMetadataScanner)}.{nameof(Scan)}";
		if (!File.Exists(absoluteBgmPath)) {
			Trace.TraceWarning($"{tracePrefix}: Scanning jobs outstanding: {jobCount - 1}. Missing audio file. Skipping {absoluteBgmPath}...");
			return;
		}
		if (HasMetadata(absoluteBgmPath)) {
			Trace.TraceWarning($"{tracePrefix}: Scanning jobs outstanding: {jobCount - 1}. Pre-existing metadata. Skipping {absoluteBgmPath}...");
			return;
		}

		Trace.TraceInformation($"{tracePrefix}: Scanning jobs outstanding: {jobCount}. Scanning {absoluteBgmPath}...");
		var stopwatch = Stopwatch.StartNew();
		if (bundled) {
			try {
				var (integrated, truePeak) = FfmpegLoudnessAnalyzer.Measure(absoluteBgmPath, isStopped);
				WriteMetadata(loudnessMetadataPath, integrated, truePeak);
			} catch (Exception e) when (e is InvalidOperationException or FormatException) {
				// silent, damaged or not audio: without the mark it would be tried again at every start
				Trace.TraceWarning($"{tracePrefix}: {absoluteBgmPath} keeps its own volume: {e.Message}");
				WriteMark(loudnessMetadataPath);
				return;
			}
		} else {
			File.Delete(loudnessMetadataPath);
			var arguments = $"-it --xml -f \"{Path.GetFileName(loudnessMetadataPath)}\" \"{Path.GetFileName(absoluteBgmPath)}\"";
			Execute(Path.GetDirectoryName(absoluteBgmPath), Bs1770GainExeFileName, arguments, true);
		}
		Trace.TraceInformation($"{tracePrefix}: Scanned in {stopwatch.Elapsed.TotalSeconds:F2}s.");
	}

	// the part of BS1770GAIN's format that is read above
	internal static void WriteMetadata(string loudnessMetadataPath, double integrated, double truePeak) {
		if (!double.IsFinite(integrated) || !double.IsFinite(truePeak) || integrated <= -70.0 || truePeak >= 12.04)
			throw new FormatException($"No usable loudness was measured (integrated {integrated} LUFS, true peak {truePeak} dB).");
		WriteFile(loudnessMetadataPath, writer => {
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
		});
	}

	// "cannot be measured"
	private static void WriteMark(string loudnessMetadataPath)
		=> WriteFile(loudnessMetadataPath, writer => writer.WriteAttributeString("unusable", "true"));

	private static void WriteFile(string loudnessMetadataPath, Action<XmlWriter> writeContent) {
		string temporaryPath = loudnessMetadataPath + ".tmp";
		try {
			using (var writer = XmlWriter.Create(temporaryPath, new XmlWriterSettings { Indent = true })) {
				writer.WriteStartElement("bs1770gain");
				writeContent(writer);
				writer.WriteEndElement();
			}
			File.Move(temporaryPath, loudnessMetadataPath, overwrite: true);
		} finally {
			File.Delete(temporaryPath);
		}
	}

	private static bool IsBs1770GainAvailable() {
		try {
			Execute(null, Bs1770GainExeFileName, "-h");
			return true;
		} catch (Win32Exception) {
			return false;
		} catch (Exception e) {
			var tracePrefix = $"{nameof(LoudnessMetadataScanner)}.{nameof(IsBs1770GainAvailable)}";
			Trace.TraceError($"{tracePrefix}: Encountered an exception. Returning false...");
			Trace.TraceError(e.ToString());

			return false;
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
