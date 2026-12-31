namespace OpDk;

/// <summary>Curves for movements: 0 stays 0 and 1 stays 1, the way between them differs.</summary>
public static class Ease {
	/// <summary>Curves are "in", "out", "inout" or "outin" and a shape: sine, quad, cubic, quart, quint, expo, circ, elastic, back or bounce, like "out_quad". "linear" and "smooth" stand alone.</summary>
	/// <param name="t">0 to 1, values outside count as the nearer end.</param>
	public static double At(string curve, double t) {
		t = Math.Clamp(t, 0, 1);
		string name = curve.Replace("_", "").Replace("-", "").ToLowerInvariant();
		if (name == "linear") return t;
		if (name == "smooth") return t * t * (3 - 2 * t);
		foreach (string way in new[] { "inout", "outin", "in", "out" })
			if (name.StartsWith(way, StringComparison.Ordinal) && Enum.TryParse<HEasingMethods.EEaseFunction>(name[way.Length..], true, out var shape) && !char.IsDigit(name[^1]))
				return way switch {
					"in" => In(shape, t),
					"out" => 1 - In(shape, 1 - t),
					"inout" => t < 0.5 ? In(shape, 2 * t) / 2 : 1 - In(shape, 2 - 2 * t) / 2,
					_ => t < 0.5 ? (1 - In(shape, 1 - 2 * t)) / 2 : (1 + In(shape, 2 * t - 1)) / 2,
				};
		throw new ArgumentException($"No curve is called '{curve}'");
	}
	// the bounce of the counters goes past its end; stages know it that way, so it stays there
	private static double In(HEasingMethods.EEaseFunction shape, double t) {
		if (shape != HEasingMethods.EEaseFunction.BOUNCE) return HEasingMethods.tCalculateEaseNorm(HEasingMethods.EEaseType.IN, shape, t);
		t = 1 - t;
		const double n = 7.5625, d = 2.75;
		return 1 - (t < 1 / d ? n * t * t : t < 2 / d ? n * (t -= 1.5 / d) * t + 0.75 : t < 2.5 / d ? n * (t -= 2.25 / d) * t + 0.9375 : n * (t -= 2.625 / d) * t + 0.984375);
	}
	/// <summary>The value between from and to at t.</summary>
	public static double Between(double from, double to, string curve, double t) => from + (to - from) * At(curve, t);
}
