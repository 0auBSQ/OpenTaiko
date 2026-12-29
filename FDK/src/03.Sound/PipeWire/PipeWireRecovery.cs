namespace FDK;

/// <summary>Finds out when PipeWire can play again: one attempt at a time on another thread, with growing pauses.</summary>
internal sealed class PipeWireRecovery(long now) {
	private const int FirstDelayMs = 5000, LongestDelayMs = 30000;

	private Task<bool>? attempt;
	private int delay = FirstDelayMs;
	private long nextAttempt = now + FirstDelayMs;

	/// <summary>An attempt worked.</summary>
	internal bool Ready { get; private set; }

	internal void Poll(long now, Func<bool> tryOutput) {
		if (Ready) return;
		if (attempt == null) {
			if (now >= nextAttempt) attempt = Task.Run(tryOutput);
		} else if (attempt.IsCompleted) {
			if (attempt is { IsCompletedSuccessfully: true, Result: true }) Ready = true;
			else Wait(now);
			attempt = null;
		}
	}

	/// <summary>The game's own output did not open after all: go on with longer pauses.</summary>
	internal void Failed(long now) {
		Ready = false;
		Wait(now);
	}

	private void Wait(long now) {
		delay = Math.Min(delay * 2, LongestDelayMs);
		nextAttempt = now + delay;
	}
}
