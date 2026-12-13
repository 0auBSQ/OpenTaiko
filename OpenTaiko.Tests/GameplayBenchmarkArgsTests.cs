using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	public class GameplayBenchmarkArgsTests {
		[Fact]
		public void ParsesBenchmarkWorkloadWithoutChangingRecordMode() {
			var benchmark = CommandLineArgs.Parse(["--mode=benchmark", "--uid=chart", "--frames=1000", "--warmup=40", "--difficulties=3,4", "--gpu-sync"]);
			Assert.Equal(AppMode.Benchmark, benchmark.Mode);
			Assert.Equal("chart", benchmark.Uid);
			Assert.Equal(1000, benchmark.BenchmarkFrames);
			Assert.Equal(40, benchmark.BenchmarkWarmup);
			Assert.True(benchmark.BenchmarkGpuSync);
			Assert.Equal(new[] { 3, 4 }, benchmark.Difficulties);
			Assert.Null(benchmark.BenchmarkError);
			Assert.Equal(AppMode.Record, CommandLineArgs.Parse(["--mode=record", "--uid=chart"]).Mode);
			Assert.Equal("songs/chart.tja", CommandLineArgs.Parse(["--mode=benchmark", "--chart=songs/chart.tja"]).BenchmarkChart);
		}

		[Theory]
		[InlineData("--frames=0")]
		[InlineData("--frames=100001")]
		[InlineData("--warmup=-1")]
		[InlineData("--warmup=bad")]
		public void RejectsInvalidBenchmarkFrameCounts(string option) {
			Assert.NotNull(CommandLineArgs.Parse(["--mode=benchmark", option]).BenchmarkError);
		}
	}
}