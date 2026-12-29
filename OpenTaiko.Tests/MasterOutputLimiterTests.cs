using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Runtime.InteropServices;
using FDK;
using ManagedBass;
using ManagedBass.Mix;
using Xunit;

namespace OpenTaikoTests;

public class MasterOutputLimiterTests {
	private static T[] Limit<T>(T[] samples) where T : unmanaged {
		var limiter = new MasterOutputLimiter(48000, 2, typeof(T) == typeof(float));
		var pin = GCHandle.Alloc(samples, GCHandleType.Pinned);
		try { limiter.Process(pin.AddrOfPinnedObject(), samples.Length * Marshal.SizeOf<T>()); } finally { pin.Free(); }
		return samples;
	}

	[Fact]
	public void PeakIsTurnedDownAtOnceAndOnBothSides() {
		float[] output = Limit<float>([1.9f, -0.95f, 0.5f, 0.5f]);
		Assert.Equal(0.95f, output[0], 4);
		Assert.Equal(-0.475f, output[1], 4);
		Assert.InRange(output[2], 0.25f, 0.251f);   // still turned down right after it
	}

	[Fact]
	public void QuietSoundIsUnchanged() {
		float[] samples = [0.5f, -0.9f, 0.1f, 0f];
		Assert.Equal(samples, Limit((float[])samples.Clone()));
	}

	[Fact]
	public void RecoversAfterAPeak() {
		float[] samples = new float[2 * 24000];   // 0.5 s
		Array.Fill(samples, 0.5f);
		samples[0] = 1.9f;
		Assert.Equal(0.5f, Limit(samples)[^1], 3);
	}

	[Fact]
	public void SixteenBitStaysBelowTheCeiling() {
		foreach (short sample in Limit<short>([short.MaxValue, short.MinValue]))
			Assert.InRange(Math.Abs(sample / 32768f), 0.94f, 0.951f);
	}

	// the real BASS device, on BASS's silent output
	private sealed class SilentDevice : CSoundDeviceBASS {
		public SilentDevice() : base(5, 50, 0) { }
		public int Mixer => this.MixerHandle;

		public float Peak(float[] sounds) {
			foreach (float level in sounds) {
				int source = Bass.CreateStream(48000, 2, BassFlags.Decode | BassFlags.Float, StreamProcedureType.Push);
				float[] data = new float[48000 * 2];
				Array.Fill(data, level);
				Bass.StreamPutData(source, data, data.Length * sizeof(float));
				Assert.True(BassMix.MixerAddChannel(this.MixerHandle, source, BassFlags.Default), Bass.LastError.ToString());
			}
			// the device mixer plays (#1019): its buffer is filled again with the new sounds, then read without taking from it
			Assert.True(Bass.ChannelUpdate(this.Mixer_DeviceOut, 0), Bass.LastError.ToString());
			float peak = 0;
			float[] output = new float[4800];
			for (int i = 0; i < 4; i++) {
				Assert.True(Bass.ChannelGetData(this.Mixer_DeviceOut, output, output.Length * sizeof(float)) > 0);
				peak = Math.Max(peak, output.Max(Math.Abs));
			}
			return peak;
		}
	}

	// Linux only: the other tests that use BASS run on Windows, and BASS has one state for the whole process
	private static readonly bool BassReady = LoadBass();

	private static bool LoadBass() {
		string folder = Path.Combine(AppContext.BaseDirectory, "Libs", "linux-x64");
		if (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture != Architecture.X64 || !Directory.Exists(folder)) return false;
		// the game copies Libs/linux-x64 next to itself; here the C limiter is loaded first, so that MasterOutputLimiter
		// finds it by name (its SONAME) as the game does
		string limiter = Path.Combine(folder, "libopentaiko-limiter.so");
		if (File.Exists(limiter)) NativeLibrary.Load(limiter);
		nint bass = NativeLibrary.Load(Path.Combine(folder, "libbass.so"));   // first: the mixer library needs it
		nint mix = NativeLibrary.Load(Path.Combine(folder, "libbassmix.so"));
		NativeLibrary.SetDllImportResolver(typeof(Bass).Assembly, (name, _, _) => name == "bass" ? bass : 0);
		NativeLibrary.SetDllImportResolver(typeof(BassMix).Assembly, (name, _, _) => name == "bassmix" ? mix : 0);
		return true;
	}

	[Theory]
	[InlineData(100, false, 1.6)]    // not cut off at 1 inside the mix
	[InlineData(94, false, 0.8)]     // so the master volume (-6 dB) brings it down clean
	[InlineData(100, true, 0.95)]
	[InlineData(94, true, 0.8)]      // nothing to do for the limiter
	public void LoudSoundsTogether(int masterVolume, bool limit, double expected) {
		if (!BassReady) return;
		MasterOutputLimiter.Enabled = limit;
		using var device = new SilentDevice();
		try {
			device.nMasterVolume = masterVolume;
			Assert.Equal(expected, device.Peak([0.8f, 0.8f]), 0.02);
		} finally {
			MasterOutputLimiter.Enabled = false;
		}
	}

	[Fact]
	public void DeviceClockRunsInRealTime() {
		if (!BassReady) return;
		using var device = new SilentDevice();
		Thread.Sleep(300);
		long start = device.ElapsedTimeMs;
		var watch = System.Diagnostics.Stopwatch.StartNew();
		Thread.Sleep(1000);
		Assert.InRange((device.ElapsedTimeMs - start) / (double)watch.ElapsedMilliseconds, 0.85, 1.15);
	}

	// output_limiter.c run on the same samples as the .NET limiter: BASS calls one or the other, and both must sound alike
	private static unsafe T[] LimitNatively<T>(T[] samples) where T : unmanaged {
		IntPtr library = NativeLibrary.Load(NativeLimiterPath!);
		var dsp = (delegate* unmanaged<uint, uint, void*, uint, void*, void>)NativeLibrary.GetExport(library, "otl_dsp");
		var size = (delegate* unmanaged[Cdecl]<int>)NativeLibrary.GetExport(library, "otl_state_size");
		Assert.Equal(sizeof(NativeState), size());
		var state = new NativeState {
			Channels = 2, FloatingPoint = typeof(T) == typeof(float) ? 1 : 0, Ceiling = MasterOutputLimiter.Ceiling,
			Release = MathF.Exp(-1000f / (MasterOutputLimiter.ReleaseMs * 48000)), Gain = 1f,
		};
		fixed (T* buffer = samples) dsp(0, 0, buffer, (uint)(samples.Length * sizeof(T)), &state);
		return samples;
	}

	private struct NativeState { public int Channels, FloatingPoint; public float Ceiling, Release, Gain; }

	// the build of output_limiter.c for this platform in Libs/, if there is one
	private static readonly string? NativeLimiterPath = FindNativeLimiter();

	private static string? FindNativeLimiter() {
		string? file = (OperatingSystem.IsWindows(), OperatingSystem.IsLinux(), RuntimeInformation.ProcessArchitecture) switch {
			(true, _, Architecture.X64) => Path.Combine("win-x64", "opentaiko-limiter.dll"),
			(true, _, Architecture.X86) => Path.Combine("win-x86", "opentaiko-limiter.dll"),
			(_, true, Architecture.X64) => Path.Combine("linux-x64", "libopentaiko-limiter.so"),
			_ => null,
		};
		if (file == null) return null;
		string path = Path.Combine(AppContext.BaseDirectory, "Libs", file);
		return File.Exists(path) ? path : null;
	}

	private static bool NativeLimiterBuilt => NativeLimiterPath != null;

	[Fact]
	public void NativeLimiterTurnsDownTheSameSamples() {
		if (!NativeLimiterBuilt) return;
		var random = new Random(1);
		float[] loud = new float[2 * 48000];   // 1 s of noise with peaks up to 2, then quiet: limiting and recovery
		for (int i = 0; i < loud.Length; i++) loud[i] = (float)(random.NextDouble() * 4 - 2) * (i < loud.Length / 2 ? 1 : 0.2f);
		Assert.Equal(Limit((float[])loud.Clone()), LimitNatively((float[])loud.Clone()));
		short[] shorts = loud.Select(sample => (short)Math.Clamp(sample * 20000, short.MinValue, short.MaxValue)).ToArray();
		Assert.Equal(Limit((short[])shorts.Clone()), LimitNatively((short[])shorts.Clone()));
	}

	[Fact]
	public void TheDeviceRunsTheNativeLimiter() {
		if (!BassReady || !NativeLimiterBuilt) return;
		Assert.True(MasterOutputLimiter.RunsNatively, "the C limiter was not found");
	}

	// BASS plays a mixer on its own thread with the limiter on; a garbage collection must not hold that thread up.
	// On a real output (OPENTAIKO_TEST_AUDIO=1): a thread that waits longer than the 10 ms buffer lets the sound run out,
	// and the mixer's position falls behind the clock by as much.
	[Fact]
	public void GarbageCollectionDoesNotHoldUpTheLimiter() {
		if (!BassReady || Environment.GetEnvironmentVariable("OPENTAIKO_TEST_AUDIO") != "1") return;
		// BASS by itself: a sound device's other streams share BASS's update thread and are not what is measured here
		Bass.Configure(Configuration.UpdatePeriod, 2);
		Bass.Configure(Configuration.PlaybackBufferLength, 10);
		Assert.True(Bass.Init(-1, 48000), Bass.LastError.ToString());
		int mixer = BassMix.CreateMixerStream(48000, 2, BassFlags.MixerNonStop | BassFlags.Float);
		Assert.NotEqual(0, mixer);
		MasterOutputLimiter.Enabled = true;
		var limiter = new MasterOutputLimiter(mixer);
		try {
			Assert.True(Bass.ChannelPlay(mixer), Bass.LastError.ToString());
			Thread.Sleep(200);
			var live = new object[3_000_000];   // a heap with many live objects, so that a full collection takes a while
			for (int index = 0; index < live.Length; index++) live[index] = new byte[16];
			Thread.Sleep(100);
			long before = Bass.ChannelGetPosition(mixer);
			long start = System.Diagnostics.Stopwatch.GetTimestamp();
			GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
			double pauseMs = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
			Thread.Sleep(100);
			double clockMs = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
			double playedMs = Bass.ChannelBytes2Seconds(mixer, Bass.ChannelGetPosition(mixer) - before) * 1000;
			GC.KeepAlive(live);
			Console.WriteLine($"limiter ({(MasterOutputLimiter.RunsNatively ? "C" : ".NET")}): collection {pauseMs:F1} ms, mixer played {playedMs:F1} of {clockMs:F1} ms");
			Assert.True(clockMs - playedMs < 10, $"the mixer fell {clockMs - playedMs:F1} ms behind during a {pauseMs:F1} ms garbage collection");
		} finally {
			limiter.Dispose();
			MasterOutputLimiter.Enabled = false;
			Bass.StreamFree(mixer);
			Bass.Free();
		}
	}
}
