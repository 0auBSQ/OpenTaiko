using System;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	public class GameplayFrameBenchmarkTests {
		[Fact]
		public void RecordsOnlyPostWarmupFramesAndReportsTail() {
			var benchmark = new GameplayFrameBenchmark(1, 4);
			foreach (double time in new[] { 100d, 4d, 8d, 16d, 20d, 999d }) benchmark.Record(time, 10);
			Assert.True(benchmark.Complete);
			var report = benchmark.Report();
			Assert.Equal(new[] { 4d, 8d, 16d, 20d }, report.SamplesMs);
			Assert.Equal(12, report.MeanMs);
			Assert.Equal(8, report.P50Ms);
			Assert.Equal(20, report.P99Ms);
			Assert.Equal(1000d / 12d, report.AverageFps, 6);
			Assert.Equal(50, report.SlowestOnePercentFps);
			Assert.Equal(50, report.WorstFrameFps);
			Assert.Equal(1, report.Over60Hz);
			Assert.Equal(40, report.AllocatedBytes);
			Assert.Equal(10, report.AllocatedBytesPerFrame);
		}

		[Fact]
		public void RejectsInvalidAndEmptyMeasurements() {
			var benchmark = new GameplayFrameBenchmark(0, 1);
			Assert.Throws<ArgumentOutOfRangeException>(() => benchmark.Record(double.NaN));
			Assert.Throws<ArgumentOutOfRangeException>(() => benchmark.Record(-1));
			Assert.Throws<ArgumentOutOfRangeException>(() => benchmark.Record(1, -1));
			Assert.Throws<InvalidOperationException>(() => benchmark.Report());
		}
	}
}