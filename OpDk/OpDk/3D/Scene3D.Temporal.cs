using System;

namespace OpDk {
	// screen reflections and motion blur from Lua, and the temporal upscale
	public partial class Scene3D {
		/// <summary>Quality: null = the player's.</summary>
		internal sealed record ShineSettings(double Length, double Thickness, double Roughness, double Strength, string? Quality);
		internal sealed record BlurSettings(double Amount, double Length, string? Quality);
		internal ShineSettings? _shine;
		internal BlurSettings? _blur;

		/// <summary>Materials reflect what is in the picture, elsewhere the probes and the environment stay: length and
		/// thickness (world units), roughness from which on nothing is reflected, strength, quality. Auto is off below
		/// "high". nil or false: off.</summary>
		public void SetScreenReflections(object? options) {
			const string call = "SetScreenReflections";
			if (TableOf(call, options) is not { } table) { _shine = null; return; }
			var o = new OptionReader(call, table, "length", "thickness", "roughness", "strength", "quality");
			_shine = new(o.Number("length", 20, 0.1, 1000), o.Number("thickness", 0.4, 0.001, 100), o.Number("roughness", 0.5, 0.05, 1), o.Number("strength", 1, 0, 1), QualityOf(o));
		}

		/// <summary>Blur along the motion of camera and objects: amount = share of the way in 1/60 s, length = longest
		/// blur as a share of the picture's height, quality. nil or false: off.</summary>
		public void SetMotionBlur(object? options) {
			const string call = "SetMotionBlur";
			if (TableOf(call, options) is not { } table) { _blur = null; return; }
			var o = new OptionReader(call, table, "amount", "length", "quality");
			_blur = new(o.Number("amount", 0.5, 0, 4), o.Number("length", 0.05, 0.001, 0.2), QualityOf(o));
		}

		internal bool _temporal;   // SetRenderScale "temporal"
		internal bool Joins => _temporal && _renderer is GpuRasterizer { TaaOk: true };
		internal bool Upscales => Joins && _shown != null;
	}
}
