using System.Text;

namespace OpenTaiko;

/// <summary>Finds settings by the words of a query, in any order and whatever their case, accents and separators.</summary>
internal static class SettingsSearch {
	/// <summary>The options that have every word in their name, section or choices; with
	/// <paramref name="inDescriptions"/> the remaining ones that need their description for it. In menu order.</summary>
	internal static List<CLuaConfigOption> Find(IEnumerable<CLuaConfigOption> options, string query, bool inDescriptions) {
		string[] words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Fold).Where(word => word != "").ToArray();
		if (words.Length == 0) return [];
		return options.Where(option => {
			string names = string.Join('\n', option.Choices.Prepend(option.Section).Prepend(option.Name).Select(Fold));
			if (words.All(names.Contains)) return !inDescriptions;
			if (!inDescriptions) return false;
			names += '\n' + Fold(option.Desc);
			return words.All(names.Contains);
		}).ToList();
	}

	// lower case letters and digits only: "V-Sync" is "vsync", "Écran" is "ecran"; half and full width are the same
	internal static string Fold(string text) {
		var folded = new StringBuilder(text.Length);
		foreach (char c in text.Normalize(NormalizationForm.FormKD))
			if (char.IsLetterOrDigit(c)) folded.Append(char.ToLowerInvariant(c));
			else if (char.IsSurrogate(c)) folded.Append(c);
		return folded.ToString();
	}
}
