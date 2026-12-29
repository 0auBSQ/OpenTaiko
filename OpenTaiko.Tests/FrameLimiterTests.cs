using FDK;
using Xunit;

namespace OpenTaiko.Tests;

public class FrameLimiterTests {
	[Fact]
	public void LateWakeUpsDoNotLowerTheAverageRate() {
		var limiter = new FrameLimiter();
		double now = 1000;
		limiter.NextWaitMs(now, 60);
		int frames = 0;
		for (; now < 11_000; frames++)
			now += 2 + limiter.NextWaitMs(now + 2, 60) + 0.5;   // 2 ms of work, each sleep 0.5 ms late
		Assert.InRange(frames, 595, 605);
	}

	[Fact]
	public void ASlowFrameIsNotCaughtUpWithABurst() {
		var limiter = new FrameLimiter();
		limiter.NextWaitMs(1000, 100);
		Assert.Equal(0, limiter.NextWaitMs(5000, 100));
		Assert.Equal(9, limiter.NextWaitMs(5001, 100), 3);
	}

	[Fact]
	public void ZeroMeansNoLimit() {
		var limiter = new FrameLimiter();
		Assert.Equal(0, limiter.NextWaitMs(1000, 0));
		Assert.Equal(0, limiter.NextWaitMs(1000.1, 0));
	}
}
