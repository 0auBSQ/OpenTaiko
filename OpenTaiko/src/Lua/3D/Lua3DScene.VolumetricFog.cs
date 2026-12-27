using System;
using System.Collections.Generic;

namespace OpenTaiko {
	/// <summary>Values of SetVolumetricFog.</summary>
	internal sealed record VolumeFog {
		internal static readonly string[] Keys = { "density", "y", "height", "start", "color", "anisotropy", "distance", "sun", "ambient", "lamps", "sky", "noise", "noiseSize", "wind", "history" };
		internal double Density = 0.03, Y, Height = 10, Start, Anisotropy = 0.4, Distance = 80, Sun = 1, Ambient = 1, Lamps = 1, Sky = 1, Noise, NoiseSize = 8, History = 0.9;
		internal double[] Color = { 1, 1, 1 }, Wind = { 0, 0, 0 };

		/// <summary>Light sent on, 1 = the same in every direction. cos 1: towards the light.</summary>
		internal double Phase(double cos) { double g = Anisotropy, k = 1 + g * g - 2 * g * cos; return (1 - g * g) / Math.Max(k * Math.Sqrt(k), 1e-4); }
	}

	/// <summary>A box or ball of fog, of CreateFogVolume.</summary>
	public sealed class FogVolume : IDisposable {
		private static readonly string[] s_keys = { "shape", "position", "size", "rotation", "density", "color", "softness", "noise", "noiseSize", "wind", "visible" };
		private Lua3DScene? _scene;
		internal struct Values {
			internal bool Ball, Visible = true;
			internal double[] Position = { 0, 0, 0 }, Size = { 4, 4, 4 }, Rotation = { 0, 0, 0 }, Color = { 1, 1, 1 }, Wind = { 0, 0, 0 };
			internal double Density = 0.2, Softness = 0.3, Noise, NoiseSize = 2;
			public Values() { }
		}
		private static readonly Values s_default = new();
		internal Values Now = s_default;
		internal readonly double[] Rows = new double[12];   // to the box from -1 to 1
		internal double Reach;

		internal FogVolume(Lua3DScene? scene) { _scene = scene; Place(); }

		/// <summary>One value. nil: back to the default.</summary>
		public FogVolume Set(string key, object? value) => Apply("Set", new[] { new KeyValuePair<string, object?>(key ?? "nil", Material.Plain(value)) });
		/// <summary>Several values, all or none.</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public FogVolume Set(object values) => Apply("Set", Material.Values("Set", values));
		/// <summary>The centre.</summary>
		public FogVolume MoveTo(double x, double y, double z) { Now.Position = new[] { x, y, z }; Place(); return this; }
		/// <summary>Takes the fog away.</summary>
		public void Dispose() { _scene?.DropFogVolume(this); _scene = null; }
		internal void Detach() => _scene = null;

		internal FogVolume Apply(string call, IEnumerable<KeyValuePair<string, object?>> values) {
			var to = Now; var none = s_default;
			try {
				foreach (var (key, v) in values) {
					double One(double least, double most, double other) => v == null ? other : Math.Clamp(Material.Numbers(key, v, 1, 1, "a number")[0], least, most);
					double[] Three(double[] other) => v == null ? other : Material.Numbers(key, v, 3, 3, "3 numbers");
					switch (key) {
						case "shape":
							if (v is not (null or "box" or "sphere")) throw new MaterialError(key, "'shape' needs one of box, sphere");
							to.Ball = v is "sphere"; break;
						case "position": to.Position = Three(none.Position); break;
						case "size":
							to.Size = v == null ? none.Size : Material.Numbers(key, v, 1, 3, "1 or 3 numbers");
							if (to.Size.Length == 1) to.Size = new[] { to.Size[0], to.Size[0], to.Size[0] };
							else if (to.Size.Length == 2) throw new MaterialError(key, "'size' needs 1 or 3 numbers, got 2 values");
							break;
						case "rotation":
							to.Rotation = v == null ? none.Rotation : Material.Numbers(key, v, 1, 3, "1 or 3 numbers");
							if (to.Rotation.Length == 1) to.Rotation = new[] { 0, to.Rotation[0], 0 };
							else if (to.Rotation.Length == 2) throw new MaterialError(key, "'rotation' needs 1 or 3 numbers, got 2 values");
							break;
						case "density": to.Density = One(-100, 100, none.Density); break;
						case "color": to.Color = Three(none.Color); break;
						case "softness": to.Softness = One(0, 1, none.Softness); break;
						case "noise": to.Noise = One(0, 1, none.Noise); break;
						case "noiseSize": to.NoiseSize = One(0.01, 1e4, none.NoiseSize); break;
						case "wind": to.Wind = Three(none.Wind); break;
						case "visible": to.Visible = v is not false; break;
						default: throw new MaterialError(key, $"unknown key '{key}'" + MaterialKeys.Hint(key, s_keys));
					}
				}
			} catch (MaterialError e) { throw new ArgumentException($"{call}: {e.Message}"); }
			Now = to;
			Place();
			return this;
		}

		// pitch, yaw and roll as for the camera
		private void Place() {
			double Half(int i) => Math.Max(Math.Abs(Now.Size[i]) / 2, 1e-4);
			double hx = Half(0), hy = Half(1), hz = Half(2);
			Reach = Now.Ball ? Math.Max(hx, Math.Max(hy, hz)) : Math.Sqrt(hx * hx + hy * hy + hz * hz);
			var (sp, cp) = Math.SinCos(Now.Rotation[0] * Math.PI / 180); var (sy, cy) = Math.SinCos(Now.Rotation[1] * Math.PI / 180); var (sr, cr) = Math.SinCos(Now.Rotation[2] * Math.PI / 180);
			double ux = -sy * sp, uy = cp, uz = -cy * sp;
			void Row(int at, double x, double y, double z, double half) {
				Rows[at] = x / half; Rows[at + 1] = y / half; Rows[at + 2] = z / half;
				Rows[at + 3] = -(x * Now.Position[0] + y * Now.Position[1] + z * Now.Position[2]) / half;
			}
			Row(0, cy * cr + ux * sr, uy * sr, -sy * cr + uz * sr, hx);
			Row(4, ux * cr - cy * sr, uy * cr, uz * cr + sy * sr, hy);
			Row(8, sy * cp, sp, cy * cp, hz);
		}
	}

	// fog with light in it
	public partial class Lua3DScene {
		internal VolumeFog? _volume;
		internal readonly List<FogVolume> _fogVolumes = new();
		private readonly AirFog _volumeAir = new();

		/// <summary>Fog lit by the sun and the lamps, in place of SetHeightFog. Keys not named keep their value; nil or false: off.</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public void SetVolumetricFog(object? values) {
			if (values is null or false) { _volume = null; return; }
			var a = _volume != null ? _volume with { } : new VolumeFog();
			try {
				if (values is not true) foreach (var (key, v) in Material.Values("SetVolumetricFog", values)) {
					double One(double least, double most) => Math.Clamp(Material.Numbers(key, v, 1, 1, "a number")[0], least, most);
					double Factor() => v is bool on ? (on ? 1 : 0) : One(0, 1000);
					double[] Three() => Material.Numbers(key, v, 3, 3, "3 numbers");
					switch (key) {
						case "density": a.Density = One(0, 100); break;
						case "y": a.Y = One(-1e6, 1e6); break;
						case "height": a.Height = One(0.01, 1e6); break;
						case "start": a.Start = One(0, 1e6); break;
						case "color": a.Color = v is null or false ? new double[] { 1, 1, 1 } : Three(); break;
						case "anisotropy": a.Anisotropy = One(-0.9, 0.9); break;
						case "distance": a.Distance = One(1, 1e5); break;
						case "sun": a.Sun = Factor(); break;
						case "ambient": a.Ambient = Factor(); break;
						case "lamps": a.Lamps = Factor(); break;
						case "sky": a.Sky = One(0, 1); break;
						case "noise": a.Noise = One(0, 1); break;
						case "noiseSize": a.NoiseSize = One(0.01, 1e4); break;
						case "wind": a.Wind = v is null or false ? new double[] { 0, 0, 0 } : Three(); break;
						case "history": a.History = One(0, 0.98); break;
						default: throw new MaterialError(key, $"unknown key '{key}'" + MaterialKeys.Hint(key, VolumeFog.Keys));
					}
				}
			} catch (MaterialError e) { throw new ArgumentException($"SetVolumetricFog: {e.Message}"); }
			_volume = a;
		}

		/// <summary>A box or ball of fog. It shows while SetVolumetricFog is on.</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public FogVolume CreateFogVolume(object? values) {
			var volume = new FogVolume(_disposedValue ? null : this);
			volume.Apply("CreateFogVolume", Material.Values("CreateFogVolume", values));
			if (!_disposedValue) _fogVolumes.Add(volume);
			return volume;
		}
		internal void DropFogVolume(FogVolume volume) => _fogVolumes.Remove(volume);
		private void ClearFogVolumes() { foreach (var v in _fogVolumes) v.Detach(); _fogVolumes.Clear(); }

		internal bool HasAir => _air != null || _volume != null;
		/// <summary>The analytic fog: SetHeightFog, or the same fog as SetVolumetricFog without shadows and lamps.</summary>
		internal AirFog? Air => _volume == null ? _air : VolumeAir(_volume);

		private AirFog VolumeAir(VolumeFog v) {
			var a = _volumeAir;
			bool linear = _linearLight || (GpuRasterizer.TestColor & 2) != 0;
			(a.Density, a.Y, a.Height, a.Start, a.Sky) = (v.Density, v.Y, v.Height, v.Start, v.Sky);
			a.Color ??= new double[3];
			var glow = a.SunColor ?? new double[3];
			double share = _useLights ? SunShare : 0, most = 0;
			a.SunColor = null; a.Sun = 0;
			for (int i = 0; i < 3; i++) {
				double amb = i == 0 ? _ambR : i == 1 ? _ambG : _ambB, sun = (i == 0 ? _sunR : i == 1 ? _sunG : _sunB) * share, tint = LightConvert.ToLinear(v.Color[i]);
				double all = !_useLights ? 1 : linear ? amb : LightConvert.ToLinear(amb), beam = 0.25 * v.Sun * (linear ? sun : LightConvert.Sun(amb, sun));
				double At(double cos) => tint * (all * v.Ambient + beam * v.Phase(cos));
				double Shown(double c) => linear ? c : LightConvert.ToDisplay(c);
				a.Color[i] = LightConvert.ToDisplay(At(0)); glow[i] = LightConvert.ToDisplay(At(1));
				double rise = Shown(At(1)) - Shown(At(0));
				if (Math.Abs(rise) <= Math.Abs(most) || Math.Abs(rise) < 1e-4) continue;
				most = rise;
				a.SunPower = Math.Clamp(Math.Log(Math.Clamp((Shown(At(0.8)) - Shown(At(0))) / rise, 1e-6, 0.98)) / Math.Log(0.8), 0.1, 1000);
			}
			if (most != 0) { a.SunColor = glow; a.Sun = 1; }
			return a;
		}
	}
}
