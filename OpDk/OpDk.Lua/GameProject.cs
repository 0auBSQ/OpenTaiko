using Newtonsoft.Json.Linq;

namespace OpDk;

/// <summary>The folder of a game with its opdk.json.</summary>
public sealed class GameProject {
	public const string FileName = "opdk.json";

	public required string Folder { get; init; }
	public required string Id { get; init; }
	public string Name { get; private init; } = "";
	public string Version { get; private init; } = "1.0.0";
	/// <summary>Version of OpDk the game was made with.</summary>
	public string OpDk { get; private init; } = "";
	public int Width { get; private init; } = 1280;
	public int Height { get; private init; } = 720;
	public string Icon { get; private init; } = "";
	/// <summary>First script, or the project file of a C# game.</summary>
	public string Start { get; private init; } = "main.lua";
	/// <summary>sound, video, data, net, aviutl2.</summary>
	public IReadOnlyList<string> AddOns { get; private init; } = [];
	/// <summary>Meeting servers for online rooms, "address:port"; null for the public ones.</summary>
	public IReadOnlyList<string>? Servers { get; private init; }
	public GraphicsKind Graphics { get; private init; }
	public WindowKind Window { get; private init; }
	public bool VSync { get; private init; } = true;
	public int FrameLimit { get; private init; }

	public bool IsLua => Start.EndsWith(".lua", StringComparison.OrdinalIgnoreCase);
	public bool Uses(string addOn) => AddOns.Contains(addOn);
	/// <summary>Also the parts an add-on works with.</summary>
	public bool Needs(string addOn) => Uses(addOn) || addOn is "sound" or "video" && Uses("aviutl2");
	public static readonly string[] KnownAddOns = ["sound", "video", "data", "net", "aviutl2"];

	public static GameProject Read(string folder) {
		folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
		string file = Path.Combine(folder, FileName);
		if (!File.Exists(file)) throw new FileNotFoundException($"There is no {FileName} in {folder}");
		JObject all;
		try {
			all = UserFiles.Read(File.ReadAllText(file));
		} catch (Newtonsoft.Json.JsonException e) {
			throw new InvalidDataException($"{file}: {e.Message}");
		}
		T Get<T>(string key, T value) {
			if (!all.TryGetValue(key, out var found)) return value;
			try { return found.ToObject<T>() ?? value; } catch (Exception e) when (e is Newtonsoft.Json.JsonException or ArgumentException or FormatException) { throw new InvalidDataException($"{file}: \"{key}\" has a wrong value"); }
		}
		T Pick<T>(string key) where T : struct, Enum {
			string text = Get(key, "");
			return text == "" ? default : Enum.TryParse<T>(text, true, out var v) && !int.TryParse(text, out _) ? v
				: throw new InvalidDataException($"{file}: \"{key}\" can be {string.Join(", ", Enum.GetNames<T>())}");
		}
		string id = Get("id", "");
		var info = new GameProject {
			Folder = folder, Id = id, Name = Get("name", id), Version = Get("version", "1.0.0"), OpDk = Get("opdk", ""),
			Width = Get("width", 1280), Height = Get("height", 720), Icon = Get("icon", ""), Start = Get("start", "main.lua"),
			AddOns = Get("addons", Array.Empty<string>()), Servers = Get<string[]?>("servers", null),
			Graphics = Pick<GraphicsKind>("graphics"), Window = Pick<WindowKind>("window"), VSync = Get("vsync", true), FrameLimit = Get("frame_limit", 0),
		};
		_ = new GameInfo(info.Id, info.Width, info.Height);   // checks them
		if (info.AddOns.FirstOrDefault(a => !KnownAddOns.Contains(a)) is { } odd) throw new InvalidDataException($"{file}: there is no add-on \"{odd}\", only {string.Join(", ", KnownAddOns)}");
		if (!File.Exists(info.PathOf(info.Start))) throw new FileNotFoundException($"{info.Start} is missing in {folder}");
		return info;
	}

	/// <summary>A file of the game; one outside its folder is an error.</summary>
	public string PathOf(string file) {
		string path = Path.GetFullPath(Path.Combine(Folder, file));
		return path.StartsWith(Folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? path : throw new InvalidDataException($"{file} lies outside the folder of the game");
	}
}
