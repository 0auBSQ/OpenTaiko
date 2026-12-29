using System.Diagnostics;
using System.Runtime.InteropServices;
using ManagedBass;
using ManagedBass.Mix;

namespace FDK;

/// <summary>
/// Keep Pitch at other song speeds with Signalsmith Stretch (TimeStretch/time_stretch.cpp): a BASS stream that plays
/// a decoding source stream at any speed with its pitch kept. BASS fills it by calling the C++ library directly, so
/// no .NET runs while it mixes. Positions given and returned are bytes of the source, as with BASS_FX's tempo stream.
/// Without the opentaiko-stretch library, <see cref="Create"/> returns null and CSound uses BASS_FX.
/// </summary>
internal sealed unsafe class TimeStretchStream : IDisposable {
	public const int LibraryVersion = 2;

	private static readonly bool available;
	private static readonly IntPtr proc, getData, setPosition;
	private static readonly delegate* unmanaged[Stdcall]<int, int, int, IntPtr, IntPtr, int> streamCreate;
	private static readonly delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, int, int, long, long, IntPtr> create;
	private static readonly delegate* unmanaged[Cdecl]<IntPtr, void> destroy;
	private static readonly delegate* unmanaged[Cdecl]<IntPtr, double, void> setSpeed;
	private static readonly delegate* unmanaged[Cdecl]<IntPtr, int, void> setLoop;
	private static readonly delegate* unmanaged[Cdecl]<IntPtr, long, void> seek;
	private static readonly delegate* unmanaged[Cdecl]<IntPtr, void> prepare;
	private static readonly delegate* unmanaged[Cdecl]<IntPtr, long, double> sourceFrame;

	static TimeStretchStream() {
		try {
			if (!NativeLibrary.TryLoad("opentaiko-stretch", typeof(TimeStretchStream).Assembly, null, out IntPtr library)) {
				Trace.TraceInformation("Keep Pitch uses BASS_FX: the opentaiko-stretch library is not there.");
				return;
			}
			var version = (delegate* unmanaged[Cdecl]<int>)NativeLibrary.GetExport(library, "ots_version");
			if (version() != LibraryVersion) {
				Trace.TraceWarning($"Keep Pitch uses BASS_FX: opentaiko-stretch is version {version()}, not {LibraryVersion}.");
				return;
			}
			// 32-bit Windows exports the stdcall stream procedure with its argument size
			if (!NativeLibrary.TryGetExport(library, "ots_proc", out proc))
				proc = NativeLibrary.GetExport(library, "ots_proc@16");
			create = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, int, int, long, long, IntPtr>)NativeLibrary.GetExport(library, "ots_create");
			destroy = (delegate* unmanaged[Cdecl]<IntPtr, void>)NativeLibrary.GetExport(library, "ots_destroy");
			setSpeed = (delegate* unmanaged[Cdecl]<IntPtr, double, void>)NativeLibrary.GetExport(library, "ots_set_speed");
			setLoop = (delegate* unmanaged[Cdecl]<IntPtr, int, void>)NativeLibrary.GetExport(library, "ots_set_loop");
			seek = (delegate* unmanaged[Cdecl]<IntPtr, long, void>)NativeLibrary.GetExport(library, "ots_seek");
			prepare = (delegate* unmanaged[Cdecl]<IntPtr, void>)NativeLibrary.GetExport(library, "ots_prepare");
			sourceFrame = (delegate* unmanaged[Cdecl]<IntPtr, long, double>)NativeLibrary.GetExport(library, "ots_source_frame");

			IntPtr bass = NativeLibrary.Load("bass", typeof(Bass).Assembly, null);   // as ManagedBass finds it
			streamCreate = (delegate* unmanaged[Stdcall]<int, int, int, IntPtr, IntPtr, int>)NativeLibrary.GetExport(bass, "BASS_StreamCreate");
			getData = NativeLibrary.GetExport(bass, "BASS_ChannelGetData");
			setPosition = NativeLibrary.GetExport(bass, "BASS_ChannelSetPosition");
			available = true;
		} catch (Exception e) {
			Trace.TraceWarning($"Keep Pitch uses BASS_FX: {e.Message}");
		}
	}

	public static bool Available => available;

	/// <summary>The stream to add to the mixer.</summary>
	public int Handle { get; private set; }
	private readonly int source;
	private IntPtr state;
	private readonly long sourceBytesPerFrame;
	private readonly int outputBytesPerFrame;
	private readonly int rate;
	private long lastSeek = -1;

	private TimeStretchStream(int source, int handle, IntPtr state, long sourceBytesPerFrame, int outputBytesPerFrame, int rate) {
		this.rate = rate;
		this.source = source;
		this.Handle = handle;
		this.state = state;
		this.sourceBytesPerFrame = sourceBytesPerFrame;
		this.outputBytesPerFrame = outputBytesPerFrame;
	}

	/// <summary>A stream that plays <paramref name="source"/> (a decoding stream, which stays the caller's) at x1.000
	/// until <see cref="SetSpeed"/>; null if that is not possible here.</summary>
	public static TimeStretchStream? Create(int source) {
		if (!available || !Bass.ChannelGetInfo(source, out ChannelInfo info) || info.Channels < 1 || info.Channels > 8)
			return null;
		int bytesPerSample = info.Flags.HasFlag(BassFlags.Float) ? 4 : info.Flags.HasFlag(BassFlags.Byte) ? 1 : 2;
		long sourceBytesPerFrame = (long)bytesPerSample * info.Channels;
		long length = Bass.ChannelGetLength(source);
		long frames = length > 0 ? length / sourceBytesPerFrame : 0;
		IntPtr state = create(getData, setPosition, source, info.Channels, info.Frequency, sourceBytesPerFrame, frames);
		if (state == IntPtr.Zero) return null;
		int handle = streamCreate(info.Frequency, info.Channels, (int)(BassFlags.Float | BassFlags.Decode), proc, state);
		if (handle == 0) {
			Trace.TraceWarning($"Keep Pitch uses BASS_FX: BASS_StreamCreate failed ({Bass.LastError}).");
			destroy(state);
			return null;
		}
		return new TimeStretchStream(source, handle, state, sourceBytesPerFrame, sizeof(float) * info.Channels, info.Frequency);
	}

	// starting the stretch takes longer than the mixer may take for a call: done here, not on the mixing thread
	public void SetSpeed(double speed) {
		if (state == IntPtr.Zero) return;
		setSpeed(state, speed);
		prepare(state);
	}

	public void SetLoop(bool loop) {
		if (state != IntPtr.Zero) setLoop(state, loop ? 1 : 0);
	}

	/// <summary>Plays on from <paramref name="sourceBytes"/>; what the mixer buffered from before is dropped.</summary>
	public bool Seek(long sourceBytes) {
		if (state == IntPtr.Zero) return false;
		sourceBytes -= sourceBytes % sourceBytesPerFrame;
		// Song select starts a preview with three seeks to the same spot (in PlayStart, Play and SetTimestamp), and the
		// mixer may play a few milliseconds in between: starting over each time repeated the start of a beat at every
		// loop. Just after a seek to the same spot it plays on.
		if (sourceBytes == lastSeek && this.OutputSinceSeek() is >= 0 and var played && played < (long)outputBytesPerFrame * rate / 20)
			return true;
		bool ok;
		// nothing is mixed meanwhile: the mixer's buffer is emptied, and the stream's position there starts at 0 again
		// on both sides
		int mixer = BassMix.ChannelGetMixer(Handle);
		int locked = mixer != 0 ? mixer : Handle;
		Bass.ChannelLock(locked, true);
		try {
			ok = Bass.ChannelSetPosition(source, sourceBytes, PositionFlags.Bytes);
			if (ok) {
				seek(state, sourceBytes / sourceBytesPerFrame);
				if (mixer != 0) BassMix.ChannelSetPosition(Handle, 0, PositionFlags.MixerReset);
			}
		} finally {
			Bass.ChannelLock(locked, false);
		}
		lastSeek = ok ? sourceBytes : -1;
		if (ok) prepare(state);
		return ok;
	}

	/// <summary>The source byte heard at output byte <paramref name="outputBytes"/> of this stream, -1 if unknown.</summary>
	public long SourceBytesAt(long outputBytes) {
		if (state == IntPtr.Zero || outputBytes < 0) return -1;
		double frame = sourceFrame(state, outputBytes / outputBytesPerFrame);
		return frame < 0 ? -1 : (long)frame * sourceBytesPerFrame;
	}

	// output bytes since the last seek (BASS counts from 0 again then); -1 if unknown
	private long OutputSinceSeek() => BassMix.ChannelGetMixer(Handle) != 0 ? BassMix.ChannelGetPosition(Handle) : Bass.ChannelGetPosition(Handle);

	/// <summary>The source byte heard now, through the mixer's buffer; -1 if unknown.</summary>
	public long PlayedSourceBytes() => this.SourceBytesAt(
		BassMix.ChannelGetMixer(Handle) != 0 ? BassMix.ChannelGetPosition(Handle) : Bass.ChannelGetPosition(Handle));

	/// <summary>Frees the stream (take it out of the mixer first) and its state, not the source.</summary>
	public void Dispose() {
		if (Handle != 0) {
			Bass.StreamFree(Handle);
			Handle = 0;
		}
		if (state != IntPtr.Zero) {
			destroy(state);
			state = IntPtr.Zero;
		}
	}
}
