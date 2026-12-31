using System;

namespace OpDk {
	// ambient occlusion and contact shadows from Lua
	public partial class Scene3D {
		/// <summary>Quality: null = the player's.</summary>
		internal sealed record AoSettings(double Radius, double Strength, string? Quality, bool Plain);
		internal sealed record ContactSettings(double Length, double Thickness, double Strength, string? Quality, bool Plain);
		internal AoSettings? _ao;
		internal ContactSettings? _contact;

		private static Table? TableOf(string call, object? options) => (Table.Of(options) ?? options) switch {
			null or false => null, Table t => t, _ => throw new ArgumentException($"{call}: a table of options or false expected"),
		};
		private static string? QualityOf(OptionReader o) => o.Text("quality", "auto") switch {
			"auto" => null, { } q when q is "low" or "medium" or "high" or "ultra" => q, _ => throw o.Wrong("quality", "'auto', 'low', 'medium', 'high' or 'ultra'"),
		};

		/// <summary>Less ambient light in corners, for materials: radius (world units), strength, quality, plain = also
		/// for lit objects without a material. nil or false: off.</summary>
		public void SetAmbientOcclusion(object? options) {
			const string call = "SetAmbientOcclusion";
			if (TableOf(call, options) is not { } table) { _ao = null; return; }
			var o = new OptionReader(call, table, "radius", "strength", "quality", "plain");
			_ao = new(o.Number("radius", 0.8, 0.01, 100), o.Number("strength", 1, 0, 8), QualityOf(o), o.Flag("plain", false));
		}

		/// <summary>Short sun shadows where things touch: length and thickness (world units), strength, quality, plain as
		/// in SetAmbientOcclusion. nil or false: off.</summary>
		public void SetContactShadows(object? options) {
			const string call = "SetContactShadows";
			if (TableOf(call, options) is not { } table) { _contact = null; return; }
			var o = new OptionReader(call, table, "length", "thickness", "strength", "quality", "plain");
			_contact = new(o.Number("length", 0.4, 0.01, 20), o.Number("thickness", 0.3, 0.001, 20), o.Number("strength", 1, 0, 1), QualityOf(o), o.Flag("plain", false));
		}

		internal const int TAA = 100;   // _aaMode
		internal double _taaSharp = 0.3;
		internal bool Taa => (_aaMode == TAA || Joins) && !Upscales && _renderer is GpuRasterizer { TaaOk: true };
	}
}
