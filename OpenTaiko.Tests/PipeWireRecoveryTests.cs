using System;
using System.Threading;
using FDK;
using Xunit;

namespace OpenTaikoTests;

public class PipeWireRecoveryTests {
	private int attempts;

	// polls until the attempt started at this time is over and was looked at
	private void Attempt(PipeWireRecovery recovery, long now, Func<bool> result) {
		int before = attempts;
		recovery.Poll(now, () => { Interlocked.Increment(ref attempts); return result(); });
		Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref attempts) > before, 5000));
		Thread.Sleep(50);
		recovery.Poll(now, () => throw new InvalidOperationException());
	}

	private static void AssertWaits(PipeWireRecovery recovery, long now) {
		recovery.Poll(now, () => throw new Exception("too early"));
		Assert.False(recovery.Ready);
	}

	[Fact]
	public void PausesGrowToThirtySeconds() {
		var recovery = new PipeWireRecovery(0);
		AssertWaits(recovery, 4999);
		Attempt(recovery, 5000, () => false);
		Attempt(recovery, 15000, () => throw new InvalidOperationException());   // like one that did not work
		Attempt(recovery, 35000, () => false);
		Attempt(recovery, 65000, () => false);
		Assert.Equal(4, attempts);
		Attempt(recovery, 95000, () => true);
		Assert.True(recovery.Ready);
		recovery.Failed(95000);
		AssertWaits(recovery, 124999);
	}

	[Fact]
	public void OnlyOneAttemptAtATime() {
		var recovery = new PipeWireRecovery(0);
		using var goOn = new ManualResetEventSlim();
		int running = 0;
		for (int i = 0; i < 20; i++)
			recovery.Poll(5000 + i * 60000, () => { Interlocked.Increment(ref running); goOn.Wait(5000); return true; });
		Thread.Sleep(100);
		Assert.Equal(1, Volatile.Read(ref running));
		Assert.False(recovery.Ready);
		goOn.Set();
		Thread.Sleep(100);
		recovery.Poll(0, () => false);
		Assert.True(recovery.Ready);
	}
}
