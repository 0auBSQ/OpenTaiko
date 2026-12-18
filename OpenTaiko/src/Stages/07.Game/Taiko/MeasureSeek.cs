namespace OpenTaiko;

/// <summary>Auto-repeat of a held key, in steps to move. The longer it is held, the further each repeat goes, scaled
/// to the length of the chart: holding the key passes a chart of any length within about <see cref="SweepMs"/>.</summary>
internal sealed class SeekKeyRepeat {
	internal const int DelayMs = 300;
	internal const int IntervalMs = 50;
	internal const int SweepMs = 1500;

	private long msStart = -1;   // when repeating begins; -1: not held
	private long msNext;
	private int moved;

	public void Reset() => this.msStart = -1;

	/// <summary>1 on a press, then the steps of each repeat while the key stays held; 0 when there is nothing to do.</summary>
	/// <param name="total">steps from one end of the chart to the other</param>
	public int Poll(bool pressed, bool held, long msNow, int total) {
		if (pressed) {
			this.msStart = this.msNext = msNow + DelayMs;
			this.moved = 0;
			return 1;
		}
		if (!held) this.Reset();
		if (this.msStart < 0 || msNow < this.msNext) return 0;
		this.msNext = msNow + IntervalMs;

		double msHeld = msNow - this.msStart, sweep = msHeld / SweepMs;
		int distance = (int)Math.Min(total, 1 + msHeld / IntervalMs + total * sweep * sweep);
		int step = Math.Max(0, distance - this.moved);
		this.moved += step;
		return step;
	}
}

internal static class MeasureSeek {
	/// <summary>The measure (from 1) playing at a time.</summary>
	/// <param name="measureTimes">start of each measure, the first at index 0</param>
	public static int MeasureAt(IReadOnlyList<double> measureTimes, double time) {
		int measure = 1;
		for (int i = 1; i < measureTimes.Count && measureTimes[i] <= time; i++) measure = i + 1;
		return measure;
	}

	/// <summary>The loop after a click on a note or measure. Nothing set: it starts there. One end set: the loop spans
	/// from there to the click, whichever comes first. Both set: cleared. Times are -1 when not set.</summary>
	/// <param name="firstEnd">where the note or measure of the first click ends</param>
	public static (double start, double end, double firstEnd) ExtendLoop(double start, double end, double firstEnd, double clickStart, double clickEnd) {
		if (start >= 0 && end >= 0) return (-1, -1, -1);
		if (start < 0 && end < 0) return (clickStart, -1, clickEnd);
		double set = Math.Max(start, end);
		return (Math.Min(set, clickStart), Math.Max(Math.Max(set, firstEnd), clickEnd), -1);
	}

	/// <summary>The time some entries after (or, for a negative count, before) a time in an ascending list; the last
	/// one that way when there are fewer, and the time itself when there is none.</summary>
	public static double StepFrom(IReadOnlyList<double> times, double time, int count) {
		const double same = 0.5;   // ms
		for (; count > 0; count--) time = times.FirstOrDefault(t => t > time + same, time);
		for (; count < 0; count++) time = times.LastOrDefault(t => t < time - same, time);
		return time;
	}
}
