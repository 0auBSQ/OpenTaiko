using Newtonsoft.Json.Linq;

namespace OpDk;

/// <summary>Texts of the game in several languages: lang/en.json, lang/fr.json ... or folders of files, lang/en/menu.json.
/// A text inside another one has a key with points, "menu.start", and the first of a list is "tips.1". Keys of a file in a folder start with its name.</summary>
public sealed class Languages {
	private readonly string _folder;
	private readonly Settings? _settings;
	private readonly Dictionary<string, Dictionary<string, string>> _texts = new();

	/// <param name="settings">Keeps the choice of the player as opdk.language.</param>
	public Languages(string folder, Settings? settings = null) {
		(_folder, _settings) = (folder, settings);
		string system = OfSystem(System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
		string id = settings?.Get("opdk.language", system) ?? system;
		Id = Ids.Contains(id) ? id : "en";
	}

	// "iv": the native library has no data of cultures, the system is asked itself
	internal static unsafe string OfSystem(string culture) {
		if (culture != "iv") return culture;
		string name = "";
		if (OperatingSystem.IsWindows()) {
			uint count, size = 256;
			char* names = stackalloc char[(int)size];
			if (GetUserPreferredUILanguages(8, &count, names, &size) != 0 && count > 0) name = new string(names);
		} else name = new[] { "LC_ALL", "LC_MESSAGES", "LANG" }.Select(Environment.GetEnvironmentVariable).FirstOrDefault(v => !string.IsNullOrEmpty(v)) ?? "";
		return name.Split('-', '_', '.')[0].ToLowerInvariant();
	}
	[System.Runtime.InteropServices.DllImport("kernel32")]
	private static extern unsafe int GetUserPreferredUILanguages(uint flags, uint* count, char* names, uint* size);

	/// <summary>The language in use: the player's choice, else the one of the system, else "en".</summary>
	public string Id { get; private set; }
	/// <summary>Every language with a file or folder, and "en".</summary>
	public string[] Ids => !Directory.Exists(_folder) ? ["en"]
		: Directory.GetFiles(_folder, "*.json").Select(f => Path.GetFileNameWithoutExtension(f)).Concat(Directory.GetDirectories(_folder).Select(d => Path.GetFileName(d)))
			.Append("en").Distinct().Order(StringComparer.Ordinal).ToArray();
	/// <summary>false when there is no such language or it is in use already.</summary>
	public bool Use(string id) {
		if (id == Id || !Ids.Contains(id)) return false;
		Id = id;
		_settings?.Set("opdk.language", id);
		Changed?.Invoke(id);
		return true;
	}
	public event Action<string>? Changed;
	/// <summary>Reads the files again at the next text.</summary>
	public void Reload() => _texts.Clear();

	private Dictionary<string, string> Of(string id) {
		if (_texts.TryGetValue(id, out var texts)) return texts;
		texts = _texts[id] = new();
		string file = Path.Combine(_folder, id + ".json"), folder = Path.Combine(_folder, id);
		if (File.Exists(file)) Add(texts, "", UserFiles.Read(File.ReadAllText(file)));
		if (Directory.Exists(folder))
			foreach (string one in Directory.GetFiles(folder, "*.json").Order(StringComparer.Ordinal)) Add(texts, Path.GetFileNameWithoutExtension(one) + ".", UserFiles.Read(File.ReadAllText(one)));
		return texts;
	}
	private static void Add(Dictionary<string, string> to, string start, JToken from) {
		switch (from) {
			case JObject rows: foreach (var (key, value) in rows) if (value != null) Add(to, start + key + ".", value); break;
			case JArray list: for (int i = 0; i < list.Count; i++) Add(to, $"{start}{i + 1}.", list[i]); break;
			default: to[start[..^1]] = from.ToString(); break;
		}
	}
	// a text left empty by a translator counts as missing
	private string? Find(string key) => Of(Id).GetValueOrDefault(key) is { Length: > 0 } own ? own : Of("en").GetValueOrDefault(key);

	/// <summary>The text of a key in the language in use, in English, or the key itself. {0}, {1} ... take the values.</summary>
	public string Text(string key, params object?[] values) {
		string text = Find(key) ?? key;
		try { return values is { Length: > 0 } ? string.Format(text, values) : text; } catch (FormatException) { return text; }
	}
	public bool Has(string key) => Find(key) != null;
	/// <summary>How many texts a list has.</summary>
	public int Count(string key) {
		int n = 0;
		while (Has($"{key}.{n + 1}")) n++;
		return n;
	}

	/// <summary>The variant of a file for the language in use, "title_fr.png" for "title.png", when it exists.</summary>
	/// <param name="exists">Looks for a file, such as Assets.Exists.</param>
	public string FileFor(string name, Func<string, bool> exists) {
		string own = Path.ChangeExtension(name, null) + "_" + Id + Path.GetExtension(name);
		return exists(own) ? own : name;
	}
}
