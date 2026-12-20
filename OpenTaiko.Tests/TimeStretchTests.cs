using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using FDK;
using ManagedBass;
using ManagedBass.Fx;
using ManagedBass.Mix;
using Xunit;

namespace OpenTaikoTests {
	// Keep Pitch with Signalsmith Stretch (opentaiko-stretch): a song keeps its pitch at other speeds, and its notes
	// stay where the song has them, through seeks and to its end
	[Collection("bass")]
	public class TimeStretchTests : IDisposable {
		private const int Rate = 44100;
		private static bool BassReady() => TestBass.Ready() && TestStretch.Ready() && BassFx.Version != null;

		public void Dispose() => TestBass.Close();

		// 16-bit stereo WAV of `seconds`, each sample from `sample(t)`
		private static string MakeWav(double seconds, Func<double, double> sample) {
			int frames = (int)(Rate * seconds);
			string path = Path.Combine(Path.GetTempPath(), "opentaiko_stretch_" + Guid.NewGuid().ToString("N") + ".wav");
			using var w = new BinaryWriter(File.Create(path));
			w.Write("RIFF"u8); w.Write(36 + frames * 4); w.Write("WAVE"u8);
			w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(Rate);
			w.Write(Rate * 4); w.Write((short)4); w.Write((short)16);
			w.Write("data"u8); w.Write(frames * 4);
			for (int i = 0; i < frames; i++) {
				short v = (short)Math.Clamp(sample(i / (double)Rate) * 32767, -32768, 32767);
				w.Write(v); w.Write(v);
			}
			return path;
		}

		private static string Sine(double seconds) => MakeWav(seconds, t => 0.5 * Math.Sin(2 * Math.PI * 440 * t));

		// a 4 ms 2 kHz click every 0.5 s, at 0.25, 0.75, 1.25 … s
		private const double ClickEvery = 0.5, FirstClick = 0.25;
		private static string Clicks(double seconds) => MakeWav(seconds, t => {
			double since = (t - FirstClick) % ClickEvery;
			return t >= FirstClick && since < 0.004 ? 0.8 * Math.Sin(2 * Math.PI * 2000 * since) : 0;
		});

		private sealed class Song : IDisposable {
			public readonly CSound Sound;
			public readonly int Mixer;
			private readonly string path;
			private readonly bool before;

			public Song(string path, ESoundGroup group = ESoundGroup.SongPlayback, double speed = 1.0) {
				this.path = path;
				before = SoundManager.bIsTimeStretch;
				SoundManager.bIsTimeStretch = true;
				Mixer = BassMix.CreateMixerStream(Rate, 2, BassFlags.MixerNonStop | BassFlags.Decode | BassFlags.Float);
				Assert.True(Mixer != 0, Bass.LastError.ToString());
				Sound = new CSound(group);
				Sound.CreateBassSound(path, Mixer);
				Sound.PlaySpeed = speed;
				Assert.True(Sound.AddBassSoundFromMixer(), Bass.LastError.ToString());
				Sound.tPlay();
			}

			public bool UsesSignalsmith => typeof(CSound).GetField("_stretch", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Sound) != null;

			// the next `seconds` of the mixer's output, left channel
			public float[] Take(double seconds) {
				var buffer = new float[(int)(Rate * seconds) * 2];
				int got = Bass.ChannelGetData(Mixer, buffer, buffer.Length * sizeof(float) | (int)DataFlags.Float);
				Assert.True(got > 0, Bass.LastError.ToString());
				var left = new float[got / sizeof(float) / 2];
				for (int i = 0; i < left.Length; i++) left[i] = buffer[2 * i];
				return left;
			}

			// as PipeWire pulls the game's output: a few frames at a time
			public float[] TakeInSmallPieces(double seconds, int frames = 32) {
				var left = new float[(int)(Rate * seconds)];
				var buffer = new float[frames * 2];
				for (int done = 0; done < left.Length; done += frames) {
					int got = Bass.ChannelGetData(Mixer, buffer, buffer.Length * sizeof(float) | (int)DataFlags.Float);
					Assert.True(got > 0, Bass.LastError.ToString());
					for (int i = 0; i < frames && done + i < left.Length; i++) left[done + i] = buffer[2 * i];
				}
				return left;
			}

			public void Dispose() {
				Sound.Dispose();
				Bass.StreamFree(Mixer);
				SoundManager.bIsTimeStretch = before;
				File.Delete(path);
			}
		}

		private static double Pitch(float[] left) {
			int crossings = 0;
			for (int i = 1; i < left.Length; i++) if (left[i - 1] < 0 && left[i] >= 0) crossings++;
			return crossings / (left.Length / (double)Rate);
		}

		// where clicks start in the output, in seconds
		private static List<double> ClickTimes(float[] left, double offset = 0) {
			var times = new List<double>();
			int quiet = 0;
			for (int i = 0; i < left.Length; i++) {
				if (Math.Abs(left[i]) > 0.2f) {
					if (quiet > Rate / 10) times.Add(offset + i / (double)Rate);
					quiet = 0;
				} else {
					quiet++;
				}
			}
			return times;
		}

		// the source time heard at each output click, given the output starts at source time `start`
		private static void AssertClicksOnTheSong(List<double> outputTimes, double start, double speed) {
			Assert.True(outputTimes.Count >= 3, $"only {outputTimes.Count} clicks heard");
			foreach (double t in outputTimes) {
				double source = start + t * speed;
				double nearest = FirstClick + Math.Round((source - FirstClick) / ClickEvery) * ClickEvery;
				Assert.InRange((source - nearest) * 1000, -10.0, 10.0);   // ms
			}
		}

		[Theory]
		[InlineData(0.5)]
		[InlineData(1.5)]
		[InlineData(2.0)]
		[InlineData(3.0)]
		public void KeepsThePitch(double speed) {
			if (!BassReady()) return;
			using var song = new Song(Sine(12), speed: speed);
			Assert.True(song.UsesSignalsmith, "opentaiko-stretch did not load");
			song.Take(0.5);   // settle
			Assert.InRange(Pitch(song.Take(1.0)), 436.0, 444.0);
		}

		// short hits (the Video Sound Test's song: 880 Hz, fading in about 50 ms, every 0.5 s) all stay audible at high
		// speeds, also taken a few frames at a time as PipeWire does; with Signalsmith's default 30 ms step some came
		// out at a twentieth of their level at x4.0
		[Theory]
		[InlineData(3.0)]
		[InlineData(4.0)]
		public void ShortHitsStayAudibleAtHighSpeeds(double speed) {
			if (!BassReady()) return;
			const double level = 0.35;
			using var song = new Song(MakeWav(12, t => level * Math.Sin(2 * Math.PI * 880 * t) * Math.Exp(-60 * (t % 0.5))), speed: speed);
			float[] left = song.TakeInSmallPieces(10.0 / speed);
			for (int k = 1; (k * 0.5 / speed + 0.08) * Rate < left.Length; k++) {
				int from = (int)((k * 0.5 / speed - 0.04) * Rate), to = (int)((k * 0.5 / speed + 0.08) * Rate);
				float peak = 0;
				for (int i = from; i < to; i++) peak = Math.Max(peak, Math.Abs(left[i]));
				Assert.True(peak > 0.3 * level, $"hit {k} at {peak / level:P0} of its level");
			}
		}

		// a start right on a hit (each loop of a preview that starts on a beat) plays the hits on time and as loud as the
		// rest: Signalsmith's own outputSeek folds its pre-roll back reversed, which made the first twice as loud and
		// 20 ms early, and without history the next ones came out at about 60%; the first one began with a jump from
		// silence, a click. The output starts 3 ms early instead, and fades in over those.
		[Theory]
		[InlineData(1.5)]
		[InlineData(3.0)]
		public void AStartOnAHitPlaysItAsTheRest(double speed) {
			if (!BassReady()) return;
			const double level = 0.35;
			using var song = new Song(MakeWav(12, t => level * Math.Sin(2 * Math.PI * 880 * t) * Math.Exp(-60 * (t % 0.5))), speed: speed);
			song.Sound.tSetPosition((long)Math.Ceiling(4000 / speed));   // the hit at 4.0 s
			double start = Math.Ceiling(4000 / speed) * speed / 1000;
			float[] left = song.TakeInSmallPieces(3.0 / speed);
			var peaks = new List<(double at, float peak)>();
			for (int k = 0; (k * 0.5 + 0.5) / speed * Rate < left.Length; k++) {
				double expected = (4.0 + k * 0.5 - start) / speed;
				int from = Math.Max(0, (int)((expected - 0.04) * Rate)), to = (int)((expected + 0.08) * Rate);
				int best = from;
				for (int i = from; i < to; i++) if (Math.Abs(left[i]) > Math.Abs(left[best])) best = i;
				peaks.Add((best / (double)Rate - expected, Math.Abs(left[best])));
			}
			float typical = peaks.Skip(2).Select(p => p.peak).OrderBy(p => p).ElementAt((peaks.Count - 2) / 2);
			for (int k = 0; k < peaks.Count; k++) {
				Assert.InRange(peaks[k].peak / typical, k == 0 ? 0.85f : 0.9f, 1.15f);
				Assert.InRange(peaks[k].at - peaks[^1].at, -0.001, 0.001);   // all equally late: by the lead-in
			}
			// no jump from silence at the start (a click): no step between two samples there larger than within a hit
			float Steepest(int from, int to) {   // silence before the output
				float most = 0;
				for (int i = from; i < Math.Min(left.Length, to); i++) most = Math.Max(most, Math.Abs(left[i] - (i > 0 ? left[i - 1] : 0)));
				return most;
			}
			int later = (int)((4.0 + 2 * 0.5 - start) / speed * Rate);
			Assert.True(Steepest(0, Rate / 100) <= 1.2f * Steepest(later - Rate / 50, later + Rate / 20),
				$"a step of {Steepest(0, Rate / 100):F3} at the start, at most {Steepest(later - Rate / 50, later + Rate / 20):F3} in a hit");
		}

		// song select starts a preview with three seeks to the same spot while the mixer plays on in between: that sounds
		// as one seek; starting over each time repeated the start of the beat at every loop of a preview
		[Fact]
		public void SeeksToTheSameSpotSoundAsOne() {
			if (!BassReady()) return;
			const double speed = 3.0;
			long at = (long)Math.Ceiling(4000 / speed);   // the hit at 4.0 s
			float[] Play(bool twice) {
				using var song = new Song(MakeWav(12, t => 0.35 * Math.Sin(2 * Math.PI * 880 * t) * Math.Exp(-60 * (t % 0.5))), speed: speed);
				song.Sound.tSetPosition(at);
				var first = song.TakeInSmallPieces(0.002);
				if (twice) song.Sound.tSetPosition(at);
				return first.Concat(song.TakeInSmallPieces(0.1)).ToArray();
			}
			float[] once = Play(false), twice = Play(true);
			Assert.Equal(once.Length, twice.Length);
			for (int i = 0; i < once.Length; i++) Assert.True(Math.Abs(once[i] - twice[i]) < 1e-6, $"differs at frame {i}");
		}

		[Fact]
		public void AtNormalSpeedTheSongIsUntouched() {
			if (!BassReady()) return;
			using var song = new Song(Sine(3));
			Assert.True(song.UsesSignalsmith);
			float[] left = song.Take(1.0);
			for (int i = 0; i < left.Length; i++) {
				double expected = Math.Round(0.5 * Math.Sin(2 * Math.PI * 440 * i / Rate) * 32767) / 32768.0;
				Assert.InRange(left[i] - expected, -1e-4, 1e-4);
			}
		}

		[Theory]
		[InlineData(0.75)]
		[InlineData(1.5)]
		[InlineData(2.0)]
		public void NotesStayOnTheSong(double speed) {
			if (!BassReady()) return;
			using var song = new Song(Clicks(10), speed: speed);
			AssertClicksOnTheSong(ClickTimes(song.Take(3.0)), 0, speed);
		}

		[Theory]
		[InlineData(1.0)]
		[InlineData(2.0)]
		public void ThePositionIsTheSongsTime(double speed) {
			if (!BassReady()) return;
			using var song = new Song(Clicks(10), speed: speed);
			song.Take(1.5);
			// the wall time: source seconds over the speed (as the play timer counts)
			Assert.InRange(song.Sound.tGetPositionWallTimeMs(), 1490, 1510);
		}

		[Theory]
		[InlineData(1.0)]
		[InlineData(1.5)]
		public void ASeekPlaysOnFromThere(double speed) {
			if (!BassReady()) return;
			using var song = new Song(Clicks(12), speed: speed);
			song.Take(1.0);
			song.Sound.tSetPosition(2000);   // wall ms: source 2000 × speed
			Assert.InRange(song.Sound.tGetPositionWallTimeMs(), 1990, 2010);
			AssertClicksOnTheSong(ClickTimes(song.Take(2.0)), 2.0 * speed, speed);
		}

		[Fact]
		public void TheSongEndsOnTime() {
			if (!BassReady()) return;
			using var song = new Song(Sine(4), speed: 2.0);
			float[] left = song.Take(3.0);
			int last = Array.FindLastIndex(left, v => Math.Abs(v) > 0.01f);
			Assert.InRange(last / (double)Rate, 1.97, 2.03);   // 4 s at x2
			Assert.True(song.Sound.IsFinishedPlaying);
		}

		[Fact]
		public void APreviewLoops() {
			if (!BassReady()) return;
			using var song = new Song(Sine(2), ESoundGroup.SongPreview, speed: 2.0);
			song.Sound.SetLoop(true);
			float[] left = song.Take(3.0);   // 3 loops of 1 s
			Assert.True(Array.FindLastIndex(left, v => Math.Abs(v) > 0.01f) > left.Length - Rate / 100, "the preview stopped");
			Assert.InRange(Pitch(left[(Rate / 2)..]), 436.0, 444.0);
			Assert.InRange(song.Sound.tGetPositionWallTimeMs(), 0, 1000);   // within the 1 s loop
		}

		[Fact]
		public void TheSpeedChangesWhilePlaying() {
			if (!BassReady()) return;
			using var song = new Song(Sine(12), ESoundGroup.SongPreview);
			song.Take(0.5);
			song.Sound.SetSpeedWhilePlaying(2.0);
			song.Take(0.5);
			Assert.InRange(Pitch(song.Take(1.0)), 436.0, 444.0);
			Assert.InRange(song.Sound.tGetPositionWallTimeMs(), 1700, 1800);   // 0.5 s of song at x1, then 3 s in 1.5 s: 3.5 s, over x2
		}
	}
}
