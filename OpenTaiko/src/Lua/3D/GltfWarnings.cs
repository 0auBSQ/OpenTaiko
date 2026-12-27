using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace OpenTaiko {
	// what a glTF file holds and the loader drops
	internal sealed class GltfWarnings {
		private static readonly HashSet<string> s_logged = new(StringComparer.OrdinalIgnoreCase);
		private int _bigW, _bigH, _unread;
		// usual in files, only in Warnings()
		private const string METAL = "metal value without a map: only with {metal = true}", SHINE = "emissive value without a map: only with {emissive = true}";
		private bool _holes, _blend;

		// shared images: file size, no alpha, has holes
		private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (int W, int H, bool Opaque, bool Holes)> s_images = new();
		internal static void Forget() => s_images.Clear();

		// a decoded base colour image; key: its share key. True: has holes
		internal bool Image(JsonElement material, int[] pixels, bool opaque, string? key, int w, int h) {
			bool holes = !opaque && Array.Exists(pixels, p => p < 0);
			if (key != null) s_images[key] = (w, h, opaque, holes);
			Note(material, opaque, holes);
			return holes;
		}
		// an image another model decoded
		internal bool Known(string key, JsonElement material, bool capped) {
			if (!s_images.TryGetValue(key, out var i)) return false;
			if (capped && Math.Max(i.W, i.H) > 512) Scaled(i.W, i.H);
			Note(material, i.Opaque, i.Holes);
			return i.Holes;
		}
		private void Note(JsonElement material, bool opaque, bool holes) {
			string mode = Mode(material);
			if (mode == "BLEND" && !opaque) _blend = true;
			if (mode == "OPAQUE" && holes) _holes = true;
		}
		internal void Scaled(int w, int h) { if ((long)w * h > (long)_bigW * _bigH) { _bigW = w; _bigH = h; } }
		internal void Unread(int count = 1) => _unread += count;

		internal static string Mode(JsonElement material) => Text(material, "alphaMode", "OPAQUE");
		// a value of the wrong kind counts as not given
		internal static bool Has(JsonElement e, string name, JsonValueKind kind, out JsonElement v) {
			v = default;
			return e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out v) && v.ValueKind == kind;
		}
		internal static string Text(JsonElement e, string name, string other) => Has(e, name, JsonValueKind.String, out var v) ? v.GetString() ?? other : other;
		internal static int Int(JsonElement e, string name, int other) => Has(e, name, JsonValueKind.Number, out var v) && v.TryGetInt32(out int i) ? i : other;
		internal static double Num(JsonElement e, string name, double other) => Has(e, name, JsonValueKind.Number, out var v) ? v.GetDouble() : other;
		internal static JsonElement[] List(JsonElement e, string name) => Has(e, name, JsonValueKind.Array, out var v) ? v.EnumerateArray().ToArray() : [];
		private static IEnumerable<string> Extensions(JsonElement e) =>
			e.TryGetProperty("extensions", out var v) && v.ValueKind == JsonValueKind.Object ? v.EnumerateObject().Select(p => p.Name) : [];

		// one line per kind that is dropped or waits for an option. tiles: material index; needs: material index, drawn with a
		// material of its own; repeats: largest uv range that shares its vertex with a second set
		internal string Finish(JsonElement root, ModelOptions options, bool coloured, Func<int, bool> tiles, Func<int, bool> needs, int repeats) {
			var lines = new List<string>();
			void Add(bool found, string line) { if (found) lines.Add(line); }

			// geometry
			int sets = 1; var modes = new SortedSet<int>(); bool weights = false;
			foreach (var mesh in List(root, "meshes")) foreach (var prim in List(mesh, "primitives")) {
				if (Int(prim, "mode", 4) is >= 0 and < 4 and int mode) modes.Add(mode);
				if (!prim.TryGetProperty("attributes", out var attributes)) continue;
				foreach (var a in attributes.EnumerateObject()) {
					if (a.Name.StartsWith("TEXCOORD_") && int.TryParse(a.Name.AsSpan(9), out int set)) sets = Math.Max(sets, set + 1);
					else if (a.Name is "JOINTS_1" or "WEIGHTS_1") weights = true;
				}
			}
			Add(modes.Count > 0, $"points and lines: not drawn (mode {string.Join(", ", modes)})");
			Add(sets > 2, $"extra uv sets: only the first two of {sets} are loaded");
			Add(repeats > 8, $"uv covers {repeats} repeats: less exact");
			Add(coloured && options.VertexColor == "", "vertex colours: only with {vertexColor = true}");
			Add(weights, "more than 4 joints per vertex: the 4 strongest are used");

			// materials
			var materials = List(root, "materials"); var textures = new GltfTextures(root);
			bool normal = false, orm = false, glow = false, occlusion = false, tint = false, cutoff = false, uvSet = false, linear = false, metal = false, shine = false;
			var wraps = new SortedSet<string>(); var ignored = new SortedSet<string>(StringComparer.Ordinal);
			for (int m = 0; m < materials.Length; m++) {
				var mat = ImportedMaterial.Read(textures, materials[m], out _);
				if (!options.Maps) {
					normal |= mat.Normal != null; orm |= mat.Orm != null; occlusion |= mat.Occlusion != null; glow |= mat.Glow != null;
				}
				foreach (string e in Extensions(materials[m])) if (!needs(m) || !ImportedMaterial.Drawable(e)) ignored.Add(e);
				uvSet |= mat.Maps().Append(mat.Base).Any(map => map?.TexCoord > 1);
				metal |= !mat.Unlit && (mat.Orm == null || !options.Maps) && mat.Metal > 0;
				shine |= !mat.Unlit && (mat.Glow == null || !options.Maps) && mat.Emissive.Any(c => c > 0);
				cutoff |= mat.Alpha == 1 && Math.Abs(mat.Cutoff - 0.5) > 0.01;
				if (mat.Alpha == 2 && mat.Color[3] < 1) _blend = true;
				if (mat.Base == null) continue;
				tint |= mat.Color.Take(3).Any(c => c < 0.999);
				bool asked = materials[m].TryGetProperty("extras", out var ex) && ex.ValueKind == JsonValueKind.Object && ex.TryGetProperty("filter", out _);
				linear |= !asked && mat.Base.Mag == 9729;
				foreach (int wrap in new[] { mat.Base.WrapS, mat.Base.WrapT })
					if (wrap != 10497 && tiles(m)) wraps.Add(wrap == 33071 ? "clamp" : "mirror");
			}
			Add(normal, "normal textures: ignored");
			Add(orm, "metal and roughness textures: ignored");
			Add(occlusion, "occlusion textures: ignored");
			Add(glow, "emissive textures: ignored");
			Add(uvSet, "a texture on the third uv set or later: read with the first one");
			Add(metal && !options.Metal, METAL);
			Add(shine && !options.Emissive, SHINE);
			Add(tint && !options.ColorFactor, "base colour factor on a textured material: only with {colorFactor = true}");
			Add(_blend && !options.Alpha, "alpha mode BLEND: a texel is solid or cut out, blends with {alpha = true}");
			Add(cutoff && !options.Alpha, "alpha cutoff: always 0.5, follows the file with {alpha = true}");
			Add(_holes && !options.Alpha, "alpha mode OPAQUE: texels under half alpha are cut out, solid with {alpha = true}");
			Add(!options.Cull && materials.Select(m => m.TryGetProperty("doubleSided", out var d) && d.ValueKind == JsonValueKind.True).Distinct().Count() > 1,
				"single sided materials: drawn on both sides, culled with {cull = true}");
			Add(wraps.Count > 0 && !options.Samplers, $"texture wrap mode {string.Join(", ", wraps)}: textures always repeat, follows the file with {{samplers = true}}");
			Add(linear && !options.Samplers && options.Filter == "", "linear texture filter: drawn as nearest, set \"filter\" in the material's extras or load with {samplers = true}");
			Add(_bigW > 0, $"textures over 512 pixels: scaled down (largest {_bigW}x{_bigH}), set \"maxSize\" in the material's extras or load with {{maxSize = 1024}}");
			Add(_unread > 0, $"textures that could not be read: replaced by the flat colour ({_unread})");

			// scene
			var nodes = List(root, "nodes");
			Add(List(root, "scenes").Length > 1, "several scenes: all are drawn");
			Add(List(root, "cameras").Length > 0, "cameras: ignored");
			Add(nodes.SelectMany(Extensions).Contains("KHR_lights_punctual"), "lights: listed by Lights(), they light nothing");
			var known = new HashSet<string> { "KHR_mesh_quantization", "KHR_texture_transform", "KHR_lights_punctual", "EXT_texture_webp" };
			var required = List(root, "extensionsRequired").Select(e => e.GetString() ?? "").ToHashSet();
			var used = new SortedSet<string>(ignored.Concat(nodes.SelectMany(Extensions)).Concat(required.Where(e => !ImportedMaterial.Supported(e) || e.StartsWith("VRM"))), StringComparer.Ordinal);
			used.ExceptWith(known);
			Add(used.Count > 0, "extensions: ignored (" + string.Join(", ", used.Select(e => required.Contains(e) ? e + " required" : e)) + ")");
			return string.Join('\n', lines);
		}

		// once per line and file while the game runs
		internal static void Log(string file, string lines) {
			if (lines.Length == 0) return;
			foreach (string line in lines.Split('\n')) {
				if (line is METAL or SHINE) continue;
				lock (s_logged) if (!s_logged.Add(file + "|" + line)) continue;
				System.Diagnostics.Trace.TraceWarning($"MODEL {Path.GetFileName(file)}: {line}");
			}
		}
	}
}
