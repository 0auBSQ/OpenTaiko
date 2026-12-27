using System;
using System.Globalization;
using System.Numerics;

namespace OpenTaiko {
	internal enum EnvFrom { Image, Gradient, Sky, Scene }

	// what the environment shows; another value is a new picture
	internal readonly record struct EnvSource(EnvFrom From, int Texture, int Size, bool Fixed, double X, double Y, double Z, Vector3 Top, Vector3 Horizon, Vector3 Bottom);

	internal readonly record struct EnvBox(Vector3 Min, Vector3 Max);

	internal sealed record EnvSettings(EnvSource Source) {
		internal double Strength { get; init; } = 1;
		internal double Diffuse { get; init; } = 1;
		internal double Rotation { get; init; }   // degrees
		internal double Refresh { get; init; }    // seconds, 0 = once, -1 = auto
		internal EnvBox? Box { get; init; }       // walls of the room the picture shows
	}

	// environment light of materials
	public partial class Lua3DScene {
		internal EnvSettings? _environment;
		internal int _envSourceRev, _envRefreshRev;

		private static readonly string[] EnvNames = { "image", "gradient", "sky", "scene" };
		private static readonly string[] EnvKeys = { "from", "texture", "position", "top", "horizon", "bottom", "strength", "diffuse", "rotation", "refresh", "size", "box" };

		/// <summary>Light materials from a picture of the surroundings, nil = off. from: "image" (texture), "gradient"
		/// (top, horizon, bottom), "sky" or "scene" (position, box = the room around it: x, y, z of two corners). A table without from changes only the values it names;
		/// strength, diffuse, rotation and refresh are free to change every frame.</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public void SetEnvironment(object? options) {
			if (_disposedValue) return;
			var next = options == null ? null : ReadEnvironment(options);
			if (next?.Source != _environment?.Source) _envSourceRev++;
			if (next != _environment) RtEdit();
			_environment = next;
		}

		/// <summary>Make the environment's picture again, a part each frame.</summary>
		public void RefreshEnvironment() => _envRefreshRev++;

		private EnvSettings ReadEnvironment(object options) {
			const string call = "SetEnvironment";
			var given = new System.Collections.Generic.Dictionary<string, object?>();
			foreach (var (key, value) in Material.Values(call, options)) {
				if (Array.IndexOf(EnvKeys, key) < 0) throw new ArgumentException($"{call}: unknown key '{key}'");
				given[key] = value;
			}
			ArgumentException Wrong(string key, string want) => new($"{call}: '{key}' must be {want}");
			double Plain(string key, object? value, string want) {
				double v = value switch { double d => d, long l => l, int i => i, _ => throw Wrong(key, want) };
				return double.IsFinite(v) ? v : throw Wrong(key, want);
			}
			double Number(string key, double other, double min, double max) {
				if (!given.TryGetValue(key, out var value)) return other;
				string want = string.Create(CultureInfo.InvariantCulture, $"a number from {min} to {max}");
				double v = Plain(key, value, want);
				return v >= min && v <= max ? v : throw Wrong(key, want);
			}
			double[]? Three(string key) {
				if (!given.TryGetValue(key, out var value)) return null;
				if (value is not object?[] { Length: 3 } list) throw Wrong(key, "3 numbers");
				return Array.ConvertAll(list, v => Plain(key, v, "3 numbers"));
			}
			Vector3? Color(string key) => Three(key) is { } c ? Vector3.Max(new((float)c[0], (float)c[1], (float)c[2]), Vector3.Zero) : null;

			EnvSettings old;
			if (given.TryGetValue("from", out var name)) {
				int from = Array.IndexOf(EnvNames, name as string);
				if (from < 0) throw Wrong("from", "'image', 'gradient', 'sky' or 'scene'");
				old = new(new EnvSource((EnvFrom)from, -1, 512, false, 0, 0, 0, Vector3.One, Vector3.One, Vector3.One));
			} else old = _environment ?? throw new ArgumentException($"{call}: 'from' is missing");

			var s = old.Source;
			s = s with { Texture = (int)Number("texture", s.Texture, 0, int.MaxValue), Horizon = Color("horizon") ?? s.Horizon };
			// one given colour is the whole gradient
			bool fresh = given.ContainsKey("from");
			s = s with { Top = Color("top") ?? (fresh ? s.Horizon : s.Top), Bottom = Color("bottom") ?? (fresh ? s.Horizon : s.Bottom) };
			if (s.From == EnvFrom.Image && s.Texture < 0) throw new ArgumentException($"{call}: 'image' needs 'texture'");
			if (s.From == EnvFrom.Gradient && fresh && !given.ContainsKey("horizon")) throw new ArgumentException($"{call}: 'gradient' needs 'horizon'");
			if (Three("position") is { } p) s = s with { Fixed = true, X = p[0], Y = p[1], Z = p[2] };
			int size = (int)Number("size", s.Size, 256, 512);
			if (size != 256 && size != 512) throw Wrong("size", "256 or 512");
			if (TextureLimit() <= 512) size = 256;   // low quality
			double refresh = !given.TryGetValue("refresh", out var again) ? old.Refresh : again switch {
				"once" => 0, "auto" => -1,
				double or long or int when Plain("refresh", again, "") is > 0 and var seconds => seconds,
				_ => throw Wrong("refresh", "'once', 'auto' or seconds above 0"),
			};
			EnvBox? box = old.Box;
			if (given.TryGetValue("box", out var walls)) {
				const string six = "6 numbers, the lower corner first";
				if (s.From != EnvFrom.Scene) throw new ArgumentException($"{call}: 'box' needs from = 'scene'");
				if (walls is not object?[] { Length: 6 } list) throw Wrong("box", six);
				var n = Array.ConvertAll(list, v => (float)Plain("box", v, six));
				if (!(n[0] < n[3] && n[1] < n[4] && n[2] < n[5])) throw Wrong("box", six);
				box = new(new(n[0], n[1], n[2]), new(n[3], n[4], n[5]));
			}
			return old with {
				Box = box,
				Source = s with { Size = size }, Refresh = refresh,
				Strength = Number("strength", old.Strength, 0, 10000), Diffuse = Number("diffuse", old.Diffuse, 0, 1), Rotation = Number("rotation", old.Rotation, -1e6, 1e6),
			};
		}

		// ── the six views of a capture ──
		internal readonly record struct EnvFace(Vector3 R, Vector3 U, Vector3 F);   // right, up, forward
		internal static readonly EnvFace[] EnvFaces = {
			new(new(0, 0, -1), new(0, 1, 0), new(1, 0, 0)), new(new(0, 0, 1), new(0, 1, 0), new(-1, 0, 0)),
			new(new(1, 0, 0), new(0, 0, -1), new(0, 1, 0)), new(new(1, 0, 0), new(0, 0, 1), new(0, -1, 0)),
			new(new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)), new(new(-1, 0, 0), new(0, 1, 0), new(0, 0, -1)),
		};

		/// <summary>Runs draw with a square 90 degree camera along face 0 to 5, as a mirror pass.</summary>
		internal void DrawFace(int face, int size, double x, double y, double z, Action draw) {
			var cam = SaveCamera();
			int rtRev = _rtRevision; double ortho = _orthoHeight;
			var (r, u, f) = EnvFaces[face];
			_w = _h = size;
			_camX = x; _camY = y; _camZ = z;
			_orthoHeight = 0; _fov = 90; _scale = size * 0.5;
			_yaw = Math.Atan2(f.X, f.Z) * 180 / Math.PI; _pitch = f.Y * 90;
			_Rx = r.X; _Ry = r.Y; _Rz = r.Z; _Ux = u.X; _Uy = u.Y; _Uz = u.Z; _Fx = f.X; _Fy = f.Y; _Fz = f.Z;
			_Lx = r.X; _Ly = r.Y; _Lz = r.Z;
			_rttPass = true;
			try { draw(); }
			finally {
				_rttPass = false;
				RestoreCamera(cam); _orthoHeight = ortho;
				_rtRevision = rtRev;
			}
		}
	}
}
