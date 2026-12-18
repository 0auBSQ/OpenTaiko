using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenTaiko;

internal sealed record SettingsDrumSong(string ChartPath, string Title, int Level);

internal static class SettingsDrumSongCatalog {
	internal const int MinimumLevel = 9;
	internal const int MaximumFallbackSongs = 100;
	private static readonly string DefaultSong = Path.Combine("180 - Katharsis Remix", "Katharsis.tja");
	private static readonly StringComparer PathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

	// The bundled chapters, wherever they lie in the song folders (or behind a link). Without them: other hard
	// songs, then any song with an Oni chart, up to a number one can still step through.
	internal static SettingsDrumSong[] FindSongs(IEnumerable<CSongListNode> nodes) {
		SettingsDrumSong[] oni = FindOniCharts(nodes).ToArray();
		SettingsDrumSong[] found = Existing(oni.Where(song => song.Level >= MinimumLevel && IsInBundledChapter(song.ChartPath)));
		if (found.Length == 0) found = Existing(oni.Where(song => song.Level >= MinimumLevel), MaximumFallbackSongs);
		if (found.Length == 0) found = Existing(oni, MaximumFallbackSongs);
		return found;
	}

	private static IEnumerable<SettingsDrumSong> FindOniCharts(IEnumerable<CSongListNode> nodes) {
		const int oni = (int)Difficulty.Oni;
		foreach (CSongListNode node in nodes) {
			if (node.nodeType != CSongListNode.ENodeType.SCORE || node.score[oni] is not { } score) continue;
			string chartPath;
			try { chartPath = Path.GetFullPath(score.FileInfo.FileAbsolutePath); }
			catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException) { continue; }
			if (!Path.GetExtension(chartPath).Equals(".tja", StringComparison.OrdinalIgnoreCase)) continue;
			string title = string.IsNullOrWhiteSpace(score.ChartInfo.Title) ? Path.GetFileNameWithoutExtension(chartPath) : score.ChartInfo.Title;
			yield return new SettingsDrumSong(chartPath, title, node.nLevel[oni]);
		}
	}

	// the song list may be older than the files: deleted charts and dead links are left out
	private static SettingsDrumSong[] Existing(IEnumerable<SettingsDrumSong> songs, int maximum = int.MaxValue)
		=> songs.DistinctBy(song => song.ChartPath, PathComparer)
			.OrderBy(song => song.Title, StringComparer.OrdinalIgnoreCase).ThenBy(song => song.ChartPath, PathComparer)
			.Where(song => File.Exists(song.ChartPath)).Take(maximum).ToArray();

	private static bool IsInBundledChapter(string chartPath)
		=> (Path.GetDirectoryName(chartPath) ?? "").Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(IsBundledChapter);

	private static bool IsBundledChapter(string folder)
		=> folder.Length > 3 && char.IsDigit(folder[0]) && char.IsDigit(folder[1]) && folder[2] == ' '
			&& folder.Contains("OpenTaiko Chapter", StringComparison.OrdinalIgnoreCase);

	internal static SettingsDrumSongDeck? CreateDefaultDeck() => CreateDeck(OpenTaiko.SongManager?.listSongsDB?.Values ?? Enumerable.Empty<CSongListNode>(),
		Path.Combine(OpenTaiko.strEXEFolder, "Songs", "05 OpenTaiko Chapter V", DefaultSong));

	// defaultPath: where the default song lies when the songs are not listed yet. null: there is no song to play.
	internal static SettingsDrumSongDeck? CreateDeck(IEnumerable<CSongListNode> nodes, string defaultPath) {
		SettingsDrumSong[] songs = FindSongs(nodes);
		if (songs.Length == 0) {
			if (!File.Exists(defaultPath)) return null;
			songs = [new SettingsDrumSong(defaultPath, "Katharsis (9C + Makotora Remix)", 9)];
		}
		SettingsDrumSong preferred = songs.FirstOrDefault(song => song.ChartPath.EndsWith(Path.DirectorySeparatorChar + DefaultSong,
			OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) ?? songs[0];
		return new SettingsDrumSongDeck(songs, preferred.ChartPath);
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

	internal SettingsDrumSongDeck WithCurrent(SettingsDrumSong current) {
		var available = songs.Any(song => pathComparer.Equals(song.ChartPath, current.ChartPath)) ? songs : [current, .. songs];
		return new SettingsDrumSongDeck(available, current.ChartPath);
	}
}
