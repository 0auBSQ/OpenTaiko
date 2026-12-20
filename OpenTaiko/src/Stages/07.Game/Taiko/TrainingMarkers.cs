using System.Diagnostics;
using System.Text.Json;

namespace OpenTaiko;

/// <summary>The bookmarks and the A-B loop of one chart and difficulty in training mode, kept between sessions.
/// Times are chart times in ms; -1 when a loop end is not set.</summary>
internal sealed class TrainingMarkers {
	public List<(long Time, int Measure)> Bookmarks { get; } = new();
	public double LoopStart = -1;
	public double LoopEnd = -1;

	public bool IsEmpty => this.Bookmarks.Count == 0 && this.LoopStart < 0 && this.LoopEnd < 0;

	private sealed class Stored {
		public List<long[]>? bookmarks { get; set; }
		public double loopStart { get; set; } = -1;
		public double loopEnd { get; set; } = -1;
	}

	public string ToJson() => JsonSerializer.Serialize(new Stored {
		bookmarks = this.Bookmarks.Select(b => new[] { b.Time, (long)b.Measure }).ToList(),
		loopStart = this.LoopStart,
		loopEnd = this.LoopEnd,
	});

	/// <summary>The markers from <see cref="ToJson"/>; none for an empty or unreadable text.</summary>
	public static TrainingMarkers Parse(string? json) {
		var markers = new TrainingMarkers();
		if (string.IsNullOrWhiteSpace(json)) return markers;
		try {
			var stored = JsonSerializer.Deserialize<Stored>(json);
			if (stored == null) return markers;
			foreach (var b in stored.bookmarks ?? new())
				if (b.Length >= 2) markers.Bookmarks.Add((b[0], (int)b[1]));
			markers.LoopStart = stored.loopStart;
			markers.LoopEnd = stored.loopEnd;
		} catch (JsonException) {
			return new TrainingMarkers();
		}
		return markers;
	}

	/// <summary>Only what fits the chart: markers past its end or before its start are dropped, and the bookmarks
	/// come sorted, each once.</summary>
	/// <param name="length">the chart's length in ms</param>
	/// <param name="measureCount">its number of measures</param>
	public TrainingMarkers FitTo(double length, int measureCount) {
		var fit = new TrainingMarkers();
		foreach (var b in this.Bookmarks.Where(b => b.Time >= 0 && b.Time <= length && b.Measure >= 1 && b.Measure <= measureCount)
					 .Distinct().OrderBy(b => b.Time))
			fit.Bookmarks.Add(b);
		static bool inChart(double t, double length) => t >= 0 && t <= length;
		fit.LoopStart = inChart(this.LoopStart, length) ? this.LoopStart : -1;
		fit.LoopEnd = inChart(this.LoopEnd, length) ? this.LoopEnd : -1;
		if (fit.LoopStart >= 0 && fit.LoopEnd >= 0 && fit.LoopStart > fit.LoopEnd)
			(fit.LoopStart, fit.LoopEnd) = (fit.LoopEnd, fit.LoopStart);
		return fit;
	}

	/// <summary>Key of a chart's markers: the chart file's MD5 (as replays use, so an edited chart starts afresh) and
	/// the difficulty.</summary>
	public static string Key(string chartMd5, int difficulty) => $"{chartMd5}_{difficulty}";
}

/// <summary>Training markers in the global database TrainingMarkers (with the other user data under LMDB).</summary>
internal static class TrainingMarkerStore {
	private static LuaDataStorage Open() => new(DataPath.GetAbsoluteDataPath("LMDB/TrainingMarkers"));

	public static TrainingMarkers Load(string key) {
		try {
			return TrainingMarkers.Parse(Open().Read(key));
		} catch (Exception e) {
			Trace.TraceWarning($"Training markers could not be read: {e.Message}");
			return new TrainingMarkers();
		}
	}

	public static void Save(string key, TrainingMarkers markers) {
		try {
			Open().Write(key, markers.IsEmpty ? "" : markers.ToJson());
		} catch (Exception e) {
			Trace.TraceWarning($"Training markers could not be saved: {e.Message}");
		}
	}
}
