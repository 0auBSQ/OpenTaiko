using System;
using System.Collections.Generic;

namespace OpenTaiko {
	/// <summary>Values of an emitter. Tables have <see cref="STEPS"/> + 1 rows over the life.</summary>
	internal sealed record EmitterSpec {
		internal const int STEPS = 32, MAX_POINTS = 32, MOST = 20000;
		internal static readonly string[] Keys = {
			"position", "direction", "spread", "shape", "area", "space", "rate", "bursts", "duration", "prewarm", "max", "share", "seed", "visible",
			"life", "speed", "size", "turn", "spin", "gravity", "drag", "wind", "color", "color2", "alpha", "glow", "lit", "blend",
			"sizeOver", "alphaOver", "speedOver", "colorOver", "sprite", "frames", "frameRate", "frameStart", "frameBlend", "soft", "stretch", "trail", "collide",
		};
		internal double[] Direction = { 0, 1, 0 }, Area = { 0, 0, 0 }, Wind = { 0, 0, 0 };
		internal double Spread = 15, Rate, Duration, Prewarm, Share = 1, Gravity, Drag;
		internal string Shape = "point";
		internal bool Local, Visible = true, Lit, Add, RandomFrame, FrameBlend;
		internal double[][] Bursts = Array.Empty<double[]>();   // time, count, every, times
		internal int Max = 1000, Seed = 1, Sprite = -1, Columns = 1, Rows = 1, Frames = 1;
		internal double[] Life = { 1, 1 }, Speed = { 1, 1 }, Size = { 0.2, 0.2 }, Turn = { 0, 0 }, Spin = { 0, 0 };
		internal double[] Color = { 1, 1, 1 }; internal double[]? Color2;
		internal float Alpha = 1, Glow = 1, FrameRate, Soft, Stretch;
		internal float[]? SizeOver, SpeedOver, ColorOver;       // null: 1. ColorOver: rgba rows
		internal float[] AlphaOver = Curve("alphaOver", new object?[] { 1.0, 0.0 })!;
		internal float TrailTime, TrailWidth = 1; internal int TrailPoints = 12, TrailSprite = -1;
		internal EmitterFloor? Floor;

		private static double Number(string key, object? v, double least, double most) => Math.Clamp(Material.Numbers(key, v, 1, 1, "a number")[0], least, most);
		private static double[] Three(string key, object? v) => Material.Numbers(key, v, 3, 3, "3 numbers");
		private static double[] Range(string key, object? v, double least, double most) {
			var n = Material.Numbers(key, v, 1, 2, "a number or {least, most}");
			double a = Math.Clamp(n[0], least, most), b = Math.Clamp(n[^1], least, most);
			return new[] { a, b };
		}
		private static bool Flag(string key, object? v) => v as bool? ?? throw new MaterialError(key, $"'{key}' needs true or false, got {Material.What(v)}");
		private static string Word(string key, object? v, params string[] known) =>
			v is string s && Array.IndexOf(known, s) >= 0 ? s : throw new MaterialError(key, $"'{key}' needs one of {string.Join(", ", known)}");
		private static object?[] Items(string key, object? v, string want) => v as object?[] ?? throw new MaterialError(key, $"'{key}' needs {want}, got {Material.What(v)}");
		private static double Of(string key, Dictionary<string, object?> t, string name, double def, double least, double most) =>
			t.TryGetValue(name, out var v) && v != null ? Number(key + "." + name, v, least, most) : def;
		private static void Known(string key, Dictionary<string, object?> t, params string[] names) {
			foreach (string name in t.Keys) if (Array.IndexOf(names, name) < 0) throw new MaterialError(key, $"'{key}': unknown key '{name}'" + MaterialKeys.Hint(name, names));
		}

		/// <summary>A list of numbers evenly over the life, or of {time 0-1, values...}. Rows of <paramref name="width"/> floats.</summary>
		private static float[]? Table(string key, object? value, int width, int most) {
			if (value == null) return null;
			string want = width == 1 ? "a list of numbers or of {time, value}" : "a list of {time, r, g, b, a}";
			var list = value is double or long or int or float ? new[] { value } : Items(key, value, want);
			var at = new double[list.Length]; var rows = new double[list.Length][];
			for (int i = 0; i < list.Length; i++) {
				if (list[i] is object?[]) {
					var n = Material.Numbers(key, list[i], most, width + 1, want);
					at[i] = Math.Clamp(n[0], 0, 1);
					if (i > 0 && at[i] < at[i - 1]) throw new MaterialError(key, $"'{key}': the times have to rise");
					rows[i] = new double[width];
					for (int k = 0; k < width; k++) rows[i][k] = k + 1 < n.Length ? n[k + 1] : 1;
				} else if (width == 1) {
					at[i] = list.Length == 1 ? 0 : i / (list.Length - 1.0);
					rows[i] = Material.Numbers(key, list[i], 1, 1, want);
				} else throw new MaterialError(key, $"'{key}' needs {want}");
			}
			if (Array.Exists(rows, r => r.Length == 0) || at.Length == 0) throw new MaterialError(key, $"'{key}' needs {want}");
			var table = new float[(STEPS + 1) * width];
			for (int s = 0, i = 0; s <= STEPS; s++) {
				double t = s / (double)STEPS;
				while (i + 1 < at.Length && at[i + 1] < t) i++;
				int j = Math.Min(i + 1, at.Length - 1);
				double f = t <= at[i] || at[j] <= at[i] ? (t > at[i] ? 1 : 0) : Math.Min((t - at[i]) / (at[j] - at[i]), 1);
				for (int k = 0; k < width; k++) table[s * width + k] = (float)(rows[i][k] + (rows[j][k] - rows[i][k]) * f);
			}
			return table;
		}
		private static float[]? Curve(string key, object? value) => Table(key, value, 1, 2);

		/// <summary>One key. null: back to the default <paramref name="def"/> has.</summary>
		internal void Set(string key, object? v, EmitterSpec def) {
			switch (key) {
				case "direction":
					var d = v == null ? def.Direction : Three(key, v);
					double l = Math.Sqrt(d[0] * d[0] + d[1] * d[1] + d[2] * d[2]);
					if (!(l > 1e-9)) throw new MaterialError(key, "'direction' has no length");
					Direction = new[] { d[0] / l, d[1] / l, d[2] / l }; break;
				case "spread": Spread = v == null ? def.Spread : Number(key, v, 0, 180); break;
				case "shape": Shape = v == null ? def.Shape : Word(key, v, "point", "sphere", "ring", "box"); break;
				case "area":
					if (v == null) { Area = def.Area; break; }
					var area = Material.Numbers(key, v, 1, 3, "a radius or 3 numbers");
					Area = area.Length == 3 ? area : new[] { area[0], area[^1], area[0] }; break;
				case "space": Local = v != null && Word(key, v, "world", "local") == "local"; break;
				case "rate": Rate = v == null ? def.Rate : Number(key, v, 0, 100000); break;
				case "bursts":
					if (v == null) { Bursts = def.Bursts; break; }
					var list = Items(key, v, "a list of {time, count, every, times}");
					if (list.Length > 0 && list[0] is not object?[]) list = new object?[] { list };
					Bursts = Array.ConvertAll(list, one => {
						var n = Material.Numbers(key, one, 2, 4, "{time, count, every, times}");
						return new[] { Math.Max(n[0], 0), Math.Clamp(n[1], 0, MOST), n.Length > 2 ? Math.Max(n[2], 0) : 0, n.Length > 3 ? Math.Max(Math.Floor(n[3]), 0) : 0 };
					}); break;
				case "duration": Duration = v == null ? def.Duration : Number(key, v, 0, 1e6); break;
				case "prewarm": Prewarm = v == null ? def.Prewarm : Number(key, v, 0, 60); break;
				case "max": Max = v == null ? def.Max : (int)Number(key, v, 1, MOST); break;
				case "share": Share = v == null ? def.Share : Number(key, v, 0, 100); break;
				case "seed": Seed = v == null ? def.Seed : (int)Number(key, v, 0, int.MaxValue); break;
				case "visible": Visible = v == null || Flag(key, v); break;
				case "life": Life = v == null ? def.Life : Range(key, v, 0.01, 1000); break;
				case "speed": Speed = v == null ? def.Speed : Range(key, v, -10000, 10000); break;
				case "size": Size = v == null ? def.Size : Range(key, v, 0, 10000); break;
				case "turn": Turn = v == null ? def.Turn : Range(key, v, -36000, 36000); break;
				case "spin": Spin = v == null ? def.Spin : Range(key, v, -36000, 36000); break;
				case "gravity": Gravity = v == null ? def.Gravity : Number(key, v, -10000, 10000); break;
				case "drag": Drag = v == null ? def.Drag : Number(key, v, 0, 1000); break;
				case "wind": Wind = v == null ? def.Wind : Three(key, v); break;
				case "color": Color = v == null ? def.Color : Three(key, v); break;
				case "color2": Color2 = v == null ? null : Three(key, v); break;
				case "alpha": Alpha = v == null ? def.Alpha : (float)Number(key, v, 0, 1); break;
				case "glow": Glow = v == null ? def.Glow : (float)Number(key, v, 0, 1000); break;
				case "lit": Lit = v != null && Flag(key, v); break;
				case "blend": Add = v != null && Word(key, v, "alpha", "add") == "add"; break;
				case "sizeOver": SizeOver = Curve(key, v); break;
				case "alphaOver": AlphaOver = Curve(key, v) ?? def.AlphaOver; break;
				case "speedOver": SpeedOver = Curve(key, v); break;
				case "colorOver": ColorOver = Table(key, v, 4, 4); break;
				case "sprite": Sprite = v == null ? -1 : (int)Number(key, v, -1, int.MaxValue); break;
				case "frames":
					if (v == null) { Columns = Rows = Frames = 1; break; }
					var g = Material.Numbers(key, v, 2, 3, "{columns, rows, count}");
					Columns = (int)Math.Clamp(g[0], 1, 64); Rows = (int)Math.Clamp(g[1], 1, 64);
					Frames = g.Length > 2 ? (int)Math.Clamp(g[2], 1, Columns * Rows) : Columns * Rows; break;
				case "frameRate": FrameRate = v == null ? 0 : (float)Number(key, v, 0, 1000); break;
				case "frameStart": RandomFrame = v != null && Word(key, v, "first", "random") == "random"; break;
				case "frameBlend": FrameBlend = v != null && Flag(key, v); break;
				case "soft": Soft = v == null ? 0 : (float)Number(key, v, 0, 1000); break;
				case "stretch": Stretch = v == null ? 0 : (float)Number(key, v, 0, 100); break;
				case "trail":
					if (v is null or false) { TrailTime = 0; break; }
					if (v is not Dictionary<string, object?> t) { TrailTime = (float)Number(key, v, 0, 60); break; }
					Known(key, t, "time", "width", "points", "sprite");
					TrailTime = (float)Of(key, t, "time", 0.3, 0, 60); TrailWidth = (float)Of(key, t, "width", 1, 0, 100);
					TrailPoints = (int)Of(key, t, "points", 12, 2, MAX_POINTS); TrailSprite = (int)Of(key, t, "sprite", -1, -1, int.MaxValue); break;
				case "collide": Floor = v is null or false ? null : EmitterFloor.Of(key, v); break;
				default: throw new MaterialError(key, $"unknown key '{key}'" + MaterialKeys.Hint(key, Keys));
			}
		}

		/// <summary>What particles bounce on: a plane, or a height map over a rectangle.</summary>
		internal sealed class EmitterFloor {
			internal double Nx, Ny = 1, Nz, D;
			internal LuaHeightfield? Map; internal double X, Y, Z, Cell = 1, Scale = 1;
			internal float Bounce, Friction, Radius; internal bool Die;

			internal static EmitterFloor Of(string key, object? v) {
				if (v is not Dictionary<string, object?> t) throw new MaterialError(key, $"'{key}' needs a table with names, got {Material.What(v)}");
				Known(key, t, "y", "plane", "heights", "x", "z", "cell", "scale", "bounce", "friction", "radius", "die");
				var f = new EmitterFloor {
					Bounce = (float)EmitterSpec.Of(key, t, "bounce", 0.4, 0, 1), Friction = (float)EmitterSpec.Of(key, t, "friction", 0.2, 0, 1), Radius = (float)EmitterSpec.Of(key, t, "radius", 0, 0, 100),
					Y = EmitterSpec.Of(key, t, "y", 0, -1e6, 1e6), Die = t.TryGetValue("die", out var die) && die != null && Flag(key + ".die", die),
				};
				f.D = f.Y;
				if (t.TryGetValue("heights", out var map) && map != null) {
					f.Map = map as LuaHeightfield ?? throw new MaterialError(key, $"'{key}.heights' needs a height map of HEIGHTMAP");
					f.X = EmitterSpec.Of(key, t, "x", 0, -1e6, 1e6); f.Z = EmitterSpec.Of(key, t, "z", 0, -1e6, 1e6);
					f.Cell = EmitterSpec.Of(key, t, "cell", 1, 1e-3, 1e6); f.Scale = EmitterSpec.Of(key, t, "scale", 1, -1e6, 1e6);
				} else if (t.TryGetValue("plane", out var plane) && plane != null) {
					var n = Material.Numbers(key, plane, 4, 4, "a plane of 4 numbers {x, y, z, distance}");
					double l = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]);
					if (!(l > 1e-9)) throw new MaterialError(key, $"'{key}.plane' has no direction");
					(f.Nx, f.Ny, f.Nz, f.D) = (n[0] / l, n[1] / l, n[2] / l, n[3] / l);
				}
				return f;
			}
			private double HeightAt(double x, double z) => Y + Map!.Sample((x - X) / Cell, (z - Z) / Cell) * Scale;

			/// <summary>How far a point lies over it, and which way is up there. Beside the map there is nothing.</summary>
			internal double Over(double x, double y, double z, out double nx, out double ny, out double nz) {
				(nx, ny, nz) = (Nx, Ny, Nz);
				if (Map == null) return x * Nx + y * Ny + z * Nz - D;
				double u = (x - X) / Cell, v = (z - Z) / Cell;
				if (u < 0 || v < 0 || u > Map.W() - 1 || v > Map.H() - 1) return double.MaxValue;
				double over = y - HeightAt(x, z);
				if (over >= Radius) return over;
				double e = Cell * 0.5, dx = (HeightAt(x + e, z) - HeightAt(x - e, z)) / Cell, dz = (HeightAt(x, z + e) - HeightAt(x, z - e)) / Cell;
				double l = Math.Sqrt(dx * dx + dz * dz + 1);
				nx = -dx / l; ny = 1 / l; nz = -dz / l;
				return over * ny;
			}
		}
	}

	internal struct EmitterParticle {
		public float X, Y, Z, VX, VY, VZ, Age, Life, Size, Turn, Spin, R, G, B, Frame;
		public float Clock;        // since the last trail point
		public byte Head, Points;  // newest trail point, how many there are
	}

	/// <summary>An emitter of CreateEmitter. It moves on with Update, or UpdateEmitters of the scene.</summary>
	public sealed class Emitter : IDisposable {
		private const double STEP = 1 / 30.0;
		private static readonly Dictionary<string, double> s_most = new() { ["low"] = 300, ["medium"] = 600, ["high"] = 1000, ["ultra"] = 2000 };
		private static EmitterSpec Defaults() {
			string quality = Lua3DSceneFunc.Quality();
			return new EmitterSpec { Max = (int)s_most.GetValueOrDefault(quality, 1000), Share = quality == "low" ? 0.5 : quality == "medium" ? 0.75 : 1 };
		}

		private Lua3DScene? _scene;
		internal EmitterSpec Spec;
		internal EmitterParticle[] Parts = Array.Empty<EmitterParticle>();
		internal float[] Trails = Array.Empty<float>();   // xyz, Spec.TrailPoints a particle
		internal double X, Y, Z;
		private double _fromX, _fromY, _fromZ;
		private double _clock, _owed;
		private bool _running = true, _placed;
		private uint _random;

		/// <summary>Live particles.</summary>
		public int Count { get; private set; }
		/// <summary>Whether more particles will come.</summary>
		public bool Running {
			get {
				if (!_running || _scene == null || Spec.Duration > 0 && _clock >= Spec.Duration) return false;
				if (Spec.Rate > 0) return true;
				foreach (var b in Spec.Bursts) if (b[1] > 0 && (_clock <= b[0] || b[2] > 0 && (b[3] == 0 || _clock <= b[0] + b[2] * (b[3] - 1)))) return true;
				return false;
			}
		}

		internal Emitter(Lua3DScene? scene) { _scene = scene; Spec = Defaults(); }

		/// <summary>One value. nil: back to the default.</summary>
		public Emitter Set(string key, object? value) => Apply("Set", new[] { new KeyValuePair<string, object?>(key ?? "nil", Material.Plain(value)) });
		/// <summary>Several values, all or none.</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public Emitter Set(object values) => Apply("Set", Material.Values("Set", values));

		internal Emitter Apply(string call, IEnumerable<KeyValuePair<string, object?>> values) {
			var spec = Spec with { };
			var place = (X, Y, Z);
			try {
				EmitterSpec? def = null;
				foreach (var (key, v) in values) {
					if (key != "position") { spec.Set(key, v, def ??= Defaults()); continue; }
					var p = v == null ? new double[3] : Material.Numbers(key, v, 3, 3, "3 numbers");
					place = (p[0], p[1], p[2]);
				}
			} catch (MaterialError e) { throw new ArgumentException($"{call}: {e.Message}"); }
			bool seed = spec.Seed != Spec.Seed || _random == 0;
			if (spec.TrailTime > 0 && spec.TrailPoints != Spec.TrailPoints || Spec.TrailTime <= 0 && spec.TrailTime > 0) {
				for (int i = 0; i < Count; i++) Parts[i].Points = 0;
				Trails = new float[Parts.Length * spec.TrailPoints * 3];
			} else if (spec.TrailTime <= 0) Trails = Array.Empty<float>();
			Spec = spec;
			(X, Y, Z) = place;
			if (seed) _random = (uint)Spec.Seed * 2654435761u | 1;
			if (Count > Spec.Max) Count = Spec.Max;
			return this;
		}

		/// <summary>The place, without a table.</summary>
		public void MoveTo(double x, double y, double z) {
			if (double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(z)) (X, Y, Z) = (x, y, z);
		}
		/// <summary>From the beginning: clock, bursts, prewarm. Live particles stay.</summary>
		public void Start() { _running = true; _clock = _owed = 0; _placed = false; Warm(); }
		/// <summary>No new particles. The live ones go on.</summary>
		public void Stop() { _running = false; }
		/// <summary>Removes the live particles.</summary>
		public void Clear() { Count = 0; }
		/// <summary>Particles at once, times the share.</summary>
		public void Emit(int count) {
			if (_scene == null) return;
			Emit(Math.Clamp(count, 0, EmitterSpec.MOST) * Spec.Share, X, Y, Z, X, Y, Z, 0);
		}
		/// <summary>Takes the emitter and its particles away.</summary>
		public void Dispose() { _scene?.DropEmitter(this); Detach(); }
		internal void Detach() { _scene = null; Count = 0; Parts = Array.Empty<EmitterParticle>(); Trails = Array.Empty<float>(); }

		internal void Warm() { if (Spec.Prewarm > 0) for (double t = 0; t < Spec.Prewarm - 1e-9; t += STEP) Update(Math.Min(STEP, Spec.Prewarm - t)); }

		/// <summary>Moves on by dt seconds, at most one.</summary>
		public void Update(double dt) {
			if (_scene == null || !(dt > 0)) return;
			dt = Math.Min(dt, 1);
			if (!_placed) { _placed = true; (_fromX, _fromY, _fromZ) = (X, Y, Z); }
			int steps = Math.Max((int)Math.Ceiling(dt / STEP - 1e-6), 1);
			double h = dt / steps, dx = X - _fromX, dy = Y - _fromY, dz = Z - _fromZ;
			for (int k = 0; k < steps; k++) {
				double a = k / (double)steps, b = (k + 1) / (double)steps;
				Move((float)h);
				if (_running) Born(h, _fromX + dx * a, _fromY + dy * a, _fromZ + dz * a, _fromX + dx * b, _fromY + dy * b, _fromZ + dz * b);
			}
			(_fromX, _fromY, _fromZ) = (X, Y, Z);
		}

		private void Born(double dt, double x0, double y0, double z0, double x1, double y1, double z1) {
			var s = Spec;
			double from = _clock, to = from + dt;
			_clock = to;
			if (s.Duration > 0) { if (from >= s.Duration) return; to = Math.Min(to, s.Duration); }
			if (s.Rate > 0) {
				_owed += s.Rate * s.Share * (to - from);
				double n = Math.Floor(_owed);
				_owed -= n;
				Emit(n, x0, y0, z0, x1, y1, z1, dt);
			}
			foreach (var b in s.Bursts) {
				// firings in [from, to)
				double first = b[0], every = b[2];
				if (every <= 0) { if (first >= from && first < to) Emit(b[1] * s.Share, x1, y1, z1, x1, y1, z1, 0); continue; }
				double k0 = Math.Max(Math.Ceiling((from - first) / every), 0), k1 = Math.Ceiling((to - first) / every);
				if (b[3] > 0) k1 = Math.Min(k1, b[3]);
				for (double k = k0; k < k1 && Count < s.Max; k++) Emit(b[1] * s.Share, x1, y1, z1, x1, y1, z1, 0);
			}
		}

		private float Random() {
			_random ^= _random << 13; _random ^= _random >> 17; _random ^= _random << 5;
			return (_random >> 8) * (1f / 16777216);
		}
		private float Between(double[] range) => (float)(range[0] + (range[1] - range[0]) * Random());

		// spread over the way of the emitter; dt: how old the oldest can be
		private void Emit(double count, double x0, double y0, double z0, double x1, double y1, double z1, double dt) {
			var s = Spec;
			int n = (int)count;
			if (Random() < count - n) n++;
			n = Math.Min(n, s.Max - Count);
			if (n <= 0) return;
			Room(Count + n);
			// two directions across the main one
			double dx = s.Direction[0], dy = s.Direction[1], dz = s.Direction[2];
			double ax = Math.Abs(dy) < 0.9 ? -dz : 0, ay = Math.Abs(dy) < 0.9 ? 0 : dz, az = Math.Abs(dy) < 0.9 ? dx : -dy;
			double al = 1 / Math.Sqrt(ax * ax + ay * ay + az * az); ax *= al; ay *= al; az *= al;
			double bx = dy * az - dz * ay, by = dz * ax - dx * az, bz = dx * ay - dy * ax;
			double least = Math.Cos(s.Spread * Math.PI / 180);
			for (int i = 0; i < n; i++) {
				double way = dt > 0 ? (i + Random()) / n : 1;
				double px = x0 + (x1 - x0) * way, py = y0 + (y1 - y0) * way, pz = z0 + (z1 - z0) * way;
				if (s.Local) px = py = pz = 0;
				if (s.Shape == "box") { px += (Random() - 0.5) * s.Area[0]; py += (Random() - 0.5) * s.Area[1]; pz += (Random() - 0.5) * s.Area[2]; }
				else if (s.Shape != "point") {
					bool ring = s.Shape == "ring";
					double turn = Random() * Math.PI * 2, h = ring ? 0 : Random() * 2 - 1, r = Math.Sqrt(1 - h * h), inside = ring ? 1 : Math.Cbrt(Random());
					r *= inside; h *= inside;
					px += Math.Cos(turn) * r * s.Area[0]; py += h * s.Area[1]; pz += Math.Sin(turn) * r * s.Area[2];
				}
				double c = least + (1 - least) * Random(), q = Math.Sqrt(Math.Max(1 - c * c, 0)), around = Random() * Math.PI * 2, u = q * Math.Cos(around), v = q * Math.Sin(around);
				float speed = Between(s.Speed), tint = s.Color2 != null ? Random() : 0;
				ref var p = ref Parts[Count++];
				p = new EmitterParticle {
					VX = (float)(dx * c + ax * u + bx * v) * speed, VY = (float)(dy * c + ay * u + by * v) * speed, VZ = (float)(dz * c + az * u + bz * v) * speed,
					Life = Between(s.Life), Size = Between(s.Size), Turn = Between(s.Turn) * (MathF.PI / 180), Spin = Between(s.Spin) * (MathF.PI / 180),
					R = Tint(s, 0, tint), G = Tint(s, 1, tint), B = Tint(s, 2, tint), Frame = s.RandomFrame ? MathF.Floor(Random() * s.Frames) : 0,
				};
				p.Age = Math.Min((float)((1 - way) * dt), p.Life * 0.99f);
				p.X = (float)px + p.VX * p.Age; p.Y = (float)py + p.VY * p.Age; p.Z = (float)pz + p.VZ * p.Age;
			}
		}
		private static float Tint(EmitterSpec s, int i, float t) => (float)(s.Color2 == null ? s.Color[i] : s.Color[i] + (s.Color2[i] - s.Color[i]) * t);

		private void Room(int count) {
			if (Parts.Length < count) Array.Resize(ref Parts, Math.Min(Math.Max(count, Parts.Length * 2), Math.Max(Spec.Max, count)));
			if (Spec.TrailTime > 0 && Trails.Length < Parts.Length * Spec.TrailPoints * 3) Array.Resize(ref Trails, Parts.Length * Spec.TrailPoints * 3);
		}

		internal static float At(float[] table, float t) {
			float x = t * EmitterSpec.STEPS; int i = Math.Min((int)x, EmitterSpec.STEPS - 1);
			return table[i] + (table[i + 1] - table[i]) * (x - i);
		}

		private void Move(float dt) {
			var s = Spec;
			float keep = (float)Math.Exp(-s.Drag * dt), fall = (float)(s.Gravity * dt), wx = (float)s.Wind[0], wy = (float)s.Wind[1], wz = (float)s.Wind[2];
			var speedOver = s.SpeedOver; var floor = s.Floor;
			double ox = s.Local ? X : 0, oy = s.Local ? Y : 0, oz = s.Local ? Z : 0;
			int points = s.TrailTime > 0 ? s.TrailPoints : 0, row = points * 3;
			float every = points > 0 ? s.TrailTime / (points - 1) : 0;
			for (int i = 0; i < Count; i++) {
				ref var p = ref Parts[i];
				p.Age += dt;
				bool dead = p.Age >= p.Life;
				if (!dead) {
					if (points > 0) {
						// the place it leaves
						p.Clock += dt;
						if (p.Points == 0 || p.Clock >= every) {
							p.Clock = p.Points == 0 ? 0 : p.Clock % every;
							p.Head = (byte)(p.Points == 0 ? 0 : (p.Head + 1) % points);
							if (p.Points < points) p.Points++;
							int at = i * row + p.Head * 3;
							Trails[at] = p.X; Trails[at + 1] = p.Y; Trails[at + 2] = p.Z;
						}
					}
					p.VX = wx + (p.VX - wx) * keep; p.VY = wy + (p.VY - wy) * keep - fall; p.VZ = wz + (p.VZ - wz) * keep;
					float k = dt * (speedOver != null ? At(speedOver, p.Age / p.Life) : 1);
					p.X += p.VX * k; p.Y += p.VY * k; p.Z += p.VZ * k;
					if (floor != null) {
						double over = floor.Over(p.X + ox, p.Y + oy, p.Z + oz, out double nx, out double ny, out double nz) - floor.Radius;
						if (over < 0) {
							dead = floor.Die;
							p.X -= (float)(nx * over); p.Y -= (float)(ny * over); p.Z -= (float)(nz * over);
							double into = p.VX * nx + p.VY * ny + p.VZ * nz;
							if (into < 0) {
								double slide = 1 - floor.Friction, up = -into * floor.Bounce;
								p.VX = (float)((p.VX - nx * into) * slide + nx * up); p.VY = (float)((p.VY - ny * into) * slide + ny * up); p.VZ = (float)((p.VZ - nz * into) * slide + nz * up);
							}
						}
					}
				}
				if (!dead) continue;
				Count--;
				if (i < Count) {
					Parts[i] = Parts[Count];
					if (points > 0) Array.Copy(Trails, Count * row, Trails, i * row, row);
				}
				i--;
			}
		}
	}

	public partial class Lua3DScene {
		internal readonly List<Emitter> _emitters = new();
		// for the programs: 1 particles, 2 trails
		internal int EmitterKinds { get { int k = 0; foreach (var e in _emitters) k |= e.Spec.TrailTime > 0 ? 3 : 1; return k; } }

		/// <summary>Particles described by data. Update it, or all with UpdateEmitters.</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public Emitter CreateEmitter(object? values) {
			var e = new Emitter(_disposedValue ? null : this);
			e.Apply("CreateEmitter", Material.Values("CreateEmitter", values));
			if (_disposedValue) return e;
			_emitters.Add(e);
			e.Warm();
			return e;
		}
		/// <summary>Moves every emitter on by dt seconds.</summary>
		public void UpdateEmitters(double dt) { foreach (var e in _emitters) e.Update(dt); }
		internal void DropEmitter(Emitter e) => _emitters.Remove(e);
		private void ClearEmitters() { foreach (var e in _emitters) e.Detach(); _emitters.Clear(); }
	}
}
