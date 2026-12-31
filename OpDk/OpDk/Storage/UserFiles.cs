using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;

namespace OpDk;

/// <summary>Folders and files of the player.</summary>
public static class UserFiles {
	/// <summary>The system's folder for a game id.</summary>
	public static string Folder(string id) {
		string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		if (OperatingSystem.IsWindows()) return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), id);
		if (OperatingSystem.IsMacOS()) return Path.Combine(home, "Library", "Application Support", id);
		return Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } data ? Path.Combine(data, id) : Path.Combine(home, ".local", "share", id);
	}

	/// <summary>Writes a new file and swaps it with the old one, which stays as .bak.</summary>
	public static void Write(string path, byte[] data) {
		Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
		string next = path + ".new";
		using (var file = new FileStream(next, FileMode.Create, FileAccess.Write)) {
			file.Write(data);
			file.Flush(true);
		}
		if (File.Exists(path)) File.Replace(next, path, path + ".bak", true);
		else File.Move(next, path);
	}
	public static void Write(string path, string text) => Write(path, Encoding.UTF8.GetBytes(text));

	/// <summary>Reads JSON; a text that looks like a date stays a text.</summary>
	public static JObject Read(string json) {
		using var reader = new Newtonsoft.Json.JsonTextReader(new StringReader(json)) { DateParseHandling = Newtonsoft.Json.DateParseHandling.None };
		return JObject.Load(reader);
	}
}

/// <summary>Options of the player in one readable file. Keys that start with "opdk." belong to the engine.</summary>
public sealed class Settings {
	private readonly string _path;
	private readonly SortedDictionary<string, JToken> _values = new(StringComparer.Ordinal);
	private bool _changed;

	public Settings(string path) {
		_path = path;
		foreach (string file in new[] { path, path + ".bak" }) {
			if (!File.Exists(file)) continue;
			try {
				foreach (var (key, value) in UserFiles.Read(File.ReadAllText(file)))
					if (value != null) _values[key] = value;
				return;
			} catch (Exception e) when (e is Newtonsoft.Json.JsonException or IOException) {
				_values.Clear();
				EngineHost.Current.Warning($"Settings not read from {file}: {e.Message}");
			}
		}
	}

	// a value of another kind than the default counts as missing
	public string Get(string key, string value) => _values.GetValueOrDefault(key) is JValue { Type: JTokenType.String } v ? (string)v! : value;
	public double Get(string key, double value) => _values.GetValueOrDefault(key) is JValue { Type: JTokenType.Integer or JTokenType.Float } v ? (double)v : value;
	public bool Get(string key, bool value) => _values.GetValueOrDefault(key) is JValue { Type: JTokenType.Boolean } v ? (bool)v : value;
	public bool Has(string key) => _values.ContainsKey(key);
	public void Set(string key, string value) => Put(key, value);
	public void Set(string key, double value) => Put(key, value);
	public void Set(string key, bool value) => Put(key, value);
	public void Remove(string key) => _changed |= _values.Remove(key);
	private void Put(string key, JToken value) {
		if (_values.TryGetValue(key, out var old) && JToken.DeepEquals(old, value)) return;
		_values[key] = value;
		_changed = true;
	}

	/// <summary>Writes the file when something changed; also done at the end of the program.</summary>
	public void Save() {
		if (!_changed) return;
		var all = new JObject();
		foreach (var (key, value) in _values) all[key] = value;
		UserFiles.Write(_path, all.ToString());
		_changed = false;
	}
}

/// <summary>Saved games: a text of the game's own (JSON for example) per slot, with its version and a checksum.</summary>
public sealed class Saves {
	private readonly string _folder;
	private readonly Dictionary<int, Func<string, string>> _steps = new();

	public Saves(string folder) { _folder = folder; }

	/// <summary>Version written into new saves.</summary>
	public int Version { get; set; } = 1;
	/// <summary>How to turn a save of this version into one of the next.</summary>
	public void AddStep(int from, Func<string, string> step) => _steps[from] = step;

	private string File_(string slot) {
		if (string.IsNullOrWhiteSpace(slot) || slot.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || slot.Contains('/') || slot.Contains('\\') || slot.Trim('.', ' ') != slot)
			throw new ArgumentException($"'{slot}' can't be the name of a save");
		return Path.Combine(_folder, slot + ".save");
	}
	public IReadOnlyList<string> Slots => !Directory.Exists(_folder) ? []
		: Directory.GetFiles(_folder, "*.save").Select(f => Path.GetFileNameWithoutExtension(f)).Order(StringComparer.Ordinal).ToArray();
	public bool Exists(string slot) => File.Exists(File_(slot));

	public void Write(string slot, string text) => UserFiles.Write(File_(slot), $"{Version} {Sum(text)}\n{text}");

	/// <summary>The text of a slot in today's version; null when there is none. A damaged file falls back to the one before.</summary>
	public string? Read(string slot) {
		string path = File_(slot);
		foreach (string file in new[] { path, path + ".bak" }) {
			if (!File.Exists(file) || Open(file) is not { } save) continue;
			var (version, text) = save;
			if (version > Version) throw new InvalidDataException($"The save '{slot}' comes from a newer version of the game");
			if (version == Version) return text;
			for (int v = version; v < Version; v++)
				text = _steps.TryGetValue(v, out var step) ? step(text) : throw new InvalidOperationException($"No step from save version {v} to {v + 1}");
			File.Copy(file, $"{path}.v{version}", true);
			Write(slot, text);
			return text;
		}
		return null;
	}

	public void Delete(string slot) {
		string path = File_(slot);
		File.Delete(path);
		File.Delete(path + ".bak");
	}

	private static (int version, string text)? Open(string file) {
		string all = File.ReadAllText(file);
		int line = all.IndexOf('\n');
		string[] head = line < 0 ? [] : all[..line].Split(' ');
		if (head.Length == 2 && int.TryParse(head[0], out int version) && head[1] == Sum(all[(line + 1)..])) return (version, all[(line + 1)..]);
		EngineHost.Current.Warning($"The save {file} is damaged");
		return null;
	}
	private static string Sum(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
}
