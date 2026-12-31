using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;

namespace OpDk;

/// <summary>Loads the native libraries from a folder of the program's choice.</summary>
public static class NativeFiles {
	// in load order: a library comes after the ones it needs
	private static readonly string[] Names = [
		"vulkan-1", "GLESv2", "EGL", "glfw3", "glfw", "SDL2", "SkiaSharp", "HarfBuzzSharp", "cimgui", "lua54", "lmdb", "e_sqlite3",
		"bass", "bassmix", "bass_fx", "bassopus", "bassenc", "basswasapi", "bassasio",
	];
	private static readonly ConcurrentDictionary<string, nint> _loaded = new(StringComparer.OrdinalIgnoreCase);
	private static readonly ConcurrentDictionary<Assembly, bool> _resolving = new();

	/// <summary>Name of this system as in the folders of native files: win-x64, linux-x64 ...</summary>
	public static string System => $"{(OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux")}-{RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant()}";

	/// <summary>The folder given to <see cref="Use"/>, else the one of the program.</summary>
	public static string Folder { get; private set; } = AppContext.BaseDirectory;

	/// <summary>Loads what the folder holds; later calls by name find these files.</summary>
	public static void Use(string folder) {
		if (!Directory.Exists(folder)) throw new DirectoryNotFoundException($"No folder with native libraries: {folder}");
		Folder = folder;
		foreach (string name in Names)
			foreach (string file in Files(name)) {
				string path = Path.Combine(folder, file);
				if (_loaded.ContainsKey(name) || !File.Exists(path)) continue;
				if (NativeLibrary.TryLoad(path, out nint handle)) _loaded[name] = handle;
				else Trace.TraceWarning($"Native library not loaded: {path}");
			}
		// other systems don't find a loaded library by its short name in every case
		if (!OperatingSystem.IsWindows()) Resolve(typeof(NativeFiles).Assembly);
	}

	/// <summary>Imports of this assembly look at the loaded files first.</summary>
	public static void Resolve(Assembly assembly) {
		if (_loaded.IsEmpty || !_resolving.TryAdd(assembly, true)) return;
		try {
			NativeLibrary.SetDllImportResolver(assembly, (name, _, _) => _loaded.GetValueOrDefault(Short(name)));
		} catch (InvalidOperationException) { }   // it has a resolver of its own
	}

	private static string Short(string name) {
		name = Path.GetFileName(name);
		int dot = name.IndexOf('.');
		if (dot > 0) name = name[..dot];
		return name.StartsWith("lib", StringComparison.Ordinal) ? name[3..] : name;
	}

	private static string[] Files(string name) => OperatingSystem.IsWindows() ? [name + ".dll", "lib" + name + ".dll"]
		: OperatingSystem.IsMacOS() ? ["lib" + name + ".dylib", name + ".dylib"]
		: ["lib" + name + ".so", name + ".so", "lib" + name + ".so.3", "lib" + name + "-2.0.so.0"];
}
