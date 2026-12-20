using System;
using System.Diagnostics;
using FDK;
using Xunit;

namespace OpenTaiko.Tests;

public class IdlePowerSaverTests : IDisposable {
	public void Dispose() => IdlePowerSaver.Update(false, 0, Environment.TickCount64);

	[Fact]
	public void IdlesAfterTheTimeoutAndWakesOnInput() {
		IdlePowerSaver.NotifyActivity(1000);
		IdlePowerSaver.Update(true, 500, 1499);
		Assert.False(IdlePowerSaver.IsIdle);
		IdlePowerSaver.Update(true, 500, 1500);
		Assert.True(IdlePowerSaver.IsIdle);
		IdlePowerSaver.NotifyActivity(1600);
		IdlePowerSaver.Update(true, 500, 1601);
		Assert.False(IdlePowerSaver.IsIdle);
	}

	[Fact]
	public void ZeroTimeoutNeverIdles() {
		IdlePowerSaver.NotifyActivity(0);
		IdlePowerSaver.Update(true, 0, 1_000_000);
		Assert.False(IdlePowerSaver.IsIdle);
	}

	[Fact]
	public void TheScreenAfterASongGetsTheWholeTimeout() {
		IdlePowerSaver.NotifyActivity(0);
		IdlePowerSaver.Update(false, 500, 10_000);
		IdlePowerSaver.Update(true, 500, 10_499);
		Assert.False(IdlePowerSaver.IsIdle);
		IdlePowerSaver.Update(true, 500, 10_500);
		Assert.True(IdlePowerSaver.IsIdle);
	}

	[Fact]
	public void InputDuringAnIdleFrameEndsItsWait() {
		IdlePowerSaver.NotifyActivity(0);
		IdlePowerSaver.Update(true, 500, 500);
		var sw = Stopwatch.StartNew();
		Assert.True(IdlePowerSaver.WaitForNextFrame(0));
		Assert.True(sw.ElapsedMilliseconds >= IdlePowerSaver.IdleFrameMs - 20);
		IdlePowerSaver.NotifyActivity(501);
		Assert.False(IdlePowerSaver.WaitForNextFrame(0));
	}
}
