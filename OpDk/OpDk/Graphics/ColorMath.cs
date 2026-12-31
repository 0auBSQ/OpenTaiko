namespace OpDk;

/// <summary>Colours made of other colours. Cover (alpha) stays as it is unless said otherwise.</summary>
public static class ColorMath {
	/// <summary>0 gives the first colour, 1 the second, cover included.</summary>
	public static Color4 Mix(Color4 a, Color4 b, float t) => new(a.Red + (b.Red - a.Red) * t, a.Green + (b.Green - a.Green) * t, a.Blue + (b.Blue - a.Blue) * t, a.Alpha + (b.Alpha - a.Alpha) * t);
	/// <summary>0 changes nothing, 1 is white.</summary>
	public static Color4 Lighten(Color4 c, float amount) { var (h, s, l) = ToHsl(c); return FromHsl(h, s, l + (1 - l) * amount, c.Alpha); }
	/// <summary>0 changes nothing, 1 is black.</summary>
	public static Color4 Darken(Color4 c, float amount) { var (h, s, l) = ToHsl(c); return FromHsl(h, s, l * (1 - amount), c.Alpha); }
	/// <summary>Stronger above 1, 0 is grey.</summary>
	public static Color4 Saturate(Color4 c, float factor) { var (h, s, v) = ToHsv(c); return FromHsv(h, s * factor, v, c.Alpha); }
	public static Color4 Fade(Color4 c, float cover) => new(c.Red, c.Green, c.Blue, c.Alpha * cover);

	/// <summary>Hue, saturation and value, each 0 to 1. The hue goes round: 1 is 0 again.</summary>
	public static Color4 FromHsv(float h, float s, float v, float alpha = 1) {
		(h, s, v) = (h - MathF.Floor(h), Math.Clamp(s, 0, 1), Math.Clamp(v, 0, 1));
		float Part(float n) { float k = (n + h * 6) % 6; return v - v * s * Math.Clamp(Math.Min(k, 4 - k), 0, 1); }
		return new(Part(5), Part(3), Part(1), alpha);
	}
	public static (float h, float s, float v) ToHsv(Color4 c) {
		float max = Math.Max(c.Red, Math.Max(c.Green, c.Blue)), min = Math.Min(c.Red, Math.Min(c.Green, c.Blue));
		return (Hue(c, max, max - min), max > 0 ? (max - min) / max : 0, max);
	}
	/// <summary>Hue, saturation and lightness, each 0 to 1.</summary>
	public static Color4 FromHsl(float h, float s, float l, float alpha = 1) {
		(h, s, l) = (h - MathF.Floor(h), Math.Clamp(s, 0, 1), Math.Clamp(l, 0, 1));
		float a = s * Math.Min(l, 1 - l);
		float Part(float n) { float k = (n + h * 12) % 12; return l - a * Math.Clamp(Math.Min(k - 3, 9 - k), -1, 1); }
		return new(Part(0), Part(8), Part(4), alpha);
	}
	public static (float h, float s, float l) ToHsl(Color4 c) {
		float max = Math.Max(c.Red, Math.Max(c.Green, c.Blue)), min = Math.Min(c.Red, Math.Min(c.Green, c.Blue)), l = (max + min) / 2;
		return (Hue(c, max, max - min), max - min <= 0 ? 0 : (max - min) / (l > 0.5f ? 2 - max - min : max + min), l);
	}
	private static float Hue(Color4 c, float max, float range) {
		if (range <= 0) return 0;
		float h = max == c.Red ? (c.Green - c.Blue) / range : max == c.Green ? (c.Blue - c.Red) / range + 2 : (c.Red - c.Green) / range + 4;
		return (h < 0 ? h + 6 : h) / 6;
	}

	/// <summary>From 0xRRGGBBAA.</summary>
	public static Color4 FromNumber(uint c) => new((c >> 24) / 255f, (c >> 16 & 255) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f);
	public static uint ToNumber(Color4 c) {
		static uint Byte(float v) => (uint)Math.Clamp((int)MathF.Round(v * 255), 0, 255);
		return Byte(c.Red) << 24 | Byte(c.Green) << 16 | Byte(c.Blue) << 8 | Byte(c.Alpha);
	}
	/// <summary>From "#RGB", "#RRGGBB" or "#RRGGBBAA".</summary>
	public static Color4 FromText(string text) {
		string t = text.Trim().TrimStart('#');
		if (t.Length == 3) t = $"{t[0]}{t[0]}{t[1]}{t[1]}{t[2]}{t[2]}";
		if (t.Length == 6) t += "FF";
		return t.Length == 8 && uint.TryParse(t, System.Globalization.NumberStyles.AllowHexSpecifier, null, out uint c) ? FromNumber(c) : throw new ArgumentException($"'{text}' is no colour");
	}
}
