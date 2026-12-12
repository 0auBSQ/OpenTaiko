using System.Runtime.InteropServices;
using ManagedBass;
using ManagedBass.Mix;

namespace FDK;

// BASS decodes and mixes as usual; PipeWire pulls the mix from its own thread, without BASS's output buffer
internal sealed class CSoundDevicePipeWire : ISoundDevice {
	private const int BytesPerFrame = 4;
	private readonly int sampleRate;
	private readonly int requestedFrames;
	private readonly PipeWireNative.FillCallback fillCallback;
	private int mixerHandle;
	private int outputMixerHandle;
	private IntPtr outputHandle;
	private bool bassInitialized;
	private long totalBytes;
	private long latencyMicroseconds = -1;
	private int graphRate;
	private int callbackFrames;

	public ESoundDeviceType SoundDeviceType { get; private set; }
	public long OutputDelay => Interlocked.Read(ref latencyMicroseconds) < 0 ? -1 : (Interlocked.Read(ref latencyMicroseconds) + 999) / 1000;
	public long BufferSize => OutputDelay;
	public long ElapsedTimeMs { get; private set; }
	public double dbElapsedTimeMs { get; private set; }
	public long UpdateSystemTimeMs { get; private set; } = CTimer.UnusedNum;
	public double dbUpdateSystemTimeMs { get; private set; }
	public CTimer SystemTimer { get; }
	public long nBytesPerSec => (long)sampleRate * BytesPerFrame;
	internal string Status => $"{sampleRate} Hz / {requestedFrames} frames requested; graph {(Volatile.Read(ref graphRate) > 0 ? $"{Volatile.Read(ref graphRate)} Hz" : "pending")}, callback {Volatile.Read(ref callbackFrames)} frames";
	/// <summary>The last attempt found a PipeWire that is there but does not answer. BASS would wait for it
	/// forever, as its default output usually leads to PipeWire too.</summary>
	internal static bool ServerFrozen { get; private set; }

	internal bool HasFailed => outputHandle != IntPtr.Zero && PipeWireNative.Failed(outputHandle) != 0;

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
		fillCallback = Fill;
		try {
			Bass.Configure(Configuration.UpdatePeriod, 0);
			Bass.Configure(Configuration.UpdateThreads, 0);
			if (!Bass.Init(0, sampleRate, DeviceInitFlags.Latency))
				throw new InvalidOperationException($"Could not initialize BASS decoding: {Bass.LastError}");
			bassInitialized = true;
			Bass.Configure(Configuration.LogarithmicVolumeCurve, true);
			var flags = BassFlags.MixerNonStop | BassFlags.Decode;
			mixerHandle = BassMix.CreateMixerStream(sampleRate, 2, flags);
			outputMixerHandle = BassMix.CreateMixerStream(sampleRate, 2, flags);
			if (mixerHandle == 0 || outputMixerHandle == 0 || !BassMix.MixerAddChannel(outputMixerHandle, mixerHandle, BassFlags.Default))
				throw new InvalidOperationException($"Could not initialize the PipeWire mixer: {Bass.LastError}");
			ServerFrozen = false;
			outputHandle = PipeWireNative.Open((uint)sampleRate, (uint)quantumFrames, target, forceGraphRate ? 1 : 0, fillCallback, IntPtr.Zero, out int noAnswer);
			ServerFrozen = noAnswer != 0;
			if (outputHandle == IntPtr.Zero)
				throw new InvalidOperationException(ServerFrozen ? "PipeWire does not answer." : "Could not open a PipeWire output.");
			if (PipeWireNative.Failed(outputHandle) != 0)
				throw new InvalidOperationException("PipeWire disconnected while opening the stream.");
			SoundDeviceType = ESoundDeviceType.PipeWire;
		} catch {
			Dispose();
			throw;
		}
	}

	private int Fill(IntPtr user, IntPtr buffer, uint bytes) {
		try {
			int count = Bass.ChannelGetData(outputMixerHandle, buffer, checked((int)bytes));
			IntPtr handle = Volatile.Read(ref outputHandle);
			if (handle != IntPtr.Zero) {
				long measuredLatency = PipeWireNative.LatencyMicroseconds(handle);
				if (measuredLatency >= 0) Interlocked.Exchange(ref latencyMicroseconds, measuredLatency);
				Volatile.Write(ref graphRate, (int)PipeWireNative.GraphRate(handle));
				Volatile.Write(ref callbackFrames, (int)PipeWireNative.CallbackFrames(handle));
			}
			long latency = Math.Max(0, Interlocked.Read(ref latencyMicroseconds));
			dbElapsedTimeMs = totalBytes * 1000.0 / nBytesPerSec - latency / 1000.0;
			ElapsedTimeMs = (long)dbElapsedTimeMs;
			UpdateSystemTimeMs = SystemTimer.SystemTimeMs;
			dbUpdateSystemTimeMs = SystemTimer.SystemTimeMs_Double;
			totalBytes += bytes;
			return count;
		} catch {
			return -1;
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

	[DllImport(Library, EntryPoint = "opw_open", CallingConvention = CallingConvention.Cdecl)]
	internal static extern IntPtr Open(uint rate, uint quantum, [MarshalAs(UnmanagedType.LPUTF8Str)] string? target, int forceGraphRate, FillCallback fill, IntPtr user, out int noAnswer);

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
