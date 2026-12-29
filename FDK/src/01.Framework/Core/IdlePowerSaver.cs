namespace FDK;

/// <summary>
/// Slows the game loop down while nobody uses the game. "In use" means input from any device, not window focus: drums
/// and pads play without it, and with several seats the window can keep the focus of a seat nobody sits at.
/// </summary>
public static class IdlePowerSaver {
	public const int IdleFrameMs = 33;   // about 30 fps
	public const int IdleWindowPollMs = 10;

	private static long _lastActivityMs = Environment.TickCount64;
	private static volatile bool _isIdle;
	private static readonly ManualResetEventSlim _activity = new(false, 0);   // no spinning: the wait is there to save power

	public static bool IsIdle => _isIdle;

	/// <summary>Any thread: the game is in use. Ends an idle frame's wait at once.</summary>
	public static void NotifyActivity() => NotifyActivity(Environment.TickCount64);

	public static void NotifyActivity(long nowMs) {
		Volatile.Write(ref _lastActivityMs, nowMs);
		_activity.Set();
	}

	/// <summary>Game thread, once per frame. While <paramref name="canIdle"/> is false (a song plays, something loads)
	/// the time counts as use, so the screen that follows gets the whole timeout. A timeout of 0 turns idling off.</summary>
	public static void Update(bool canIdle, long timeoutMs, long nowMs) {
		_activity.Reset();   // before the time is read: a press from here on still ends this frame's wait
		if (!canIdle || timeoutMs <= 0) {
			Volatile.Write(ref _lastActivityMs, nowMs);
			_isIdle = false;
			return;
		}
		_isIdle = nowMs - Volatile.Read(ref _lastActivityMs) >= timeoutMs;
	}

	/// <summary>Game thread, after a frame that took <paramref name="frameMs"/>: waits out the rest of an idle frame.
	/// Returns false when input cut the wait short.</summary>
	public static bool WaitForNextFrame(double frameMs) {
		int rest = IdleFrameMs - (int)frameMs;
		return !_isIdle || rest <= 0 || !_activity.Wait(rest);
	}
}
