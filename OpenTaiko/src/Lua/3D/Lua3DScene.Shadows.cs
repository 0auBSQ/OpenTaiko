using System;
using NLua;

namespace OpenTaiko {
	// sun cascades and lamp shadows, GPU rasterizer
	public partial class Lua3DScene {
		/// <summary>0 or below in a setting = by the 3D quality.</summary>
		internal sealed record CascadeSetup(int Count = 0, double Distance = 120, double Blend = 0.1, int Size = 0, double Near = -1, double Split = 0.75,
			double Softness = 0.08, double LightSize = 0.02, int Contact = -1);
		internal sealed record LampSetup(int Tiles = -1, int Size = 0, int PerFrame = 0, double Softness = 1.5, double LightSize = 0.15, int Contact = -1);

		/// <summary>Limits of one 3D quality. Taps: samples per lookup.</summary>
		internal readonly record struct ShadowLimits(int Cascades, int Size, int Taps, bool Contact, int Tiles, int Atlas, int PerFrame);
		internal static ShadowLimits LimitsOf(string quality) => quality switch {
			"low" => new(1, 1024, 4, false, 0, 1024, 4),
			"medium" => new(2, 1536, 6, false, 6, 1024, 6),
			"ultra" => new(4, 2048, 16, true, 32, 4096, 16),
			_ => new(3, 2048, 8, false, 16, 2048, 8),
		};

		internal const int MAX_CASCADES = 4, MAX_TILES = 64;
		internal CascadeSetup? _cascades;   // null = the single map
		internal LampSetup _lampShadows = new();

		/// <summary>Sun shadows of the GPU rasterizer in 1 to 4 maps, near ones sharper. A count, "auto" (by the 3D quality) or a
		/// table: count, distance, blend, size, near, split, softness, lightSize, contact. nil, false or 0: the single map of
		/// SetShadowArea and SetShadowFocus.</summary>
		// one method for all: NLua may take a number for a table
		public void SetShadowCascades(object? value) {
			const string call = "SetShadowCascades";
			switch (value) {
				case null or false: _cascades = null; return;
				case "auto": _cascades = new(); return;
				case LuaTable table: {
					var o = new Options(call, table, "count", "distance", "blend", "size", "near", "split", "softness", "lightSize", "contact");
					var d = new CascadeSetup();
					_cascades = new(Auto(o, table, "count", 1, MAX_CASCADES), o.Number("distance", d.Distance, 1, 3000), o.Number("blend", d.Blend, 0, 0.5), Auto(o, table, "size", 256, 4096),
						Or(o, table, "near", d.Near, 0, 3000), o.Number("split", d.Split, 0, 1), o.Number("softness", d.Softness, 0, 10), o.Number("lightSize", d.LightSize, 0, 1), Contact(o, table));
					return;
				}
			}
			double n = value is double or float or long or int ? Convert.ToDouble(value) : throw new ArgumentException($"{call}: a number, 'auto' or a table expected");
			if (!(n >= 0 && n <= MAX_CASCADES)) throw new ArgumentException($"{call}: from 0 to {MAX_CASCADES} expected");
			_cascades = n < 1 ? null : new((int)n);
		}

		/// <summary>Limits of the lamp shadows: tiles (0 = none, a spot takes one, a point lamp six), size of the atlas, perFrame,
		/// softness, lightSize, contact. nil: by the 3D quality.</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public void SetLampShadows(object? value) {
			if (value == null) { _lampShadows = new(); return; }
			if (value is not LuaTable options) throw new ArgumentException("SetLampShadows: a table or nil expected, { tiles = 0 } for none");
			var o = new Options("SetLampShadows", options, "tiles", "size", "perFrame", "softness", "lightSize", "contact");
			var d = new LampSetup();
			_lampShadows = new((int)Or(o, options, "tiles", d.Tiles, 0, MAX_TILES), Auto(o, options, "size", 256, 8192), Auto(o, options, "perFrame", 1, MAX_TILES),
				o.Number("softness", d.Softness, 0, 4), o.Number("lightSize", d.LightSize, 0, 10), Contact(o, options));
		}
		private static int Auto(in Options o, LuaTable table, string key, int min, int max) => (int)Or(o, table, key, 0, min, max);
		// other: outside the range, stands for the quality
		private static double Or(in Options o, LuaTable table, string key, double other, double min, double max) => table[key] is null or "auto" ? other : o.Number(key, min, min, max);
		private static int Contact(in Options o, LuaTable table) => table["contact"] == null ? -1 : o.Flag("contact", false) ? 1 : 0;
	}
}
