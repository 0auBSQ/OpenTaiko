using System.Runtime.InteropServices;
using ManagedBass;
using ManagedBass.Mix;

namespace FDK;

internal sealed class CSoundDeviceAlsa : ISoundDevice {
	private readonly int sampleRate;
	private readonly AlsaNative.FillCallback fillCallback;
	private int mixerHandle, outputMixerHandle;
	private IntPtr outputHandle;
	private bool bassInitialized;
	private long totalBytes, latencyMicroseconds = -1;
	private uint actualRate, actualBuffer, actualPeriod;
	private int recoveries;

	public ESoundDeviceType SoundDeviceType { get; private set; }
	public long OutputDelay { get { long value = Interlocked.Read(ref latencyMicroseconds); return value < 0 ? -1 : (value + 999) / 1000; } }
	public long BufferSize => OutputDelay;
	public long ElapsedTimeMs { get; private set; }
	public double dbElapsedTimeMs { get; private set; }
	public long UpdateSystemTimeMs { get; private set; } = CTimer.UnusedNum;
	public double dbUpdateSystemTimeMs { get; private set; }
	public CTimer SystemTimer { get; }
	public long nBytesPerSec => (long)sampleRate * 4;
	internal string Status => $"{actualRate} Hz / {actualBuffer} buffer frames / {actualPeriod} period frames / {Volatile.Read(ref recoveries)} recoveries";

	public int nMasterVolume {
		get => Bass.ChannelGetAttribute(mixerHandle, ChannelAttribute.Volume, out float value) ? (int)(value * 100) : 0;
		set => Bass.ChannelSetAttribute(mixerHandle, ChannelAttribute.Volume, Math.Clamp(value, 0, 100) / 100f);
	}

	public CSoundDeviceAlsa(string device, int sampleRate, int bufferFrames) {
		if (sampleRate < 8000 || sampleRate > 768000) throw new ArgumentOutOfRangeException(nameof(sampleRate));
		if (bufferFrames < 4 || bufferFrames > 65536) throw new ArgumentOutOfRangeException(nameof(bufferFrames));
		this.sampleRate = sampleRate;
		SystemTimer = new CTimer(CTimer.TimerType.GameTimeAtDraw);
		fillCallback = Fill;
		try {
			Bass.Configure(Configuration.UpdatePeriod, 0);
			Bass.Configure(Configuration.UpdateThreads, 0);
			if (!Bass.Init(0, sampleRate, DeviceInitFlags.Latency)) throw new InvalidOperationException($"Could not initialize BASS decoding: {Bass.LastError}");
			bassInitialized = true;
			Bass.Configure(Configuration.LogarithmicVolumeCurve, true);
			var flags = BassFlags.MixerNonStop | BassFlags.Decode;
			mixerHandle = BassMix.CreateMixerStream(sampleRate, 2, flags);
			outputMixerHandle = BassMix.CreateMixerStream(sampleRate, 2, flags);
			if (mixerHandle == 0 || outputMixerHandle == 0 || !BassMix.MixerAddChannel(outputMixerHandle, mixerHandle, BassFlags.Default))
				throw new InvalidOperationException($"Could not initialize the ALSA mixer: {Bass.LastError}");
			outputHandle = AlsaNative.Open(device, (uint)sampleRate, (uint)bufferFrames, fillCallback, IntPtr.Zero);
			if (outputHandle == IntPtr.Zero) throw new InvalidOperationException("Could not open ALSA output with the requested rate and buffer.");
			actualRate = AlsaNative.Rate(outputHandle);
			actualBuffer = AlsaNative.BufferFrames(outputHandle);
			actualPeriod = AlsaNative.PeriodFrames(outputHandle);
			SoundDeviceType = ESoundDeviceType.ALSA;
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
				long measured = AlsaNative.LatencyMicroseconds(handle);
				if (measured >= 0) Interlocked.Exchange(ref latencyMicroseconds, measured);
				Volatile.Write(ref recoveries, (int)AlsaNative.Recoveries(handle));
			}
			long latency = Math.Max(0, Interlocked.Read(ref latencyMicroseconds));
			dbElapsedTimeMs = totalBytes * 1000.0 / nBytesPerSec - latency / 1000.0;
			ElapsedTimeMs = (long)dbElapsedTimeMs;
			UpdateSystemTimeMs = SystemTimer.SystemTimeMs;
			dbUpdateSystemTimeMs = SystemTimer.SystemTimeMs_Double;
			totalBytes += bytes;
			return count;
		} catch { return -1; }
	}

	public void tCreateSound(string filename, CSound sound) => sound.CreateBassSound(filename, mixerHandle, deviceType: ESoundDeviceType.ALSA);
	public void tCreateUserSound(int frequency, int channels, double durationSeconds, StreamProcedure proc, CSound sound)
		=> sound.CreateBassUserSound(frequency, channels, durationSeconds, mixerHandle, proc, ESoundDeviceType.ALSA, SoundManager.bIsTimeStretch);
	internal void StopOutput() { if (outputHandle != IntPtr.Zero) AlsaNative.Stop(outputHandle); }
	public void Dispose() {
		SoundDeviceType = ESoundDeviceType.Unknown;
		IntPtr handle = Interlocked.Exchange(ref outputHandle, IntPtr.Zero);
		if (handle != IntPtr.Zero) AlsaNative.Close(handle);
		if (outputMixerHandle != 0) { Bass.StreamFree(outputMixerHandle); outputMixerHandle = 0; }
		if (mixerHandle != 0) { Bass.StreamFree(mixerHandle); mixerHandle = 0; }
		if (bassInitialized) { Bass.Free(); bassInitialized = false; }
		SystemTimer.Dispose();
	}
}

internal static class AlsaNative {
	private const string Library = "opentaiko-alsa";
	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	internal delegate int FillCallback(IntPtr user, IntPtr buffer, uint bytes);
	[DllImport(Library, EntryPoint = "oa_open", CallingConvention = CallingConvention.Cdecl)]
	internal static extern IntPtr Open([MarshalAs(UnmanagedType.LPUTF8Str)] string device, uint rate, uint bufferFrames, FillCallback fill, IntPtr user);
	[DllImport(Library, EntryPoint = "oa_stop", CallingConvention = CallingConvention.Cdecl)] internal static extern void Stop(IntPtr output);
	[DllImport(Library, EntryPoint = "oa_close", CallingConvention = CallingConvention.Cdecl)] internal static extern void Close(IntPtr output);
	[DllImport(Library, EntryPoint = "oa_latency_us", CallingConvention = CallingConvention.Cdecl)] internal static extern long LatencyMicroseconds(IntPtr output);
	[DllImport(Library, EntryPoint = "oa_rate", CallingConvention = CallingConvention.Cdecl)] internal static extern uint Rate(IntPtr output);
	[DllImport(Library, EntryPoint = "oa_buffer_frames", CallingConvention = CallingConvention.Cdecl)] internal static extern uint BufferFrames(IntPtr output);
	[DllImport(Library, EntryPoint = "oa_period_frames", CallingConvention = CallingConvention.Cdecl)] internal static extern uint PeriodFrames(IntPtr output);
	[DllImport(Library, EntryPoint = "oa_recoveries", CallingConvention = CallingConvention.Cdecl)] internal static extern uint Recoveries(IntPtr output);
}