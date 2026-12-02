using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using FDK;
using ManagedBass;
using Xunit;

namespace OpenTaiko.Tests;

[CollectionDefinition("PipeWire device", DisableParallelization = true)]
public class PipeWireDeviceCollection { }

[Collection("PipeWire device")]
public class PipeWireDeviceTests {
	[Theory]
	[InlineData(1000, 1000, 48000, 32, false)]
	[InlineData(1000, 3000, 48000, 32, false)]
	[InlineData(1000, 3001, 48000, 32, true)]
	[InlineData(3001, 3001, 48000, 32, false)]
	[InlineData(1000, 3001, 8000, 65536, false)]
	[InlineData(1000, 33769, 8000, 65536, true)]
	public void CallbackWatchdogAllowsNormalAndLargeBuffers(long last, long now, int rate, int frames, bool stalled) {
		Assert.Equal(stalled, CSoundDevicePipeWire.CallbacksStalled(last, now, rate, frames));
	}

	[Fact]
	public void LegacyBridgeMissingVersionedEntryPointFailsBeforeCallback() {
		if (Environment.GetEnvironmentVariable("OPENTAIKO_TEST_PIPEWIRE_LEGACY_BRIDGE") != "1") return;
		PipeWireNative.FillCallback fill = (_, _, _) => throw new InvalidOperationException("Legacy bridge must not invoke this callback.");
		Assert.Throws<EntryPointNotFoundException>(() => PipeWireNative.Open(48000, 32, null, 1, fill, IntPtr.Zero));
	}

	[Fact]
	public void OlderBridgeWithoutDisconnectStatusIsRejected() {
		if (Environment.GetEnvironmentVariable("OPENTAIKO_TEST_PIPEWIRE_OLD_STATUS_BRIDGE") != "1") return;
		Assert.Throws<EntryPointNotFoundException>(() => new CSoundDevicePipeWire(48000, 256));
	}

	[Fact]
	public void ForceGraphRateDefaultsOff() {
		var config = new global::OpenTaiko.CConfigIni();
		Assert.False(config.bPipeWireForceGraphRate);
		Assert.Equal(32, config.nPipeWireQuantum);
	}

	[Theory]
	[InlineData("alsa_output.test")]
	[InlineData("pw-bus:pci-0000%3A22%3A00.0-usb-0%3A2.4%3A1.0/analog-stereo")]
	public void PipeWireSettingsRoundTrip(string target) {
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		var config = new global::OpenTaiko.CConfigIni {
			bUsePipeWire = true,
			bPipeWireForceGraphRate = true,
			nPipeWireSampleRate = 768000,
			nPipeWireQuantum = 128,
			sPipeWireTarget = target,
		};
		string filePath = Path.Combine(Path.GetTempPath(), $"opentaiko-pipewire-{Guid.NewGuid():N}.ini");
		try {
			config.tExport(filePath);
			var loaded = new global::OpenTaiko.CConfigIni();
			loaded.LoadFromFile(filePath);
			Assert.True(loaded.bUsePipeWire);
			Assert.True(loaded.bPipeWireForceGraphRate);
			Assert.Equal(768000, loaded.nPipeWireSampleRate);
			Assert.Equal(128, loaded.nPipeWireQuantum);
			Assert.Equal(target, loaded.sPipeWireTarget);
		} finally {
			File.Delete(filePath);
		}
	}

	[Theory]
	[InlineData(48000, 256)]
	[InlineData(192000, 128)]
	[InlineData(768000, 256)]
	public void PipeWireMixerRunsAndReportsLatency(int sampleRate, int quantum) {
		if (!OperatingSystem.IsLinux() || Environment.GetEnvironmentVariable("OPENTAIKO_TEST_PIPEWIRE") != "1") return;
		using var device = new CSoundDevicePipeWire(sampleRate, quantum);
		Assert.True(SpinWait.SpinUntil(() => device.UpdateSystemTimeMs != CTimer.UnusedNum && device.OutputDelay >= 0, TimeSpan.FromSeconds(5)));
		Assert.Equal(ESoundDeviceType.PipeWire, device.SoundDeviceType);
		Assert.Equal((long)sampleRate * 4, device.nBytesPerSec);
		Assert.Equal(device.OutputDelay, device.BufferSize);
		Assert.True(SpinWait.SpinUntil(() => !device.Status.Contains("graph pending") && !device.Status.Contains("callback 0 frames"), TimeSpan.FromSeconds(5)));
		Assert.Contains($"{sampleRate} Hz / {quantum} frames requested", device.Status);
		device.StopOutput();
		device.StopOutput();
	}

	[Theory]
	[InlineData(48000, 32, false)]
	[InlineData(192000, 128, true)]
	public void PipeWireCanRequestLowLatencyGraphRate(int sampleRate, int frames, bool forceGraphRate) {
		if (!OperatingSystem.IsLinux() || Environment.GetEnvironmentVariable("OPENTAIKO_TEST_PIPEWIRE_FORCE_RATE") != "1") return;
		using var device = new CSoundDevicePipeWire(sampleRate, frames, forceGraphRate: forceGraphRate);
		Assert.True(SpinWait.SpinUntil(() => device.Status.Contains($"graph {sampleRate} Hz") && !device.Status.Contains("callback 0 frames"), TimeSpan.FromSeconds(3)), device.Status);
	}

	[Fact]
	public void PipeWireUnavailableAtStartupUsesSilentDevice() {
		string? serverPid = Environment.GetEnvironmentVariable("OPENTAIKO_TEST_STALLED_PIPEWIRE_PID");
		if (!OperatingSystem.IsLinux() || !int.TryParse(serverPid, out int processId)) return;
		SoundManager? manager = null;
		try {
			using (var stop = Process.Start("/bin/kill", $"-STOP {processId}")!) {
				stop.WaitForExit();
				Assert.Equal(0, stop.ExitCode);
			}
			var elapsed = Stopwatch.StartNew();
			manager = new SoundManager(null!, ESoundDeviceType.PipeWire, 10, 0, 0, 0, false, 48000, 256, "isolated-sink");
			Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(8), "Startup exceeded its bounded timeout.");
			Assert.Equal("Bass", manager.GetCurrentSoundDeviceType());
			Assert.Equal(0, Bass.CurrentDevice);
			Assert.NotNull(SoundManager.PlayTimer);
			long before = SoundManager.PlayTimer.Device.ElapsedTimeMs;
			Assert.True(SpinWait.SpinUntil(() => SoundManager.PlayTimer.Device.ElapsedTimeMs > before, TimeSpan.FromSeconds(3)), "Silent playback clock stopped.");
			AssertAutomaticRestoration(processId, manager);
		} finally {
			using (var resume = Process.Start("/bin/kill", $"-CONT {processId}")!) resume.WaitForExit();
			manager?.Dispose();
		}
	}

	[Fact]
	public void PipeWireCallbackStallTriggersSilentRecovery() {
		string? serverPid = Environment.GetEnvironmentVariable("OPENTAIKO_TEST_STALLED_PIPEWIRE_PID");
		if (!OperatingSystem.IsLinux() || !int.TryParse(serverPid, out int processId)) return;
		var manager = new SoundManager(null!, ESoundDeviceType.PipeWire, 10, 0, 0, 0, false, 48000, 256, "isolated-sink");
		try {
			Assert.Equal("PipeWire", manager.GetCurrentSoundDeviceType());
			Assert.False(SoundManager.IsDeviceChangeDue);
			using (var stop = Process.Start("/bin/kill", $"-STOP {processId}")!) {
				stop.WaitForExit();
				Assert.Equal(0, stop.ExitCode);
			}
			Assert.True(SpinWait.SpinUntil(() => SoundManager.IsDeviceChangeDue, TimeSpan.FromSeconds(5)), "Missing callbacks did not trigger recovery.");
			var elapsed = Stopwatch.StartNew();
			SoundManager.tCheckDeviceChange();
			Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(8), "Recovery exceeded its bounded timeout.");
			Assert.Equal("Bass", manager.GetCurrentSoundDeviceType());
			Assert.Equal(0, Bass.CurrentDevice);
			Assert.NotNull(SoundManager.PlayTimer);
			Assert.False(SoundManager.IsDeviceChangeDue);
			long before = SoundManager.PlayTimer.Device.ElapsedTimeMs;
			Assert.True(SpinWait.SpinUntil(() => SoundManager.PlayTimer.Device.ElapsedTimeMs > before, TimeSpan.FromSeconds(3)), "Recovered silent playback clock stopped.");
			var probeWait = Stopwatch.StartNew();
			var spinner = new SpinWait();
			while (probeWait.Elapsed < TimeSpan.FromSeconds(9)) {
				var poll = Stopwatch.StartNew();
				Assert.False(SoundManager.IsDeviceChangeDue);
				Assert.True(poll.Elapsed < TimeSpan.FromSeconds(1), "Background probing blocked the game thread.");
				spinner.SpinOnce();
			}
			AssertAutomaticRestoration(processId, manager);
		} finally {
			using (var resume = Process.Start("/bin/kill", $"-CONT {processId}")!) resume.WaitForExit();
			manager.Dispose();
		}
	}

	private static void AssertAutomaticRestoration(int processId, SoundManager manager) {
		var timer = SoundManager.PlayTimer;
		using (var resume = Process.Start("/bin/kill", $"-CONT {processId}")!) {
			resume.WaitForExit();
			Assert.Equal(0, resume.ExitCode);
		}
		Assert.True(SpinWait.SpinUntil(() => SoundManager.IsDeviceChangeDue, TimeSpan.FromSeconds(12)), "Recovered PipeWire output was not detected.");
		SoundManager.tCheckDeviceChange();
		Assert.Equal("PipeWire", manager.GetCurrentSoundDeviceType());
		Assert.Same(timer, SoundManager.PlayTimer);
		Assert.False(SoundManager.IsDeviceChangeDue);
		long before = SoundManager.PlayTimer.Device.ElapsedTimeMs;
		Assert.True(SpinWait.SpinUntil(() => SoundManager.PlayTimer.Device.ElapsedTimeMs > before, TimeSpan.FromSeconds(3)), "Restored PipeWire playback clock stopped.");
	}

	[Fact]
	public void PipeWireDisconnectTriggersDeviceRecovery() {
		string? serverPid = Environment.GetEnvironmentVariable("OPENTAIKO_TEST_PRIVATE_PIPEWIRE_PID");
		if (!OperatingSystem.IsLinux() || !int.TryParse(serverPid, out int processId)) return;
		var manager = new SoundManager(null!, ESoundDeviceType.PipeWire, 10, 0, 0, 0, false, 48000, 256);
		try {
			Assert.Equal("PipeWire", manager.GetCurrentSoundDeviceType());
			Assert.False(SoundManager.IsDeviceChangeDue);
			using var server = Process.GetProcessById(processId);
			server.Kill();
			Assert.True(SpinWait.SpinUntil(() => SoundManager.IsDeviceChangeDue, TimeSpan.FromSeconds(5)), "PipeWire disconnect did not trigger recovery.");
			SoundManager.tCheckDeviceChange();
			Assert.Equal("Bass", manager.GetCurrentSoundDeviceType());
			Assert.NotNull(SoundManager.PlayTimer);
			Assert.True(manager.GetSoundDelay() >= 0, "Recovery did not create an output or silent device.");
		} finally {
			manager.Dispose();
		}
	}

	[Fact]
	public void PipeWirePullsAudioFromBassMixer() {
		if (!OperatingSystem.IsLinux() || Environment.GetEnvironmentVariable("OPENTAIKO_TEST_PIPEWIRE") != "1") return;
		using var device = new CSoundDevicePipeWire(48000, 256);
		device.nMasterVolume = 0;
		int callbacks = 0;
		byte[] samples = new byte[65536];
		byte[] sample = BitConverter.GetBytes(0.001f);
		for (int index = 0; index < samples.Length; index += sample.Length)
			Array.Copy(sample, 0, samples, index, sample.Length);
		StreamProcedure source = (_, buffer, length, _) => {
			int count = Math.Min(length, samples.Length);
			Marshal.Copy(samples, 0, buffer, count);
			Interlocked.Increment(ref callbacks);
			return count;
		};
		var sound = new CSound(ESoundGroup.SongPlayback);
		try {
			device.tCreateUserSound(48000, 2, 0, source, sound);
			sound.tPlay();
			Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref callbacks) > 0, TimeSpan.FromSeconds(5)), "PipeWire did not pull the BASS source stream.");
		} finally {
			device.StopOutput();
			sound.tDispose(true);
			GC.KeepAlive(source);
		}
	}
}