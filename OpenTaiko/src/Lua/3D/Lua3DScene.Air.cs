using System;
using System.Collections.Generic;

namespace OpenTaiko {
	/// <summary>Values of SetHeightFog. Colours are display values, null: from the scene.</summary>
	internal sealed record AirFog {
		internal static readonly string[] Keys = { "density", "y", "height", "start", "amount", "color", "sun", "sunColor", "sunPower", "sky" };
		internal double Density = 0.03, Y, Height = 10, Start, Amount = 1, Sun = 0.5, SunPower = 8, Sky = 1;
		internal double[]? Color, SunColor;
	}

	// height fog
	public partial class Lua3DScene {
		internal AirFog? _air;

		/// <summary>Fog that thins with height, on top of SetFog. Keys not named keep their value; nil or false: off.</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public void SetHeightFog(object? values) {
			if (values is null or false) { _air = null; return; }
			var a = new AirFog();
			if (_air != null) a = _air with { };
			try {
				if (values is not true) foreach (var (key, v) in Material.Values("SetHeightFog", values)) {
					double One(double least, double most) => Math.Clamp(Material.Numbers(key, v, 1, 1, "a number")[0], least, most);
					double[]? Three() => v is null or false ? null : Material.Numbers(key, v, 3, 3, "3 numbers");
					switch (key) {
						case "density": a.Density = One(0, 100); break;
						case "y": a.Y = One(-1e6, 1e6); break;
						case "height": a.Height = One(0.01, 1e6); break;
						case "start": a.Start = One(0, 1e6); break;
						case "amount": a.Amount = One(0, 1); break;
						case "color": a.Color = Three(); break;
						case "sun": a.Sun = One(0, 1); break;
						case "sunColor": a.SunColor = Three(); break;
						case "sunPower": a.SunPower = One(0.1, 1000); break;
						case "sky": a.Sky = One(0, 1); break;
						default: throw new MaterialError(key, $"unknown key '{key}'" + MaterialKeys.Hint(key, AirFog.Keys));
					}
				}
			} catch (MaterialError e) { throw new ArgumentException($"SetHeightFog: {e.Message}"); }
			_air = a;
		}

		/// <summary>The six rows of airfog.glsl for the camera in use.</summary>
		internal void AirRows(float[] to, bool linear) {
			var a = Air!;
			void Row(int row, double x, double y, double z, double w) { to[row * 4] = (float)x; to[row * 4 + 1] = (float)y; to[row * 4 + 2] = (float)z; to[row * 4 + 3] = (float)w; }
			double C(double c) => linear ? LightConvert.ToLinear(c) : c;
			if (a.Color is { } own) Row(0, C(own[0]), C(own[1]), C(own[2]), a.Density);
			else if (_fogSky[3] > 0) Row(0, C(_fogSky[0]), C(_fogSky[1]), C(_fogSky[2]), a.Density);
			else if (_fog) Row(0, C(_fogR / 255.0), C(_fogG / 255.0), C(_fogB / 255.0), a.Density);
			else Row(0, C(0.7), C(0.75), C(0.8), a.Density);
			Row(1, a.Y, 1 / a.Height, a.Start, a.Amount);
			double share = _useLights && _sunR + _sunG + _sunB > 0 || a.SunColor != null ? a.Sun : 0;
			if (a.SunColor is { } glow) Row(2, C(glow[0]), C(glow[1]), C(glow[2]), a.SunPower);
			else {
				// the sun's numbers are light already
				double most = Math.Max(1, Math.Max(_sunR, Math.Max(_sunG, _sunB)));
				Row(2, _sunR / most, _sunG / most, _sunB / most, a.SunPower);
			}
			Row(3, _sunX, _sunY, _sunZ, share);
			Row(4, _Fx, _Fy, _Fz, _orthoHeight > 0 ? 1 : 0);
			Row(5, _camX, _camY, _camZ, a.Sky);
		}
	}
}
