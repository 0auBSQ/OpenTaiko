using System.Threading.Tasks;
using FDK;
using Xunit;

namespace OpenTaiko.Tests;

public class PipeWireRecoveryTests {
	[Fact]
	public void FaultedAndCancelledProbesDoNotBreakRecovery() {
		var recovery = new PipeWireRecovery(0);
		Assert.False(recovery.Poll(5000, () => Task.FromException<bool>(new System.InvalidOperationException())));
		Assert.False(recovery.Poll(5000, () => throw new System.InvalidOperationException()));
		Assert.False(recovery.Poll(15000, () => Task.FromCanceled<bool>(new System.Threading.CancellationToken(true))));
		Assert.False(recovery.Poll(15000, () => throw new System.InvalidOperationException()));
		Assert.False(recovery.Poll(35000, () => Task.FromResult(true)));
		Assert.True(recovery.Poll(35000, () => throw new System.InvalidOperationException()));
	}

	[Fact]
	public void WaitsBeforeProbingAndNeverOverlapsProbes() {
		var recovery = new PipeWireRecovery(1000);
		var completion = new TaskCompletionSource<bool>();
		int calls = 0;
		Task<bool> Probe() { calls++; return completion.Task; }
		Assert.False(recovery.Poll(5999, Probe));
		Assert.Equal(0, calls);
		Assert.False(recovery.Poll(6000, Probe));
		Assert.False(recovery.Poll(60000, Probe));
		Assert.Equal(1, calls);
		completion.SetResult(true);
		Assert.True(recovery.Poll(60001, Probe));
		Assert.True(recovery.Poll(60002, Probe));
		Assert.Equal(1, calls);
	}

	[Fact]
	public void FailedProbesBackOffAndCapAtThirtySeconds() {
		var recovery = new PipeWireRecovery(0);
		int calls = 0;
		Task<bool> Probe() { calls++; return Task.FromResult(false); }
		long tick = 5000;
		foreach (int delay in new[] { 10000, 20000, 30000, 30000 }) {
			Assert.False(recovery.Poll(tick, Probe));
			int before = calls;
			Assert.False(recovery.Poll(tick, Probe));
			Assert.False(recovery.Poll(tick + delay - 1, Probe));
			Assert.Equal(before, calls);
			tick += delay;
		}
		Assert.Equal(4, calls);
	}
}