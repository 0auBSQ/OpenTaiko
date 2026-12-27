using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenTaiko {
	internal struct LinearLight { public Vector3 Ambient, Sun; }

	// display light numbers to linear ones, same formula as World/OWM3d/light.lua
	internal static class LightConvert {
		// sRGB curve, extended above 1
		internal static double ToLinear(double x) => x < 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
		internal static double ToDisplay(double x) => x < 0.0031308 ? x * 12.92 : 1.055 * Math.Pow(x, 1 / 2.4) - 0.055;

		/// <summary>One channel of the sun. A surface at dot(N, sun) = 0.75 keeps its brightness.</summary>
		internal static double Sun(double ambient, double sun) => (ToLinear(ambient + 0.75 * sun) - ToLinear(ambient)) / 0.75;

		/// <summary>One channel of a lamp, colour times intensity.</summary>
		internal static double Lamp(double ambient, double lamp) => ToLinear(ambient + lamp) - ToLinear(ambient);

		/// <summary>One channel of a linear lamp as a display number, the way back of Lamp.</summary>
		internal static double DisplayLamp(double ambient, double lamp) => ToDisplay(ToLinear(ambient) + lamp) - ambient;
	}

	public partial class Lua3DScene {
		/// <summary>The scene's display numbers as linear light. lamps takes one colour per light, ranges stay.</summary>
		internal LinearLight LinearLights(Span<Vector3> lamps, IReadOnlyList<SceneLight> lights) {
			for (int i = 0; i < lights.Count; i++) {
				var l = lights[i];
				if (l.Linear) { lamps[i] = new((float)l.R, (float)l.G, (float)l.B); continue; }
				lamps[i] = new((float)LightConvert.Lamp(_ambR, l.R), (float)LightConvert.Lamp(_ambG, l.G), (float)LightConvert.Lamp(_ambB, l.B));
			}
			return new() {
				Ambient = new((float)LightConvert.ToLinear(_ambR), (float)LightConvert.ToLinear(_ambG), (float)LightConvert.ToLinear(_ambB)),
				Sun = new((float)LightConvert.Sun(_ambR, _sunR), (float)LightConvert.Sun(_ambG, _sunG), (float)LightConvert.Sun(_ambB, _sunB)),
			};
		}
	}
}
