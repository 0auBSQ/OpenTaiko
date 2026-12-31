using System.Globalization;
using Newtonsoft.Json.Linq;

namespace OpDk.UI;

/// <summary>Colours, sizes, fonts and sounds of a UI by name. "fill" counts for everything, "button.fill" for buttons only.</summary>
public sealed class Style {
	private readonly Dictionary<string, Dictionary<string, object>> _values = new(StringComparer.OrdinalIgnoreCase);
	private static readonly Dictionary<string, object> Usual = new(StringComparer.OrdinalIgnoreCase) {
		// colours
		["text"] = Of("#FFFFFF"), ["text_off"] = Of("#FFFFFF66"), ["text_outline"] = Of("#00000000"),
		["fill"] = Of("#3A4256"), ["fill_low"] = Of("#2C3345"), ["fill_off"] = Of("#2A2E38"),
		["line"] = Of("#5A6480"), ["focus"] = Of("#FFD166"), ["accent"] = Of("#5AB0FF"), ["track"] = Of("#171B26"), ["knob"] = Of("#FFFFFF"),
		["shadow"] = Of("#00000059"), ["dim"] = Of("#00000099"),
		// sizes in pixels of the game
		["radius"] = 12.0, ["line_width"] = 2.0, ["focus_width"] = 4.0, ["shadow_size"] = 10.0, ["shadow_drop"] = 4.0,
		["padding"] = 16.0, ["gap"] = 10.0, ["row"] = 52.0, ["font_size"] = 24.0,
		// size under the mouse and while pressed, seconds of the way there
		["hover"] = 1.03, ["press"] = 0.96, ["time"] = 0.1,
		// "" is the built-in font; font_style: bold, italic
		["font"] = "", ["font_style"] = "",
		// files of the game
		["sound_move"] = "", ["sound_click"] = "", ["sound_change"] = "", ["sound_back"] = "", ["sound_volume"] = 100.0,
	};
	private static readonly Dictionary<string, Dictionary<string, object>> UsualOf = new(StringComparer.OrdinalIgnoreCase) {
		["label"] = new() { ["fill"] = Of("#00000000") }, ["panel"] = new() { ["fill"] = Of("#222838F2"), ["fill_low"] = Of("#1B2030F2"), ["radius"] = 18.0 },
		["list"] = new() { ["fill"] = Of("#1B2030"), ["fill_low"] = Of("#1B2030") }, ["textbox"] = new() { ["fill"] = Of("#171B26"), ["fill_low"] = Of("#171B26"), ["hover"] = 1.0, ["press"] = 1.0 },
	};
	private static Color4 Of(string s) => ColorMath.FromText(s);

	/// <summary>Names a value can have.</summary>
	public static IReadOnlyCollection<string> Names => Usual.Keys;

	/// <summary>Colours are "#RRGGBB" or "#RRGGBBAA", sizes are numbers.</summary>
	public void Set(string name, string value) {
		var (kind, key) = Split(name);
		object read = Usual[key] switch {
			Color4 => ColorMath.FromText(value),
			double => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) && double.IsFinite(n) ? n : throw new ArgumentException($"'{name}' needs a number, not '{value}'"),
			_ => value,
		};
		if (!_values.TryGetValue(kind, out var values)) _values[kind] = values = new(StringComparer.OrdinalIgnoreCase);
		values[key] = read;
	}
	/// <summary>Back to the usual value.</summary>
	public void Unset(string name) {
		var (kind, key) = Split(name);
		if (_values.TryGetValue(kind, out var values)) values.Remove(key);
	}
	public string Get(string name) {
		var (kind, key) = Split(name);
		return Find(kind, key) switch { Color4 c => $"#{ColorMath.ToNumber(c):X8}", double n => n.ToString(CultureInfo.InvariantCulture), var s => (string)s };
	}
	/// <summary>Values as JSON: { "accent": "#FF8800", "button": { "radius": 30 } }.</summary>
	public void Load(string json) {
		foreach (var (name, value) in UserFiles.Read(json))
			if (value is JObject inside) foreach (var (key, one) in inside) Set($"{name}.{key}", Plain(one));
			else Set(name, Plain(value));
	}
	private static string Plain(JToken? t) => Convert.ToString((t as JValue)?.Value, CultureInfo.InvariantCulture) ?? "";

	private static (string kind, string key) Split(string name) {
		int dot = name.IndexOf('.');
		var (kind, key) = dot < 0 ? ("", name) : (name[..dot], name[(dot + 1)..]);
		return Usual.ContainsKey(key) ? (kind, key) : throw new ArgumentException($"No style is called '{name}'");
	}
	internal object Find(string kind, string key) {
		if (_values.TryGetValue(kind, out var own) && Take(own, key) is { } value) return value;
		if (kind != "" && UsualOf.TryGetValue(kind, out own) && (value = Take(own, key)) != null) return value;
		if (_values.TryGetValue("", out own) && (value = Take(own, key)) != null) return value;
		return Usual[key];
	}
	internal object? Own(string key) => _values.TryGetValue("", out var own) ? Take(own, key) : null;
	// a fill alone is one plain colour
	private static object? Take(Dictionary<string, object> values, string key) =>
		values.GetValueOrDefault(key) ?? (key.Equals("fill_low", StringComparison.OrdinalIgnoreCase) ? values.GetValueOrDefault("fill") : null);
}
