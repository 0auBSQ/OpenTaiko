using System;
using System.Collections.Generic;

namespace OpenTaiko {
	/// <summary>A lamp of CreateLight.</summary>
	public sealed class Light : IDisposable {
		private static readonly string[] s_keys = { "type", "position", "color", "intensity", "range", "direction", "up", "inner", "outer", "size", "image", "layers", "shadow", "mode" };
		private static readonly string[] s_types = { "point", "spot", "rect" };
		private Lua3DScene? _scene;
		private struct Values {
			internal int Kind = 0, Image = -1;
			internal double[] Position = { 0, 0, 0 }, Color = { 1, 1, 1 }, Direction = { 0, -1, 0 }, Up = { 0, 1, 0 }, Size = { 1, 1 };
			internal double Intensity = 1, Range = 8, Inner = 0, Outer = 45;   // half angles in degrees
			internal double Radius = 0;    // of a point or spot, for bakes
			internal uint Layers = uint.MaxValue;
			internal bool Shadow = false;
			internal LightMode Mode = LightMode.Baked;
			public Values() { }
		}
		private static readonly Values s_default = new();
		private Values _now = s_default;

		internal Light(Lua3DScene scene) { _scene = scene; }

		/// <summary>One value. nil: back to the default.</summary>
		public Light Set(string key, object? value) => Apply("Set", new[] { new KeyValuePair<string, object?>(key ?? "nil", Material.Plain(value)) });
		/// <summary>Several values, all or none.</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public Light Set(object values) => Apply("Set", Material.Values("Set", values));
		/// <summary>Takes the lamp away.</summary>
		public void Dispose() { _scene?.DropLight(this); _scene = null; }

		internal Light Apply(string call, IEnumerable<KeyValuePair<string, object?>> values) {
			var to = _now; var none = s_default;
			try {
				foreach (var (key, v) in values) {
					double[] Three(double[] other) => v == null ? other : Material.Numbers(key, v, 3, 3, "3 numbers");
					double One(double other) => v == null ? other : Material.Numbers(key, v, 1, 1, "a number")[0];
					switch (key) {
						case "type":
							to.Kind = v == null ? 0 : Array.IndexOf(s_types, v as string);
							if (to.Kind < 0) throw new MaterialError(key, v is string t ? $"unknown type '{t}' ({string.Join(", ", s_types)})" : $"'type' needs a string, got {Material.What(v)}");
							break;
						case "position": to.Position = Three(none.Position); break;
						case "color": to.Color = Three(none.Color); break;
						case "intensity": to.Intensity = One(none.Intensity); break;
						case "range": to.Range = Math.Max(One(none.Range), 0); break;
						case "direction": to.Direction = Way(key, Three(none.Direction)); break;
						case "up": to.Up = Way(key, Three(none.Up)); break;
						case "inner": to.Inner = Math.Clamp(One(none.Inner), 0, 89); break;
						case "outer": to.Outer = Math.Clamp(One(none.Outer), 0.5, 89); break;
						case "size":
							to.Size = v == null ? none.Size : Material.Numbers(key, v, 1, 2, "1 or 2 numbers");
							to.Radius = v != null && to.Size.Length == 1 ? Math.Max(to.Size[0], 0) : 0;
							if (to.Size.Length == 1) to.Size = new[] { to.Size[0], to.Size[0] };
							break;
						case "image": to.Image = Picture(key, v); break;
						case "layers": to.Layers = Mask(key, v); break;
						case "shadow": to.Shadow = v == null ? none.Shadow : v is bool on ? on : throw new MaterialError(key, $"'shadow' needs true or false, got {Material.What(v)}"); break;
						case "mode":
							to.Mode = none.Mode;
							if (v != null && !Lua3DScene.ModeOf(v, out to.Mode)) throw new MaterialError(key, $"'mode' must be 'live', 'mixed' or 'baked', got {(v is string m ? $"'{m}'" : Material.What(v))}");
							break;
						default: throw new MaterialError(key, $"unknown key '{key}'" + MaterialKeys.Hint(key, s_keys));
					}
				}
			} catch (MaterialError e) { throw new ArgumentException($"{call}: {e.Message}"); }
			_now = to;
			_scene?.ChangeLight(this);
			return this;
		}

		// ── values shared with decals ──
		internal static uint Mask(string key, object? v) {
			if (v == null) return uint.MaxValue;
			double n = Material.Numbers(key, v, 1, 1, "a number")[0];
			return n >= 0 && n <= uint.MaxValue && n == Math.Floor(n) ? (uint)n : throw new MaterialError(key, $"'{key}' needs a whole number from 0 to 4294967295");
		}
		internal static int Picture(string key, object? v) => v is null or false ? -1 : Material.TexId("", key, Material.Numbers(key, v, 1, 1, "a texture id")[0]);

		private static double[] Way(string key, double[] v) {
			double l = Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
			return l > 1e-9 ? new[] { v[0] / l, v[1] / l, v[2] / l } : throw new MaterialError(key, $"'{key}' has no length");
		}
		private static double[] Cross(double[] a, double[] b) => new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };

		internal SceneLight Now {
			get {
				var v = _now;
				double[] d = v.Direction, side = Cross(v.Up, d);
				// up along the direction: another one
				if (side[0] * side[0] + side[1] * side[1] + side[2] * side[2] < 1e-6) side = Cross(Math.Abs(d[2]) < 0.9 ? new[] { 0.0, 0, 1 } : new[] { 0.0, 1, 0 }, d);
				double[] up = Cross(d, Way("up", side));
				double cos = Math.Cos(v.Outer * Math.PI / 180);
				return new() {
					X = v.Position[0], Y = v.Position[1], Z = v.Position[2], R = v.Color[0] * v.Intensity, G = v.Color[1] * v.Intensity, B = v.Color[2] * v.Intensity,
					Range = v.Range, Linear = true, Handle = this,
					Kind = v.Kind, Dx = d[0], Dy = d[1], Dz = d[2], Ux = up[0], Uy = up[1], Uz = up[2],
					CosOut = cos, CosIn = Math.Max(Math.Cos(v.Inner * Math.PI / 180), cos), HalfW = Math.Max(Math.Abs(v.Size[0]) / 2, 1e-4), HalfH = Math.Max(Math.Abs(v.Size[1]) / 2, 1e-4),
					Image = v.Kind == 0 ? 0 : v.Image + 1, Skip = ~v.Layers, Shadow = v.Shadow, Mode = v.Mode, Size = v.Kind == 2 ? 0 : v.Radius,
				};
			}
		}
	}

	// lamps with a handle, in one list with those of AddLight
	public partial class Lua3DScene {
		private int _heldLights;
		internal int _pictureRev;   // images of lamps or maps of decals changed

		/// <summary>A lamp that can be moved and changed. Its numbers are linear light in every scene.</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public Light CreateLight(object? values) {
			var light = new Light(this);
			light.Apply("CreateLight", Material.Values("CreateLight", values));
			if (_disposedValue) return light;
			_lights.Add(light.Now); _heldLights++; _pictureRev++;
			RtEdit();
			return light;
		}
		private int LightAt(Light light) => _heldLights == 0 ? -1 : _lights.FindIndex(l => l.Handle == light);
		internal void ChangeLight(Light light) {
			if (LightAt(light) is not (>= 0 and var i)) return;
			var now = light.Now;
			now.ShadowTile = _lights[i].ShadowTile;
			if (now.Image != _lights[i].Image) _pictureRev++;
			_lights[i] = now;
			RtEdit();
		}
		internal void DropLight(Light light) { if (LightAt(light) is >= 0 and var i) { _lights.RemoveAt(i); _heldLights--; _pictureRev++; RtEdit(); } }

		// place in the list of a lamp made with AddLight
		private int AddedLight(int index) {
			if (_heldLights == 0 || index < 0) return index;
			for (int i = 0; i < _lights.Count; i++) if (_lights[i].Handle == null && index-- == 0) return i;
			return -1;
		}

		/// <summary>The lamp as today's display formula takes it.</summary>
		internal SceneLight DisplayLight(SceneLight l) {
			l.R = LightConvert.DisplayLamp(_ambR, l.R); l.G = LightConvert.DisplayLamp(_ambG, l.G); l.B = LightConvert.DisplayLamp(_ambB, l.B);
			return l;
		}

		/// <summary>The lamps of the path tracers: those that light the first layer.</summary>
		internal List<SceneLight> TracedLights() => _heldLights > 0 && _lights.Exists(l => !l.Reaches(1)) ? _lights.FindAll(l => l.Reaches(1)) : _lights;
	}
}
