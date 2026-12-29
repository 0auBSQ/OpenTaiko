using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using ManagedBass;
using ManagedBass.Fx;
using ManagedBass.Mix;
using Xunit;

namespace OpenTaikoTests;

// BASS has one state for the whole process: the tests that use TestBass run in this collection, one at a time and
// while no other test runs.
[CollectionDefinition("bass", DisableParallelization = true)]
public class BassCollection { }

// BASS, BASSmix and BASS_FX from Libs/<platform>, for tests that mix sound.
internal static class TestBass {
	private static readonly Lazy<bool> Loaded = new(LoadLibraries);

	private static bool opened;   // device 0 was opened here, and is closed again by Close

	/// <summary>The libraries are loaded and BASS's "no sound" device (0) is open. False where the libraries are missing.</summary>
	public static bool Ready() {
		if (!Loaded.Value) return false;
		// BASS's own defaults: a sound device that a test opened before (ASIO, WASAPI, PipeWire) may have turned
		// off its update threads, and those settings are for the whole process
		Bass.Configure(Configuration.UpdateThreads, 1);
		Bass.Configure(Configuration.UpdatePeriod, 10);
		Bass.Configure(Configuration.PlaybackBufferLength, 500);
		if (Bass.Init(0, 48000, DeviceInitFlags.Default, IntPtr.Zero)) opened = true;
		else Assert.Equal(Errors.Already, Bass.LastError);
		Bass.CurrentDevice = 0;
		return true;
	}

	/// <summary>Closes device 0 if Ready opened it, so that the next test finds BASS as it was (other tests open it themselves).</summary>
	public static void Close() {
		if (!opened) return;
		opened = false;
		Bass.CurrentDevice = 0;
		Bass.Free();
	}

	private static bool LoadLibraries() {
		if (OperatingSystem.IsWindows()) {
			string libs = Path.Combine(AppContext.BaseDirectory, "Libs", Environment.Is64BitProcess ? "win-x64" : "win-x86");
			if (!Directory.Exists(libs)) return false;
			foreach (string file in new[] { "bass.dll", "bassmix.dll", "bass_fx.dll" }) NativeLibrary.Load(Path.Combine(libs, file));
			return true;
		}
		if (OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture == Architecture.X64) {
			string libs = Path.Combine(AppContext.BaseDirectory, "Libs", "linux-x64");
			if (!File.Exists(Path.Combine(libs, "libbass.so"))) return false;
			nint bass = NativeLibrary.Load(Path.Combine(libs, "libbass.so"));   // first: the others need it
			nint mix = NativeLibrary.Load(Path.Combine(libs, "libbassmix.so"));
			nint fx = NativeLibrary.Load(Path.Combine(libs, "libbass_fx.so"));
			Resolve(typeof(Bass).Assembly, "bass", bass);
			Resolve(typeof(BassMix).Assembly, "bassmix", mix);
			Resolve(typeof(BassFx).Assembly, "bass_fx", fx);
			return true;
		}
		return false;
	}

	// an assembly takes one resolver; another test class may have set it already, to the same library
	private static void Resolve(Assembly assembly, string name, nint library) {
		try {
			NativeLibrary.SetDllImportResolver(assembly, (requested, _, _) => requested == name ? library : 0);
		} catch (InvalidOperationException) {
		}
	}
}
