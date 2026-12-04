using System.Text;
using System.Threading;

namespace OpenTaiko;

internal readonly record struct SearchChart(int Difficulty, int Level, string Charter);
internal sealed record SearchSong(int Index, string Title, string Subtitle, SearchChart[] Charts);
internal readonly record struct SearchQuery(int Difficulty, int LevelFrom, int LevelTo, string Title, string Subtitle, string Charter);

internal static class SongSearchWorker {
	internal static string Normalize(string? value) {
		var result = new StringBuilder();
		bool separator = false;
		foreach (char character in value ?? "") {
			bool space = character is ' ' or '\t' or '\n' or '\r' or '\v' or '\f';
			bool punctuation = character is >= '!' and <= '/' or >= ':' and <= '@' or >= '[' and <= '`' or >= '{' and <= '~';
			if (space || punctuation) { separator = result.Length > 0; continue; }
			if (separator) result.Append(' ');
			separator = false;
			result.Append(character is >= 'A' and <= 'Z' ? (char)(character + 32) : character);
		}
		return result.ToString();
	}

	private static bool Matches(string? value, string query, string compactQuery) {
		if (query.Length == 0) return true;
		string text = Normalize(value);
		if (text.Contains(query, StringComparison.Ordinal)) return true;
		if (Encoding.UTF8.GetByteCount(compactQuery) > 1 && text.Replace(" ", "").Contains(compactQuery, StringComparison.Ordinal)) return true;
		foreach (string term in query.Split(' ', StringSplitOptions.RemoveEmptyEntries)) {
			if (Encoding.UTF8.GetByteCount(term) == 1) {
				if (!(" " + text + " ").Contains(" " + term + " ", StringComparison.Ordinal)) return false;
			} else if (!text.Contains(term, StringComparison.Ordinal)) return false;
		}
		return true;
	}

	internal static int[] Search(IReadOnlyList<SearchSong> songs, SearchQuery query, CancellationToken cancellationToken) {
		string title = Normalize(query.Title), subtitle = Normalize(query.Subtitle), charter = Normalize(query.Charter);
		string compactTitle = title.Replace(" ", ""), compactSubtitle = subtitle.Replace(" ", ""), compactCharter = charter.Replace(" ", "");
		var results = new List<int>();
		foreach (SearchSong song in songs) {
			cancellationToken.ThrowIfCancellationRequested();
			if (!Matches(song.Subtitle, subtitle, compactSubtitle)) continue;
			var charts = song.Charts.Where(chart => query.Difficulty == -1 || chart.Difficulty == query.Difficulty ||
				(query.Difficulty == 34 && chart.Difficulty is 3 or 4)).ToArray();
			if (charts.Length == 0) continue;
			string text = song.Title + " " + song.Subtitle + " " + string.Join(" ", charts.Select(chart => chart.Charter));
			if (!Matches(text, title, compactTitle)) continue;
			if (!charts.Any(chart => (query.LevelFrom < 0 || chart.Level >= query.LevelFrom) && (query.LevelTo < 0 || chart.Level <= query.LevelTo))) continue;
			if (charter.Length > 0 && !charts.Any(chart => Matches(chart.Charter, charter, compactCharter))) continue;
			results.Add(song.Index);
		}
		return results.ToArray();
	}
}