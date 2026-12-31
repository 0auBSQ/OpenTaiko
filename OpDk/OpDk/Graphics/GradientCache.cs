namespace OpDk;

/// <summary>A cached gradient map paired with its blend strength.</summary>
public sealed class PaletteGradientEntry {
	public CGradientMap  Map    { get; }
	public float         Blend  { get; }
	public GradientMap LuaMap { get; }
	internal PaletteGradientEntry(CGradientMap map, float blend) {
		Map    = map;
		Blend  = blend;
		LuaMap = new GradientMap(map, null) { BlendStrength = blend };
	}
}

/// <summary>
/// Gradient textures by their stops and blend, kept for the whole program: the same stops and blend share one texture.
/// </summary>
public static class GradientCache {
	private static readonly Dictionary<string, PaletteGradientEntry> _cache = new();
	internal static void Reset() => _cache.Clear();   // their graphics context is gone

	/// <summary>
	/// Reads a table of stops into the internal stop list format.
	/// Each entry in the table must be a sub-table <c>{ position, r, g, b [, a] }</c>.
	/// </summary>
	public static List<(float Pos, float R, float G, float B, float A)> Stops(Table stops) {
		var list = new List<(float Pos, float R, float G, float B, float A)>();
		foreach (object key in stops.Keys) {
			if (Table.Of(stops[key]) is not Table inner) continue;
			list.Add((
				Convert.ToSingle(inner[1]),
				Convert.ToSingle(inner[2]) / 255f,
				Convert.ToSingle(inner[3]) / 255f,
				Convert.ToSingle(inner[4]) / 255f,
				inner[5] != null ? Convert.ToSingle(inner[5]) / 255f : 1f));
		}
		return list;
	}

	/// <summary>
	/// Builds the cache key string for the given stops and blend.
	/// Format: <c>blend:2dp|pos%:2dp;r;g;b[;a]|...</c>
	/// </summary>
	public static string BuildCacheKey(
			List<(float Pos, float R, float G, float B, float A)> stops, float blend) {
		var sb = new System.Text.StringBuilder();
		sb.Append(blend.ToString("F2"));
		foreach (var (pos, r, g, b, a) in stops) {
			sb.Append('|');
			sb.Append((pos * 100f).ToString("F2"));
			sb.Append(';'); sb.Append((int)Math.Round(r * 255));
			sb.Append(';'); sb.Append((int)Math.Round(g * 255));
			sb.Append(';'); sb.Append((int)Math.Round(b * 255));
			if (a < 0.999f) { sb.Append(';'); sb.Append((int)Math.Round(a * 255)); }
		}
		return sb.ToString();
	}

	/// <summary>
	/// Returns a cached entry for <paramref name="key"/>, creating and caching it first if absent.
	/// Returns null when fewer than 2 stops are provided.
	/// </summary>
	public static PaletteGradientEntry? GetOrCreate(
			string key,
			List<(float Pos, float R, float G, float B, float A)> stops,
			float blend) {
		if (_cache.TryGetValue(key, out var existing)) return existing;
		if (stops.Count < 2) return null;
		var entry = new PaletteGradientEntry(new CGradientMap(stops), Math.Clamp(blend, 0f, 1f));
		_cache[key] = entry;
		return entry;
	}
}
