using System.Diagnostics;

namespace FDK;

/// <summary>
/// Caps the frame rate below the display's refresh rate. A timer rather than a longer swap interval: EGL on Wayland
/// clamps the interval to 1. VSync stays on underneath, so frames still appear on a refresh.
/// </summary>
public sealed class FrameLimiter {
	private double _nextMs;

	/// <summary>How long to wait before the next frame. Deadlines build on each other, so a late wake-up does not lower
	/// the average rate; after a frame that missed its deadline altogether they start again from now.</summary>
	public double NextWaitMs(double nowMs, int fps) {
		if (fps <= 0) {
			_nextMs = 0;
			return 0;
		}
		_nextMs += 1000.0 / fps;
		if (_nextMs <= nowMs) _nextMs = nowMs;
		return Math.Min(_nextMs - nowMs, 1000.0 / fps);
	}

	public void Wait(int fps) {
		double wait = this.NextWaitMs(Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency, fps);
		if (wait > 0) Thread.Sleep(TimeSpan.FromMilliseconds(wait));
	}
}
