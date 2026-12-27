using System.Collections.Generic;

namespace OpenTaiko {
	// NewMaterial and MatSet*: materials for the path tracers only
	public partial class Lua3DScene {
		private sealed class OldMaterial {
			public int Type;              // 0 diffuse, 1 metal, 2 glass, 3 emissive
			public double R = 0.8, G = 0.8, B = 0.8, Rough, Ior = 1.5, ER, EG, EB;   // linear
			public int Tex = -1, NormalTex = -1; public string Pattern = "none";
		}
		private readonly Dictionary<Material, OldMaterial> _oldMaterials = new();

		private Material OldLook(int id) {
			var m = new Material(this, id) { RayKind = 0 };
			_oldMaterials[m] = new OldMaterial();
			WriteOld(m, _oldMaterials[m]);
			return m;
		}
		private static void WriteOld(Material m, OldMaterial o) {
			static object?[] Display(double r, double g, double b) => new object?[] { Shown(r), Shown(g), Shown(b) };
			static double Shown(double c) => LightConvert.ToDisplay(double.IsFinite(c) ? c < 0 ? 0 : c : 0);
			m.RayKind = o.Type;
			m.Apply("MatSet", new Dictionary<string, object?> {
				["color"] = Display(o.R, o.G, o.B), ["specular"] = 0.0, ["metalness"] = o.Type == 1 ? 1.0 : 0.0,
				["transmission"] = o.Type == 2 ? 1.0 : 0.0, ["ior"] = o.Ior, ["roughness"] = o.Type is 1 or 2 ? o.Rough : 1.0, ["emissive"] = Display(o.ER, o.EG, o.EB),
				["colorMap"] = (double)o.Tex, ["normalMap"] = (double)o.NormalTex, ["rayPattern"] = o.Pattern,
			}, true);
		}
		private delegate void OldChange(OldMaterial m);
		private void OldSet(int id, OldChange change) {
			if (id < 0 || id >= _materials.Count || !_oldMaterials.TryGetValue(_materials[id], out var o)) return;
			change(o); WriteOld(_materials[id], o); RtEdit();
		}

		/// <summary>Create a material (default: diffuse mid-grey); returns its id.</summary>
		public int NewMaterial() { _materials.Add(OldLook(_materials.Count)); _looks.Add(null); RtEdit(); return _materials.Count - 1; }
		/// <summary>"diffuse" | "metal" | "glass" | "emissive".</summary>
		public void MatSetType(int id, string type) => OldSet(id, m => m.Type = type switch { "metal" => 1, "glass" => 2, "emissive" => 3, _ => 0 });
		/// <summary>Albedo / base colour (linear 0-1). For metal this tints the reflection.</summary>
		public void MatSetAlbedo(int id, double r, double g, double b) => OldSet(id, m => (m.R, m.G, m.B) = (r, g, b));
		/// <summary>0 = sharp mirror / clear glass, 1 = fully rough.</summary>
		public void MatSetRoughness(int id, double rough) => OldSet(id, m => m.Rough = rough < 0 ? 0 : rough > 1 ? 1 : rough);
		/// <summary>Glass index of refraction, 1 to 3 (e.g. 1.5 for crown glass, 1.33 water, 2.4 diamond).</summary>
		public void MatSetIOR(int id, double ior) => OldSet(id, m => m.Ior = ior < 1 ? 1 : ior > 3 ? 3 : ior);
		/// <summary>Emission colour (linear 0-1) × strength. Lights the scene via GI.</summary>
		public void MatSetEmission(int id, double r, double g, double b, double strength) => OldSet(id, m => (m.ER, m.EG, m.EB) = (r * strength, g * strength, b * strength));
		/// <summary>Optional albedo texture (a RegisterTexture id), sampled by uv. -1 = none.</summary>
		public void MatSetTexture(int id, int texId) => OldSet(id, m => m.Tex = texId);
		/// <summary>Procedural normal-map preset: "none" | "wood" | "perlin" | "waves".</summary>
		public void MatSetNormalMap(int id, string preset) => OldSet(id, m => m.Pattern = preset is "wood" or "perlin" or "waves" ? preset : "none");
		/// <summary>Tangent-space normal-map texture (a RegisterTexture id, RGB = encoded normal).
		/// Applies to textured geometry (triangles/quads with UVs); overrides the procedural preset.
		/// Pass -1 to clear.</summary>
		public void MatSetNormalMapTexture(int id, int texId) => OldSet(id, m => m.NormalTex = texId);
	}
}
