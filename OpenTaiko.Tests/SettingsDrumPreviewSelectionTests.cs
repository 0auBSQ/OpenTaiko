using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using FDK;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	[Collection("tja")]
	public sealed class SettingsDrumPreviewSelectionTests : IClassFixture<TjaFixture> {
		public SettingsDrumPreviewSelectionTests(TjaFixture _) { }

		[Theory]
		[InlineData(0, true, 0)]
		[InlineData(1, true, 1)]
		[InlineData(0, false, 1)]
		[InlineData(1, false, 0)]
		public void SystemSoundResumeKeepsCurrentClone(int nextIndex, bool resume, int expectedNextIndex) {
			Assert.Equal(expectedNextIndex, CSkin.CSystemSound.NextSoundIndexAfterPlayback(nextIndex, resume));
		}

		[Theory]
		[InlineData(false, false, 0)]
		[InlineData(true, false, 1)]
		[InlineData(false, true, 2)]
		[InlineData(true, true, 3)]
		public void SystemSoundTracksOnlyPlayingClones(bool firstPlaying, bool secondPlaying, int expectedMask) {
			Assert.Equal(expectedMask, CSkin.CSystemSound.PlayingCloneMask(firstPlaying, secondPlaying));
		}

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
			}, backgroundUpdates: true);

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
			Assert.False(preview.IsPaused);
		}

		[Fact]
		public void BackgroundPreviewSchedulesAndLoopsWithoutFrames() {
			using var files = new PreviewFiles("Background song");
			var chart = SettingsDrumChart.Load(files.Chart);
			var sounds = new List<FakeSound>();
			using var preview = new SettingsDrumPreview(files.Chart, files.Don, files.Ka, (path, group) => {
				var sound = new FakeSound();
				sounds.Add(sound);
				return sound;
			}, backgroundUpdates: true);
			Assert.True(preview.Start(), preview.Status);
			int previousHits;
			lock (preview) {
				previousHits = sounds.Skip(1).Sum(sound => sound.PlayCount);
				sounds[0].PositionMs = (long)Math.Ceiling(chart.Cues.First(cue => cue.TimeMs > 0).TimeMs);
			}
			Assert.True(SpinWait.SpinUntil(() => {
				lock (preview) return sounds.Skip(1).Sum(sound => sound.PlayCount) > previousHits;
			}, TimeSpan.FromSeconds(2)));
			lock (preview) sounds[0].Finished = true;
			Assert.True(SpinWait.SpinUntil(() => {
				lock (preview) return sounds[0].PlayCount == 2;
			}, TimeSpan.FromSeconds(2)));
			preview.Pause();
			lock (preview) sounds[0].Finished = true;
			preview.Update();
			lock (preview) Assert.Equal(2, sounds[0].PlayCount);
			Assert.True(preview.Resume(), preview.Status);
			Assert.True(SpinWait.SpinUntil(() => {
				lock (preview) return sounds[0].PlayCount == 3;
			}, TimeSpan.FromSeconds(2)));
			preview.Stop();
			Assert.All(sounds, sound => Assert.True(sound.Disposed));
			preview.Dispose();
			preview.Stop();
			Assert.Equal("Disposed", preview.Status);
		}

		[Fact]
		public void BackgroundPreviewWaitsForDeviceChangesAndReleasesSoundsOnError() {
			using var files = new PreviewFiles("Device change song");
			var sounds = new List<FakeSound>();
			using var preview = new SettingsDrumPreview(files.Chart, files.Don, files.Ka, (path, group) => {
				var sound = new FakeSound();
				sounds.Add(sound);
				return sound;
			}, backgroundUpdates: true);
			Assert.True(preview.Start(), preview.Status);
			lock (HitSoundOnArrival.Gate) {
				lock (preview) sounds[0].Finished = true;
				Assert.False(SpinWait.SpinUntil(() => {
					lock (preview) return sounds[0].PlayCount > 1;
				}, TimeSpan.FromMilliseconds(100)));
			}
			Assert.True(SpinWait.SpinUntil(() => {
				lock (preview) return sounds[0].PlayCount == 2;
			}, TimeSpan.FromSeconds(2)));
			lock (preview) sounds[0].PositionMs = -1;
			Assert.True(SpinWait.SpinUntil(() => !preview.IsPlaying, TimeSpan.FromSeconds(2)));
			lock (preview) {
				Assert.Contains("position is unavailable", preview.Status);
				Assert.All(sounds, sound => Assert.True(sound.Disposed));
			}
			Assert.True(preview.Start(), preview.Status);
		}

		[Fact]
		public void SwitchingToKongaLoadsClapVoices() {
			using var files = new PreviewFiles("Konga mode song");
			File.WriteAllText(files.Chart, "TITLE:Mode\nBPM:120\nWAVE:audio.wav\nCOURSE:Oni\nLEVEL:9\n#START\n4000,\n#END\n");
			string clap = Path.Combine(Path.GetDirectoryName(files.Don)!, "clap.ogg");
			File.WriteAllBytes(clap, Array.Empty<byte>());
			var claps = new List<FakeSound>();
			using var preview = new SettingsDrumPreview(files.Chart, files.Don, files.Ka, (path, group) => {
				var sound = new FakeSound();
				if (path == clap) claps.Add(sound);
				return sound;
			});
			Assert.True(preview.Start(), preview.Status);
			Assert.True(preview.SelectDrumMode(1));
			preview.Update();
			Assert.Equal(4, claps.Count);
			Assert.Equal(1, claps.Sum(sound => sound.PlayCount));
			Assert.Equal("Clap", preview.Hit);
		}

		[Fact]
		public void SpecialDrumChannelsMapToBasicOrCombinedCueKinds() {
			Assert.Equal(SettingsDrumCueKind.Don, SettingsDrumCueKindMap.ForChannel(0x11, SettingsDrumPreviewMode.Taiko));
			Assert.Equal(SettingsDrumCueKind.Ka, SettingsDrumCueKindMap.ForChannel(0x12, SettingsDrumPreviewMode.Taiko));
			Assert.Equal(SettingsDrumCueKind.Ka, SettingsDrumCueKindMap.ForChannel(0x14, SettingsDrumPreviewMode.Taiko));
			Assert.Equal(SettingsDrumCueKind.Ka, SettingsDrumCueKindMap.ForChannel(0x1B, SettingsDrumPreviewMode.Taiko));
			Assert.Equal(SettingsDrumCueKind.DonKa, SettingsDrumCueKindMap.ForChannel(0x101, SettingsDrumPreviewMode.Taiko));
			Assert.Equal(SettingsDrumCueKind.Bomb, SettingsDrumCueKindMap.ForChannel(0x1C, SettingsDrumPreviewMode.Taiko));
			Assert.Equal(SettingsDrumCueKind.Po, SettingsDrumCueKindMap.ForChannel(0x11, SettingsDrumPreviewMode.Konga));
			Assert.Equal(SettingsDrumCueKind.Pa, SettingsDrumCueKindMap.ForChannel(0x12, SettingsDrumPreviewMode.Konga));
			Assert.Equal(SettingsDrumCueKind.Clap, SettingsDrumCueKindMap.ForChannel(0x14, SettingsDrumPreviewMode.Konga));
			Assert.Equal(SettingsDrumCueKind.Clap, SettingsDrumCueKindMap.ForChannel(0x1B, SettingsDrumPreviewMode.Konga));
			Assert.Equal(SettingsDrumCueKind.DonKa, SettingsDrumCueKindMap.ForChannel(0x13, SettingsDrumPreviewMode.Konga));
			Assert.Equal(SettingsDrumCueKind.DonKa, SettingsDrumCueKindMap.ForChannel(0x1A, SettingsDrumPreviewMode.Konga));
			Assert.Equal(SettingsDrumCueKind.DonKa, SettingsDrumCueKindMap.ForChannel(0x101, SettingsDrumPreviewMode.Konga));
		}

		[Fact]
		public void HitSoundChooserSelectsAValidPackWithoutChangingTheSong() {
			using var files = new PreviewFiles("Sound choices");
			using var replacement = new PreviewFiles("Second pack");
			SettingsPreviewHitSound[] packs = [
				new("Original", "original", files.Don, files.Ka, ""),
				new("Second", "second", replacement.Don, replacement.Ka, ""),
				new("Broken", "broken", "missing", replacement.Ka, "")
			];
			var paths = new List<string>();
			using var preview = new SettingsDrumPreview(files.Chart, files.Don, files.Ka, (path, group) => {
				paths.Add(path);
				return new FakeSound();
			}, availableHitSounds: packs);
			Assert.Equal(new[] { "Original", "Second", "Broken" }, preview.HitSoundChoices);
			Assert.True(preview.SelectHitSound(1));
			Assert.Equal(1, preview.SelectedHitSoundIndex);
			Assert.False(preview.SelectHitSound(2));
			Assert.Equal(1, preview.SelectedHitSoundIndex);
			Assert.True(preview.Start(), preview.Status);
			Assert.Equal(4, paths.Count(path => path == replacement.Don));
			Assert.Equal(4, paths.Count(path => path == replacement.Ka));
		}

		[Fact]
		public void RefreshingSongDeckPreservesPlayingSongAndAddsChoices() {
			using var first = new PreviewFiles("Fallback song");
			using var second = new PreviewFiles("Discovered song");
			var fallback = new SettingsDrumSong(first.Chart, "Fallback song", 9);
			var discovered = new SettingsDrumSong(second.Chart, "Discovered song", 10);
			var sounds = new List<FakeSound>();
			using var preview = new SettingsDrumPreview(new SettingsDrumSongDeck([fallback], first.Chart), first.Don, first.Ka, (path, group) => {
				var sound = new FakeSound();
				sounds.Add(sound);
				return sound;
			});
			Assert.True(preview.Start(), preview.Status);
			var song = sounds[0];
			song.PositionMs = 12345;
			Assert.True(preview.RefreshSongDeck(new SettingsDrumSongDeck([discovered], second.Chart)));
			Assert.Equal(new[] { "01 / 02", "02 / 02" }, preview.SongChoices);
			Assert.Equal(0, preview.SelectedSongIndex);
			Assert.True(preview.IsPlaying);
			Assert.Equal(12345, song.PositionMs);
			Assert.Equal(1, song.PlayCount);
			Assert.False(song.Disposed);
			Assert.True(preview.SelectSong(1));
			Assert.Contains("Discovered song", preview.SongDetails);
		}

		[Fact]
		public void RefreshingSongDeckKeepsCurrentSongWhenCatalogOrderChanges() {
			using var first = new PreviewFiles("First song");
			using var second = new PreviewFiles("Second song");
			var firstSong = new SettingsDrumSong(first.Chart, "First song", 9);
			var secondSong = new SettingsDrumSong(second.Chart, "Second song", 9);
			using var preview = new SettingsDrumPreview(new SettingsDrumSongDeck([firstSong], first.Chart), first.Don, first.Ka, (path, group) => new FakeSound());
			Assert.True(preview.RefreshSongDeck(new SettingsDrumSongDeck([secondSong, firstSong], second.Chart)));
			Assert.Equal(1, preview.SelectedSongIndex);
			Assert.Contains("First song", preview.SongDetails);
		}

		[Fact]
		public void ChangingHitSoundsKeepsSongPlayingAndRollsBackOnFailure() {
			using var files = new PreviewFiles("Sound selection song");
			using var replacement = new PreviewFiles("Other sounds");
			var sounds = new List<(string Path, FakeSound Sound)>();
			using var preview = new SettingsDrumPreview(files.Chart, files.Don, files.Ka, (path, group) => {
				var sound = new FakeSound();
				sounds.Add((path, sound));
				return sound;
			});
			Assert.True(preview.Start(), preview.Status);
			var song = sounds[0].Sound;
			song.PositionMs = 12345;
			var previousVoices = sounds.Skip(1).Select(item => item.Sound).ToArray();
			Assert.True(preview.SelectHitSounds(replacement.Don, replacement.Ka, ""));
			Assert.True(preview.IsPlaying);
			Assert.Equal(12345, song.PositionMs);
			Assert.Equal(1, song.PlayCount);
			Assert.All(previousVoices, sound => Assert.True(sound.Disposed));
			Assert.Equal(4, sounds.Count(item => item.Path == replacement.Don));
			Assert.Equal(4, sounds.Count(item => item.Path == replacement.Ka));
			var replacementVoices = sounds.Skip(1 + previousVoices.Length).Select(item => item.Sound).ToArray();
			Assert.False(preview.SelectHitSounds("missing", replacement.Ka, ""));
			Assert.True(preview.IsPlaying);
			Assert.All(replacementVoices, sound => Assert.False(sound.Disposed));
			preview.Pause();
			Assert.True(preview.SelectHitSounds(files.Don, files.Ka, ""));
			Assert.True(preview.IsPaused);
			Assert.True(preview.Resume());
			Assert.Equal(12345, song.PositionMs);
		}

		[Fact]
		public void ChangingDrumModePreservesPlaybackPosition() {
			using var files = new PreviewFiles("Mode change song");
			var deck = new SettingsDrumSongDeck([
				new SettingsDrumSong(files.Chart, "Mode change song", 9)
			], files.Chart);
			var sounds = new List<FakeSound>();
			using var preview = new SettingsDrumPreview(deck, files.Don, files.Ka, (path, group) => {
				var sound = new FakeSound();
				sounds.Add(sound);
				return sound;
			});

			Assert.True(preview.Start(), preview.Status);
			FakeSound song = sounds[0];
			song.PositionMs = 12345;
			int playCount = song.PlayCount;
			Assert.True(preview.SelectDrumMode(1));
			Assert.True(preview.IsPlaying);
			Assert.Equal(12345, song.PositionMs);
			Assert.Equal(playCount, song.PlayCount);
			Assert.True(preview.IsKongaPreview);
		}

		private sealed class FakeSound : ISettingsPreviewSound {
			public long PositionMs { get; set; }
			public long DurationMs => 240000;
			public bool Finished { get; set; }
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