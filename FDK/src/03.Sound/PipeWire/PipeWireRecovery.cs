namespace FDK;

internal sealed class PipeWireRecovery(long now) {
	private Task<bool>? pending;
	private long nextAttempt = now + 5000;
	private int retryDelay = 5000;
	internal bool Ready { get; private set; }

	internal bool Poll(long now, Func<Task<bool>> probe) {
		if (Ready) return true;
		if (pending != null) {
			if (!pending.IsCompleted) return false;
			Ready = pending.Status == TaskStatus.RanToCompletion && pending.Result;
			if (pending.IsFaulted) _ = pending.Exception;
			pending = null;
			if (Ready) return true;
			retryDelay = Math.Min(30000, retryDelay * 2);
			nextAttempt = now + retryDelay;
		}
		if (now >= nextAttempt) pending = probe();
		return false;
	}
}