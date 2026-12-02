using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FDK;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	[Collection("tja")]
	public sealed class SettingsDrumPreviewSongSelectionTests : IClassFixture<TjaFixture> {
		public SettingsDrumPreviewSongSelectionTests(TjaFixture _) { }

		[Fact]
		public void CatalogOnlyIncludesBundledOniChartsAtLevelNineOrHigher() {
			using var files = new TestSongFiles();
			string eligible = files.Add(files.BundledRoot, "hard.tja");
			string tooEasy = files.Add(files.BundledRoot, "easy.tja");
			string custom = files.Add(files.CustomRoot, "custom.tja");
			var nodes = new[] { MakeNode(eligible, 9), MakeNode(tooEasy, 8), MakeNode(custom, 10) };

			SettingsDrumSong[] found = SettingsDrumSongCatalog.FindEligible(nodes, files.SongsRoot);

			Assert.Single(found);
			Assert.Equal(eligible, found[0].ChartPath);
		}

		[Fact]
		public void SongChoicesAreUniqueAndSelectTheRequestedChart() {
			SettingsDrumSong[] songs = [
				new(Path.Combine("Songs", "05 OpenTaiko Chapter V", "set-a", "song.tja"), "Same title", 9),
				new(Path.Combine("Songs", "06 OpenTaiko Chapter VI", "set-b", "song.tja"), "Same title", 9),
			];
			var deck = new SettingsDrumSongDeck(songs, songs[0].ChartPath);

			Assert.Equal(2, deck.ChoiceLabels.Length);
			Assert.Equal(2, deck.ChoiceLabels.Distinct(StringComparer.Ordinal).Count());
			Assert.All(deck.ChoiceLabels, label => Assert.True(label.Length <= 8));
			Assert.Equal(Path.GetFullPath(songs[1].ChartPath), deck.Select(1).ChartPath);
			Assert.Equal(1, deck.CurrentIndex);
		}

		[Fact]
		public void RhythmProfileShowsQuietAndDenseSectionsAcrossTrack() {
			SettingsDrumCue[] cues = [
				new(0, SettingsDrumCueKind.Don),
				new(10, SettingsDrumCueKind.Ka),
				new(20, SettingsDrumCueKind.Don),
				new(500, SettingsDrumCueKind.Ka),
				new(990, SettingsDrumCueKind.Don)
			];

			float[] profile = SettingsDrumPreview.CreateRhythmProfile(cues, 1000, 10);

			Assert.Equal(10, profile.Length);
			Assert.Equal(1f, profile[0]);
			Assert.Equal(1f / 3, profile[5], 5);
			Assert.Equal(1f / 3, profile[9], 5);
			Assert.All(profile.Skip(1).Take(4), value => Assert.Equal(0f, value));
		}

		[Fact]
		public void SelectingSongSwitchesPlayingPreviewAndKeepsPausedPreviewPaused() {
			using var first = new PreviewFiles("First hard song");
			using var second = new PreviewFiles("Second hard song");
			SettingsDrumSong[] songs = [
				new(first.Chart, "First hard song", 9),
				new(second.Chart, "Second hard song", 9)
			];
			var deck = new SettingsDrumSongDeck(songs, first.Chart);
			var voices = new List<FakeSound>();
			using var preview = new SettingsDrumPreview(deck, first.Don, first.Ka, (path, group) => {
				var voice = new FakeSound();
				voices.Add(voice);
				return voice;
			});

			Assert.False(preview.IsPlaying);
			Assert.Equal("Ready", preview.Status);
			Assert.NotEmpty(preview.RhythmProfile);
			Assert.Equal(240000, preview.DurationMs);
			Assert.Single(voices);
			Assert.Equal(0, voices[0].PlayCount);
			Assert.True(preview.Start(), preview.Status);
			Assert.Contains("First hard song", preview.SongDetails);
			Assert.True(preview.SelectSong(1));
			Assert.True(preview.IsPlaying);
			Assert.Contains("Second hard song", preview.SongDetails);
			Assert.All(voices.Take(9), voice => Assert.True(voice.Disposed));
			preview.Pause();
			Assert.True(preview.SelectSong(0));
			Assert.True(preview.IsPaused);
			Assert.False(preview.IsPlaying);
			Assert.True(preview.Resume(), preview.Status);
		}

		private static CSongListNode MakeNode(string path, int oniLevel) {
			var node = new CSongListNode { nodeType = CSongListNode.ENodeType.SCORE };
			int oni = (int)Difficulty.Oni;
			node.nLevel[oni] = oniLevel;
			node.score[oni] = new CScore {
				FileInfo = new CScore.STFileInfo(path, Path.GetDirectoryName(path)!, DateTime.UtcNow, 0)
			};
			return node;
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

		private sealed class TestSongFiles : IDisposable {
			private readonly string root = Path.Combine(Path.GetTempPath(), "preview-song-tests-" + Guid.NewGuid().ToString("N"));
			public string SongsRoot => Path.Combine(root, "Songs");
			public string BundledRoot => Path.Combine(SongsRoot, "05 OpenTaiko Chapter V");
			public string CustomRoot => Path.Combine(SongsRoot, "L2 Custom Charts");

			public TestSongFiles() {
				Directory.CreateDirectory(BundledRoot);
				Directory.CreateDirectory(CustomRoot);
			}

			public string Add(string directory, string filename) {
				string path = Path.Combine(directory, filename);
				File.WriteAllText(path, "");
				return path;
			}

			public void Dispose() => Directory.Delete(root, true);
		}

		private sealed class PreviewFiles : IDisposable {
			private readonly string directory = Path.Combine(Path.GetTempPath(), "preview-chart-" + Guid.NewGuid().ToString("N"));
			public string Chart => Path.Combine(directory, "chart.tja");
			public string Don => Path.Combine(directory, "don.wav");
			public string Ka => Path.Combine(directory, "ka.wav");

			public PreviewFiles(string title) {
				Directory.CreateDirectory(directory);
				File.WriteAllText(Chart, $"TITLE:{title}\nBPM:120\nWAVE:audio.wav\nCOURSE:Oni\nLEVEL:9\n#START\n#LYRIC first line\n1020,\n#LYRIC\n5008,\n#LYRIC second line\n1122,\n#END\n");
				File.WriteAllBytes(Path.Combine(directory, "audio.wav"), Array.Empty<byte>());
				File.WriteAllBytes(Don, Array.Empty<byte>());
				File.WriteAllBytes(Ka, Array.Empty<byte>());
			}

			public void Dispose() => Directory.Delete(directory, true);
		}
	}
}