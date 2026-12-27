using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using NLua;
using Keys = OpenTaiko.MaterialKeys;

namespace OpenTaiko {
	/// <summary>What a call changed. Traced: a value the raytracer reads.</summary>
	[Flags]
	internal enum MatChange { None = 0, Block = 1, Maps = 2, Bits = 4, Code = 8, Params = 16, Traced = 32, Disposed = 64 }

	/// <summary>How a surface looks: numbers, maps, own code.</summary>
	public sealed class Material : IDisposable {
		internal const int BLOCK = 4 * (15 + 2 * Keys.MAPS);   // floats of the Mat block

		private static readonly int
			MODEL = Keys.Index("model"), COLOR = Keys.Index("color"), OPACITY = Keys.Index("opacity"), ALPHA = Keys.Index("alphaMode"), CUTOFF = Keys.Index("alphaCutoff"),
			DOUBLE_SIDED = Keys.Index("doubleSided"), NORMAL_SCALE = Keys.Index("normalScale"), GREEN_DOWN = Keys.Index("normalGreenDown"), ROUGH = Keys.Index("roughness"),
			METAL = Keys.Index("metalness"), OCCLUSION = Keys.Index("occlusionStrength"), EMISSIVE = Keys.Index("emissive"), STRENGTH = Keys.Index("emissiveStrength"),
			VERTEX_COLOR = Keys.Index("vertexColor"), DETAIL_SCALE = Keys.Index("detailScale"), DETAIL_STRENGTH = Keys.Index("detailStrength"), HEIGHT_SCALE = Keys.Index("heightScale"),
			SPECULAR = Keys.Index("specular"), SPECULAR_COLOR = Keys.Index("specularColor"), IOR = Keys.Index("ior"), COAT = Keys.Index("clearcoat"), COAT_ROUGH = Keys.Index("clearcoatRoughness"),
			SHEEN = Keys.Index("sheenColor"), SHEEN_ROUGH = Keys.Index("sheenRoughness"), ANISO = Keys.Index("anisotropy"), ANISO_TURN = Keys.Index("anisotropyRotation"),
			FILM = Keys.Index("iridescence"), FILM_THICK = Keys.Index("iridescenceThickness"), FILM_IOR = Keys.Index("iridescenceIor"), TRANSMISSION = Keys.Index("transmission"),
			DARK_COLOR = Keys.Index("attenuationColor"), DARK_AT = Keys.Index("attenuationDistance"), FLOW_SPEED = Keys.Index("flowSpeed"),
			RAY_COLOR = Keys.Index("rayColor"), RAY_EMISSIVE = Keys.Index("rayEmissive"), RAY_PATTERN = Keys.Index("rayPattern"),
			THICK = Keys.Index("thickness"), PUSH = Keys.Index("displacementScale"),
			PARAMS = Keys.Index("params"), TEXTURES = Keys.Index("textures"), CODE = Keys.Index("code"), USE = Keys.Index("use"), NAME = Keys.Index("name");
		// model "cloth"
		private static readonly double[] s_one = { 1 };
		private static readonly double[] CLOTH_SHEEN = { 0.3, 0.3, 0.3 }, CLOTH_SPECULAR = { 0.5 };

		internal Lua3DScene? Scene;
		internal int Id;                              // index in the scene, -1 after Dispose
		internal string? File;                        // LoadMaterial: path as given
		internal Action<Material, MatChange>? Changed;
		internal int RayKind = -1;                    // type of a NewMaterial material, -1 = none

		private readonly double[]?[] _given = new double[]?[Keys.All.Length];   // null = default
		private string? _name;
		private MatBits _kept, _use, _warm;
		private uint _missing;                        // maps whose texture is not there
		private readonly HashSet<(int, int)> _told = new();
		private string _codeText = "";
		private bool _twoChannel;

		/// <summary>Bits of the keys alone. Holes of a texture and what a batch has come in with Key().</summary>
		internal MatBits Want { get; private set; }
		/// <summary>Want with the features named in "warm".</summary>
		internal MatBits WantWarm { get; private set; }
		internal readonly float[] Block = new float[BLOCK];
		internal int BlockRev, MapRev, CodeRev, ParamRev;
		internal int CodeId { get; private set; }
		internal MaterialCode? Snippets { get; private set; }   // null without code

		// linear
		internal readonly float[] Color = new float[3], SpecularColor = new float[3], Sheen = new float[3];
		internal readonly float[] Emissive = new float[3];   // times the strength
		internal float[]? RayColor, RayEmissive;
		internal double Rough => One(ROUGH);
		internal double Metal => One(METAL);
		internal double Opacity => One(OPACITY);
		internal double Cutoff => One(CUTOFF);
		internal double Specular => One(SPECULAR);
		internal double Ior => One(IOR);
		internal double Coat => One(COAT);
		internal double CoatRough => One(COAT_ROUGH);
		internal double Transmission => One(TRANSMISSION);
		internal double NormalScale => One(NORMAL_SCALE);
		internal bool DoubleSided => One(DOUBLE_SIDED) != 0;
		internal bool GreenDown => One(GREEN_DOWN) != 0;
		internal bool Unlit => (int)One(MODEL) == 1;
		internal bool FromFile;                       // comes with a model
		internal int Alpha => (int)One(ALPHA);        // 0 auto, 1 opaque, 2 cut, 3 blend, 4 dither
		internal int Pattern => (int)One(RAY_PATTERN);   // 0 none, 1 wood, 2 perlin, 3 waves
		internal int VertexColor => (int)One(VERTEX_COLOR) - 1;   // uVColor, -1 off
		/// <summary>Drawn in the transparent queue.</summary>
		internal bool Blends => Alpha == 3 || Alpha == 0 && Transmission > 0;
		/// <summary>Drawn with the copy of the solid scene.</summary>
		internal bool ReadsScene => Blends && (Transmission > 0 && (Want & MatBits.Transmit) != 0 || Snippets is { ReadsScene: true });

		internal readonly MapUse[] Maps = Enumerable.Repeat(MapUse.None, Keys.MAPS).ToArray();
		internal readonly SortedDictionary<string, MatParam> Params = new(StringComparer.Ordinal);
		internal string[] TexNames = Array.Empty<string>();   // maps 13 and 14, units 15 and 14
		internal readonly string[] Code = { "", "", "", "", "" };   // in the order of MaterialKeys.Slots

		internal Material(Lua3DScene? scene = null, int id = 0) {
			Scene = scene; Id = id;
			Resolve();
		}

		/// <summary>For messages: the key "name", else the file, else the number.</summary>
		internal string Name => _name ?? (File != null ? System.IO.Path.GetFileNameWithoutExtension(File) : "#" + Id.ToString(CultureInfo.InvariantCulture));

		// ── Lua ──
		/// <summary>One value, live. nil: back to the default. Also a name of params or textures.</summary>
		public Material Set(string key, object? value) => Apply("Set", new[] { new KeyValuePair<string, object?>(key ?? "nil", Plain(value)) });

		/// <summary>Several values, all or none.</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public Material Set(object values) => Apply("Set", Values("Set", values));

		/// <summary>The value now. A colour gives three numbers, a map its texture id, nil = none.</summary>
		public object? Get(string key) {
			int k = Keys.Index(key ?? "nil");
			if (k < 0) {
				if (key != null && Params.TryGetValue(key, out var p)) return Many(p.Value.Select(v => (double)v).ToArray());
				int t = Array.IndexOf(TexNames, key);
				if (t >= 0) return TexOf(Maps[Keys.FREE_MAP + t]);
				throw new ArgumentException("Get: " + Unknown(key ?? "nil"));
			}
			var info = Keys.All[k];
			switch (info.Kind) {
				case Keys.Kind.Map: return TexOf(Maps[info.Slot]);
				case Keys.Kind.Name: return Name;
				case Keys.Kind.Number: return One(k);
				case Keys.Kind.Flag: return One(k) != 0;
				case Keys.Kind.Word: return k == VERTEX_COLOR && One(k) == 0 ? false : info.Words![(int)One(k)];
				case Keys.Kind.Color or Keys.Kind.Pair: return Value(k) is { } v ? Many(v) : null;
				default: throw new ArgumentException($"Get: '{key}' cannot be read, ask for one of its names");
			}
		}
		private static object? TexOf(MapUse map) => map.Tex >= 0 ? map.Tex : null;
		// a tuple reaches Lua as several values
		private static object Many(double[] v) => v.Length switch { 1 => v[0], 2 => (v[0], v[1]), 3 => (v[0], v[1], v[2]), _ => (v[0], v[1], v[2], v[3]) };

		/// <summary>GLSL for "position", "surface", "light", "output" or "globals". "" removes it.</summary>
		public Material SetCode(string slot, string? glsl) {
			if (Id < 0) return this;
			int i = Array.IndexOf(Keys.Slots, slot);
			if (i < 0) throw new ArgumentException("SetCode: " + UnknownSlot(slot));
			string text;
			try { text = Included(i, glsl ?? ""); }
			catch (MaterialError e) { throw new ArgumentException("SetCode: " + e.Message); }
			Commit(new List<Edit> { new() { Key = CODE, Index = i, Text = text } }, false);
			return this;
		}

		/// <summary>Frees it. Objects that use it go back to no material.</summary>
		public void Dispose() {
			if (Id < 0) return;
			_name = Name; Id = -1;
			var changed = Changed; Changed = null;
			changed?.Invoke(this, MatChange.Disposed);
		}

		// ── values in ──
		private struct Edit {
			internal int Key, Index;
			internal string? Name, Text;
			internal double[]? Numbers;
			internal MapUse Map;
		}

		/// <summary>Checks everything first, so an error changes nothing. call: name in the message.</summary>
		internal Material Apply(string call, IEnumerable<KeyValuePair<string, object?>> values, bool fresh = false) {
			try { return Apply(values, fresh); }
			catch (MaterialError e) { throw new ArgumentException($"{call}: {e.Message}"); }
		}
		/// <summary>fresh: every value not given goes back to its default.</summary>
		internal Material Apply(IEnumerable<KeyValuePair<string, object?>> values, bool fresh) {
			if (Id < 0) return this;
			var edits = new List<Edit>();
			string? name = _name;
			if (fresh) _told.Clear();
			try {
				if (fresh) _name = null;
				// messages use the new name
				foreach (var (key, value) in values) if (key == "name") _name = value as string ?? _name;
				foreach (var (key, value) in values) Read(edits, key, value, fresh);
				CheckAll(edits, fresh);
			} finally { _name = name; }
			Commit(edits, fresh);
			return this;
		}
		private void CheckAll(List<Edit> edits, bool fresh) {
			if (!edits.Exists(e => e.Name != null)) return;
			CheckCount(edits, PARAMS, "params", Keys.MAX_PARAMS, fresh ? Array.Empty<string>() : Params.Keys);
			CheckCount(edits, TEXTURES, "textures", Keys.MAX_TEXTURES, fresh ? Array.Empty<string>() : TexNames);
			foreach (var e in edits)
				if (e.Key == PARAMS && (edits.Any(t => t.Key == TEXTURES && t.Name == e.Name) || !fresh && TexNames.Contains(e.Name)) || e.Key == TEXTURES && !fresh && Params.ContainsKey(e.Name!))
					throw new MaterialError((e.Key == PARAMS ? "params." : "textures.") + e.Name, $"'{e.Name}' is a parameter and a texture");
		}
		private static void CheckCount(List<Edit> edits, int key, string what, int most, IEnumerable<string> have) {
			int n = edits.Where(e => e.Key == key).Select(e => e.Name!).Union(have).Count();
			if (n > most) throw new MaterialError(what, $"{n} {what} given, at most {most}");
		}

		internal static IEnumerable<KeyValuePair<string, object?>> Values(string call, object? table) => Plain(table) switch {
			Dictionary<string, object?> d => d,
			object?[] => throw new ArgumentException($"{call}: names and values expected, got a list"),
			var other => throw new ArgumentException($"{call}: a table expected, got {What(other)}"),
		};

		// Lua tables become arrays or dictionaries
		internal static object? Plain(object? value, int depth = 0) {
			if (value is not LuaTable t) return value;
			if (depth > 3) throw new ArgumentException("the table is nested too deep");
			object? Item(object key) {
				object? v = t[key];
				try { return Plain(v, depth + 1); } finally { (v as LuaTable)?.Dispose(); }
			}
			var list = new List<object?>();
			while (list.Count < 32 && Item(list.Count + 1) is { } v) list.Add(v);
			if (list.Count > 0) return list.ToArray();
			var d = new Dictionary<string, object?>();
			foreach (object key in t.Keys) d[Convert.ToString(key, CultureInfo.InvariantCulture) ?? ""] = Item(key);
			return d;
		}

		internal static string What(object? value) => value switch {
			null => "nothing", string => "a string", bool => "true or false", object?[] a => a.Length == 1 ? "1 value" : $"{a.Length} values",
			Dictionary<string, object?> d => d.Count == 0 ? "an empty table" : "a table with names", double or float or long or int => "a number", _ => "something else",
		};
		private static bool IsNumber(object? value, out double v) {
			switch (value) {
				case double d: v = d; return true;
				case float f: v = f; return true;
				case long l: v = l; return true;
				case int i: v = i; return true;
				default: v = 0; return false;
			}
		}
		private static double Finite(string group, string key, double v) => float.IsFinite((float)v) ? v : throw new MaterialError(group + key, $"'{key}' is not a number");

		private string Unknown(string key) => $"unknown key '{key}'" + Keys.Hint(key, Keys.All.Select(k => k.Name).Concat(Params.Keys).Concat(TexNames));
		private static string UnknownSlot(string? slot) => $"unknown slot '{slot}' ({string.Join(", ", Keys.Slots)})";

		private void Read(List<Edit> edits, string key, object? value, bool fresh) {
			int k = Keys.Index(key);
			if (k < 0) {
				if (!fresh && Params.TryGetValue(key, out var p)) {
					var n = Numbers(key, value, 1, 4, "1 to 4 numbers");
					if (n.Length != p.Value.Length) throw new MaterialError(key, CountText(key, p.Value.Length, n.Length));
					edits.Add(new Edit { Key = PARAMS, Name = key, Numbers = n });
				} else if (!fresh && TexNames.Contains(key)) edits.Add(new Edit { Key = TEXTURES, Name = key, Map = Map(key, value) });
				else throw new MaterialError(key, Unknown(key));
				return;
			}
			var info = Keys.All[k];
			var edit = new Edit { Key = k };
			switch (info.Kind) {
				case Keys.Kind.Map: edit.Map = Map(key, value); break;
				case var _ when value == null && info.Kind is not (Keys.Kind.Params or Keys.Kind.Textures or Keys.Kind.Code): break;
				case Keys.Kind.Number: edit.Numbers = Limited(info, Numbers(key, value, 1, 1, "a number")); break;
				case Keys.Kind.Color: edit.Numbers = Limited(info, Numbers(key, value, 3, 3, "3 numbers")); break;
				case Keys.Kind.Pair:
					var pair = Limited(info, Numbers(key, value, 1, 2, "1 or 2 numbers"));
					edit.Numbers = pair.Length == 1 ? new[] { pair[0], pair[0] } : pair;
					break;
				case Keys.Kind.Flag: edit.Numbers = new[] { value is bool b ? b ? 1.0 : 0 : throw new MaterialError(key, $"'{key}' needs true or false, got {What(value)}") }; break;
				case Keys.Kind.Word:
					if (k == VERTEX_COLOR && value is bool on) value = on ? "color" : "false";
					int w = Array.IndexOf(info.Words!, value as string);
					if (w < 0) throw new MaterialError(key, $"'{key}' needs {string.Join(", ", info.Words!)}, got {(value is string s ? $"'{s}'" : What(value))}");
					edit.Numbers = new double[] { w };
					break;
				case Keys.Kind.Name: edit.Text = value as string ?? throw new MaterialError(key, $"'{key}' needs a string, got {What(value)}"); break;
				case Keys.Kind.Features:
					var bits = MatBits.None;
					foreach (object? f in value is string single ? new object?[] { single } : value as object?[] ?? (value is Dictionary<string, object?> { Count: 0 } ? Array.Empty<object?>() : throw new MaterialError(key, $"'{key}' needs a list of keys, got {What(value)}"))) {
						int of = f is string name ? Keys.Index(name) : -1;
						if (of < 0 || Keys.All[of].Bits == 0)
							throw new MaterialError(key, $"'{key}' knows no feature '{f}'" + Keys.Hint(f as string ?? "", Keys.All.Where(x => x.Bits != 0).Select(x => x.Name)));
						bits |= Keys.All[of].Bits;
					}
					edit.Numbers = new double[] { (uint)bits, (uint)((ulong)bits >> 32) };   // more bits than a double holds
					break;
				default:
					if (value is null) { if (!fresh) edits.Add(edit); return; }   // all of them go
					if (value is Dictionary<string, object?> { Count: 0 }) return;
					if (value is not Dictionary<string, object?> table) throw new MaterialError(key, $"'{key}' needs names and values, got {What(value)}");
					foreach (var (name, v) in table) {
						var e = new Edit { Key = k, Name = name };
						if (info.Kind == Keys.Kind.Code) {
							e.Index = Array.IndexOf(Keys.Slots, name);
							if (e.Index < 0) throw new MaterialError("code." + name, UnknownSlot(name));
							e.Text = Included(e.Index, v as string ?? throw new MaterialError("code." + name, $"code '{name}' needs a string, got {What(v)}"));
						} else {
							Keys.CheckName(key, name);
							if (info.Kind == Keys.Kind.Params) e.Numbers = Numbers(name, v, 1, 4, "1 to 4 numbers", "params.");
							else e.Map = Map(name, v, "textures.");
						}
						edits.Add(e);
					}
					return;
			}
			edits.Add(edit);
		}

		internal static string CountText(string key, int has, int got) => $"'{key}' has {has} {(has == 1 ? "number" : "numbers")}, got {got}";

		internal static double[] Numbers(string key, object? value, int least, int most, string want, string group = "") {
			if (IsNumber(value, out double one) && least <= 1) return new[] { Finite(group, key, one) };
			if (value is not object?[] list || list.Length < least || list.Length > most || list.Any(v => !IsNumber(v, out _)))
				throw new MaterialError(group + key, $"'{key}' needs {want}, got {What(value)}{(value is object?[] l && l.Any(v => !IsNumber(v, out _)) ? ", not all of them numbers" : "")}");
			var n = new double[list.Length];
			for (int i = 0; i < n.Length; i++) { IsNumber(list[i], out n[i]); Finite(group, key, n[i]); }
			return n;
		}

		private double[] Limited(MaterialKeys.Key info, double[] v) {
			for (int i = 0; i < v.Length; i++) {
				double to = Math.Clamp(v[i], info.Min, info.Max);
				if (to == v[i]) continue;
				if (_told.Add((-1, Keys.Index(info.Name)))) Trace.TraceWarning($"material {Name}: {info.Name} {Keys.Text(v[i])} limited to {Keys.Text(to)}");
				v[i] = to;
			}
			return v;
		}

		private static MapUse Map(string key, object? value, string group = "") {
			if (value is null or false) return MapUse.None;
			if (IsNumber(value, out double id)) return new MapUse(TexId(group, key, id));
			if (value is not Dictionary<string, object?> { Count: > 0 } t) throw new MaterialError(group + key, $"'{key}' needs a texture id or {{tex = id}}, got {What(value)}");
			var map = MapUse.None;
			foreach (var (name, v) in t) {
				string at = $"{key}.{name}";
				double Single() => Numbers(at, v, 1, 1, "a number", group)[0];
				double[] Two(bool one) { var n = Numbers(at, v, one ? 1 : 2, 2, one ? "1 or 2 numbers" : "2 numbers", group); return n.Length == 1 ? new[] { n[0], n[0] } : n; }
				switch (name) {
					case "tex": map.Tex = v is null or false ? -1 : TexId(group, key, Single()); break;
					case "uv": map.Uv = Single() switch { 0 => 0, 1 => 1, _ => throw new MaterialError(group + at, $"'{at}' needs 0 or 1") }; break;
					case "scale": var s = Two(true); map.Su = (float)s[0]; map.Sv = (float)s[1]; break;
					case "offset": var o = Two(false); map.Ou = (float)o[0]; map.Ov = (float)o[1]; break;
					case "rotate": map.Rot = (float)Single(); break;
					default: throw new MaterialError(group + at, $"unknown key '{at}'{Keys.Hint(name, new[] { "tex", "uv", "scale", "offset", "rotate" })}");
				}
			}
			return map;
		}
		internal static int TexId(string group, string key, double id) {
			Finite(group, key, id);
			if (id != Math.Floor(id) || Math.Abs(id) > int.MaxValue) throw new MaterialError(group + key, $"'{key}' needs a whole number as texture id, got {Keys.Text(id)}");
			return id < 0 ? -1 : (int)id;
		}

		// ── values kept ──
		private double[]? Value(int key) {
			if (_given[key] is { } v) return v;
			if ((key == SHEEN || key == SPECULAR) && _given[MODEL] is { } m && m[0] == 2) return key == SHEEN ? CLOTH_SHEEN : CLOTH_SPECULAR;
			if (key == THICK && Has(15)) return s_one;
			return Keys.All[key].Default;
		}
		private double One(int key) => Value(key)![0];

		private static bool Same(double[]? a, double[]? b) => a == b || a != null && b != null && a.AsSpan().SequenceEqual(b);

		private void Commit(List<Edit> edits, bool fresh) {
			var change = MatChange.None;
			var maps = Maps.ToArray(); var given = _given.ToArray();
			var modes = (Alpha, VertexColor, WantWarm);
			if (fresh) {
				Array.Clear(_given); Array.Fill(Maps, MapUse.None); Array.Fill(Code, "");
				Params.Clear(); TexNames = Array.Empty<string>(); _name = null; _kept = _use = _warm = 0;
				change |= MatChange.Params;
			}
			bool textures = false, code = fresh;
			foreach (var e in edits) {
				var info = Keys.All[e.Key];
				switch (info.Kind) {
					case Keys.Kind.Map: Maps[info.Slot] = e.Map; break;
					case Keys.Kind.Name: _name = string.IsNullOrWhiteSpace(e.Text) ? null : e.Text; break;
					case Keys.Kind.Features:
						var bits = e.Numbers is { } two ? (MatBits)((ulong)two[0] | (ulong)two[1] << 32) : 0;
						if (e.Key == USE) _use = bits; else _warm = bits;
						break;
					case Keys.Kind.Code when e.Text == null: Array.Fill(Code, ""); code = true; break;
					case Keys.Kind.Code: Code[e.Index] = e.Text; code = true; break;
					case Keys.Kind.Textures when e.Name == null: Array.Fill(Maps, MapUse.None, Keys.FREE_MAP, Keys.MAX_TEXTURES); TexNames = Array.Empty<string>(); code = true; break;
					case Keys.Kind.Textures:
						if (!textures) { textures = code = true; SetTextures(edits); }
						break;
					case Keys.Kind.Params when e.Name == null:
						if (Params.Count > 0) { Params.Clear(); code = true; change |= MatChange.Params; }
						break;
					case Keys.Kind.Params:
						var v = Array.ConvertAll(e.Numbers!, x => (float)x);
						if (Params.TryGetValue(e.Name!, out var old) && old.Value.AsSpan().SequenceEqual(v)) break;
						code |= old.Value?.Length != v.Length;
						Params[e.Name!] = new MatParam { Value = v };
						change |= MatChange.Params;
						break;
					default: _given[e.Key] = e.Numbers; break;
				}
			}
			for (int i = 0; i < Maps.Length; i++) {
				if (Maps[i] == maps[i]) continue;
				change |= MatChange.Maps;
				if (Keys.All.Any(k => k.Slot == i && k.Traced)) change |= MatChange.Traced;
			}
			for (int i = 0; i < given.Length; i++) if (Keys.All[i].Traced && !Same(_given[i], given[i])) change |= MatChange.Traced;
			if ((change & MatChange.Params) != 0) PlaceParams();
			change |= Resolve(code);
			// not all of it is in Want
			if (modes != (Alpha, VertexColor, WantWarm)) change |= MatChange.Bits;
			if ((change & MatChange.Maps) != 0) MapRev++;
			if ((change & MatChange.Params) != 0) ParamRev++;
			if (change != MatChange.None) Changed?.Invoke(this, change);
		}

		// in name order: the first one gets unit 15
		private void SetTextures(List<Edit> edits) {
			var maps = new SortedDictionary<string, MapUse>(StringComparer.Ordinal);
			for (int i = 0; i < TexNames.Length; i++) maps[TexNames[i]] = Maps[Keys.FREE_MAP + i];
			foreach (var e in edits) if (e.Key == TEXTURES) maps[e.Name!] = e.Map;
			TexNames = maps.Keys.ToArray();
			for (int i = 0; i < TexNames.Length; i++) Maps[Keys.FREE_MAP + i] = maps[TexNames[i]];
		}

		// ── block and bits ──
		private bool Has(int map) => Maps[map].Tex >= 0;

		private static bool Above0(double[] v) { foreach (double x in v) if (x > 0) return true; return false; }

		// the only place where Block, Want and the linear colours are worked out
		private MatChange Resolve(bool code = true) {
			var change = MatChange.None;
			void Linear(int key, float[] to, double k = 1) { var v = Value(key)!; for (int i = 0; i < 3; i++) to[i] = (float)(Keys.Linear(v[i]) * k); }
			float[]? Ray(int key, double k) { if (Value(key) == null) return null; var c = new float[3]; Linear(key, c, k); return c; }
			Linear(COLOR, Color); Linear(SPECULAR_COLOR, SpecularColor); Linear(SHEEN, Sheen); Linear(EMISSIVE, Emissive, One(STRENGTH));
			RayColor = Ray(RAY_COLOR, 1); RayEmissive = Ray(RAY_EMISSIVE, One(STRENGTH));

			bool unlit = Unlit, blends = Blends;
			var bits = _use;
			for (int k = 0; k < Keys.All.Length; k++) {
				var info = Keys.All[k];
				if (info.Bits != 0 && (info.Kind == Keys.Kind.Map ? Has(info.Slot) : Above0(Value(k)!))) bits |= info.Bits;
			}
			foreach (var m in Maps) if (m.Tex >= 0 && (m.Uv != 0 || m.Moves)) bits |= MatBits.Uvx | (m.Uv != 0 ? MatBits.Uv2 : 0);
			_kept = bits |= _kept;
			if (!unlit) bits |= MatBits.Lit;
			if ((int)One(MODEL) == 3) bits |= MatBits.Foliage;
			if ((int)One(MODEL) == 4) bits |= MatBits.Skin;
			if (blends) bits |= MatBits.Blend; else if (Alpha == 2) bits |= MatBits.Cutout; else if (Alpha == 4) bits |= MatBits.Dither;
			if (!DoubleSided) bits |= MatBits.OneSide;
			if (VertexColor >= 0) bits |= MatBits.VColor;
			var want = Keys.Clean(bits);
			WantWarm = Keys.Clean(bits | _warm);
			if (want != Want) { Want = want; change |= MatChange.Bits; }

			if (WriteBlock(blends)) { BlockRev++; change |= MatChange.Block; }

			if (code && CodeText() is var text && text != _codeText) { _codeText = text; CodeId = Keys.CodeId(text); Snippets = CodeId == 0 ? null : new MaterialCode(this); CodeRev++; change |= MatChange.Code; }
			return change;
		}

		private bool WriteBlock(bool blends) {
			bool changed = false;
			var b = Block;
			void Put(int row, double x, double y, double z, double w) {
				ReadOnlySpan<float> v = stackalloc float[] { (float)x, (float)y, (float)z, (float)w };
				var to = b.AsSpan(row * 4, 4);
				if (v.SequenceEqual(to)) return;
				v.CopyTo(to); changed = true;
			}
			double f0 = (Ior - 1) / (Ior + 1), turn = One(ANISO_TURN) * Math.PI / 180, scale = NormalScale;
			// 0 would lose the green direction
			if (scale == 0) scale = 1e-6;
			var thick = Value(FILM_THICK)!;
			double detail = One(DETAIL_STRENGTH);
			Put(0, Color[0], Color[1], Color[2], blends || Alpha == 4 ? Opacity * (1 - 0.8 * Transmission) : Opacity);
			Put(1, Rough, Metal, One(OCCLUSION), Cutoff);
			Put(2, Emissive[0], Emissive[1], Emissive[2], GreenDown ? -scale : scale);
			Put(3, SpecularColor[0], SpecularColor[1], SpecularColor[2], Specular);
			Put(4, f0 * f0, Coat, CoatRough, scale);   // w: normal scale with its own sign
			Put(5, Sheen[0], Sheen[1], Sheen[2], One(SHEEN_ROUGH));
			Put(6, One(ANISO), Math.Cos(turn), Math.Sin(turn), One(HEIGHT_SCALE));
			Put(7, One(FILM), thick[0], thick[1], One(FILM_IOR));
			Put(8, One(DETAIL_SCALE), detail, detail, _twoChannel ? 1 : 0);
			Span<int> layer = stackalloc int[Keys.LayerMaps.Length];
			for (int i = 0, n = 0; i < layer.Length; i++) layer[i] = MapOn(Keys.LayerMaps[i]) ? n++ : -1;
			for (int r = 0; r < 3; r++) Put(9 + r, layer[r * 4], layer[r * 4 + 1], layer[r * 4 + 2], layer[r * 4 + 3]);
			for (int i = 0; i < Maps.Length; i++) {
				var (u, v) = Rows(Maps[i]);
				Put(12 + i * 2, u.X, u.Y, u.Z, u.W); Put(13 + i * 2, v.X, v.Y, v.Z, v.W);
			}
			int glass = 12 + Maps.Length * 2;
			double Dark(int c) => One(DARK_AT) > 0 ? -Math.Log(Math.Max(Keys.Linear(Value(DARK_COLOR)![c]), 1e-4)) / One(DARK_AT) : 0;
			Put(glass, Transmission, Ior, One(THICK), One(FLOW_SPEED));
			Put(glass + 1, Dark(0), Dark(1), Dark(2), layer[14]);
			Put(glass + 2, One(THICK), One(PUSH), layer[12], layer[13]);
			return changed;
		}

		/// <summary>Two rows for (u, v, 1): scale, then turn, then offset. A positive turn moves u towards smaller v. W of the first: uv set.</summary>
		internal static (System.Numerics.Vector4 U, System.Numerics.Vector4 V) Rows(MapUse m) {
			double c = Math.Cos(m.Rot * Math.PI / 180), s = Math.Sin(m.Rot * Math.PI / 180);
			return (new((float)(c * m.Su), (float)(s * m.Sv), m.Ou, m.Uv), new((float)(-s * m.Su), (float)(c * m.Sv), m.Ov, 0));
		}

		/// <summary>The map is set and its texture is there. Layers of the array are these maps of LayerMaps, in order.</summary>
		internal bool MapOn(int map) => Has(map) && (_missing & 1u << map) == 0;

		/// <summary>Vertices move by a displacement map: at most this far, in model units.</summary>
		internal float Reach => MapOn(18) ? (float)Math.Abs(One(PUSH)) : 0;
		internal bool Displaces => Reach > 0;

		/// <summary>The normal map has red and green only: the shader works blue out.</summary>
		internal void SetTwoChannel(bool on) {
			if (_twoChannel == on) return;
			_twoChannel = on;
			if (WriteBlock(Blends)) { BlockRev++; Changed?.Invoke(this, MatChange.Block); }
		}

		/// <summary>Leaves out maps whose texture is missing. Call it after a map or the textures of the scene changed.
		/// True: other maps are drawn than before.</summary>
		internal bool CheckMaps(Func<int, TexKind> kind) {
			uint missing = 0;
			for (int i = 0; i < Maps.Length; i++) {
				if (!Has(i)) continue;
				int tex = Maps[i].Tex;
				var k = kind(tex);
				if (k == TexKind.Missing) {
					missing |= 1u << i;
					if (_told.Add((i, tex))) Trace.TraceWarning($"material {Name}: {MapName(i)} {tex} is not a texture yet");
				} else if (k == TexKind.Color && Keys.NeedsData(i) && _told.Add((i, -2 - tex)))
					Trace.TraceWarning($"material {Name}: {MapName(i)} {tex} was loaded as \"color\", it needs kind = \"data\"");
			}
			if (missing == _missing) return false;
			_missing = missing;
			MapRev++;
			var change = MatChange.Maps;
			if (WriteBlock(Blends)) { BlockRev++; change |= MatChange.Block; }
			Changed?.Invoke(this, change);
			return true;
		}
		private string MapName(int map) => map - Keys.FREE_MAP is >= 0 and < Keys.MAX_TEXTURES and var free ? TexNames[free] : Keys.All.First(k => k.Slot == map).Name;

		/// <summary>The program for a batch. frame: state of the scene. batch: Tangents, Uv2, VColor it has, Uvx, Peers, Instanced, Fade, Skinned it needs.
		/// holes: its colour texture has some.</summary>
		internal MatKey Key(MatBits frame, MatBits batch, bool holes, bool warm = false) {
			const MatBits ATTRIBUTES = MatBits.Uv2 | MatBits.VColor;
			var bits = warm ? WantWarm : Want;
			if (Alpha == 0 && holes && !Blends) bits |= MatBits.Cutout;
			bits = bits & ~(ATTRIBUTES & ~batch) | batch & (MatBits.Tangents | MatBits.Uvx | MatBits.Peers | MatBits.Instanced | MatBits.Fade | MatBits.Skinned | MatBits.Lmap | MatBits.Probes) | frame;
			bits |= batch & (MatBits.Scatter | MatBits.Impostor);
			return new MatKey((ulong)Keys.Clean(bits), CodeId);
		}

		// ── code and params ──
		private string Included(int slot, string glsl) => MaterialCode.Include(glsl, slot, Scene?._dir ?? ".");

		private string CodeText() {
			if (Code.All(c => c == "")) return "";
			var s = new StringBuilder();
			foreach (string c in Code) s.Append(c).Append('\0');
			return s.Append(ParamGlsl()).Append('\0').Append(TextureGlsl()).ToString();
		}

		/// <summary>The User block for both stages, "" without params.</summary>
		internal string ParamGlsl() => Params.Count == 0 ? "" :
			$"layout(std140) uniform User {{ {string.Concat(Params.Select(p => $"{(p.Value.Value.Length == 1 ? "float" : "vec" + p.Value.Value.Length)} {p.Key}; "))}}};\n";
		/// <summary>The stage's textures, fragment stage.</summary>
		internal string TextureGlsl() => string.Concat(TexNames.Select(n => $"uniform sampler2D {n};\n"));

		/// <summary>Bytes of the User block, 0 without params.</summary>
		internal int UserBytes { get; private set; }
		// std140
		private void PlaceParams() {
			int at = 0;
			foreach (string name in Params.Keys.ToArray()) {
				var p = Params[name]; int n = p.Value.Length, align = n switch { 1 => 4, 2 => 8, _ => 16 };
				p.Offset = (at + align - 1) / align * align;
				at = p.Offset + n * 4;
				Params[name] = p;
			}
			UserBytes = (at + 15) / 16 * 16;
		}

		/// <summary>Values for the User block. own: those of one object, over the material's. code: older snippets with their own block.</summary>
		internal float[] UserBlock(IReadOnlyDictionary<string, float[]>? own = null, MaterialCode? code = null) {
			var block = new float[(code?.Bytes ?? UserBytes) / 4];
			foreach (var (name, p) in code?.Params ?? Params) ParamNow(name, own, code).CopyTo(block, p.Offset / 4);
			return block;
		}
		/// <summary>One value of that block. A param the material no longer has keeps what it was in the snippets.</summary>
		internal float[] ParamNow(string name, IReadOnlyDictionary<string, float[]>? own, MaterialCode? code) {
			float[] was = (code?.Params ?? Params)[name].Value;
			if (own != null && own.TryGetValue(name, out var v) && v.Length == was.Length) return v;
			return Params.TryGetValue(name, out var now) && now.Value.Length == was.Length ? now.Value : was;
		}

		/// <summary>Checks one value of ObjSetParam. Null: no numbers, back to the material's.</summary>
		internal float[]? ObjectParam(int obj, string name, params double[] numbers) {
			if (name == null || !Params.TryGetValue(name, out var p)) throw new ArgumentException($"ObjSetParam: material of object {obj} has no parameter '{name}'");
			if (numbers.Length == 0) return null;
			if (numbers.Length != p.Value.Length) throw new ArgumentException("ObjSetParam: " + CountText(name, p.Value.Length, numbers.Length));
			if (numbers.Any(v => !float.IsFinite((float)v))) throw new ArgumentException($"ObjSetParam: '{name}' is not a number");
			return Array.ConvertAll(numbers, v => (float)v);
		}

		/// <summary>For ObjSetMaterial.</summary>
		internal void CheckOwner(Lua3DScene scene, string call = "ObjSetMaterial") {
			if (Id < 0) throw new ArgumentException($"{call}: material {Name} is disposed");
			if (Scene != scene) throw new ArgumentException($"{call}: this material belongs to another scene");
		}
	}
}
