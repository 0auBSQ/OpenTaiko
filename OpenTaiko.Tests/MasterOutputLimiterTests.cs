using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using FDK;
using ManagedBass;
using ManagedBass.Mix;
using Xunit;

public class MasterOutputLimiterTests {
	[Fact]
	public void FloatProcessingLimitsStereoLinkedSamplesWithoutAddingDelay() {
		MasterOutputLimiter.Configure(true, 50, 120);
		using var limiter = new MasterOutputLimiter(48000, 2, floatingPoint: true);
		float[] samples = { 2f, -1f, 0.25f, 0.25f };
		IntPtr buffer = Marshal.AllocHGlobal(samples.Length * sizeof(float));
		try {
			Marshal.Copy(samples, 0, buffer, samples.Length);
			limiter.ProcessBuffer(buffer, samples.Length * sizeof(float));
			Marshal.Copy(buffer, samples, 0, samples.Length);
			Assert.Equal(0.5f, samples[0], 4);
			Assert.Equal(-0.25f, samples[1], 4);
			Assert.InRange(samples[2], 0.0624f, 0.0627f);
			Assert.InRange(samples[3], 0.0624f, 0.0627f);
		} finally {
			Marshal.FreeHGlobal(buffer);
			MasterOutputLimiter.Configure(false, 95, 120);
		}
	}

	[Fact]
	public void Pcm16ProcessingRespectsCeiling() {
		MasterOutputLimiter.Configure(true, 50, 120);
		using var limiter = new MasterOutputLimiter(48000, 2, floatingPoint: false);
		short[] samples = { short.MaxValue, short.MinValue };
		IntPtr buffer = Marshal.AllocHGlobal(samples.Length * sizeof(short));
		try {
			Marshal.Copy(samples, 0, buffer, samples.Length);
			limiter.ProcessBuffer(buffer, samples.Length * sizeof(short));
			Marshal.Copy(buffer, samples, 0, samples.Length);
			Assert.InRange(samples[0], 16383, 16384);
			Assert.InRange(samples[1], -16384, -16383);
		} finally {
			Marshal.FreeHGlobal(buffer);
			MasterOutputLimiter.Configure(false, 95, 120);
		}
	}

	[Fact]
	public void DisabledProcessingPassesSamplesUnchanged() {
		MasterOutputLimiter.Configure(false, 50, 120);
		using var limiter = new MasterOutputLimiter(48000, 2, floatingPoint: true);
		float[] samples = { 1.5f, -1.25f };
		IntPtr buffer = Marshal.AllocHGlobal(samples.Length * sizeof(float));
		try {
			Marshal.Copy(samples, 0, buffer, samples.Length);
			limiter.ProcessBuffer(buffer, samples.Length * sizeof(float));
			Marshal.Copy(buffer, samples, 0, samples.Length);
			Assert.Equal(1.5f, samples[0]);
			Assert.Equal(-1.25f, samples[1]);
		} finally {
			Marshal.FreeHGlobal(buffer);
		}
	}

	[Fact]
	public void BassDecodeMixerOutputIsLimitedInPlace() {
		if (!(OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())) return;
		string nativeDirectory = Path.Combine(AppContext.BaseDirectory, "Libs",
			OperatingSystem.IsMacOS() ? "osx-" + RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant() : "linux-x64");
		string extension = OperatingSystem.IsMacOS() ? "dylib" : "so";
		string bassPath = Path.Combine(nativeDirectory, $"libbass.{extension}");
		string bassMixPath = Path.Combine(nativeDirectory, $"libbassmix.{extension}");
		if (OperatingSystem.IsMacOS() && !File.Exists(bassPath)) return;   // no BASS for this Mac's architecture in the tree
		Assert.True(File.Exists(bassPath), $"BASS test library missing: {bassPath}");
		Assert.True(File.Exists(bassMixPath), $"BASSmix test library missing: {bassMixPath}");
		NativeLibrary.SetDllImportResolver(typeof(Bass).Assembly, (name, _, _) =>
			name.Contains("bass", StringComparison.OrdinalIgnoreCase) ? NativeLibrary.Load(bassPath) : IntPtr.Zero);
		if (typeof(BassMix).Assembly != typeof(Bass).Assembly)
			NativeLibrary.SetDllImportResolver(typeof(BassMix).Assembly, (name, _, _) =>
				name.Contains("bassmix", StringComparison.OrdinalIgnoreCase) ? NativeLibrary.Load(bassMixPath) : IntPtr.Zero);

		Assert.True(Bass.Init(0, 48000, DeviceInitFlags.Latency), $"BASS init failed: {Bass.LastError}");
		int source = 0;
		int mixer = 0;
		MasterOutputLimiter? limiter = null;
		IntPtr outputBuffer = IntPtr.Zero;
		try {
			var flags = BassFlags.Decode | BassFlags.Float;
			source = Bass.CreateStream(48000, 2, flags, StreamProcedureType.Push);
			mixer = BassMix.CreateMixerStream(48000, 2, BassFlags.Decode | BassFlags.Float | BassFlags.MixerNonStop);
			Assert.NotEqual(0, source);
			Assert.NotEqual(0, mixer);
			Assert.True(BassMix.MixerAddChannel(mixer, source, BassFlags.Default));

			float[] input = new float[2048];
			for (int index = 0; index < input.Length; index += 2) {
				input[index] = 1f;
				input[index + 1] = -1f;
			}
			int queuedBytes = Bass.StreamPutData(source, input, input.Length * sizeof(float));
			Assert.True(queuedBytes > 0);
			var mixerInfo = Bass.ChannelGetInfo(mixer);
			MasterOutputLimiter.Configure(true, 50, 120);
			limiter = new MasterOutputLimiter(mixer);
			outputBuffer = Marshal.AllocHGlobal(input.Length * sizeof(float));
			int bytesRead = Bass.ChannelGetData(mixer, outputBuffer, input.Length * sizeof(float));
			Assert.True(bytesRead >= sizeof(float) * 2, $"BASS returned no mixer audio: {Bass.LastError}");
			float[] output = new float[bytesRead / sizeof(float)];
			Marshal.Copy(outputBuffer, output, 0, output.Length);
			float peak = output.Max(MathF.Abs);
			Assert.True(peak >= 0.49f && peak <= 0.501f,
				$"Peak {peak}; first {output[0]}; queued {queuedBytes}; read {bytesRead}; mixer flags {mixerInfo.Flags}");
			Assert.True(Math.Abs(output[0]) > 0f, "BASS mixer inserted an unexpected silent look-ahead gap.");
		} finally {
			MasterOutputLimiter.Configure(false, 95, 120);
			limiter?.Dispose();
			if (outputBuffer != IntPtr.Zero) Marshal.FreeHGlobal(outputBuffer);
			if (mixer != 0) Bass.StreamFree(mixer);
			if (source != 0) Bass.StreamFree(source);
			Bass.Free();
		}
	}
}