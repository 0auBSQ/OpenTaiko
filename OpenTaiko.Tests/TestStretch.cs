using System;
using System.IO;
using System.Runtime.InteropServices;

namespace OpenTaikoTests;

// opentaiko-stretch from Libs/<platform>. FDK looks for it by name, next to the game, and only once: the tests load
// it here first, before any sound needs it, so that FDK finds it already loaded.
internal static class TestStretch {
	private static readonly Lazy<bool> Loaded = new(Load);

	/// <summary>The library is loaded. False where Libs/<platform> has none.</summary>
	public static bool Ready() => Loaded.Value;

	private static bool Load() {
		string libs = Path.Combine(AppContext.BaseDirectory, "Libs");
		string? file = OperatingSystem.IsWindows() ? Path.Combine(libs, Environment.Is64BitProcess ? "win-x64" : "win-x86", "opentaiko-stretch.dll")
			: OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture == Architecture.X64 ? Path.Combine(libs, "linux-x64", "libopentaiko-stretch.so")
			: null;
		return file != null && File.Exists(file) && NativeLibrary.TryLoad(file, out _);
	}
}
