using System.Collections.Concurrent;

namespace OpDk;

/// <summary>The one place that opens a game's own files. Paths are relative to its folder.</summary>
public sealed class Assets : IDisposable {
	public string Folder { get; }
	private readonly HashSet<Texture> _textures = [], _canvases = [];
	private readonly HashSet<Sound> _sounds = [];
	private readonly HashSet<Font> _fonts = [];
	private readonly HashSet<GlyphFont> _glyphFonts = [];
	private readonly HashSet<Scene3D> _scenes = [];
	private readonly List<IDisposable> _others = [];
	private readonly Textures _pictures;
	private readonly Sounds _soundFiles;

	public Assets(string folder) {
		Folder = System.IO.Path.GetFullPath(folder);
		_pictures = new Textures(_textures, Folder);
		_soundFiles = new Sounds(_sounds, Folder);
		Models = new Models(Folder);
	}

	/// <summary>The full path of a file; an error when it lies outside the folder.</summary>
	public string Path(string name) {
		string full = System.IO.Path.GetFullPath(System.IO.Path.Combine(Folder, name));
		string rel = System.IO.Path.GetRelativePath(Folder, full);
		if (rel == ".." || rel.StartsWith(".." + System.IO.Path.DirectorySeparatorChar, StringComparison.Ordinal) || System.IO.Path.IsPathRooted(rel))
			throw new ArgumentException($"'{name}' is outside the folder of the game");
		return full;
	}
	public bool Exists(string name) => File.Exists(Path(name));
	// with a hint when only the case differs: that works on Windows and fails on Linux
	private string Found(string name) {
		string full = Path(name);
		bool other = OtherCase(full, out string? real);
		if (File.Exists(full)) {
			if (other) Warn($"'{name}' is spelled '{real}' on disk; other systems won't find it");
			return full;
		}
		throw new FileNotFoundException(other ? $"No file '{name}'; there is '{real}'" : $"No file '{name}' in {Folder}", full);
	}
	private static readonly ConcurrentDictionary<string, bool> _warned = new();
	private static void Warn(string text) { if (_warned.TryAdd(text, true)) EngineHost.Current.Warning(text); }
	private static bool OtherCase(string full, out string? real) {
		real = null;
		string? dir = System.IO.Path.GetDirectoryName(full);
		string file = System.IO.Path.GetFileName(full);
		if (dir == null || !Directory.Exists(dir)) return false;
		foreach (string f in Directory.EnumerateFiles(dir)) {
			string name = System.IO.Path.GetFileName(f);
			if (name == file) return false;
			if (string.Equals(name, file, StringComparison.OrdinalIgnoreCase)) real = name;
		}
		return real != null;
	}

	public Stream Open(string name) => File.OpenRead(Found(name));
	public byte[] Bytes(string name) => File.ReadAllBytes(Found(name));
	public string Text(string name) => File.ReadAllText(Found(name));

	/// <summary>A picture. Its size is known at once, its pixels may come a few frames later.</summary>
	public Texture Texture(string name) => _pictures.CreateTextureFromAbsolutePath(Found(name));
	/// <summary>A picture to draw into.</summary>
	public Canvas Canvas(int width, int height) {
		var c = new Canvas(width, height);
		_canvases.Add(c);
		return c;
	}
	/// <summary>A sound of a volume group (<see cref="Engine.Volume"/>).</summary>
	public Sound Sound(string name, string group = "sound") {
		var s = _soundFiles.CreateSoundFromAbsolutePath(Found(name), group == "music" ? ESoundGroup.SongPlayback : ESoundGroup.SoundEffect);
		s.SetGroup(group);
		return s;
	}
	/// <summary>Music that starts over at its end.</summary>
	public Sound Music(string name) {
		var s = Sound(name, "music");
		s.SetLoop(true);
		return s;
	}
	/// <summary>A font file, or the built-in font for "". Styles: bold, italic, underline, strikeout.</summary>
	public Font Font(string name, int size, params string[] style) {
		var f = new Font(name == "" ? "" : Found(name), size, style);
		_fonts.Add(f);
		f._disposeList = _fonts;
		return f;
	}
	/// <summary>Text that changes often: one picture per letter, none per text.</summary>
	public GlyphFont GlyphFont(int size, params string[] style) => Keep(new GlyphFont(size, style));
	/// <summary>The same with a font file, or the built-in font for "".</summary>
	public GlyphFont GlyphFont(string name, int size, params string[] style) => Keep(new GlyphFont(name == "" ? null : Found(name), size, style));
	private GlyphFont Keep(GlyphFont f) {
		_glyphFonts.Add(f);
		f._disposeList = _glyphFonts;
		return f;
	}
	public Models Models { get; }
	/// <summary>A 3D scene drawn at this size.</summary>
	public Scene3D Scene3D(int width, int height) => new Scenes3D(_scenes, Folder) { Models = Models }.CreateScene(width, height);

	/// <summary>Frees an object together with these assets.</summary>
	public T Own<T>(T item) where T : IDisposable {
		_others.Add(item);
		return item;
	}

	internal void Disown(IDisposable item) => _others.Remove(item);

	public void Dispose() {
		foreach (var o in Enumerable.Reverse(_others)) o.Dispose();
		_others.Clear();
		Free(_scenes);
		Free(_canvases);
		Free(_textures);
		Free(_sounds);
		Free(_fonts);
		Free(_glyphFonts);
	}
	private static void Free<T>(HashSet<T> set) where T : IDisposable {
		foreach (var item in set.ToArray()) item.Dispose();
		set.Clear();
	}
}
