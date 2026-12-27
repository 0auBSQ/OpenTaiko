using System;
using System.Collections.Generic;

namespace OpenTaiko {
	/// <summary>A picture laid over the surfaces inside a box, of CreateDecal.</summary>
	public sealed class Decal : IDisposable {
		private static readonly string[] s_keys = { "texture", "normalMap", "orm", "position", "rotation", "size", "opacity", "fade", "layers" };
		private Lua3DScene? _scene;
		private struct Values {
			internal int Texture = -1, NormalMap = -1, Orm = -1;
			internal double[] Position = { 0, 0, 0 }, Rotation = { 0, 0, 0 }, Size = { 1, 1, 0.5 }, Fade = { 0.3, 75 };
			internal double Opacity = 1;
			internal uint Layers = uint.MaxValue;
			public Values() { }
		}
		private static readonly Values s_default = new();
		private Values _now = s_default;

		internal readonly double[] Axes = new double[9];   // right of the picture, its top, out of the surface
		internal double X, Y, Z, Hx, Hy, Hz, Reach;        // centre, half size
		internal double FadeScale, AngleScale, AngleOffset;
		internal int Texture => _now.Texture;
		internal int NormalMap => _now.NormalMap;
		internal int Orm => _now.Orm;
		internal double Opacity => _now.Opacity;
		internal uint Layers => _now.Layers;

		internal Decal(Lua3DScene scene) { _scene = scene; }

		/// <summary>One value. nil: back to the default.</summary>
		public Decal Set(string key, object? value) => Apply("Set", new[] { new KeyValuePair<string, object?>(key ?? "nil", Material.Plain(value)) });
		/// <summary>Several values, all or none.</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public Decal Set(object values) => Apply("Set", Material.Values("Set", values));
		/// <summary>Takes the decal away.</summary>
		public void Dispose() { _scene?.DropDecal(this); _scene = null; }
		internal void Detach() => _scene = null;

		internal Decal Apply(string call, IEnumerable<KeyValuePair<string, object?>> values) {
			var to = _now; var none = s_default;
			try {
				foreach (var (key, v) in values) switch (key) {
					case "texture": to.Texture = Light.Picture(key, v); break;
					case "normalMap": to.NormalMap = Light.Picture(key, v); break;
					case "orm": to.Orm = Light.Picture(key, v); break;
					case "position": to.Position = v == null ? none.Position : Material.Numbers(key, v, 3, 3, "3 numbers"); break;
					case "rotation":
						to.Rotation = v == null ? none.Rotation : Material.Numbers(key, v, 1, 3, "1 or 3 numbers");
						if (to.Rotation.Length == 1) to.Rotation = new[] { 0, to.Rotation[0], 0 };
						else if (to.Rotation.Length == 2) throw new MaterialError(key, "'rotation' needs 1 or 3 numbers, got 2 values");
						break;
					case "size":
						to.Size = v == null ? none.Size : Material.Numbers(key, v, 2, 3, "2 or 3 numbers");
						if (to.Size.Length == 2) to.Size = new[] { to.Size[0], to.Size[1], none.Size[2] };
						break;
					case "opacity": to.Opacity = v == null ? none.Opacity : Math.Clamp(Material.Numbers(key, v, 1, 1, "a number")[0], 0, 1); break;
					case "fade":
						to.Fade = v == null ? none.Fade : Material.Numbers(key, v, 1, 2, "1 or 2 numbers");
						if (to.Fade.Length == 1) to.Fade = new[] { to.Fade[0], none.Fade[1] };
						break;
					case "layers": to.Layers = Light.Mask(key, v); break;
					default: throw new MaterialError(key, $"unknown key '{key}'" + MaterialKeys.Hint(key, s_keys));
				}
			} catch (MaterialError e) { throw new ArgumentException($"{call}: {e.Message}"); }
			bool maps = (to.Texture, to.NormalMap, to.Orm) != (_now.Texture, _now.NormalMap, _now.Orm);
			_now = to;
			Place();
			if (maps && _scene != null) _scene._pictureRev++;
			return this;
		}

		// pitch and yaw turn like the camera: its view is the top of the picture, its top points out of the surface. Roll turns the picture on the surface
		private void Place() {
			(X, Y, Z) = (_now.Position[0], _now.Position[1], _now.Position[2]);
			double Half(int i) => Math.Max(Math.Abs(_now.Size[i]) / 2, 1e-4);
			(Hx, Hy, Hz) = (Half(0), Half(1), Half(2));
			Reach = Math.Sqrt(Hx * Hx + Hy * Hy + Hz * Hz);
			var (sp, cp) = Math.SinCos(_now.Rotation[0] * Math.PI / 180); var (sy, cy) = Math.SinCos(_now.Rotation[1] * Math.PI / 180); var (sr, cr) = Math.SinCos(_now.Rotation[2] * Math.PI / 180);
			double ux = -sy * sp, uy = cp, uz = -cy * sp;
			double tx = sy * cp, ty = sp, tz = cy * cp;
			(Axes[0], Axes[1], Axes[2]) = (cy * cr - tx * sr, -ty * sr, -sy * cr - tz * sr);
			(Axes[3], Axes[4], Axes[5]) = (tx * cr + cy * sr, ty * cr, tz * cr - sy * sr);
			(Axes[6], Axes[7], Axes[8]) = (ux, uy, uz);
			FadeScale = 2 / Math.Clamp(_now.Fade[0], 1e-4, 1);
			double angle = Math.Clamp(_now.Fade[1], 1, 90) * Math.PI / 180, gone = Math.Cos(angle);
			AngleScale = 1 / (Math.Cos(angle * 0.7) - gone); AngleOffset = -gone * AngleScale;
		}
	}

	public partial class Lua3DScene {
		internal readonly List<Decal> _decals = new();

		/// <summary>A picture laid over surfaces with a material. Later ones lie on top.</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public Decal CreateDecal(object? values) {
			var decal = new Decal(this);
			decal.Apply("CreateDecal", Material.Values("CreateDecal", values));
			if (!_disposedValue) { _decals.Add(decal); _pictureRev++; }
			return decal;
		}
		internal void DropDecal(Decal decal) { if (_decals.Remove(decal)) _pictureRev++; }
		private void ClearDecals() {
			if (_decals.Count == 0) return;
			foreach (var d in _decals) d.Detach();
			_decals.Clear(); _pictureRev++;
		}
	}
}
