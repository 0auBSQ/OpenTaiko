using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using FDK;
using ManagedBass;
using ManagedBass.Mix;
using Xunit;
using Xunit.Abstractions;

namespace OpenTaikoTests;

// A user sound (a video's sound) is fed from a stream procedure. BASS must not call that procedure on its
// mixing thread: a .NET garbage collection stops every thread that runs .NET code, and the sound with it.
[Collection("bass")]
public class UserStreamTests(ITestOutputHelper output) : IDisposable {
	public void Dispose() => TestBass.Close();

	private const int Rate = 48000;

	// a procedure that numbers the frames it hands out (1, 2, 3, ...), and notes a call made while the same
	// thread is inside the mixing
	private sealed class Counter(int channels) {
		[ThreadStatic] public static bool Mixing;
		public long Next = 1;
		public int CallsWhileMixing;
		public float Value = float.NaN;   // NaN: the frame numbers; otherwise this value

		public unsafe int Proc(int handle, IntPtr buffer, int length, IntPtr user) {
			if (Mixing) Interlocked.Increment(ref this.CallsWhileMixing);
			float* p = (float*)buffer;
			int frames = length / (channels * sizeof(float));
			for (int i = 0; i < frames; i++, this.Next++)
				for (int c = 0; c < channels; c++) *p++ = float.IsNaN(this.Value) ? this.Next : this.Value;
			return frames * channels * sizeof(float);
		}
	}

	private static float[] Mix(int mixer, int frames) {
		var data = new float[frames * 2];
		Counter.Mixing = true;
		try {
			int got = Bass.ChannelGetData(mixer, data, data.Length * sizeof(float));
			Assert.True(got >= 0, Bass.LastError.ToString());
		} finally {
			Counter.Mixing = false;
		}
		return data;
	}

	private static (int mixer, CSound sound) Start(Counter counter, int channels, bool timeStretch = false) {
		int mixer = BassMix.CreateMixerStream(Rate, 2, BassFlags.Float | BassFlags.Decode | BassFlags.MixerNonStop);
		Assert.NotEqual(0, mixer);
		var sound = new CSound(ESoundGroup.SongPlayback);
		sound.CreateBassUserSound(Rate, channels, 0, mixer, counter.Proc, timeStretch: timeStretch);
		sound.PlayStart();
		return (mixer, sound);
	}

	[Fact]
	public void TheMixingDoesNotCallTheProcedure_AndEveryFrameComesThroughInOrder() {
		if (!TestBass.Ready()) return;
		var counter = new Counter(2);
		var (mixer, sound) = Start(counter, 2);
		try {
			float scale = 0, last = 0;
			long frames = 0;
			for (int i = 0; i < 100; i++) {   // 1 s, at the pace of an output
				float[] data = Mix(mixer, Rate / 100);
				for (int f = 0; f < data.Length; f += 2) {
					if (data[f] == 0) continue;   // before the sound starts
					if (scale == 0) scale = data[f];   // the first frame is number 1, times the volume
					Assert.Equal(data[f], data[f + 1]);
					if (last != 0) Assert.Equal(last + scale, data[f], scale * 1e-3f);
					last = data[f];
					frames++;
				}
				Thread.Sleep(10);
			}
			output.WriteLine($"{frames} frames in order; procedure calls inside the mixing: {counter.CallsWhileMixing}");
			Assert.True(frames > Rate / 2, $"only {frames} frames came through");
			Assert.Equal(0, counter.CallsWhileMixing);
		} finally {
			sound.Dispose();
			Bass.StreamFree(mixer);
		}
	}

	// a seek: what was queued before it is not heard after it
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AFlushDropsWhatWasQueued(bool timeStretch) {
		if (!TestBass.Ready()) return;
		var counter = new Counter(2) { Value = 1 };
		var (mixer, sound) = Start(counter, 2, timeStretch);
		try {
			for (int i = 0; i < 10; i++) { Mix(mixer, Rate / 100); Thread.Sleep(10); }
			float before = Mix(mixer, 480)[200];
			Assert.NotEqual(0, before);
			counter.Value = 2;   // the samples after the seek
			Assert.True(sound.UserStreamFlush(), Bass.LastError.ToString());
			Thread.Sleep(20);
			int old = 0, total = 0;
			for (int i = 0; i < 20; i++) {
				foreach (float v in Mix(mixer, Rate / 100)) {
					if (v == 0) continue;
					total++;
					if (Math.Abs(v - before) < before * 0.1f) old++;
				}
				Thread.Sleep(10);
			}
			output.WriteLine($"time stretch {timeStretch}: {old} of {total} samples after the flush were from before it");
			Assert.True(total > 0);
			Assert.True(old <= 2 * 64, $"{old} samples from before the flush");   // at most what the tempo filter holds
		} finally {
			sound.Dispose();
			Bass.StreamFree(mixer);
		}
	}

	[Fact]
	public void StereoBlend_MixesTheSides_LeavesMonoAlone_AndStaysWhenAddedAgain() {
		if (!TestBass.Ready()) return;
		var stereo = new Counter(2) { Value = 0 };
		int mixer = BassMix.CreateMixerStream(Rate, 2, BassFlags.Float | BassFlags.Decode | BassFlags.MixerNonStop);
		var left = new CSound(ESoundGroup.SongPlayback);
		left.CreateBassUserSound(Rate, 2, 0, mixer, (h, buffer, length, u) => {
			unsafe { float* p = (float*)buffer; for (int i = 0; i < length / 4; i++) p[i] = i % 2 == 0 ? 1f : 0f; }
			return length;
		});
		var mono = new CSound(ESoundGroup.SongPlayback);
		var monoCounter = new Counter(1) { Value = 0.5f };
		mono.CreateBassUserSound(Rate, 1, 0, mixer, monoCounter.Proc);
		try {
			// a short read at the pace of an output, which never takes more than the pump has queued
			(float l, float r) Heard(CSound only) {
				Thread.Sleep(30);
				Mix(mixer, 480);
				float[] d = Mix(mixer, 480);
				return (d[800], d[801]);
			}
			left.PlayStart();
			var asRecorded = Heard(left);
			Assert.True(asRecorded.l > 0 && asRecorded.r == 0, $"{asRecorded}");
			left.StereoBlend = 1;
			var blended = Heard(left);
			Assert.Equal(blended.l, blended.r, 1e-4f);
			Assert.Equal(asRecorded.l / 2, blended.l, 1e-4f);
			left.StereoBlend = 0.5f;   // a quarter of each side to the other
			var half = Heard(left);
			Assert.Equal(asRecorded.l * 0.75f, half.l, 1e-4f);
			Assert.Equal(asRecorded.l * 0.25f, half.r, 1e-4f);

			Assert.True(left.tRemoveFromMixer());   // as when a sound stops, and plays again later
			Assert.True(left.AddBassSoundFromMixer());
			left.PlayStart();
			var again = Heard(left);
			Assert.Equal(half.l, again.l, 1e-4f);
			Assert.Equal(half.r, again.r, 1e-4f);
			left.tStop();

			mono.PlayStart();
			var monoHeard = Heard(mono);
			Assert.True(monoHeard.l > 0);
			Assert.Equal(monoHeard.l, monoHeard.r, 1e-6f);   // in the middle, as without the matrix
			mono.StereoBlend = 1;   // no effect on mono
			var monoBlended = Heard(mono);
			Assert.Equal(monoHeard.l, monoBlended.l, 1e-6f);
			Assert.Equal(monoHeard.r, monoBlended.r, 1e-6f);
		} finally {
			left.Dispose();
			mono.Dispose();
			Bass.StreamFree(mixer);
		}
	}

	// On a real output (OPENTAIKO_TEST_AUDIO=1): BASS plays a mixer with a video-like sound in it, and a forced
	// garbage collection must not stop that sound. Measured: how much of the sound played, against the clock.
	[Fact]
	public void GarbageCollectionDoesNotStopAVideosSound() {
		if (Environment.GetEnvironmentVariable("OPENTAIKO_TEST_AUDIO") != "1" || !TestBass.Ready()) return;
		Bass.Configure(Configuration.UpdatePeriod, 2);
		Bass.Configure(Configuration.PlaybackBufferLength, 10);
		Assert.True(Bass.Init(-1, Rate), Bass.LastError.ToString());
		int device = Bass.CurrentDevice;
		int mixer = BassMix.CreateMixerStream(Rate, 2, BassFlags.Float | BassFlags.MixerNonStop);
		var counter = new Counter(2) { Value = 0.01f };
		var sound = new CSound(ESoundGroup.SongPlayback);
		sound.CreateBassUserSound(Rate, 2, 0, mixer, counter.Proc);
		try {
			sound.PlayStart();
			Assert.True(Bass.ChannelPlay(mixer), Bass.LastError.ToString());
			Thread.Sleep(300);
			var live = new object[3_000_000];   // a heap with many live objects, so that a full collection takes a while
			for (int i = 0; i < live.Length; i++) live[i] = new byte[16];
			Thread.Sleep(300);
			int source = (int)sound.Pointer;
			long before = BassMix.ChannelGetPosition(source);
			long start = Stopwatch.GetTimestamp();
			GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
			double pauseMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
			Thread.Sleep(150);
			double clockMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
			double playedMs = Bass.ChannelBytes2Seconds(source, BassMix.ChannelGetPosition(source) - before) * 1000;
			GC.KeepAlive(live);
			output.WriteLine($"video sound: collection {pauseMs:F1} ms, sound played {playedMs:F1} of {clockMs:F1} ms, {clockMs - playedMs:F1} ms missing");
			Console.WriteLine($"video sound: collection {pauseMs:F1} ms, sound played {playedMs:F1} of {clockMs:F1} ms, {clockMs - playedMs:F1} ms missing");
			Assert.True(clockMs - playedMs < 10, $"{clockMs - playedMs:F1} ms of the sound missing during a {pauseMs:F1} ms garbage collection");
		} finally {
			sound.Dispose();
			Bass.StreamFree(mixer);
			Bass.CurrentDevice = device;
			Bass.Free();
			Bass.CurrentDevice = 0;
		}
	}
}
