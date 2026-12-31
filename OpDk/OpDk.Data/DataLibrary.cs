using System.Diagnostics;
using LightningDB.Native;

namespace OpDk;

/// <summary>The native LMDB library.</summary>
public static class DataLibrary {
	/// <summary>false once <see cref="Check"/> found that it can't be loaded: stores then read nothing.</summary>
	public static bool Available { get; private set; } = true;

	/// <summary>Loads the library; null when it works, else the name of the missing file.</summary>
	public static string? Check() {
		try {
			Lmdb.mdb_version(out _, out _, out _);
			return null;
		} catch (Exception e) {
			Available = false;
			Trace.TraceWarning($"LMDB failed to load: {e.Message}");
			return OperatingSystem.IsWindows() ? "lmdb.dll"
				: OperatingSystem.IsMacOS() ? "lmdb.dylib"
				: OperatingSystem.IsIOS() ? "liblmdb.framework"
				: "liblmdb.so";
		}
	}
}
