using System;
using System.Runtime.InteropServices;
using System.Threading;
using FDK;
using ManagedBass;
using Xunit;

namespace OpenTaiko.Tests;

[CollectionDefinition("ALSA device", DisableParallelization = true)]
public class AlsaDeviceCollection { }

[Collection("ALSA device")]
public class AlsaDeviceTests {
	[Theory]
	[InlineData(48000, 256)]
	[InlineData(192000, 128)]
	public void DefaultDevicePullsAudioAndReportsDelay(int sampleRate, int bufferFrames) {
		if (!OperatingSystem.IsLinux() || Environment.GetEnvironmentVariable("OPENTAIKO_TEST_ALSA") != "1") return;
		var capabilities = global::OpenTaiko.AlsaCapabilities.Query("default", sampleRate);
		Assert.Contains(sampleRate, capabilities.Rates);
		Assert.Contains(bufferFrames, capabilities.Frames);
		using var device = new CSoundDeviceAlsa("default", sampleRate, bufferFrames);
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
			device.tCreateUserSound(sampleRate, 2, 0, source, sound);
			sound.tPlay();
			Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref callbacks) > 0 && device.OutputDelay >= 0, TimeSpan.FromSeconds(5)));
			Assert.Contains($"{sampleRate} Hz / {bufferFrames} buffer frames", device.Status);
			Assert.Equal(device.OutputDelay, device.BufferSize);
		} finally {
			device.StopOutput();
			sound.tDispose(true);
			GC.KeepAlive(source);
		}
	}
}