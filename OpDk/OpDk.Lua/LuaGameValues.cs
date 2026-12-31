using Newtonsoft.Json.Linq;

namespace OpDk;

/// <summary>info: what a script can ask about its game.</summary>
public sealed class LuaGameValues(GameProject project, string folder, LuaLanguages languages) {
	public string dir => folder;
	public string lang => languages.GetLanguageId();
	public string gameName => project.Name;
	public string gameVersion => project.Version;
	/// <summary>true outside OpenTaiko.</summary>
	public bool standalone => true;
	public bool online => System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable();
}

/// <summary>SETTINGS: options of the player. The type of the default value decides what is read.</summary>
public sealed class LuaSettings(Settings settings) {
	public object? Get(string key, object? value = null) => value switch {
		bool b => settings.Get(key, b),
		string s => settings.Get(key, s),
		double or long or int => settings.Get(key, Convert.ToDouble(value)),
		null => null,
		_ => throw new ArgumentException("A setting is a text, a number or true/false"),
	};
	public void Set(string key, object? value) {
		if (key.StartsWith("opdk.")) throw new ArgumentException("Names that start with \"opdk.\" belong to the engine");
		if (value is bool b) settings.Set(key, b);
		else if (value is string s) settings.Set(key, s);
		else if (value is double or long or int) settings.Set(key, Convert.ToDouble(value));
		else if (value == null) settings.Remove(key);
		else throw new ArgumentException("A setting is a text, a number or true/false");
	}
	public bool Has(string key) => settings.Has(key);
	public void Save() => settings.Save();
}

/// <summary>GAME: the window and the running game.</summary>
public sealed class LuaWindow(Engine engine) {
	public int Width => engine.Info.Width;
	public int Height => engine.Info.Height;
	public int FramesPerSecond => engine.FramesPerSecond;
	public bool Focused => engine.Focused;
	public void Quit() => engine.Quit();
	public void SetTitle(string title) => engine.Title = title;
	/// <summary>"window", "fullscreen" or "borderless".</summary>
	public void SetWindow(string kind) => engine.Window = Enum.TryParse<WindowKind>(kind, true, out var k) ? k : throw new ArgumentException($"'{kind}' is no kind of window");
	public void SetVSync(bool on) => engine.VSync = on;
	/// <summary>r, g, b: 0 to 1.</summary>
	public void SetBackground(double r, double g, double b) => engine.Background = new Color4((float)r, (float)g, (float)b, 1);
	/// <summary>0 = by the graphics card, 1 low to 4 ultra.</summary>
	public void SetQuality3D(int level) => engine.Quality3D = level;
	/// <summary>Volume of "master", "sound", "voice" or "music", 0 to 1; kept in the settings.</summary>
	public void SetVolume(string group, double volume) {
		if (group == "master") engine.Volume.Master = volume;
		else engine.Volume[group] = volume;
		engine.Volume.WriteTo(engine.Settings);
	}
	public double GetVolume(string group) => group == "master" ? engine.Volume.Master : engine.Volume[group];
	/// <summary>Moves "music" to 0.3 of its volume while a message speaks, and with 1 back.</summary>
	public void Duck(string group, double level, double seconds = 0.35) => engine.Volume.Duck(group, level, seconds);
	/// <summary>Keeps the player's bindings of an action in the settings.</summary>
	public void SaveBindings(string action) => engine.Input.WriteTo(engine.Settings, action);
}

/// <summary>STORAGE outside OpenTaiko: writes into the player's folder and reads from there first.</summary>
public sealed class UserStorage(string folder, string files, bool writable) : Storage(folder, writable) {
	// null for a path that leaves the folder
	private static string? Within(string root, string name) {
		if (string.IsNullOrEmpty(name) || Path.IsPathRooted(name)) return null;
		string full = Path.GetFullPath(Path.Combine(root, name));
		return full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? full : null;
	}
	private readonly string _files = Path.TrimEndingDirectorySeparator(Path.GetFullPath(files)), _folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
	private string? Find(string name, Func<string, bool> exists) => new[] { Within(_files, name), Within(_folder, name) }.FirstOrDefault(p => p != null && exists(p));

	public override bool FileExists(string path) => Find(path, File.Exists) != null;
	public override bool DirectoryExists(string path) => Find(path, Directory.Exists) != null;
	public override string? ReadText(string name) => Find(name, File.Exists) is { } path ? File.ReadAllText(path) : null;
	public override string? GetFullPath(string name) => Find(name, File.Exists) ?? Within(_files, name);
	public override bool WriteText(string name, string contents) {
		if (!_writable) { BlockWrite("STORAGE.WriteText"); return false; }
		if (Within(_files, name) is not { } path) return false;
		try {
			UserFiles.Write(path, contents);
			return true;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			EngineHost.Current.Warning($"{name} not written: {e.Message}");
			return false;
		}
	}
	public override string[] GetFiles(string dir, string ext) => new[] { _files, _folder }
		.Select(root => dir is "" or "." ? root : Within(root, dir)).Where(d => d != null && Directory.Exists(d))
		.SelectMany(d => Directory.GetFiles(d!, ext)).Select(f => Path.Combine(dir, Path.GetFileName(f)))
		.Where(f => !f.EndsWith(".bak") || ext.EndsWith(".bak")).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
}

/// <summary>LANG outside OpenTaiko: the texts of <see cref="Languages"/> by the names of OpenTaiko.</summary>
public sealed class LuaLanguages {
	private readonly Languages _texts;
	internal LuaLanguages(Languages texts) {
		_texts = texts;
		texts.Changed += id => CLuaScript.tReloadLanguage(id);
	}
	public string GetString(string key, params object?[] args) => _texts.Text(key, args);
	public string GetLanguageId() => _texts.Id;
	/// <summary>File and folder names in lang.</summary>
	public string[] GetLanguageIds() => _texts.Ids;
	public bool ChangeLanguage(string id) => _texts.Use(id);
	public bool Has(string key) => _texts.Has(key);
	/// <summary>How many texts a list has: "tips.1" is the first.</summary>
	public int Count(string key) => _texts.Count(key);
}

/// <summary>EASE: the curves of <see cref="OpDk.Ease"/>.</summary>
public sealed class LuaEase {
	public double At(string curve, double t) => Ease.At(curve, t);
	public double Between(double from, double to, string curve, double t) => Ease.Between(from, to, curve, t);
}
