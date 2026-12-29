using System.Diagnostics;
using FDK;

namespace OpenTaiko;

/// <summary>
/// The automatic loudness target: measures all songs in the background and recommends their median loudness.
/// A new target waits for <see cref="TakeNewTarget"/>, which a starting song calls, so nothing playing changes its volume.
/// </summary>
internal static class SongLibraryLoudness {
	internal const double HighestTarget = -14;   // leaves room for hit sounds on top of loud songs

	private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase) { ".ogg", ".mp3", ".wav", ".opus", ".flac", ".m4a" };
	private static readonly object Lock = new();
	private static CancellationTokenSource? _run;
	private static string[] _roots = [];
	private static bool _queued;
	private static double? _newTarget;

	static SongLibraryLoudness() => LoudnessMetadataScanner.QueueFinished += (_, _) => {
		lock (Lock) {
			if (!_queued || _run == null) return;   // only single songs were measured
			_queued = false;
			StartThread(queueMissing: false);
		}
	};

	/// <summary>Start or stop the scanner and the library scan as set in <paramref name="config"/>.</summary>
	public static void ApplySettings(CConfigIni config) {
		Stop();
		LoudnessMetadataScanner.StopBackgroundScanning(joinImmediately: false);
		LoudnessMetadataScanner.ClearQueue();
		LoudnessMetadataScanner.UseBundledFfmpeg = config.ScanSongLoudness || config.AutoLoudnessTarget;
		LoudnessMetadataScanner.StartBackgroundScanning();
		if (config.AutoLoudnessTarget)
			Start(config.strSongsPath.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(path => Path.GetFullPath(path, OpenTaiko.strEXEFolder)));
	}

	internal static void Start(IEnumerable<string> roots) {
		lock (Lock) {
			Stop();
			_roots = roots.Distinct().ToArray();
			_run = new CancellationTokenSource();
			StartThread(queueMissing: true);
		}
	}

	internal static void Stop() {
		lock (Lock) {
			_run?.Cancel();
			_run = null;
			_queued = false;
			_newTarget = null;
		}
	}

	/// <summary>The target to use from now on, if there is a new one.</summary>
	public static double? TakeNewTarget() {
		lock (Lock) {
			double? target = _newTarget;
			_newTarget = null;
			return target;
		}
	}

	private static void StartThread(bool queueMissing) {
		string[] roots = _roots;
		CancellationToken cancelled = _run!.Token;
		new Thread(() => Run(roots, queueMissing, cancelled)) {
			IsBackground = true,
			Name = "Song library loudness",
			Priority = ThreadPriority.Lowest
		}.Start();
	}

	private static void Run(string[] roots, bool queueMissing, CancellationToken cancelled) {
		try {
			var measured = new List<double>();
			var missing = new List<string>();
			foreach (string song in roots.SelectMany(AudioFiles)) {
				if (cancelled.IsCancellationRequested) return;
				if (!LoudnessMetadataScanner.HasMetadata(song)) missing.Add(song);
				else if (LoudnessMetadataScanner.LoadForAudioPath(song) is { } loudness) measured.Add(loudness.Integrated.ToDouble());
			}
			double? target = Recommend(measured);
			lock (Lock) {
				if (cancelled.IsCancellationRequested) return;
				if (target != null) _newTarget = target;
				if (queueMissing && missing.Count > 0) {
					_queued = true;
					LoudnessMetadataScanner.Queue(missing);
				}
			}
			Trace.TraceInformation($"Song library loudness: {measured.Count} files measured, {missing.Count} not; target {target?.ToString("F1") ?? "unchanged"} LUFS.");
		} catch (Exception e) {
			Trace.TraceError($"Song library loudness: {e}");
		}
	}

	private static IEnumerable<string> AudioFiles(string root)
		=> Directory.Exists(root)
			? Directory.EnumerateFiles(root, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
				.Where(file => AudioExtensions.Contains(Path.GetExtension(file)))
			: [];

	// the median: a few very loud or quiet songs do not move it
	internal static double? Recommend(List<double> measured) {
		if (measured.Count == 0) return null;
		measured.Sort();
		double median = (measured[(measured.Count - 1) / 2] + measured[measured.Count / 2]) / 2;
		return Math.Round(Math.Min(median, HighestTarget), 1);
	}
}
