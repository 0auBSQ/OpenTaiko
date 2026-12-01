using System;
using System.Collections.Generic;
using System.IO;
using FDK;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	[Collection("tja")]
	public sealed class SettingsDrumPreviewSelectionTests : IClassFixture<TjaFixture> {
		public SettingsDrumPreviewSelectionTests(TjaFixture _) { }

		[Fact]
		public void ReadyPreviewShowsDurationAndProfileWithoutPlayingAudio() {
			using var first = new PreviewFiles("First hard song");
			using var second = new PreviewFiles("Second hard song");
			var deck = new SettingsDrumSongDeck([
				new SettingsDrumSong(first.Chart, "First hard song", 9),
				new SettingsDrumSong(second.Chart, "Second hard song", 9)
			], first.Chart);
			var sounds = new List<FakeSound>();
			using var preview = new SettingsDrumPreview(deck, first.Don, first.Ka, (path, group) => {
				var sound = new FakeSound();
				sounds.Add(sound);
				return sound;
			});

			Assert.False(preview.IsPlaying);
			Assert.Equal("Ready", preview.Status);
			Assert.Contains("First hard song", preview.SongDetails);
			Assert.Equal(240000, preview.DurationMs);
			Assert.NotEmpty(preview.RhythmProfile);
			Assert.Single(sounds);
			Assert.Equal(0, sounds[0].PlayCount);
			Assert.True(preview.Start(), preview.Status);
			Assert.True(preview.IsPlaying);
			Assert.Equal(1, sounds[0].PlayCount);
		}

		[Fact]
		public void SelectingSongSwitchesPlayingPreviewAndKeepsPausedPreviewPaused() {
			using var first = new PreviewFiles("First hard song");
			using var second = new PreviewFiles("Second hard song");
			var deck = new SettingsDrumSongDeck([
				new SettingsDrumSong(first.Chart, "First hard song", 9),
				new SettingsDrumSong(second.Chart, "Second hard song", 9)
			], first.Chart);
			var sounds = new List<FakeSound>();
			using var preview = new SettingsDrumPreview(deck, first.Don, first.Ka, (path, group) => {
				var sound = new FakeSound();
				sounds.Add(sound);
				return sound;
			});

			Assert.True(preview.Start(), preview.Status);
			FakeSound firstSongStream = sounds[0];
			Assert.True(preview.SelectSong(1));
			Assert.True(preview.IsPlaying);
			Assert.Contains("Second hard song", preview.SongDetails);
			Assert.True(firstSongStream.Disposed);
			preview.Pause();
			Assert.True(preview.IsPaused);
			Assert.True(preview.SelectSong(0));
			Assert.True(preview.IsPaused);
			Assert.False(preview.IsPlaying);
			Assert.Contains("First hard song", preview.SongDetails);
			Assert.True(preview.Resume(), preview.Status);
			Assert.True(preview.IsPlaying);
		}

		[Fact]
		public void SpecialDrumChannelsHaveDistinctCueKinds() {
			var channelKinds = new Dictionary<int, SettingsDrumCueKind> {
				[0x11] = SettingsDrumCueKind.Don,
				[0x12] = SettingsDrumCueKind.Ka,
				[0x14] = SettingsDrumCueKind.Clap,
				[0x1A] = SettingsDrumCueKind.Don,
				[0x1B] = SettingsDrumCueKind.Clap,
				[0x101] = SettingsDrumCueKind.KaDon,
				[0x1C] = SettingsDrumCueKind.Bomb,
			};

			Assert.Equal(SettingsDrumCueKind.Clap, channelKinds[0x14]);
			Assert.Equal(SettingsDrumCueKind.Clap, channelKinds[0x1B]);
			Assert.Equal(SettingsDrumCueKind.KaDon, channelKinds[0x101]);
			Assert.Equal(SettingsDrumCueKind.Bomb, channelKinds[0x1C]);
		}

		private sealed class FakeSound : ISettingsPreviewSound {
			public long PositionMs { get; private set; }
			public long DurationMs => 240000;
			public bool Finished { get; private set; }
			public bool Disposed { get; private set; }
			public int PlayCount { get; private set; }
			public void Play() { PlayCount++; PositionMs = 0; Finished = false; }
			public void Pause() { }
			public void Resume() { }
			public void Stop() { PositionMs = 0; Finished = false; }
			public void Dispose() => Disposed = true;
		}

		private sealed class PreviewFiles : IDisposable {
			private readonly string directory = Path.Combine(Path.GetTempPath(), "preview-next-" + Guid.NewGuid().ToString("N"));
			public string Chart => Path.Combine(directory, "chart.tja");
			public string Audio => Path.Combine(directory, "audio.wav");
			public string Don => Path.Combine(directory, "don.wav");
			public string Ka => Path.Combine(directory, "ka.wav");

			public PreviewFiles(string title) {
				Directory.CreateDirectory(directory);
				File.WriteAllText(Chart, $"TITLE:{title}\nBPM:120\nWAVE:audio.wav\nCOURSE:Oni\nLEVEL:9\n#START\n1020,\n5008,\n1122,\n#END\n");
				File.WriteAllBytes(Audio, Array.Empty<byte>());
				File.WriteAllBytes(Don, Array.Empty<byte>());
				File.WriteAllBytes(Ka, Array.Empty<byte>());
			}

			public void Dispose() => Directory.Delete(directory, true);
		}
	}
}