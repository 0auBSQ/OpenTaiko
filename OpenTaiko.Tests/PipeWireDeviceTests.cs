using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using FDK;
using ManagedBass;
using Xunit;

namespace OpenTaikoTests;

[CollectionDefinition("PipeWire device", DisableParallelization = true)]
public class PipeWireDeviceCollection { }

[Collection("PipeWire device")]
public class PipeWireDeviceTests {
	[Fact]
	public void PipeWireIsOffAndAsksForAModestBufferByDefault() {
		var config = new OpenTaiko.CConfigIni();
		Assert.False(config.bUsePipeWire);
		Assert.False(config.bPipeWireForceGraphRate);
		Assert.Equal(256, config.nPipeWireQuantum);
	}

	[Fact]
	public void PipeWireSettingsRoundTrip() {
		const string target = "alsa_output.test";
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		var config = new OpenTaiko.CConfigIni {
			bUsePipeWire = true,
			bPipeWireForceGraphRate = true,
			nPipeWireSampleRate = 768000,
			nPipeWireQuantum = 128,
			sPipeWireTarget = target,
		};
		string filePath = Path.Combine(Path.GetTempPath(), $"opentaiko-pipewire-{Guid.NewGuid():N}.ini");
		try {
			config.tExport(filePath);
			var loaded = new OpenTaiko.CConfigIni();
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
		Assert.Equal((long)sampleRate * 8, device.nBytesPerSec);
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
	public void FrozenPipeWireAtStartupDoesNotHangTheGame() {
		string? serverPid = Environment.GetEnvironmentVariable("OPENTAIKO_TEST_STALLED_PIPEWIRE_PID");
		if (!OperatingSystem.IsLinux() || !int.TryParse(serverPid, out int processId)) return;
		SoundManager? manager = null;
		try {
			Signal("-STOP", processId);
			var elapsed = Stopwatch.StartNew();
			manager = new SoundManager(null!, ESoundDeviceType.PipeWire, 10, 0, 0, 0, false, 48000, 256, "isolated-sink");
			Console.WriteLine($"frozen start: {elapsed.ElapsedMilliseconds} ms, BASS device {Bass.CurrentDevice}");
			Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(8), $"Startup took {elapsed.Elapsed}.");
			Assert.Equal("Bass", manager.GetCurrentSoundDeviceType());
			Assert.True(SoundManager.PipeWireFrozen);
			Assert.Equal(0, Bass.CurrentDevice);   // the silent one
			long before = SoundManager.PlayTimer.Device.ElapsedTimeMs;
			Assert.True(SpinWait.SpinUntil(() => SoundManager.PlayTimer.Device.ElapsedTimeMs > before, TimeSpan.FromSeconds(3)), "The playback clock stands still.");
			Signal("-CONT", processId);
			AssertGoesBackToPipeWire(manager);
		} finally {
			Signal("-CONT", processId);
			manager?.Dispose();
		}
	}

	[Fact]
	public void FrozenPipeWireWhilePlayingIsNoticedAndRecoveredFrom() {
		string? serverPid = Environment.GetEnvironmentVariable("OPENTAIKO_TEST_STALLED_PIPEWIRE_PID");
		if (!OperatingSystem.IsLinux() || !int.TryParse(serverPid, out int processId)) return;
		SoundManager? manager = null;
		try {
			manager = new SoundManager(null!, ESoundDeviceType.PipeWire, 10, 0, 0, 0, false, 48000, 256, "isolated-sink");
			Assert.Equal("PipeWire", manager.GetCurrentSoundDeviceType());
			Thread.Sleep(2500);
			Assert.False(SoundManager.IsDeviceChangeDue);
			Signal("-STOP", processId);
			Assert.True(SpinWait.SpinUntil(() => SoundManager.IsDeviceChangeDue, TimeSpan.FromSeconds(5)), "The stall was not noticed.");
			SoundManager.tCheckDeviceChange();
			Assert.True(SoundManager.PipeWireFrozen);
			Signal("-CONT", processId);
			AssertGoesBackToPipeWire(manager);
		} finally {
			Signal("-CONT", processId);
			manager?.Dispose();
		}
	}

	// also in a song: nothing can be heard until then
	private static void AssertGoesBackToPipeWire(SoundManager manager) {
		var longestPoll = TimeSpan.Zero;
		Assert.True(SpinWait.SpinUntil(() => {
			var poll = Stopwatch.StartNew();
			SoundManager.tPollPipeWire(songPlays: true);
			if (poll.Elapsed > longestPoll) longestPoll = poll.Elapsed;
			Thread.Sleep(5);
			return SoundManager.IsDeviceChangeDue;
		}, TimeSpan.FromSeconds(20)), "PipeWire was not found again.");
		Assert.True(longestPoll < TimeSpan.FromMilliseconds(100), $"A poll took {longestPoll.TotalMilliseconds} ms.");
		SoundManager.tCheckDeviceChange();
		Assert.Equal("PipeWire", manager.GetCurrentSoundDeviceType());
		Assert.False(SoundManager.PipeWireFellBack);
		Assert.False(SoundManager.IsDeviceChangeDue);
	}

	private static void Signal(string signal, int processId) {
		using var kill = Process.Start("/bin/kill", $"{signal} {processId}")!;
		kill.WaitForExit();
		Assert.Equal(0, kill.ExitCode);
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
			Assert.True(SoundManager.PipeWireFellBack);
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

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void GarbageCollectionDoesNotHoldUpPipeWire(bool limiter) {
		if (!OperatingSystem.IsLinux() || Environment.GetEnvironmentVariable("OPENTAIKO_TEST_PIPEWIRE") != "1") return;
		bool wasEnabled = MasterOutputLimiter.Enabled;
		MasterOutputLimiter.Enabled = limiter;
		try {
			PlayThroughACollection();
		} finally {
			MasterOutputLimiter.Enabled = wasEnabled;
		}
	}

	private static void PlayThroughACollection() {
		using var device = new CSoundDevicePipeWire(48000, 64);
		Assert.True(SpinWait.SpinUntil(() => device.UpdateSystemTimeMs != CTimer.UnusedNum, TimeSpan.FromSeconds(5)));
		// a heap with many live objects, so that a full blocking collection takes a while
		var live = new object[3_000_000];
		for (int index = 0; index < live.Length; index++) live[index] = new byte[16];
		Thread.Sleep(100);
		device.TakeLongestCallbackGapMicroseconds();
		var watch = Stopwatch.StartNew();
		GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
		double pauseMs = watch.Elapsed.TotalMilliseconds;
		Thread.Sleep(100);
		long gapUs = device.TakeLongestCallbackGapMicroseconds();
		GC.KeepAlive(live);
		Console.WriteLine($"collection {pauseMs:F1} ms, longest callback gap {gapUs / 1000.0:F2} ms");
		// a 64-frame quantum is 1.3 ms; anything near the collection's length means the callback waited for it
		Assert.True(gapUs is >= 0 and < 10_000, $"PipeWire waited {gapUs / 1000.0:F1} ms during a {pauseMs:F1} ms garbage collection.");
	}
}
