using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace OpenTaiko {
	// materials of parts with maps
	public sealed partial class GltfModel {
		/// <summary>pixels for one map of a material, kept until a scene has them.</summary>
		internal sealed class MapPicture {
			internal string Key = "", Source = "", Filter = "mipmap";
			internal int Width, Height, WrapU, WrapV;
			internal bool Data, Alpha;
			internal Ktx2? Blocks;                 // a packed KTX2 instead of Read
			internal Func<Ktx2?>? ReadBlocks;
			internal Func<int[]?>? Read;
			private int[]? _px; private WeakReference<int[]>? _seen;
			internal long Bytes => 4L * (_px?.Length ?? 0) + (Blocks?.Data.Length ?? 0);
			internal void Keep(int[] px) { _px = px; _seen = new(px); }
			internal int[]? Take() {
				var px = _px; _px = null;
				if (px != null || _seen?.TryGetTarget(out px) == true) return px;
				px = Read?.Invoke();
				return px != null && px.Length == Width * Height ? px : null;
			}
			internal Ktx2? TakeBlocks() { var b = Blocks ?? ReadBlocks?.Invoke(); Blocks = null; return b; }
			/// <summary>A scene has the picture already, the file can be read again.</summary>
			internal void Drop() {
				if (Read != null) _px = null;
				if (ReadBlocks != null) Blocks = null;
			}
		}
		/// <summary>values for one material. Maps: key, picture, place of the uv.</summary>
		internal sealed class LookPlan {
			internal readonly Dictionary<string, object?> Values = new();
			internal readonly List<(string Key, MapPicture Picture, Dictionary<string, object?> Use)> Maps = new();
			internal readonly List<int> Parts = new();
			internal int Mat;
		}
		private List<LookPlan> _lookPlans = new();
		internal IReadOnlyList<LookPlan> LookPlans => _lookPlans;

		// ---- uv sets ----
		private static bool SameMove(ImportedMap a, ImportedMap b) => a.Ou == b.Ou && a.Ov == b.Ov && a.Su == b.Su && a.Sv == b.Sv && a.Rot == b.Rot;
		private static int SetOf(ImportedMap? map, bool two) => two && map?.TexCoord == 1 ? 1 : 0;
		// drawn with the uv of the part, which have the transform of the base texture in them
		private static bool OnPartUv(ImportedMaterial im, ImportedMap map, bool two) =>
			SetOf(map, two) == SetOf(im.Base, two) && (im.Base is not { Moves: true } b || SameMove(map, b));
		/// <summary>set of the file in the second uv slot, -1 none.</summary>
		private static int SecondSet(ImportedMaterial im, bool two) => UsedMaps(im).Where(m => !OnPartUv(im, m, two)).Select(m => SetOf(m, two)).DefaultIfEmpty(-1).First();
		private static Dictionary<string, object?>? UvOf(ImportedMaterial im, ImportedMap map, bool two) {
			var use = new Dictionary<string, object?>();
			bool own = OnPartUv(im, map, two);
			if (!own && SetOf(map, two) != SecondSet(im, two)) return null;
			if (!own) use["uv"] = 1;
			if (map.Moves && !(own && im.Base is { Moves: true })) {
				use["scale"] = new object?[] { (double)map.Su, (double)map.Sv };
				use["offset"] = new object?[] { (double)map.Ou, (double)map.Ov };
				use["rotate"] = (double)map.Rot;
			}
			return use;
		}
		// the second uv slot, null when neither a map nor a bake reads it
		private float[]? SecondUv(int part) {
			var pr = _prims[part];
			if (PartImport(part) is not { } im) return _options.Lightmap ? pr.Uv2 : null;
			if (_options.Lightmap && SecondSet(im, pr.Uv2 != null) < 0) return pr.Uv2;
			return SecondSet(im, pr.Uv2 != null) switch { 1 => pr.Uv2, 0 => pr.Set0 ?? pr.Uv, _ => null };
		}

		// ---- what a part has ----
		// normal, metal and coat maps need the normals of the file
		private float[]? FileNormals(int part, bool smooth) =>
			smooth || PartImport(part) is { } im && (im.Normal != null || im.Orm != null || im.Layered) ? _prims[part].Nrm : null;
		private const MatBits ATTRIBUTES = MatBits.Tangents | MatBits.Uv2 | MatBits.VColor;
		private MatBits HasOf(int part, bool flat) {
			var pr = _prims[part];
			return PartImport(part) == null ? _options.Lightmap && pr.Uv2 != null ? MatBits.Uv2 : 0
				: (!flat && pr.Tan != null ? MatBits.Tangents : 0) | (SecondUv(part) != null ? MatBits.Uv2 : 0) | (pr.Col != null ? MatBits.VColor : 0);
		}
		/// <summary>vertex data of a part for its material as it is posed now.</summary>
		internal MatBits HasOf(int part) => HasOf(part, FileNormals(part, _smooth) == null);

		// normals under a stretched or mirrored node; tangents follow the surface
		private void NodeNormals(Prim pr) {
			if (BoneOf(pr) != null || pr.Node < 0 || pr.Node >= _global.Length) return;
			var g = _global[pr.Node]; var n = NrmOf(pr);
			double a = g[5] * g[10] - g[9] * g[6], b = g[8] * g[6] - g[4] * g[10], c = g[4] * g[9] - g[8] * g[5];
			double s = g[0] * a + g[1] * b + g[2] * c < 0 ? -1 : 1;
			for (int v = 0; v * 3 < n.Length; v++) {
				double x = n[v * 3], y = n[v * 3 + 1], z = n[v * 3 + 2];
				double ax = s * (a * x + (g[9] * g[2] - g[1] * g[10]) * y + (g[1] * g[6] - g[5] * g[2]) * z);
				double ay = s * (b * x + (g[0] * g[10] - g[8] * g[2]) * y + (g[4] * g[2] - g[0] * g[6]) * z);
				double az = s * (c * x + (g[8] * g[1] - g[0] * g[9]) * y + (g[0] * g[5] - g[4] * g[1]) * z);
				double l = Math.Sqrt(ax * ax + ay * ay + az * az);
				if (l > 1e-12) { _snx[v] = ax / l; _sny[v] = ay / l; _snz[v] = az / l; }
			}
		}
		private bool MirroredNode(Prim pr) => BoneOf(pr) == null && pr.Node >= 0 && pr.Node < _global.Length && _global[pr.Node] is var g
			&& g[0] * (g[5] * g[10] - g[9] * g[6]) + g[1] * (g[8] * g[6] - g[4] * g[10]) + g[2] * (g[4] * g[9] - g[8] * g[5]) < 0;

		// ---- plans, made while the file is read ----
		// maps of the file, key of the material, channels: 0 to 3 of the first image, 4 to 7 of the second, -1 full
		// On: the number that must be above 0
		private static readonly (string First, string Second, string On, string Key, int[] From, bool Data)[] s_layerMaps = {
			("clearcoat", "clearcoatRoughness", "clearcoat", "clearcoatMap", new[] { 0, 5, -1, -1 }, true),
			("clearcoatNormal", "", "clearcoat", "clearcoatNormalMap", new[] { 0, 1, 2, -1 }, true),
			("sheenColor", "sheenRoughness", "sheenColor", "sheenMap", new[] { 0, 1, 2, 7 }, false),
			("specularColor", "specular", "specular", "specularMap", new[] { 0, 1, 2, 7 }, false),
			("iridescence", "iridescenceThickness", "iridescence", "iridescenceMap", new[] { 0, 5, -1, -1 }, true),
			("anisotropy", "", "anisotropy", "anisotropyMap", new[] { 0, 1, 2, -1 }, true),
			("transmission", "", "transmission", "transmissionMap", new[] { 0, -1, -1, -1 }, true),
			("thickness", "", "transmission", "thicknessMap", new[] { -1, 1, -1, -1 }, true),
		};
		private static readonly int[] s_asIs = { 0, 1, 2, -1 }, s_first = { 0, -1, -1, -1 }, s_orm = { 0, 5, 6, -1 };
		private static ImportedMap? LayerMap(ImportedMaterial im, string name, string on) =>
			im.ExtraMaps.TryGetValue(name, out var map) && im.Extra.TryGetValue(on, out var v) && v.Any(c => c > 0) ? map : null;
		private static IEnumerable<ImportedMap> UsedMaps(ImportedMaterial im) => new[] { im.Normal, im.Orm, im.Occlusion, im.Glow }
			.Concat(s_layerMaps.SelectMany(l => new[] { LayerMap(im, l.First, l.On), LayerMap(im, l.Second, l.On) })).OfType<ImportedMap>();

		private void PlanLooks() {
			var plans = new Dictionary<(int, bool), LookPlan>(); var read = new Dictionary<int, (ImportedImage? Image, string Hash)>();
			var told = new HashSet<string>(); int without = 0;
			for (int p = 0; p < _prims.Count; p++) {
				if (_options.Lightmap && (_prims[p].Uv2 == null || PartImport(p) is { } used && SecondSet(used, true) == 0)) without++;
				if (PartImport(p) is not { } im) continue;
				var key = (_prims[p].Mat, _prims[p].Uv2 != null);
				if (!plans.TryGetValue(key, out var plan)) {
					plans[key] = plan = new LookPlan { Mat = key.Mat };
					try { Plan(plan, im, key.Item2, read, told); }
					catch (Exception e) when (e is not OutOfMemoryException) { told.Add($"{im.Name}: {e.Message}"); }
				}
				plan.Parts.Add(p);
			}
			_lookPlans = plans.Values.ToList();
			if (without > 0) told.Add($"lightmap: {without} of {_prims.Count} parts have no second uv, or a map with another uv takes its place");
			foreach (string text in told) System.Diagnostics.Trace.TraceWarning($"MODEL {Path.GetFileName(_file)}: {text}");
		}

		private void Plan(LookPlan plan, ImportedMaterial im, bool two, Dictionary<int, (ImportedImage?, string)> read, HashSet<string> told) {
			var v = plan.Values;
			void Colour(string key, float[] c) { if (Array.TrueForAll(c, float.IsFinite)) v[key] = c.Select(k => (object?)(double)k).ToArray(); }
			void Number(string key, float n) { if (float.IsFinite(n)) v[key] = (double)n; }
			if (im.Name != "") v["name"] = im.Name;
			if (im.Unlit) v["model"] = "unlit";
			// without a base texture the colour is in the picture of the part already
			if (im.Base != null) Colour("color", im.Color[..3]);
			Number("opacity", im.Color[3]);
			v["alphaMode"] = im.Alpha switch { 0 => im.Extra.TryGetValue("transmission", out var through) && through[0] > 0 ? "auto" : "opaque", 1 => "cut", 2 => "blend", _ => "auto" };
			Number("alphaCutoff", im.Cutoff);
			v["doubleSided"] = im.DoubleSided;
			Number("roughness", im.Rough); Number("metalness", im.Metal);
			Colour("emissive", im.Emissive); Number("emissiveStrength", im.EmissiveStrength);
			if (im.VertexColor != "") v["vertexColor"] = im.VertexColor;
			bool glass = im.Extra.TryGetValue("transmission", out var clear) && clear[0] > 0;
			foreach (var (key, n) in im.Extra) if (MaterialKeys.Index(key) >= 0 && (glass || key != "thickness")) { if (n.Length == 1) Number(key, n[0]); else Colour(key, n); }
			if (im.Extra.TryGetValue("attenuationColor", out var dark)) Colour("attenuationColor", Array.ConvertAll(dark, c => (float)LightConvert.ToDisplay(c)));

			// false: left out
			bool Add(string key, ImportedMap? a, ImportedMap? b, int[] from, bool data) {
				var map = a ?? b;
				if (map == null) return false;
				if (UvOf(im, map, two) is not { } use) { told.Add($"{im.Name}: {key} needs a third set of uv, not drawn"); return false; }
				if (a != null && b != null && (SetOf(a, two) != SetOf(b, two) || !SameMove(a, b))) {
					told.Add($"{im.Name}: the two images of {key} have different uv, one is drawn");
					if (from == s_orm) a = null; else b = null;
					map = a ?? b!; use = UvOf(im, map, two);
					if (use == null) return false;
				}
				if (Picture(im, a, b, from, data, read, told, key) is not { } picture) return false;
				plan.Maps.Add((key, picture, use));
				return true;
			}
			if (Add("normalMap", im.Normal, null, s_asIs, true)) Number("normalScale", im.Normal!.Scale);
			float strength = im.Occlusion?.Scale ?? 0;
			if (im.Orm != null && im.Occlusion?.Image == im.Orm.Image && SetOf(im.Orm, two) == SetOf(im.Occlusion, two) && SameMove(im.Orm, im.Occlusion)) Add("ormMap", im.Orm, null, s_asIs, true);
			else if (im.Orm != null && im.Occlusion == null) Add("ormMap", im.Orm, null, s_asIs, true);
			else {
				if (im.Orm != null && (SetOf(im.Orm, two) != SetOf(im.Occlusion, two) || !SameMove(im.Orm, im.Occlusion!))) strength = 0;
				if (im.Orm != null) Add("ormMap", im.Occlusion, im.Orm, s_orm, true); else Add("ormMap", im.Occlusion, null, s_first, true);
			}
			Number("occlusionStrength", strength);
			Add("emissiveMap", im.Glow, null, s_asIs, false);
			foreach (var l in s_layerMaps) Add(l.Key, LayerMap(im, l.First, l.On), LayerMap(im, l.Second, l.On), l.From, l.Data);
		}

		private static int WrapCode(int gl) => gl switch { 33071 => 1, 33648 => 2, _ => 0 };
		private MapPicture? Picture(ImportedMaterial im, ImportedMap? a, ImportedMap? b, int[] from, bool data, Dictionary<int, (ImportedImage? Image, string Hash)> read, HashSet<string> told, string key) {
			(ImportedImage? Image, string Hash) Read(ImportedMap? map) {
				if (map == null) return (null, "");
				if (read.TryGetValue(map.Image, out var known)) return known;
				string error = "no such image"; ImportedImage? image = null; string hash = "";
				if (_mapImages.TryGetValue(map.Image, out var at)) {
					var bytes = at.Read();
					hash = Convert.ToHexString(SHA256.HashData(bytes));
					image = ImportedImage.Read(bytes, im.MaxSize, out error);
				}
				if (image == null) told.Add($"{im.Name}: {key}: {error}");
				return read[map.Image] = (image, hash);
			}
			var (one, hash1) = Read(a); var (two, hash2) = Read(b);
			if (one == null && two == null) return null;
			var wraps = a ?? b!;
			int side = im.MaxSize;
			var p = new MapPicture {
				Key = $"map:{string.Join(',', from)}:{(one != null ? hash1 : "")}:{(two != null ? hash2 : "")}:{side}:{wraps.WrapS}:{wraps.WrapT}:{(im.FilterGiven ? im.Filter ?? "nearest" : "mipmap")}:{data}",
				Source = $"{_file} {key}", Data = data, Alpha = from[3] >= 0, WrapU = WrapCode(wraps.WrapS), WrapV = WrapCode(wraps.WrapT),
				Filter = im.FilterGiven ? im.Filter ?? "nearest" : "mipmap",
				Width = Math.Max(one?.Width ?? 0, two?.Width ?? 0), Height = Math.Max(one?.Height ?? 0, two?.Height ?? 0),
			};
			var at1 = one != null ? _mapImages[a!.Image] : null; var at2 = two != null ? _mapImages[b!.Image] : null;
			if (one?.Blocks != null || two?.Blocks != null) {
				if (from[1] != 1 || from[3] >= 0 || one?.Blocks is not { } blocks) { told.Add($"{im.Name}: {key}: a packed KTX2 cannot be put together with other channels, not drawn"); return null; }
				p.Blocks = blocks;
				p.ReadBlocks = () => ImportedImage.Read(at1!.Read(), side, out _)?.Blocks;
				return p;
			}
			int w = p.Width, h = p.Height;
			p.Read = () => Joined(at1 != null ? ImportedImage.Read(at1.Read(), side, out _) : null, at2 != null ? ImportedImage.Read(at2.Read(), side, out _) : null, from, w, h);
			p.Keep(Joined(one, two, from, w, h));
			return p;
		}

		/// <summary>channels of two images in one, as pixels of a texture entry.</summary>
		internal static int[] Joined(ImportedImage? a, ImportedImage? b, int[] from, int w, int h) {
			byte[]? Sized(ImportedImage? i) => i?.Rgba == null ? null
				: GpuRasterizer.Resized(Lua3DScene.ImageRgba(MemoryMarshal.AsBytes(i.Rgba.AsSpan())), i.Width, i.Height, w, h);
			byte[]? one = Sized(a), two = Sized(b);
			var px = new int[w * h];
			for (int k = 0; k < 4; k++) {
				var src = from[k] < 0 ? null : from[k] < 4 ? one : two;
				int at = from[k] & 3, shift = k == 3 ? 24 : 16 - 8 * k;
				if (k == 3 && from[3] < 0) break;
				for (int i = 0; i < px.Length; i++) {
					int c = src == null ? 255 : src[i * 4 + at];
					px[i] |= (k == 3 ? c ^ 128 : c) << shift;
				}
			}
			return px;
		}

		// ---- in a scene ----
		/// <summary>material per part, null without any.</summary>
		private Material?[]? LooksIn(Lua3DScene scene, int[]? shown, PackLayout l) {
			if (_lookPlans.Count == 0 || scene.ModelLooksOf(_key) is not { } looks || looks.Parts.Length != _prims.Count) return null;
			for (int i = 0; i < (shown?.Length ?? l.Parts.Length); i++) { int p = shown?[i] ?? i; if (looks.Parts[p] != null && l.Parts[p].Count > 0) return looks.Parts; }
			return null;
		}
		private void RegisterLooks(Lua3DScene scene) {
			if (_lookPlans.Count == 0) return;
			int tb = TexBase(scene);
			scene.AddModelLooks(this, _key, _lookPlans, _prims.Count, m => TexId(scene, tb, m >= 0 && m < _matRgb.Length ? m : 0));
		}
		/// <summary>the mesh of the bind pose ahead of the first Pose; null when clips move it or triangles stay floats.</summary>
		internal MeshGeometry? BindAhead() {
			if (AnimCount() > 0 || _prims.Count == 0 || !Packs(1)) return null;
			lock (_reloadLock) return BindMesh(LayoutOf(_smooth, null));
		}
	}
}
