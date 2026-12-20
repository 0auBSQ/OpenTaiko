using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using FDK;
using Xunit;
using Xunit.Abstractions;

namespace OpenTaikoTests;

[CollectionDefinition("Sound output device", DisableParallelization = true)]
public class SoundOutputDeviceCollection { }

// A .NET garbage collection stops every thread that runs managed code, a native audio thread that called into C#
// included. When an output's audio thread runs C# for each buffer, the sound stops for the whole collection and the
// play position falls behind by as much. Each test plays an output at a small buffer, forces a long blocking
// collection, and checks that the position kept up with the clock. They need a real output, so they run only when
// asked to: OPENTAIKO_TEST_AUDIO=1 for BASS (Windows and Linux) and WASAPI, OPENTAIKO_TEST_ASIO=<device index> for ASIO.
[Collection("Sound output device")]
public class AudioThreadGarbageCollectionTests {
	private readonly ITestOutputHelper output;
	public AudioThreadGarbageCollectionTests(ITestOutputHelper output) {
		this.output = output;
		LoadBass();
		// other tests leave BASS's silent device open, which ASIO and WASAPI open themselves; this collection runs
		// alone, after the parallel ones, so it is closed here
		if (OperatingSystem.IsWindows() && ManagedBass.Bass.GetDeviceInfo(0, out var silent) && silent.IsInitialized) {
			ManagedBass.Bass.CurrentDevice = 0;
			ManagedBass.Bass.Free();
		}
	}

	// the game copies Libs/<platform> next to itself at startup; here the BASS libraries load from there by path,
	// after which the [DllImport("bass")] calls find them already loaded
	private static void LoadBass() {
		if (!OperatingSystem.IsWindows()) return;
		string arch = Environment.Is64BitProcess ? "win-x64" : "win-x86";
		foreach (string library in new[] { "bass", "bassmix", "basswasapi", "bassasio", "bass_fx" }) {
			string path = Path.Combine(AppContext.BaseDirectory, "Libs", arch, library + ".dll");
			if (File.Exists(path)) NativeLibrary.Load(path);
		}
	}

	private static bool AudioTestsEnabled => OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable("OPENTAIKO_TEST_AUDIO") == "1";

	[Fact]
	public void GarbageCollectionDoesNotHoldUpBass() {
		// BASS plays on Linux (through ALSA) as on Windows
		if (Environment.GetEnvironmentVariable("OPENTAIKO_TEST_AUDIO") != "1" || !(OperatingSystem.IsWindows() || OperatingSystem.IsLinux())) return;
		using var device = new CSoundDeviceBASS(updatePeriod: 2, bufferSize: 10);
		AssertKeptPlaying(device, "BASS");
	}

	[Fact]
	public void GarbageCollectionDoesNotHoldUpExclusiveWasapi() {
		if (!AudioTestsEnabled) return;
		using var device = new CSoundDeviceWASAPI(CSoundDeviceWASAPI.EWASAPIMode.Exclusion, bufferSize: 10, interval: 3);
		AssertKeptPlaying(device, "WASAPI exclusive");
	}

	[Fact]
	public void GarbageCollectionDoesNotHoldUpAsio() {
		if (!OperatingSystem.IsWindows() || !int.TryParse(Environment.GetEnvironmentVariable("OPENTAIKO_TEST_ASIO"), out int asioDevice)) return;
		// 1 ms asks for the smallest buffer the driver takes; OPENTAIKO_TEST_ASIO_BUFFER_MS=0 asks for its preferred one
		long bufferMs = long.TryParse(Environment.GetEnvironmentVariable("OPENTAIKO_TEST_ASIO_BUFFER_MS"), out long ms) ? ms : 1;
		using var device = new CSoundDeviceASIO(bufferSize: bufferMs, deviceIndex: asioDevice);
		try {
			AssertKeptPlaying(device, "ASIO");
		} finally {
			device.StopOutput();
		}
	}

	// BASSASIO reads the mixer itself: what the game plays reaches the driver, and the sound manager still sees
	// whether the driver asks for sound (it reopens a driver that stopped)
	[Fact]
	public void AsioPlaysTheMixerAndTellsWhenTheDriverStops() {
		if (!OperatingSystem.IsWindows() || !int.TryParse(Environment.GetEnvironmentVariable("OPENTAIKO_TEST_ASIO"), out int asioDevice)) return;
		using var device = new CSoundDeviceASIO(bufferSize: 1, deviceIndex: asioDevice);
		int phase = 0;
		ManagedBass.StreamProcedure tone = (handle, buffer, length, user) => {
			int frames = length / 8;   // float stereo
			unsafe {
				float* samples = (float*)buffer;
				for (int frame = 0; frame < frames; frame++, phase++)
					samples[2 * frame] = samples[2 * frame + 1] = (float)(Math.Sin(phase * 2 * Math.PI * 440 / 48000) * 0.1);
			}
			return length;
		};
		var sound = new CSound(ESoundGroup.SongPlayback);
		try {
			Assert.True(SpinWait.SpinUntil(() => device.HasCalledBack, TimeSpan.FromSeconds(2)), "The ASIO driver did not ask for sound.");
			device.tCreateUserSound(48000, 2, 0, tone, sound);
			sound.tPlay();
			double level = 0;
			Assert.True(SpinWait.SpinUntil(() => (level = ManagedBass.Asio.BassAsio.ChannelGetLevel(false, 0)) > 0.01, TimeSpan.FromSeconds(2)),
				$"No sound reached the ASIO driver (level {level}).");
			output.WriteLine($"ASIO channel level {level:F3}");
			Assert.True(Environment.TickCount64 - device.LastCallbackTick < 250, "The driver's last request for sound looks old while it plays.");

			device.StopOutput();
			// the stamp is the time a look first saw the driver's count move: the game looks every frame, and here the
			// first look after the stop sees the buffers taken until then
			_ = device.LastCallbackTick;
			Thread.Sleep(400);
			Assert.True(Environment.TickCount64 - device.LastCallbackTick >= 300, "The driver still looks like it asks for sound after it stopped.");
		} finally {
			sound.tDispose(true);
			GC.KeepAlive(tone);
		}
	}

	private void AssertKeptPlaying(ISoundDevice device, string name) {
		Assert.True(SpinWait.SpinUntil(() => device.UpdateSystemTimeMs != CTimer.UnusedNum && device.dbElapsedTimeMs > 0, TimeSpan.FromSeconds(5)),
			$"{name} did not start playing.");
		// a heap with many live objects, so that a full blocking collection takes a while
		var live = new object[3_000_000];
		for (int index = 0; index < live.Length; index++) live[index] = new byte[16];
		Thread.Sleep(200);

		double positionBefore = device.dbElapsedTimeMs;
		long start = Stopwatch.GetTimestamp();
		GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
		double pauseMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
		Thread.Sleep(100);
		double positionAfter = device.dbElapsedTimeMs;
		double clockMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
		GC.KeepAlive(live);

		double behindMs = clockMs - (positionAfter - positionBefore);
		output.WriteLine($"{name}: collection {pauseMs:F1} ms, play position {behindMs:F2} ms behind the clock over {clockMs:F1} ms");
		Console.WriteLine($"{name}: collection {pauseMs:F1} ms, play position {behindMs:F2} ms behind the clock over {clockMs:F1} ms");
		// a buffer is a few milliseconds; a position near the collection's length behind means the output waited for it
		Assert.True(Math.Abs(behindMs) < 10, $"{name}: the play position fell {behindMs:F1} ms behind during a {pauseMs:F1} ms garbage collection.");
	}
}
