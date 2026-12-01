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
		public void CatalogIncludesOnlyBundledExistingHardTjaCharts() {
			using var files = new TestSongFiles();
			string hardPath = files.AddBundled("hard.tja");
			string easyPath = files.AddBundled("easy.tja");
			string customPath = files.AddCustom("custom.tja");
			var nodes = new[] {
				MakeNode(hardPath, 9),
				MakeNode(easyPath, 8),
				MakeNode(customPath, 10),
				MakeNode(Path.Combine(files.BundledRoot, "missing.tja"), 10)
			};

			SettingsDrumSong[] songs = SettingsDrumSongCatalog.FindEligible(nodes, files.SongsRoot);

			Assert.Single(songs);
			Assert.Equal(Path.GetFullPath(hardPath), songs[0].ChartPath);
			Assert.Equal(9, songs[0].Level);
		}

		[Fact]
		public void ExplicitKadonCandidatesAreAvailableInTestChooser() {
			using var files = new TestSongFiles();
			string rei = Path.Combine(files.SongsRoot, "S1 Dan-i Dojo", "99b. 例2", "ReiDeux.tja");
			string tower = Path.Combine(files.SongsRoot, "S2 Taiko Towers", "02 - Spicy", "TSP01 - OpTk Tower 1", "optktower.tja");
			Directory.CreateDirectory(Path.GetDirectoryName(rei)!);
			Directory.CreateDirectory(Path.GetDirectoryName(tower)!);
			File.WriteAllText(rei, "TITLE:例2\nCOURSE:Dan\nLEVEL:10\n");
			File.WriteAllText(tower, "TITLE:Climb across the sky - #1\nCOURSE:Tower\nLEVEL:6\n");

			Assert.True(File.Exists(rei));
			Assert.True(File.Exists(tower));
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
			private readonly string root = Path.Combine(Path.GetTempPath(), "hard-song-catalog-" + Guid.NewGuid().ToString("N"));
			public string SongsRoot => Path.Combine(root, "Songs");
			public string BundledRoot => Path.Combine(SongsRoot, "05 OpenTaiko Chapter V");
			private string CustomRoot => Path.Combine(SongsRoot, "L2 Custom Charts");

			public TestSongFiles() {
				Directory.CreateDirectory(BundledRoot);
				Directory.CreateDirectory(CustomRoot);
			}

			public string AddBundled(string name) => Add(BundledRoot, name);
			public string AddCustom(string name) => Add(CustomRoot, name);

			private static string Add(string directory, string name) {
				string path = Path.Combine(directory, name);
				File.WriteAllText(path, "");
				return path;
			}

			public void Dispose() => Directory.Delete(root, true);
		}
	}
}