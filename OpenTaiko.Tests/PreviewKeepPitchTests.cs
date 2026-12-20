using System;
using System.IO;
using FDK;
using ManagedBass;
using ManagedBass.Fx;
using ManagedBass.Mix;
using Xunit;

namespace OpenTaikoTests {
	// "Keep Pitch at Other Speeds" holds for the song preview too, whose speed changes while it plays (PgUp/PgDn)
	[Collection("bass")]
	public class PreviewKeepPitchTests : IDisposable {
		private static bool BassReady() => TestBass.Ready() && TestStretch.Ready() && BassFx.Version != null;

		public void Dispose() => TestBass.Close();

		// 6 s of a 440 Hz sine, 16-bit mono at 44.1 kHz
		private static string MakeWav() {
			const int rate = 44100, seconds = 6;
			int samples = rate * seconds;
			string path = Path.Combine(Path.GetTempPath(), "opentaiko_preview_" + Guid.NewGuid().ToString("N") + ".wav");
			using var w = new BinaryWriter(File.Create(path));
			w.Write("RIFF"u8); w.Write(36 + samples * 2); w.Write("WAVE"u8);
			w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate);
			w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
			w.Write("data"u8); w.Write(samples * 2);
			for (int i = 0; i < samples; i++) w.Write((short)(Math.Sin(2 * Math.PI * 440 * i / rate) * 16000));
			return path;
		}

		// the tone's pitch in the mixer's output at x1.5, set while it plays, from its rising zero crossings
		private static double PitchAfterSpeedChange(bool keepPitch) {
			string wav = MakeWav();
			int mixer = 0;
			bool before = SoundManager.bIsTimeStretch;
			SoundManager.bIsTimeStretch = keepPitch;
			try {
				mixer = BassMix.CreateMixerStream(44100, 2, BassFlags.MixerNonStop | BassFlags.Decode | BassFlags.Float);
				Assert.True(mixer != 0, Bass.LastError.ToString());
				var preview = new CSound(ESoundGroup.SongPreview);
				preview.CreateBassSound(wav, mixer);
				Assert.True(preview.AddBassSoundFromMixer(), Bass.LastError.ToString());
				preview.tPlay();
				var buffer = new float[44100];   // 0.5 s, stereo
				Bass.ChannelGetData(mixer, buffer, buffer.Length * sizeof(float));   // 0.5 s at x1
				preview.SetSpeedWhilePlaying(1.5);   // what the song speed keys do to the preview
				Bass.ChannelGetData(mixer, buffer, buffer.Length * sizeof(float));   // let the tempo settle
				int got = Bass.ChannelGetData(mixer, buffer, buffer.Length * sizeof(float));
				Assert.True(got > 0, Bass.LastError.ToString());
				int crossings = 0;
				for (int i = 2; i < buffer.Length; i += 2) if (buffer[i - 2] < 0 && buffer[i] >= 0) crossings++;   // left channel
				preview.Dispose();
				return crossings * 2.0;   // per 0.5 s → Hz
			} finally {
				SoundManager.bIsTimeStretch = before;
				if (mixer != 0) Bass.StreamFree(mixer);
				File.Delete(wav);
			}
		}

		[Fact]
		public void PreviewKeepsItsPitchWhenTheSpeedChanges() {
			if (!BassReady()) return;
			Assert.InRange(PitchAfterSpeedChange(keepPitch: true), 420.0, 460.0);
		}

		// the full search for where pieces join, not the quick one that sounded choppy at x2.0
		[Fact]
		public void TimeStretchUsesTheFullSearch() {
			if (!BassReady()) return;
			string wav = MakeWav();
			int source = Bass.CreateStream(wav, 0, 0, BassFlags.Decode);
			int tempo = BassFx.TempoCreate(source, BassFlags.Decode | BassFlags.FxFreeSource);
			try {
				Assert.True(tempo != 0, Bass.LastError.ToString());
				float Get(ChannelAttribute attribute) { Assert.True(Bass.ChannelGetAttribute(tempo, attribute, out float v), Bass.LastError.ToString()); return v; }
				Bass.ChannelSetAttribute(tempo, ChannelAttribute.TempoUseQuickAlgorithm, 1);   // as it was
				CSound.SetTimeStretchQuality(tempo);
				Assert.Equal(0f, Get(ChannelAttribute.TempoUseQuickAlgorithm));
			} finally {
				if (tempo != 0) Bass.StreamFree(tempo); else if (source != 0) Bass.StreamFree(source);
				File.Delete(wav);
			}
		}

		[Fact]
		public void WithoutKeepPitchThePreviewPitchFollowsTheSpeed() {
			if (!BassReady()) return;
			Assert.InRange(PitchAfterSpeedChange(keepPitch: false), 630.0, 690.0);   // 440 × 1.5
		}
	}
}
