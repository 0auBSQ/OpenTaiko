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