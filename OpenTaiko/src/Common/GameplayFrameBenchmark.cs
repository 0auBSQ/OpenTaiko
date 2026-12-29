using System;
using System.Linq;

namespace OpenTaiko;

internal sealed class GameplayFrameBenchmark {
	private readonly double[] samples;
	private int warmupRemaining;
	private int count;
	private long allocatedBytes;

	internal GameplayFrameBenchmark(int warmup, int frameCount) {
		if (warmup < 0 || frameCount < 1) throw new ArgumentOutOfRangeException();
		warmupRemaining = warmup;
		samples = new double[frameCount];
	}

	internal int Count => count;
	internal bool Complete => count == samples.Length;

	internal void Record(double frameMs, long allocated = 0) {
		if (Complete) return;
		if (!double.IsFinite(frameMs) || frameMs < 0) throw new ArgumentOutOfRangeException(nameof(frameMs));
		if (allocated < 0) throw new ArgumentOutOfRangeException(nameof(allocated));
		if (warmupRemaining > 0) { warmupRemaining--; return; }
		samples[count++] = frameMs;
		allocatedBytes += allocated;
	}

	internal GameplayFrameReport Report() {
		if (count == 0) throw new InvalidOperationException("No gameplay frames were measured.");
		double[] chronological = samples[..count];
		double[] sorted = (double[])chronological.Clone();
		Array.Sort(sorted);
		int slowCount = Math.Max(1, (int)Math.Ceiling(count * 0.01));
		double slowMean = sorted.AsSpan(count - slowCount).ToArray().Average();
		return new GameplayFrameReport(count, chronological.Average(), Percentile(sorted, 0.5), Percentile(sorted, 0.95),
			Percentile(sorted, 0.99), sorted[^1], 1000 / Math.Max(chronological.Average(), 1e-9),
			1000 / Math.Max(slowMean, 1e-9), 1000 / Math.Max(sorted[^1], 1e-9),
			chronological.Count(ms => ms > 1000.0 / 120), chronological.Count(ms => ms > 1000.0 / 60),
			chronological.Count(ms => ms > 1000.0 / 30), allocatedBytes, (double)allocatedBytes / count, chronological);
	}

	private static double Percentile(double[] sorted, double fraction) => sorted[(int)Math.Ceiling(fraction * sorted.Length) - 1];
}

internal sealed record GameplayFrameReport(int Frames, double MeanMs, double P50Ms, double P95Ms, double P99Ms,
	double MaxMs, double AverageFps, double SlowestOnePercentFps, double WorstFrameFps,
	int Over120Hz, int Over60Hz, int Over30Hz, long AllocatedBytes, double AllocatedBytesPerFrame, double[] SamplesMs);