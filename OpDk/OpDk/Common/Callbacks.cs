namespace OpDk;

/// <summary>Functions given to the engine: a delegate, or a function of a script language.</summary>
internal static class Callbacks {
	// calls a script function: its host turns the object into a call, null when it is no function
	internal static Func<object, Func<object?[], object?[]?>?>? Foreign;

	private static Func<object?[], object?[]?> Script(object f)
		=> Foreign?.Invoke(f) ?? throw new ArgumentException($"a function expected, got {f.GetType().Name}");

	public static Action? Plain(object? f) {
		if (f is null or Action) return (Action?)f;
		var call = Script(f);
		return () => call([]);
	}

	public static Action<T>? With<T>(object? f) {
		if (f is null or Action<T>) return (Action<T>?)f;
		var call = Script(f);
		return v => call([v]);
	}

	// neither nil nor false counts as true
	private static bool True(object?[]? r) => r is { Length: > 0 } && r[0] is not (null or false);

	public static Func<T, bool>? Test<T>(object? f) {
		if (f is null or Func<T, bool>) return (Func<T, bool>?)f;
		var call = Script(f);
		return v => True(call([v]));
	}

	public static Func<T1, T2, bool>? Test<T1, T2>(object? f) {
		if (f is null or Func<T1, T2, bool>) return (Func<T1, T2, bool>?)f;
		var call = Script(f);
		return (a, b) => True(call([a, b]));
	}
}
