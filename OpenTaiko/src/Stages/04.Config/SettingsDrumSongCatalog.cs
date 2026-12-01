using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenTaiko;

internal sealed record SettingsDrumSong(string ChartPath, string Title, int Level);

internal static class SettingsDrumSongCatalog {
	internal const int MinimumLevel = 9;

	private static readonly string[] KadonChartPaths = [
		"S1 Dan-i Dojo/99b. 例2/ReiDeux.tja",
		"S2 Taiko Towers/02 - Spicy/TSP01 - OpTk Tower 1/optktower.tja",
	];

	internal static SettingsDrumSong[] FindEligible(IEnumerable<CSongListNode> nodes, string bundledSongsRoot, int minimumLevel = MinimumLevel) {
		string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(bundledSongsRoot)) + Path.DirectorySeparatorChar;
		StringComparison pathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
		StringComparer pathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
		var songs = new Dictionary<string, SettingsDrumSong>(pathComparer);

		foreach (CSongListNode node in nodes) {
			if (node.nodeType != CSongListNode.ENodeType.SCORE) continue;
			int oni = (int)Difficulty.Oni;
			CScore? score = node.score[oni];
			if (score == null || node.nLevel[oni] < minimumLevel || string.IsNullOrWhiteSpace(score.FileInfo.FileAbsolutePath)) continue;

			string chartPath;
			try { chartPath = Path.GetFullPath(score.FileInfo.FileAbsolutePath); }
			catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException) { continue; }
			if (!chartPath.StartsWith(root, pathComparison) || !Path.GetExtension(chartPath).Equals(".tja", StringComparison.OrdinalIgnoreCase) || !File.Exists(chartPath)) continue;
			string relativePath = Path.GetRelativePath(root, chartPath);
			string chapterFolder = relativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
			if (!IsBundledChapter(chapterFolder)) continue;

			string title = string.IsNullOrWhiteSpace(score.ChartInfo.Title) ? Path.GetFileNameWithoutExtension(chartPath) : score.ChartInfo.Title;
			songs.TryAdd(chartPath, new SettingsDrumSong(chartPath, title, node.nLevel[oni]));
		}

		return songs.Values.OrderBy(song => song.Title, StringComparer.OrdinalIgnoreCase).ThenBy(song => song.ChartPath, pathComparer).ToArray();
	}

	private static bool IsBundledChapter(string folder)
		=> folder.Length > 3 && char.IsDigit(folder[0]) && char.IsDigit(folder[1]) && folder[2] == ' '
			&& folder.Contains("OpenTaiko Chapter", StringComparison.OrdinalIgnoreCase);

	internal static SettingsDrumSongDeck? CreateDefaultDeck() {
		string songsRoot = Path.Combine(OpenTaiko.strEXEFolder, "Songs");
		string initialPath = Path.Combine(songsRoot, "05 OpenTaiko Chapter V", "180 - Katharsis Remix", "Katharsis.tja");
		var nodes = OpenTaiko.SongManager?.listSongsDB?.Values;
		SettingsDrumSong[] songs = nodes == null ? [] : FindEligible(nodes, songsRoot);
		SettingsDrumSong[] kadonSongs = KadonChartPaths
			.Select(relative => Path.Combine(songsRoot, relative.Replace('/', Path.DirectorySeparatorChar)))
			.Where(File.Exists)
			.Select(path => new SettingsDrumSong(path,
				Path.GetFileNameWithoutExtension(path) == "ReiDeux" ? "例2 — Kadon Dan" : "OpTk Tower 1 — Kadon",
				Path.GetFileNameWithoutExtension(path) == "ReiDeux" ? 10 : 6))
			.ToArray();
		songs = songs.Concat(kadonSongs).DistinctBy(song => song.ChartPath, StringComparer.OrdinalIgnoreCase).ToArray();
		if (songs.Length == 0 && File.Exists(initialPath))
			songs = [new SettingsDrumSong(initialPath, "Katharsis (9C + Makotora Remix)", 9)];
		return songs.Length == 0 ? null : new SettingsDrumSongDeck(songs, initialPath);
	}
}

internal sealed class SettingsDrumSongDeck {
	private readonly SettingsDrumSong[] songs;
	private readonly StringComparer pathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

	internal SettingsDrumSong Current { get; private set; }
	internal int CurrentIndex => Array.FindIndex(songs, song => pathComparer.Equals(song.ChartPath, Current.ChartPath));
	internal string[] ChoiceLabels { get; }

	internal SettingsDrumSongDeck(IEnumerable<SettingsDrumSong> songs, string preferredPath) {
		this.songs = songs.GroupBy(song => Path.GetFullPath(song.ChartPath), pathComparer)
			.Select(group => group.First() with { ChartPath = Path.GetFullPath(group.Key) })
			.ToArray();
		if (this.songs.Length == 0) throw new ArgumentException("At least one eligible hard song is required.", nameof(songs));
		string fullPreferredPath = Path.GetFullPath(preferredPath);
		Current = this.songs.FirstOrDefault(song => pathComparer.Equals(song.ChartPath, fullPreferredPath)) ?? this.songs[0];
		ChoiceLabels = Enumerable.Range(0, this.songs.Length).Select(index => $"{index + 1:D2} / {this.songs.Length:D2}").ToArray();
	}

	internal SettingsDrumSong Select(int index) => Current = songs[Math.Clamp(index, 0, songs.Length - 1)];
}