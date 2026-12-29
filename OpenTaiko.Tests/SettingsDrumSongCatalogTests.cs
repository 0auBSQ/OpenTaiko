using System;
using System.IO;
using System.Linq;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	public sealed class SettingsDrumSongCatalogTests {
		[Fact]
		public void ChoiceListUsesCompactLabelsAndSelectsRequestedChart() {
			SettingsDrumSong[] songs = MakeSongs("a", "b", "c", "d");
			var deck = new SettingsDrumSongDeck(songs, songs[0].ChartPath);

			Assert.Equal(new[] { "01 / 04", "02 / 04", "03 / 04", "04 / 04" }, deck.ChoiceLabels);
			Assert.Equal(Path.GetFullPath(songs[2].ChartPath), deck.Select(2).ChartPath);
			Assert.Equal(2, deck.CurrentIndex);
		}

		[Fact]
		public void SingleSongDeckExposesOneChoice() {
			SettingsDrumSong onlySong = MakeSongs("only")[0];
			var deck = new SettingsDrumSongDeck([onlySong], onlySong.ChartPath);

			Assert.Equal(new[] { "01 / 01" }, deck.ChoiceLabels);
			Assert.Equal(Path.GetFullPath(onlySong.ChartPath), deck.Current.ChartPath);
		}

		[Fact]
		public void BundledChaptersComeFirst() {
			using var files = new TestSongFiles();
			string hardPath = files.AddBundled("hard.tja");
			var nodes = new[] {
				MakeNode(hardPath, 9),
				MakeNode(files.AddBundled("easy.tja"), 8),
				MakeNode(files.AddCustom("custom.tja"), 10),
				MakeNode(Path.Combine(files.BundledRoot, "missing.tja"), 10)
			};

			SettingsDrumSong song = Assert.Single(SettingsDrumSongCatalog.FindSongs(nodes));

			Assert.Equal(Path.GetFullPath(hardPath), song.ChartPath);
			Assert.Equal(9, song.Level);
		}

		[Fact]
		public void ChaptersAreFoundInAnySongFolder() {
			using var files = new TestSongFiles();
			string elsewhere = files.Add(Path.Combine("Hub", "More", "06 OpenTaiko Chapter VI", "a song"), "chart.tja");

			Assert.Equal(elsewhere, Assert.Single(SettingsDrumSongCatalog.FindSongs([MakeNode(elsewhere, 9), MakeNode(files.AddCustom("custom.tja"), 10)])).ChartPath);
		}

		[Fact]
		public void LinkedChaptersAreFoundAndDeadLinksAreNot() {
			if (OperatingSystem.IsWindows()) return;   // links need special rights there
			using var files = new TestSongFiles();
			files.Add("Real", "chart.tja");
			string link = Path.Combine(files.Root, "Songs", "07 OpenTaiko Chapter VII"), dead = Path.Combine(files.Root, "Songs", "08 OpenTaiko Chapter VIII");
			Directory.CreateSymbolicLink(link, Path.Combine(files.Root, "Real"));
			Directory.CreateSymbolicLink(dead, Path.Combine(files.Root, "Gone"));

			SettingsDrumSong song = Assert.Single(SettingsDrumSongCatalog.FindSongs([MakeNode(Path.Combine(link, "chart.tja"), 9), MakeNode(Path.Combine(dead, "chart.tja"), 9)]));

			Assert.Equal(Path.Combine(link, "chart.tja"), song.ChartPath);
		}

		[Fact]
		public void OtherSongsAreUsedWithoutTheChapters() {
			using var files = new TestSongFiles();
			CSongListNode easy = MakeNode(files.AddCustom("easy.tja"), 3), hard = MakeNode(files.AddCustom("hard.tja"), 9);
			CSongListNode gone = MakeNode(Path.Combine(files.BundledRoot, "gone.tja"), 9);

			Assert.Equal("hard", Assert.Single(SettingsDrumSongCatalog.FindSongs([gone, easy, hard])).Title);
			Assert.Equal("easy", Assert.Single(SettingsDrumSongCatalog.FindSongs([gone, easy])).Title);
			Assert.Empty(SettingsDrumSongCatalog.FindSongs([gone, new CSongListNode { nodeType = CSongListNode.ENodeType.SCORE }]));

			var many = Enumerable.Range(0, SettingsDrumSongCatalog.MaximumFallbackSongs + 20).Select(index => MakeNode(files.AddCustom($"song{index}.tja"), 9));
			Assert.Equal(SettingsDrumSongCatalog.MaximumFallbackSongs, SettingsDrumSongCatalog.FindSongs(many).Length);
		}

		[Fact]
		public void DeckPrefersTheDefaultSongAndCopesWithoutAnySong() {
			using var files = new TestSongFiles();
			string missing = Path.Combine(files.Root, "nothing", "Katharsis.tja");
			string first = files.AddBundled("a.tja");
			string favourite = files.Add(Path.Combine("Hub", "05 OpenTaiko Chapter V", "180 - Katharsis Remix"), "Katharsis.tja");

			Assert.Equal(favourite, SettingsDrumSongCatalog.CreateDeck([MakeNode(first, 9), MakeNode(favourite, 9)], missing)!.Current.ChartPath);
			Assert.Equal(first, SettingsDrumSongCatalog.CreateDeck([MakeNode(first, 9)], missing)!.Current.ChartPath);
			Assert.Equal(favourite, SettingsDrumSongCatalog.CreateDeck([], favourite)!.Current.ChartPath);
			Assert.Null(SettingsDrumSongCatalog.CreateDeck([], missing));
		}

		private static SettingsDrumSong[] MakeSongs(params string[] names)
			=> names.Select(name => new SettingsDrumSong(Path.GetFullPath(name + ".tja"), name, 9)).ToArray();

		private static CSongListNode MakeNode(string path, int level) {
			int oni = (int)Difficulty.Oni;
			var node = new CSongListNode { nodeType = CSongListNode.ENodeType.SCORE };
			node.nLevel[oni] = level;
			node.score[oni] = new CScore {
				FileInfo = new CScore.STFileInfo(path, Path.GetDirectoryName(path)!, DateTime.UtcNow, 0)
			};
			return node;
		}

		private sealed class TestSongFiles : IDisposable {
			public string Root { get; } = Path.Combine(Path.GetTempPath(), "hard-song-catalog-" + Guid.NewGuid().ToString("N"));
			public string BundledRoot => Path.Combine(Root, "Songs", "05 OpenTaiko Chapter V");

			public TestSongFiles() => Directory.CreateDirectory(BundledRoot);

			public string AddBundled(string name) => Add(BundledRoot, name);
			public string AddCustom(string name) => Add(Path.Combine("Songs", "L2 Custom Charts"), name);

			public string Add(string folder, string name) {
				string path = Path.Combine(Root, folder, name);
				Directory.CreateDirectory(Path.GetDirectoryName(path)!);
				File.WriteAllText(path, "");
				return path;
			}

			public void Dispose() => Directory.Delete(Root, true);
		}
	}
}
