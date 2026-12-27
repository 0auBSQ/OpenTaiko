using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NLua;

namespace OpenTaiko {
	/// <summary>Many plants of one kind, of CreateScatter.</summary>
	public sealed class Scatter : IDisposable {
		private static readonly string[] s_keys = {
			"mesh", "model", "lods", "material", "points", "area", "ground", "y", "density", "count", "seed", "mask", "maskLayer", "slope", "altitude", "scale", "turn", "align", "lean", "tint",
			"wind", "distance", "fade", "thin", "shadows", "shadowDistance", "layers", "lit", "visible"
		};
		private const string Placing = " points area ground y density count seed mask maskLayer slope altitude scale turn align lean tint ", Building = " mesh model lods material ";
		internal const int POINTS = 16;

		// one mesh of the plant, up to a distance
		internal sealed class Level {
			internal readonly SceneObject Stand = new() { Id = 0 };
			internal double End;
			internal Impostor? Card;
			internal bool Ready => Card == null || Card.ready;
		}
		private sealed class Values {
			internal List<(object Item, double End)> Items = new();
			internal Material? Material;
			internal float[]? Points;
			internal double[]? Area; internal Dictionary<string, object?>? Ground;
			internal double Y, Density = 1, Count, Align, Lean, Seed = 1;
			internal object? Mask; internal int MaskLayer;
			internal double[] Slope = { 0, 90 }, Altitude = { -1e9, 1e9 }, Scale = { 1, 1 }, Turn = { 0, 360 };
			internal double[] TintA = { 1, 1, 1 }, TintB = { 1, 1, 1 };
			internal double Wind, WindAngle = 45, WindSpeed = 1, Gusts = 0.7, Flutter = 0.5; internal bool ByColor;
			internal double Distance, Fade = 0.1, Thin, ShadowDistance = -1;
			internal bool Shadows = true, Lit = true, Visible = true;
			internal uint Layers = 1;
			internal Values Copy() => (Values)MemberwiseClone();
		}

		private Lua3DScene? _scene;
		private Values _now = new();
		internal Level[] Levels = Array.Empty<Level>();
		internal PlantField Field = PlantField.Empty;
		internal int FieldRev;
		internal double Distance, Tall, Around;    // Tall: height of a plant of size 1, Around: reach from its root
		internal readonly float[] Push = new float[POINTS * 4];
		internal int Pushes;
		// the far level, before its pictures are ready the one in front
		internal int Last => Array.FindLastIndex(Levels, l => l.Ready);
		internal double Fade => _now.Fade;
		internal double Thin => _now.Thin;
		internal bool Shadows => _now.Shadows;
		internal double ShadowDistance => _now.ShadowDistance >= 0 ? _now.ShadowDistance : Distance * 0.5;
		internal uint Layers => _now.Layers;
		internal bool Visible => _now.Visible;
		internal bool Moves => _now.Wind > 0 || Pushes > 0;

		/// <summary>Number of plants.</summary>
		public int count => Field.Plants.Length;

		internal Scatter(Lua3DScene scene) { _scene = scene; }

		/// <summary>One value. nil: back to the default.</summary>
		public Scatter Set(string key, object? value) => Apply("Set", new[] { new KeyValuePair<string, object?>(key ?? "nil", Read(key, value)) });
		/// <summary>Several values, all or none.</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public Scatter Set(object values) => Apply("Set", Given("Set", values));
		/// <summary>Plants from bytes: five little-endian floats each, x, y, z, turn in degrees, size.</summary>
		public Scatter SetPoints(byte[] bytes) {
			if (bytes == null || bytes.Length % 20 != 0) throw new ArgumentException($"SetPoints: expected a multiple of 20 bytes, got {bytes?.Length ?? 0}");
			var rows = new float[bytes.Length / 4];
			for (int i = 0; i < rows.Length; i++) rows[i] = BitConverter.ToSingle(bytes, i * 4);
			return Apply("SetPoints", new[] { new KeyValuePair<string, object?>("points", rows) });
		}
		/// <summary>Places that push the plants aside: up to 16 of {x, y, z, radius}. nil: none.</summary>
		public void Bend(object? points) {
			object?[] list = Material.Plain(points) switch { null => Array.Empty<object?>(), object?[] l => l, Dictionary<string, object?> { Count: 0 } => Array.Empty<object?>(), _ => throw new ArgumentException("Bend: a list of {x, y, z, radius} expected") };
			if (list.Length > 0 && list[0] is not object?[]) list = new object?[] { list };
			if (list.Length > POINTS) throw new ArgumentException($"Bend: {list.Length} points, at most {POINTS}");
			var push = new float[POINTS * 4];
			try {
				for (int i = 0; i < list.Length; i++) {
					var p = Material.Numbers("points", list[i], 4, 4, "rows of {x, y, z, radius}");
					for (int k = 0; k < 4; k++) push[i * 4 + k] = (float)p[k];
				}
			} catch (MaterialError e) { throw new ArgumentException($"Bend: {e.Message}"); }
			push.CopyTo(Push, 0); Pushes = list.Length;
		}
		/// <summary>Takes the plants away.</summary>
		public void Dispose() { _scene?.DropScatter(this); _scene = null; Levels = Array.Empty<Level>(); Field = PlantField.Empty; }

		// ── reading ──
		internal static List<KeyValuePair<string, object?>> Given(string call, object? table) {
			if (table is not LuaTable t) throw new ArgumentException($"{call}: a table expected, got {Material.What(table)}");
			var list = new List<KeyValuePair<string, object?>>();
			foreach (object key in t.Keys) {
				string name = Convert.ToString(key, CultureInfo.InvariantCulture) ?? "";
				object? v = t[key];
				try { list.Add(new(name, Read(name, v))); } finally { (v as LuaTable)?.Dispose(); }
			}
			return list;
		}
		private static object? Read(string? key, object? value) => key == "points" && value is LuaTable t ? Rows(t) : Material.Plain(value);
		// numbers in threes, or rows of {x, y, z, turn, size}. NaN: by chance
		private static float[] Rows(LuaTable t) {
			var rows = new List<float>();
			static float Of(object? v, int at) => v switch { double d => (float)d, long l => l, int i => i, _ => throw new ArgumentException($"'points' needs numbers, entry {at} is {Material.What(v)}") };
			object? first = t[1];
			if (first is LuaTable) {
				for (int i = 1; t[i] is { } item; i++) {
					if (item is not LuaTable row) throw new ArgumentException($"'points' needs rows of {{x, y, z, turn, size}}, entry {i} is {Material.What(item)}");
					using (row) for (int k = 1; k <= 5; k++) { object? v = row[k]; rows.Add(v == null && k > 3 ? float.NaN : Of(v, i)); }
				}
				(first as LuaTable)?.Dispose();
				return rows.ToArray();
			}
			int n = 0;
			for (; t[n + 1] is { } v; n++) { rows.Add(Of(v, n + 1)); if (n % 3 == 2) { rows.Add(float.NaN); rows.Add(float.NaN); } }
			return n % 3 == 0 ? rows.ToArray() : throw new ArgumentException($"'points' needs three numbers per plant, got {n} numbers");
		}

		private static double Number(string key, object? v, double none, double least, double most) => v == null ? none : Math.Clamp(Material.Numbers(key, v, 1, 1, "a number")[0], least, most);
		private static double[] Range(string key, object? v, double[] none, double least, double most) {
			if (v == null) return none;
			var n = Material.Numbers(key, v, 1, 2, "a number or {least, most}");
			return new[] { Math.Clamp(n[0], least, most), Math.Clamp(n[^1], least, most) };
		}
		private static bool Flag(string key, object? v, bool none) => v == null ? none : v as bool? ?? throw new MaterialError(key, $"'{key}' needs true or false, got {Material.What(v)}");
		private static object Kind(string key, object? v) => v is SceneMesh or Impostor or IModel ? v : throw new MaterialError(key, $"'{key}' needs a mesh, a model or an impostor, got {Material.What(v)}");
		private static double Part(string key, Dictionary<string, object?> t, string name, double none, double least, double most) => Number(key + "." + name, t.GetValueOrDefault(name), none, least, most);
		private static void Known(string key, Dictionary<string, object?> t, params string[] names) {
			foreach (string name in t.Keys) if (Array.IndexOf(names, name) < 0) throw new MaterialError(key, $"'{key}': unknown key '{name}'" + MaterialKeys.Hint(name, names));
		}

		private static void Take(Values to, string key, object? v) {
			var none = new Values();
			switch (key) {
				case "mesh" or "model": to.Items = new() { (Kind(key, v), double.NaN) }; break;
				case "lods": {
					if (v is not object?[] list) throw new MaterialError(key, $"'lods' needs a list of meshes and distances, got {Material.What(v)}");
					to.Items = new();
					double last = 0;
					for (int i = 0; i < list.Length; i += 2) {
						double end = double.NaN;
						if (i + 1 < list.Length) end = Material.Numbers(key, list[i + 1], 1, 1, "a distance behind every mesh")[0];
						if (end <= last) throw new MaterialError(key, $"'lods': distance {end} is not larger than the one before");
						to.Items.Add((Kind(key, list[i]), end)); last = end;
					}
					break;
				}
				case "material": to.Material = v as Material ?? (v == null ? null : throw new MaterialError(key, $"'material' needs a material, got {Material.What(v)}")); break;
				case "points": to.Points = v switch { null => null, float[] rows => rows, object?[] or Dictionary<string, object?> { Count: 0 } => Array.Empty<float>(), _ => throw new MaterialError(key, $"'points' needs a list, got {Material.What(v)}") }; break;
				case "area": {
					var a = v == null ? null : Material.Numbers(key, v, 4, 4, "4 numbers {x0, z0, x1, z1}");
					if (a != null && !(a[2] > a[0] && a[3] > a[1])) throw new MaterialError(key, "'area' needs the smaller corner first");
					to.Area = a;
					break;
				}
				case "ground": {
					if (v != null && v is not Dictionary<string, object?>) throw new MaterialError(key, $"'ground' needs a table with names, got {Material.What(v)}");
					if (v is Dictionary<string, object?> t) {
						Known(key, t, "heights", "x", "z", "cell", "scale", "y");
						if (t.GetValueOrDefault("heights") is not LuaHeightfield) throw new MaterialError(key, "'ground.heights' needs a height map of HEIGHTMAP");
					}
					to.Ground = v as Dictionary<string, object?>;
					break;
				}
				case "y": to.Y = Number(key, v, 0, -1e6, 1e6); break;
				case "density": to.Density = Number(key, v, 1, 1e-6, 1e4); to.Count = 0; break;
				case "count": to.Count = Number(key, v, 0, 0, PlantRules.MOST); break;
				case "seed": to.Seed = Number(key, v, 1, -1e15, 1e15); break;
				case "mask": to.Mask = v is null or LuaHeightfield or LuaSplatmap ? v : throw new MaterialError(key, $"'mask' needs a height map or a splat map, got {Material.What(v)}"); break;
				case "maskLayer": to.MaskLayer = (int)Number(key, v, 0, 0, 255); break;
				case "slope": to.Slope = Range(key, v, none.Slope, 0, 90); if (v is double or long or int) to.Slope[0] = 0; break;
				case "altitude": to.Altitude = v == null ? none.Altitude : Material.Numbers(key, v, 2, 2, "{least, most}"); break;
				case "scale": to.Scale = Range(key, v, none.Scale, 0, 1e4); break;
				case "turn": to.Turn = Range(key, v, none.Turn, -3600, 3600); break;
				case "align": to.Align = Number(key, v, 0, 0, 1); break;
				case "lean": to.Lean = Number(key, v, 0, 0, 90); break;
				case "tint": {
					if (v is object?[] { Length: 2 } two) (to.TintA, to.TintB) = (Material.Numbers(key, two[0], 3, 3, "one or two colours {r, g, b}"), Material.Numbers(key, two[1], 3, 3, "one or two colours {r, g, b}"));
					else to.TintA = to.TintB = v == null ? none.TintA : Material.Numbers(key, v, 3, 3, "one or two colours {r, g, b}");
					break;
				}
				case "wind": {
					(to.WindAngle, to.WindSpeed, to.Gusts, to.Flutter, to.ByColor) = (none.WindAngle, none.WindSpeed, none.Gusts, none.Flutter, false);
					if (v is not Dictionary<string, object?> t) { to.Wind = Number(key, v, 0, 0, 10); break; }
					Known(key, t, "strength", "angle", "speed", "gusts", "flutter", "by");
					to.Wind = Part(key, t, "strength", 0.3, 0, 10); to.WindAngle = Part(key, t, "angle", none.WindAngle, -1e6, 1e6); to.WindSpeed = Part(key, t, "speed", 1, 0, 100);
					to.Gusts = Part(key, t, "gusts", none.Gusts, 0, 10); to.Flutter = Part(key, t, "flutter", none.Flutter, 0, 10);
					to.ByColor = t.GetValueOrDefault("by") switch { null or "height" => false, "color" => true, _ => throw new MaterialError(key, "'wind.by' needs one of height, color") };
					break;
				}
				case "distance": to.Distance = Number(key, v, 0, 0.1, 1e6); break;
				case "fade": to.Fade = Number(key, v, none.Fade, 0, 0.5); break;
				case "thin": to.Thin = Number(key, v, 0, 0, 0.95); break;
				case "shadows": to.Shadows = Flag(key, v, true); break;
				case "shadowDistance": to.ShadowDistance = Number(key, v, -1, 0, 1e6); break;
				case "layers": to.Layers = v == null ? 1 : Light.Mask(key, v); break;
				case "lit": to.Lit = Flag(key, v, true); break;
				case "visible": to.Visible = Flag(key, v, true); break;
				default: throw new MaterialError(key, $"unknown key '{key}'" + MaterialKeys.Hint(key, s_keys));
			}
		}

		internal Scatter Apply(string call, IReadOnlyCollection<KeyValuePair<string, object?>> values) {
			if (_scene == null) return this;
			var to = _now.Copy(); bool place = false, build = false;
			var levels = Levels; var field = Field;
			try {
				foreach (var (key, v) in values.OrderBy(p => p.Key == "count")) {   // over density
					Take(to, key, v);
					place |= Placing.Contains(" " + key + " "); build |= Building.Contains(" " + key + " ");
				}
				if (to.Items.Count == 0) throw new MaterialError("mesh", "one of mesh, model and lods is needed");
				if (build) levels = to.Items.Select(i => LevelOf(call, i.Item, to.Material)).ToArray();
				if (place) field = Plants(to);
			} catch (MaterialError e) { throw new ArgumentException($"{call}: {e.Message}"); }
			_now = to; Levels = levels;
			if (place) { Field = field; FieldRev++; }
			if (build) Measure();
			Settle();
			if (build) _scene._lookRevision++;   // other programs
			return this;
		}
		private Level LevelOf(string call, object item, Material? look) {
			var scene = _scene!;
			if (look != null) {
				if (look.Id < 0) throw new MaterialError("material", $"material {look.Name} is disposed");
				if (look.Scene != scene) throw new MaterialError("material", "the material belongs to another scene");
				if (look.Blends) throw new MaterialError("material", "a scatter cannot blend, use alphaMode cut or dither");
			}
			if (item is not Impostor card) { var l = new Level(); scene.Dress(l.Stand, item, look); return l; }
			card.CheckOwner(scene);
			var level = new Level { Card = card };
			level.Stand.SetMesh(card.Card.Geometry, card.Card.Textures);
			level.Stand.Look = card.material;
			return level;
		}
		// a disposed material
		internal void LookGone(Material look) { if (_now.Material == look) _now.Material = null; }
		private static PlantField Plants(Values v) {
			var r = new PlantRules {
				Y = v.Y, Density = v.Density, Seed = unchecked((ulong)(long)v.Seed), Slope = v.Slope, Altitude = v.Altitude, Scale = v.Scale, Turn = v.Turn, Align = v.Align, Lean = v.Lean, TintA = v.TintA, TintB = v.TintB,
				Mask = v.Mask as LuaHeightfield, Splat = v.Mask as LuaSplatmap, SplatLayer = v.MaskLayer,
			};
			var area = v.Area;
			if (v.Ground is { } g) {
				r.Map = (LuaHeightfield)g["heights"]!;
				r.MapX = Part("ground", g, "x", 0, -1e6, 1e6); r.MapZ = Part("ground", g, "z", 0, -1e6, 1e6); r.Cell = Part("ground", g, "cell", 1, 1e-3, 1e6);
				r.High = Part("ground", g, "scale", 1, -1e6, 1e6); r.Y = Part("ground", g, "y", v.Y, -1e6, 1e6);
				if (r.Map.W() < 2 || r.Map.H() < 2) throw new MaterialError("ground", "the height map is empty");
				area ??= new[] { r.MapX, r.MapZ, r.MapX + (r.Map.W() - 1) * r.Cell, r.MapZ + (r.Map.H() - 1) * r.Cell };
			}
			if (v.Points != null) return r.Points(v.Points);
			if (area == null) return PlantField.Empty;
			(r.X0, r.Z0, r.X1, r.Z1) = (area[0], area[1], area[2], area[3]);
			if (v.Count > 0) r.Density = v.Count / ((r.X1 - r.X0) * (r.Z1 - r.Z0));
			return r.Area();
		}

		// after a change of the meshes
		internal void Measure() {
			Tall = Around = 0;
			foreach (var l in Levels) {
				var o = l.Stand;
				if (!o.HasBounds) continue;
				double top = 0, far = 0;
				for (int i = 0; i < 8; i++) {
					GpuRasterizer.XfPt(o.Transform, (i & 1) == 0 ? o.MinX : o.MaxX, (i & 2) == 0 ? o.MinY : o.MaxY, (i & 4) == 0 ? o.MinZ : o.MaxZ, out double x, out double y, out double z);
					top = Math.Max(top, y); far = Math.Max(far, Math.Sqrt(x * x + y * y + z * z));
				}
				if (l.Card == null || Tall == 0) Tall = Math.Max(Tall, top);
				Around = Math.Max(Around, far);
			}
		}
		// ends of the levels, settings of their stands
		private void Settle() {
			double last = 0;
			for (int i = 0; i < Levels.Length; i++) {
				var l = Levels[i];
				l.End = _now.Items[i].End;
				if (i < Levels.Length - 1) last = l.End;
				l.Stand.Lit = _now.Lit; l.Stand.Layers = _now.Layers;
			}
			double end = _now.Items[^1].End;
			Distance = _now.Distance > 0 ? _now.Distance : double.IsNaN(end) ? Math.Max(Lua3DSceneFunc.Quality() switch { "low" => 40, "high" => 100, "ultra" => 140, _ => 70 }, last * 1.5) : end;
			if (Distance <= last) Distance = last * 1.05;
			if (Levels.Length > 0) Levels[^1].End = Distance;
		}

		/// <summary>The rows of the Scatter block for one level.</summary>
		internal void Fill(int level, Span<float> to, ReadOnlySpan<float> was, int wasCount) {
			bool last = level == Last;
			double start = level == 0 ? 0 : Levels[level - 1].End, end = last ? 1e9 : Levels[level].End;
			void Put(Span<float> t, int at, double x, double y, double z, double w) { t[at] = (float)x; t[at + 1] = (float)y; t[at + 2] = (float)z; t[at + 3] = (float)w; }
			Put(to, 0, start, end, start * Fade, last ? 0 : end * Fade);
			Put(to, 4, Distance, Distance * Fade, Thin, Math.Max(Pushes, wasCount));
			var (s, c) = Math.SinCos(_now.WindAngle * Math.PI / 180);
			Put(to, 8, s, c, _now.Wind, _now.WindSpeed);
			Put(to, 12, _now.Gusts, _now.Flutter, Tall, _now.ByColor ? 1 : 0);
			Push.CopyTo(to[16..]); was.CopyTo(to[(16 + POINTS * 4)..]);
		}
		internal const int FLOATS = 16 + POINTS * 8;
	}
}
