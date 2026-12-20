using System.Runtime.InteropServices;
using ManagedBass;
using ManagedBass.Mix;

namespace FDK;

// BASS decodes and mixes as usual; PipeWire pulls the mix from its own thread, without BASS's output buffer.
// That thread calls BASS itself and never runs .NET code, so a garbage collection cannot hold up the sound.
internal sealed class CSoundDevicePipeWire : ISoundDevice {
	private const int BytesPerFrame = 2 * sizeof(float);
	private readonly int sampleRate;
	private readonly int requestedFrames;
	private int mixerHandle;
	private MasterOutputLimiter? outputLimiter;
	private int outputMixerHandle;
	private IntPtr outputHandle;
	private bool bassInitialized;
	private PlaybackClock? clock;
	private ulong openedAtNs;

	// what had played at the bridge's last callback, and when that was on the game's clock: read once per frame,
	// so that the play time and its update time always come from the same callback
	private sealed record PlaybackClock(double Frame, double ElapsedMs, double UpdatedAtMs, long LatencyMicroseconds);

	public ESoundDeviceType SoundDeviceType { get; private set; }
	public long OutputDelay {
		get {
			IntPtr handle = Volatile.Read(ref outputHandle);
			long latency = handle == IntPtr.Zero ? -1 : PipeWireNative.LatencyMicroseconds(handle);
			return latency < 0 ? -1 : (latency + 999) / 1000;
		}
	}
	// until PipeWire has measured its delay, the buffer asked for
	public long BufferSize => OutputDelay is long delay and >= 0 ? delay : (requestedFrames * 1000L + sampleRate - 1) / sampleRate;
	// what the window title shows: "PipeWire 48 kHz, 256 frames, 5.3 ms" (the delay is -1 until PipeWire measures it)
	public int SampleRate => sampleRate;
	public int BufferFrames {
		get {
			IntPtr handle = Volatile.Read(ref outputHandle);
			uint callbackFrames = handle == IntPtr.Zero ? 0 : PipeWireNative.CallbackFrames(handle);
			return callbackFrames > 0 ? (int)callbackFrames : requestedFrames;
		}
	}
	public double TitleDelayMs {
		get {
			IntPtr handle = Volatile.Read(ref outputHandle);
			long latency = handle == IntPtr.Zero ? -1 : PipeWireNative.LatencyMicroseconds(handle);
			return latency < 0 ? -1 : latency / 1000.0;
		}
	}
	public long ElapsedTimeMs => (long)dbElapsedTimeMs;
	public double dbElapsedTimeMs => Clock?.ElapsedMs ?? 0;
	public long UpdateSystemTimeMs => Clock is { } c ? (long)c.UpdatedAtMs : CTimer.UnusedNum;
	public double dbUpdateSystemTimeMs => Clock?.UpdatedAtMs ?? 0;
	public CTimer SystemTimer { get; }
	public long nBytesPerSec => (long)sampleRate * BytesPerFrame;
	internal string Status {
		get {
			IntPtr handle = Volatile.Read(ref outputHandle);
			uint graphRate = handle == IntPtr.Zero ? 0 : PipeWireNative.GraphRate(handle);
			uint callbackFrames = handle == IntPtr.Zero ? 0 : PipeWireNative.CallbackFrames(handle);
			return $"{sampleRate} Hz / {requestedFrames} frames requested; graph {(graphRate > 0 ? $"{graphRate} Hz" : "pending")}, callback {callbackFrames} frames";
		}
	}

	/// <summary>The longest wait between two PipeWire callbacks since the last call, in microseconds.</summary>
	internal long TakeLongestCallbackGapMicroseconds() {
		IntPtr handle = Volatile.Read(ref outputHandle);
		return handle == IntPtr.Zero ? -1 : PipeWireNative.TakeMaxGapMicroseconds(handle);
	}

	private PlaybackClock? Clock {
		get {
			PlaybackClock? current = Volatile.Read(ref clock);
			double frame = Game.dbTimeMs;
			// without a game loop (tests, tools) the frame time stands still: read every time
			if (current != null && current.Frame == frame && Game.dbGetTimeMsReal != null) return current;
			IntPtr handle = Volatile.Read(ref outputHandle);
			if (handle == IntPtr.Zero || PipeWireNative.Timing(handle, out ulong bytes, out long latency, out ulong callbackNs) == 0)
				return current;
			// the bridge stamps its callbacks on CLOCK_MONOTONIC; carry that over to the game's clock
			double nowMs = Game.dbTimeMsReal;
			ulong nowNs = PipeWireNative.NowNanoseconds();
			double updatedAt = nowMs - (nowNs > callbackNs ? (nowNs - callbackNs) / 1e6 : 0);
			double elapsed = bytes * 1000.0 / nBytesPerSec - Math.Max(0, latency) / 1000.0;
			current = new PlaybackClock(frame, elapsed, updatedAt, latency);
			Volatile.Write(ref clock, current);
			return current;
		}
	}
	/// <summary>The last attempt found a PipeWire that is there but does not answer. BASS would wait for it
	/// forever, as its default output usually leads to PipeWire too.</summary>
	internal static bool ServerFrozen { get; private set; }

	/// <summary>Disconnected, or connected to a PipeWire that no longer asks for sound.</summary>
	internal bool HasFailed {
		get {
			IntPtr handle = Volatile.Read(ref outputHandle);
			if (handle == IntPtr.Zero) return false;
			if (PipeWireNative.Failed(handle) != 0) return true;
			// the bridge stamps every callback; until the first one, count from the opening
			ulong last = PipeWireNative.Timing(handle, out _, out _, out ulong callbackNs) != 0 ? Math.Max(callbackNs, openedAtNs) : openedAtNs;
			ulong now = PipeWireNative.NowNanoseconds();
			return now > last && (now - last) / 1_000_000 > (ulong)StallMs;
		}
	}
	private long StallMs => Math.Max(2000, requestedFrames * 4000L / sampleRate);

	/// <summary>Whether an output opens now; plays a moment of silence on it. Waits a few seconds at most.</summary>
	internal static bool CanOpen(int sampleRate, int frames, string? target) {
		PipeWireNative.FillCallback silence = (_, _, _) => 0;
		IntPtr handle = PipeWireNative.Open((uint)sampleRate, (uint)frames, target, 0, silence, IntPtr.Zero, out _);
		bool opened = handle != IntPtr.Zero && PipeWireNative.Failed(handle) == 0;
		if (handle != IntPtr.Zero) PipeWireNative.Close(handle);
		GC.KeepAlive(silence);
		return opened;
	}

	public int nMasterVolume {
		get => Bass.ChannelGetAttribute(mixerHandle, ChannelAttribute.Volume, out float value) ? (int)(value * 100) : 0;
		set => Bass.ChannelSetAttribute(mixerHandle, ChannelAttribute.Volume, Math.Clamp(value, 0, 100) / 100f);
	}

	public CSoundDevicePipeWire(int sampleRate, int quantumFrames, string? target = null, bool forceGraphRate = false) {
		if (sampleRate < 8000 || sampleRate > 768000) throw new ArgumentOutOfRangeException(nameof(sampleRate));
		if (quantumFrames < 1 || quantumFrames > 65536) throw new ArgumentOutOfRangeException(nameof(quantumFrames));
		this.sampleRate = sampleRate;
		requestedFrames = quantumFrames;
		SystemTimer = new CTimer(CTimer.TimerType.GameTimeAtDraw);
		try {
			Bass.Configure(Configuration.UpdatePeriod, 0);
			Bass.Configure(Configuration.UpdateThreads, 0);
			if (!Bass.Init(0, sampleRate, DeviceInitFlags.Latency))
				throw new InvalidOperationException($"Could not initialize BASS decoding: {Bass.LastError}");
			bassInitialized = true;
			Bass.Configure(Configuration.LogarithmicVolumeCurve, true);
			var flags = BassFlags.MixerNonStop | BassFlags.Decode | BassFlags.Float;
			mixerHandle = BassMix.CreateMixerStream(sampleRate, 2, flags);
			outputMixerHandle = BassMix.CreateMixerStream(sampleRate, 2, flags);
			if (mixerHandle == 0 || outputMixerHandle == 0 || !BassMix.MixerAddChannel(outputMixerHandle, mixerHandle, BassFlags.Default))
				throw new InvalidOperationException($"Could not initialize the PipeWire mixer: {Bass.LastError}");
			ServerFrozen = false;
			openedAtNs = PipeWireNative.NowNanoseconds();
			outputHandle = PipeWireNative.OpenDirect((uint)sampleRate, (uint)quantumFrames, target, forceGraphRate ? 1 : 0,
				PipeWireNative.BassChannelGetData, outputMixerHandle, out int noAnswer);
			ServerFrozen = noAnswer != 0;
			if (outputHandle == IntPtr.Zero)
				throw new InvalidOperationException(ServerFrozen ? "PipeWire does not answer." : "Could not open a PipeWire output.");
			if (PipeWireNative.Failed(outputHandle) != 0)
				throw new InvalidOperationException("PipeWire disconnected while opening the stream.");
			// the same limiter as the other outputs: BASS runs it when the bridge reads the output mixer
			outputLimiter = new MasterOutputLimiter(outputMixerHandle);
			SoundDeviceType = ESoundDeviceType.PipeWire;
		} catch {
			Dispose();
			throw;
		}
	}

	public void tCreateSound(string filename, CSound sound)
		=> sound.CreateBassSound(filename, mixerHandle, deviceType: ESoundDeviceType.PipeWire);

	public void tCreateUserSound(int frequency, int channels, double durationSeconds, StreamProcedure proc, CSound sound)
		=> sound.CreateBassUserSound(frequency, channels, durationSeconds, mixerHandle, proc, ESoundDeviceType.PipeWire, SoundManager.bIsTimeStretch);

	internal void StopOutput() {
		IntPtr handle = Interlocked.Exchange(ref outputHandle, IntPtr.Zero);
		if (handle != IntPtr.Zero && PipeWireNative.Close(handle) == 0)
			System.Diagnostics.Trace.TraceWarning("PipeWire stream disconnect was not acknowledged before timeout.");
	}

	public void Dispose() {
		SoundDeviceType = ESoundDeviceType.Unknown;
		outputLimiter?.Dispose();   // before the mixer it sits on is freed
		outputLimiter = null;
		StopOutput();
		if (outputMixerHandle != 0) { Bass.StreamFree(outputMixerHandle); outputMixerHandle = 0; }
		if (mixerHandle != 0) { Bass.StreamFree(mixerHandle); mixerHandle = 0; }
		if (bassInitialized) { Bass.Free(); bassInitialized = false; }
		SystemTimer.Dispose();
	}
}

internal static class PipeWireNative {
	private const string Library = "opentaiko-pipewire";

	/// <summary>The bridge is a separate library that not every build of the game comes with.</summary>
	internal static bool Available => _available.Value;
	private static readonly Lazy<bool> _available = new(() =>
		OperatingSystem.IsLinux() && NativeLibrary.TryLoad(Library, typeof(PipeWireNative).Assembly, null, out _));

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	internal delegate int FillCallback(IntPtr user, IntPtr buffer, uint bytes);

	/// <summary>Opens an output that asks <paramref name="fill"/> for the sound (only for short checks: the call
	/// into .NET waits out every garbage collection).</summary>
	[DllImport(Library, EntryPoint = "opw_open", CallingConvention = CallingConvention.Cdecl)]
	internal static extern IntPtr Open(uint rate, uint quantum, [MarshalAs(UnmanagedType.LPUTF8Str)] string? target, int forceGraphRate, FillCallback fill, IntPtr user, out int noAnswer);

	/// <summary>BASS_ChannelGetData, for the bridge to call from its own thread.</summary>
	internal static IntPtr BassChannelGetData => _bassChannelGetData.Value;
	private static readonly Lazy<IntPtr> _bassChannelGetData = new(() =>
		NativeLibrary.GetExport(NativeLibrary.Load("bass", typeof(Bass).Assembly, null), "BASS_ChannelGetData"));

	[DllImport(Library, EntryPoint = "opw_open_direct", CallingConvention = CallingConvention.Cdecl)]
	internal static extern IntPtr OpenDirect(uint rate, uint quantum, [MarshalAs(UnmanagedType.LPUTF8Str)] string? target, int forceGraphRate, IntPtr getData, int channel, out int noAnswer);

	[DllImport(Library, EntryPoint = "opw_timing", CallingConvention = CallingConvention.Cdecl)]
	internal static extern int Timing(IntPtr output, out ulong bytes, out long latencyMicroseconds, out ulong timeNanoseconds);

	[DllImport(Library, EntryPoint = "opw_now_ns", CallingConvention = CallingConvention.Cdecl)]
	internal static extern ulong NowNanoseconds();

	[DllImport(Library, EntryPoint = "opw_take_max_gap_us", CallingConvention = CallingConvention.Cdecl)]
	internal static extern long TakeMaxGapMicroseconds(IntPtr output);

	[DllImport(Library, EntryPoint = "opw_latency_us", CallingConvention = CallingConvention.Cdecl)]
	internal static extern long LatencyMicroseconds(IntPtr output);

	[DllImport(Library, EntryPoint = "opw_failed", CallingConvention = CallingConvention.Cdecl)]
	internal static extern int Failed(IntPtr output);

	[DllImport(Library, EntryPoint = "opw_graph_rate", CallingConvention = CallingConvention.Cdecl)]
	internal static extern uint GraphRate(IntPtr output);

	[DllImport(Library, EntryPoint = "opw_callback_frames", CallingConvention = CallingConvention.Cdecl)]
	internal static extern uint CallbackFrames(IntPtr output);

	[DllImport(Library, EntryPoint = "opw_close", CallingConvention = CallingConvention.Cdecl)]
	internal static extern int Close(IntPtr output);
}
