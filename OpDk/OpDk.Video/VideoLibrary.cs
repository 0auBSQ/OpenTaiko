using System.Diagnostics;
using System.Runtime.InteropServices;
using FFmpeg.AutoGen;

namespace OpDk;

/// <summary>The native FFmpeg libraries.</summary>
public static class VideoLibrary {
	// dependencies first: the first failure names the root
	private static readonly string[] Libraries = ["avutil", "swresample", "swscale", "avcodec", "avformat"];

	/// <summary>Loads the libraries; null when they work, else the name of the missing file, and videos stay off.</summary>
	public static string? Check() {
		// ios and android set their ffmpeg loader in this static constructor
		System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(CVideoDecoder).TypeHandle);
		foreach (string lib in Libraries) {
			try {
				Load(lib);
			} catch (Exception e) {
				string file = FileName(lib);
				Trace.TraceWarning($"FFmpeg ({file}) failed to load: {e.Message}");
				CVideoDecoder.LibraryDisabled = true;
				return file;
			}
		}
		return null;
	}

	// first call into a library loads it
	private static void Load(string lib) {
		switch (lib) {
			case "avutil": ffmpeg.avutil_version(); break;
			case "swresample": ffmpeg.swresample_version(); break;
			case "swscale": ffmpeg.swscale_version(); break;
			case "avcodec": ffmpeg.avcodec_version(); break;
			case "avformat": ffmpeg.avformat_version(); break;
		}
	}

	internal static void UseFolder(string folder) {
		ffmpeg.RootPath = folder;
		if (OperatingSystem.IsLinux()) ffmpeg.GetOrLoadLibrary = Linux;
	}
	// the files with short names are empty and each library must find the others among the loaded ones
	private static readonly Dictionary<string, IntPtr> _loaded = new();
	private static IntPtr Linux(string lib) {
		lock (_loaded) {
			if (_loaded.TryGetValue(lib, out IntPtr handle)) return handle;
			if (ffmpeg.LibraryDependenciesMap.TryGetValue(lib, out string[]? needed))
				foreach (string one in needed) try { Linux(one); } catch (DllNotFoundException) { }
			string? file = FullFile(ffmpeg.RootPath, FileName(lib));
			if ((file == null || !NativeLibrary.TryLoad(file, out handle)) && !NativeLibrary.TryLoad(FileName(lib), out handle))
				throw new DllNotFoundException($"{FileName(lib)} is neither in {ffmpeg.RootPath} nor on the system");
			return _loaded[lib] = handle;
		}
	}
	internal static string? FullFile(string folder, string name) =>
		new DirectoryInfo(folder).GetFiles(name + "*").Where(f => f.Length > 0).OrderByDescending(f => f.Name.Length).FirstOrDefault()?.FullName;

	private static string FileName(string lib) {
		string version = ffmpeg.LibraryVersionMap.TryGetValue(lib, out int v) ? v.ToString() : "";
		if (OperatingSystem.IsWindows()) return $"{lib}-{version}.dll";
		if (OperatingSystem.IsMacOS() || OperatingSystem.IsIOS()) return $"lib{lib}.{version}.dylib";
		return $"lib{lib}.so.{version}";
	}
}
