using System;
using System.Runtime.InteropServices;
using FDK;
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
}