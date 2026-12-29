using System.Diagnostics;
using System.Runtime.InteropServices;
using ManagedBass;

namespace FDK;

/// <summary>
/// Fills the push streams of user sounds (a video's sound, <see cref="CSound.IsUserStream"/>) from their stream
/// procedures, on a thread of its own. BASS plays them from its queue, so the mixing thread never calls .NET for
/// them. During a .NET garbage collection only this thread stops, and the queue plays on: it holds
/// <see cref="QueueSeconds"/>, far longer than a collection takes.
/// </summary>
internal static class UserStreamPump {
	public const double QueueSeconds = 0.25;
	private const int PeriodMs = 5;
	private const int ChunkBytes = 64 * 1024;
	private const int StreamProcEnd = unchecked((int)0x80000000);   // BASS_STREAMPROC_END

	/// <summary>Held while samples go from a procedure into a queue; a flush takes it so that none from before it are queued after it.</summary>
	internal static readonly object Gate = new();
	private static readonly List<CSound> Sounds = new();
	private static readonly AutoResetEvent Wake = new(false);
	private static IntPtr buffer;
	private static Thread? thread;

	public static void Add(CSound sound) {
		lock (Gate) {
			if (!Sounds.Contains(sound)) Sounds.Add(sound);
			if (buffer == IntPtr.Zero) buffer = Marshal.AllocHGlobal(ChunkBytes);
			Fill(sound);
			if (thread == null) {
				thread = new Thread(Run) { IsBackground = true, Name = "Sound stream pump", Priority = ThreadPriority.AboveNormal };
				thread.Start();
			}
		}
		Wake.Set();
	}

	public static void Remove(CSound sound) {
		lock (Gate) Sounds.Remove(sound);
	}

	private static void Run() {
		while (true) {
			bool any;
			lock (Gate) {
				foreach (var sound in Sounds) Fill(sound);
				any = Sounds.Count > 0;
			}
			if (any) Thread.Sleep(PeriodMs);
			else Wake.WaitOne();
		}
	}

	// tops the queue up to QueueSeconds; stops early when the procedure has no more for now
	private static void Fill(CSound sound) {
		int stream = sound.UserPushStream;
		var proc = sound.UserProc;
		if (stream == 0 || proc == null || sound.UserStreamEnded) return;
		int queued = Bass.StreamPutData(stream, IntPtr.Zero, 0);
		if (queued < 0) return;
		int frameBytes = sound.UserFrameBytes;
		long need = Bass.ChannelSeconds2Bytes(stream, QueueSeconds) - queued;
		need -= need % frameBytes;
		int chunk = ChunkBytes - ChunkBytes % frameBytes;
		while (need > 0) {
			int ask = (int)Math.Min(need, chunk);
			int got;
			try {
				got = proc(stream, buffer, ask, IntPtr.Zero);
			} catch (Exception e) {
				Trace.TraceError("A sound's stream procedure failed; it gets no more samples: " + e);
				sound.UserStreamEnded = true;
				return;
			}
			bool end = (got & StreamProcEnd) != 0;
			got &= ~StreamProcEnd;
			if (got > 0 || end) Bass.StreamPutData(stream, buffer, got | (end ? StreamProcEnd : 0));
			if (end) {
				sound.UserStreamEnded = true;
				return;
			}
			if (got < ask) return;
			need -= got;
		}
	}
}
