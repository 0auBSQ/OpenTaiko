using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace OpenTaiko {
	/// <summary>one texture of a material. Rot in degrees, WrapS to Min as in the file, 0 = not given.</summary>
	internal sealed class ImportedMap {
		public int Image, TexCoord;
		public float Ou, Ov, Su = 1, Sv = 1, Rot, Scale = 1;   // Scale: strength of a normal or occlusion map
		public int WrapS = 10497, WrapT = 10497, Min, Mag;
		public bool Moves => Ou != 0 || Ov != 0 || Su != 1 || Sv != 1 || Rot != 0;

		/// <summary>uv with the texture transform. A positive Rot turns u towards smaller v.</summary>
		public float[] Apply(float[] uv) {
			double c = Math.Cos(Rot * Math.PI / 180), s = Math.Sin(Rot * Math.PI / 180);
			var r = new float[uv.Length];
			for (int i = 0; i + 1 < uv.Length; i += 2) {
				double u = uv[i] * Su, v = uv[i + 1] * Sv;
				r[i] = (float)(c * u + s * v + Ou);
				r[i + 1] = (float)(c * v - s * u + Ov);
			}
			return r;
		}
		internal ImportedMap Repeated() { var m = (ImportedMap)MemberwiseClone(); m.WrapS = m.WrapT = 10497; return m; }
	}

	// what the materials of a file point into
	internal sealed class GltfTextures(JsonElement root) {
		internal readonly JsonElement[] Textures = GltfWarnings.List(root, "textures"), Samplers = GltfWarnings.List(root, "samplers");
		internal readonly int Images = GltfWarnings.List(root, "images").Length;

		/// <summary>sampler of a texture, null without one.</summary>
		internal JsonElement? SamplerOf(int texture) => GltfWarnings.Int(Textures[texture], "sampler", -1) is >= 0 and int s && s < Samplers.Length ? Samplers[s] : null;
	}

	/// <summary>a glTF material. Colours as in the file, to be used as display colours.</summary>
	internal sealed class ImportedMaterial {
		public string Name = "";
		public float[] Color = { 1, 1, 1, 1 };
		public float Metal = 1, Rough = 1, Cutoff = 0.5f, EmissiveStrength = 1;
		public float[] Emissive = { 0, 0, 0 };
		public int Alpha;   // 0 opaque, 1 mask, 2 blend, -1 by the holes of the base texture (cut at half)
		public bool DoubleSided, Unlit;
		public bool Holes;             // the base texture has texels under half alpha
		public string VertexColor = "";
		public string? Filter;         // null = nearest
		public bool FilterGiven;       // else the maps use mipmaps
		public int MaxSize = 512;      // of every image
		public ImportedMap? Base, Normal, Orm, Occlusion, Glow;
		// names of CreateMaterial where it has the key, "...Texture" of the file without that word
		public Dictionary<string, float[]> Extra = new();
		public Dictionary<string, ImportedMap> ExtraMaps = new();

		private float First(string key, float other) => Extra.TryGetValue(key, out var v) ? v[0] : other;
		internal bool Layered => First("clearcoat", 0) > 0 || First("anisotropy", 0) != 0 || First("iridescence", 0) > 0 || First("transmission", 0) > 0
			|| Extra.TryGetValue("sheenColor", out var sheen) && sheen.Any(c => c > 0);
		private bool Glows => Emissive.Any(c => c > 0) && EmissiveStrength > 0;

		/// <summary>whether a part draws with a material of its own, vertex colours aside.</summary>
		internal bool Needs(ModelOptions o) =>
			o.Maps && !Unlit && (Normal != null || Orm != null || Occlusion != null || Glow != null || Layered)
			|| o.Metal && !Unlit && Orm == null && Metal > 0
			|| o.Emissive && !Unlit && Glow == null && Glows
			|| o.ColorFactor && Base != null && Color.Any(c => c != 1)
			|| o.Alpha && (Alpha == 2 || Alpha == 1 && (Math.Abs(Cutoff - 0.5f) > 0.01f || Color[3] != 1) || Alpha == 0 && Holes);

		/// <summary>the values to draw with: what the options do not follow is neutral.</summary>
		internal ImportedMaterial Drawn(ModelOptions o) {
			var m = (ImportedMaterial)MemberwiseClone();
			if (!o.Maps || Unlit) { m.Normal = m.Orm = m.Occlusion = m.Glow = null; m.Extra = new(); m.ExtraMaps = new(); }
			if (Unlit || m.Orm == null && !o.Metal) m.Metal = 0;
			if (Unlit || m.Glow == null && !o.Emissive) m.Emissive = new float[3];
			bool plain = Base != null && !o.ColorFactor;
			m.Color = new[] { plain ? 1 : Color[0], plain ? 1 : Color[1], plain ? 1 : Color[2], o.ColorFactor || o.Alpha ? Color[3] : 1 };
			if (!o.Alpha) { m.Alpha = -1; m.Cutoff = 0.5f; }
			if (!o.Cull) m.DoubleSided = true;
			m.VertexColor = o.VertexColor;
			if (!o.Samplers) {
				m.Base = m.Base?.Repeated(); m.Normal = m.Normal?.Repeated(); m.Orm = m.Orm?.Repeated(); m.Occlusion = m.Occlusion?.Repeated(); m.Glow = m.Glow?.Repeated();
				m.ExtraMaps = m.ExtraMaps.ToDictionary(e => e.Key, e => e.Value.Repeated());
			}
			return m;
		}

		/// <summary>size and filter of the images: extras, then options, then the sampler.</summary>
		internal void Ask(JsonElement mat, ModelOptions o) {
			var map = Maps().Prepend(Base).FirstOrDefault(m => m != null);
			MaxSize = o.MaxSize;
			Filter = o.Filter != "" ? o.Filter : o.Samplers && map != null ? ModelOptions.FilterOf(map.Mag, map.Min) : null;
			if (GltfWarnings.Has(mat, "extras", JsonValueKind.Object, out var extras)) {
				MaxSize = Math.Clamp(GltfWarnings.Int(extras, "maxSize", MaxSize), 16, 4096);
				if (GltfWarnings.Text(extras, "filter", "") is var f && ModelOptions.IsFilter(f)) Filter = f;
			}
			FilterGiven = Filter != null || o.Samplers && map != null;
			if (Filter == "nearest") Filter = null;
		}

		internal IEnumerable<ImportedMap> Maps() => new[] { Normal, Orm, Occlusion, Glow }.Concat(ExtraMaps.Values).OfType<ImportedMap>();

		/// <summary>drop the maps whose image is missing; number of them.</summary>
		internal int DropMaps(Func<int, bool> there) {
			int before = Maps().Count();
			if (Normal != null && !there(Normal.Image)) Normal = null;
			if (Orm != null && !there(Orm.Image)) Orm = null;
			if (Occlusion != null && !there(Occlusion.Image)) Occlusion = null;
			if (Glow != null && !there(Glow.Image)) Glow = null;
			foreach (string key in ExtraMaps.Where(e => !there(e.Value.Image)).Select(e => e.Key).ToArray()) ExtraMaps.Remove(key);
			return before - Maps().Count();
		}

		// ---- reading ----
		// value names and defaults; the key is the name without Factor or Strength
		private static readonly Dictionary<string, (string Name, float[] Default)[]> s_layers = new() {
			["KHR_materials_clearcoat"] = [("clearcoatFactor", [0]), ("clearcoatRoughnessFactor", [0])],
			["KHR_materials_sheen"] = [("sheenColorFactor", [0, 0, 0]), ("sheenRoughnessFactor", [0])],
			["KHR_materials_anisotropy"] = [("anisotropyStrength", [0]), ("anisotropyRotation", [0])],
			["KHR_materials_iridescence"] = [("iridescenceFactor", [0]), ("iridescenceIor", [1.3f]), ("iridescenceThicknessMinimum", [100]), ("iridescenceThicknessMaximum", [400])],
			["KHR_materials_transmission"] = [("transmissionFactor", [0])],
			["KHR_materials_specular"] = [("specularFactor", [1]), ("specularColorFactor", [1, 1, 1])],
			["KHR_materials_ior"] = [("ior", [1.5f])],
			["KHR_materials_volume"] = [("thicknessFactor", [0]), ("attenuationDistance", [0]), ("attenuationColor", [1, 1, 1])],   // distance 0 = none
			["KHR_materials_dispersion"] = [("dispersion", [0])],
		};
		/// <summary>drawn when the part has a material of its own.</summary>
		internal static bool Drawable(string extension) => extension is "KHR_materials_unlit" or "KHR_materials_emissive_strength"
			|| s_layers.ContainsKey(extension) && extension is not "KHR_materials_dispersion";
		/// <summary>may stand in extensionsRequired.</summary>
		internal static bool Supported(string extension) => s_layers.ContainsKey(extension) || extension.StartsWith("VRM", StringComparison.Ordinal)
			|| extension is "KHR_mesh_quantization" or "KHR_texture_transform" or "KHR_lights_punctual" or "KHR_materials_unlit" or "KHR_materials_emissive_strength" or "EXT_texture_webp";

		/// <summary>image of a texture, -1 without one.</summary>
		internal static int ImageOf(GltfTextures file, int texture) {
			if (texture < 0 || texture >= file.Textures.Length) return -1;
			var t = file.Textures[texture];
			int image = GltfWarnings.Int(t, "source", -1);
			foreach (string name in new[] { "EXT_texture_webp", "KHR_texture_basisu" })
				if (image < 0 && GltfWarnings.Has(t, "extensions", JsonValueKind.Object, out var e) && e.TryGetProperty(name, out var other)) image = GltfWarnings.Int(other, "source", -1);
			return image >= 0 && image < file.Images ? image : -1;
		}

		private static ImportedMap? Map(GltfTextures file, JsonElement owner, string name, ref int lost) {
			if (!GltfWarnings.Has(owner, name, JsonValueKind.Object, out var slot)) return null;
			int texture = GltfWarnings.Int(slot, "index", -1), image = ImageOf(file, texture);
			if (image < 0) { lost++; return null; }
			var map = new ImportedMap { Image = image, TexCoord = GltfWarnings.Int(slot, "texCoord", 0),
				Scale = (float)GltfWarnings.Num(slot, "scale", GltfWarnings.Num(slot, "strength", 1)) };
			if (GltfWarnings.Has(slot, "extensions", JsonValueKind.Object, out var e) && e.TryGetProperty("KHR_texture_transform", out var move)) {
				float[] offset = Floats(move, "offset", [0, 0]), scale = Floats(move, "scale", [1, 1]);
				(map.Ou, map.Ov, map.Su, map.Sv) = (offset[0], offset[1], scale[0], scale[1]);
				map.Rot = (float)(GltfWarnings.Num(move, "rotation", 0) * 180 / Math.PI);
				map.TexCoord = GltfWarnings.Int(move, "texCoord", map.TexCoord);
			}
			if (file.SamplerOf(texture) is { } s) {
				map.WrapS = GltfWarnings.Int(s, "wrapS", 10497); map.WrapT = GltfWarnings.Int(s, "wrapT", 10497);
				map.Min = GltfWarnings.Int(s, "minFilter", 0); map.Mag = GltfWarnings.Int(s, "magFilter", 0);
			}
			return map;
		}

		// one number or a list; short or wrong ones give the default
		private static float[] Floats(JsonElement e, string name, float[] other) {
			if (other.Length == 1) return [(float)GltfWarnings.Num(e, name, other[0])];
			var v = GltfWarnings.List(e, name);
			return v.Length < other.Length || v.Any(c => c.ValueKind != JsonValueKind.Number) ? other : v.Take(other.Length).Select(c => (float)c.GetDouble()).ToArray();
		}

		/// <summary>lost: textures without an image.</summary>
		internal static ImportedMaterial Read(GltfTextures file, JsonElement mat, out int lost) {
			lost = 0;
			var m = new ImportedMaterial {
				Name = GltfWarnings.Text(mat, "name", ""),
				Emissive = Floats(mat, "emissiveFactor", [0, 0, 0]),
				Alpha = GltfWarnings.Mode(mat) switch { "MASK" => 1, "BLEND" => 2, _ => 0 },
				Cutoff = (float)GltfWarnings.Num(mat, "alphaCutoff", 0.5),
				DoubleSided = GltfWarnings.Has(mat, "doubleSided", JsonValueKind.True, out _),
				Normal = Map(file, mat, "normalTexture", ref lost), Occlusion = Map(file, mat, "occlusionTexture", ref lost), Glow = Map(file, mat, "emissiveTexture", ref lost),
			};
			if (GltfWarnings.Has(mat, "pbrMetallicRoughness", JsonValueKind.Object, out var pbr)) {
				m.Color = Floats(pbr, "baseColorFactor", [1, 1, 1, 1]);
				m.Metal = (float)GltfWarnings.Num(pbr, "metallicFactor", 1); m.Rough = (float)GltfWarnings.Num(pbr, "roughnessFactor", 1);
				m.Base = Map(file, pbr, "baseColorTexture", ref lost); m.Orm = Map(file, pbr, "metallicRoughnessTexture", ref lost);
			}
			if (!GltfWarnings.Has(mat, "extensions", JsonValueKind.Object, out var all)) return m;
			foreach (var ext in all.EnumerateObject()) {
				if (ext.Name == "KHR_materials_unlit") m.Unlit = true;
				if (ext.Name == "KHR_materials_emissive_strength") m.EmissiveStrength = (float)GltfWarnings.Num(ext.Value, "emissiveStrength", 1);
				if (!s_layers.TryGetValue(ext.Name, out var values) || ext.Value.ValueKind != JsonValueKind.Object) continue;
				foreach (var (key, other) in values) m.Extra[key.Replace("Factor", "").Replace("Strength", "")] = Floats(ext.Value, key, other);
				foreach (var p in ext.Value.EnumerateObject())
					if (p.Name.EndsWith("Texture") && Map(file, ext.Value, p.Name, ref lost) is { } map) m.ExtraMaps[p.Name[..^7]] = map;
			}
			if (m.Extra.TryGetValue("anisotropyRotation", out var turn)) m.Extra["anisotropyRotation"] = [(float)(turn[0] * 180 / Math.PI)];
			if (m.Extra.Remove("iridescenceThicknessMinimum", out var low) && m.Extra.Remove("iridescenceThicknessMaximum", out var high))
				m.Extra["iridescenceThickness"] = [low[0], high[0]];
			return m;
		}
	}

	// place of an image: a stretch of a file (Length -1: all of it) or bytes
	internal sealed record ImageSource(string? File, long Offset, int Length, byte[]? Bytes) {
		internal byte[] Read() {
			if (Bytes != null) return Bytes;
			if (Length < 0) return System.IO.File.ReadAllBytes(File!);
			using var file = System.IO.File.OpenRead(File!);
			var data = new byte[Length];
			file.Position = Offset;
			file.ReadExactly(data);
			return data;
		}
	}

	/// <summary>pixels of a map: Rgba (red in the low byte, top row first, alpha as stored) or Blocks for a packed KTX2.</summary>
	internal sealed class ImportedImage {
		internal int Width { get; private init; }
		internal int Height { get; private init; }
		internal uint[]? Rgba { get; private init; }
		internal Ktx2? Blocks { get; private init; }

		internal static ImportedImage? Read(byte[] file, int maxSize, out string error) {
			error = "";
			if (Ktx2.Is(file)) {
				if (Ktx2.Read(new MemoryStream(file), maxSize, out error) is not { } ktx) return null;
				if (ktx.Format.Name != "rgba8") return new() { Width = ktx.Width, Height = ktx.Height, Blocks = ktx };
				var plain = new uint[ktx.Width * ktx.Height];
				Buffer.BlockCopy(ktx.Data, 0, plain, 0, plain.Length * 4);
				return new() { Width = ktx.Width, Height = ktx.Height, Rgba = plain };
			}
			using var codec = SkiaSharp.SKCodec.Create(new MemoryStream(file));
			if (codec == null) { error = "unknown picture format"; return null; }
			if (Math.Max(codec.Info.Width, codec.Info.Height) > 16384) { error = $"picture of {codec.Info.Width}x{codec.Info.Height} is over 16384"; return null; }
			var info = new SkiaSharp.SKImageInfo(codec.Info.Width, codec.Info.Height, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Unpremul);
			using var bitmap = new SkiaSharp.SKBitmap(info);
			var result = codec.GetPixels(info, bitmap.GetPixels());
			if (result is not (SkiaSharp.SKCodecResult.Success or SkiaSharp.SKCodecResult.IncompleteInput)) { error = "picture: " + result; return null; }
			int w = info.Width, h = info.Height, side = Math.Max(w, h);
			using var small = side > maxSize ? bitmap.Resize(info.WithSize(Math.Max(1, w * maxSize / side), Math.Max(1, h * maxSize / side)), SkiaSharp.SKFilterQuality.Medium) : null;
			var used = small ?? bitmap;
			return new() { Width = used.Width, Height = used.Height, Rgba = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(used.GetPixelSpan()).ToArray() };
		}
	}

	/// <summary>a lamp of a model file, in model space at the bind pose.</summary>
	public sealed class ModelLight {
		public readonly string type, name;      // "point", "spot" or "directional"; name of the light, else of its node
		public readonly double r, g, b, intensity;   // as in the file
		public readonly double range;           // 0 = no end
		public readonly double inner, outer;    // spot: half angles in degrees
		public readonly int node;
		public readonly double x, y, z, dx, dy, dz;   // place and direction

		internal ModelLight(JsonElement light, int node, string nodeName, double[] m) {
			type = GltfWarnings.Text(light, "type", "");
			name = GltfWarnings.Text(light, "name", "") is { Length: > 0 } own ? own : nodeName;
			var c = GltfWarnings.List(light, "color");
			(r, g, b) = c.Length > 2 && c.All(k => k.ValueKind == JsonValueKind.Number) ? (c[0].GetDouble(), c[1].GetDouble(), c[2].GetDouble()) : (1, 1, 1);
			intensity = GltfWarnings.Num(light, "intensity", 1);
			range = GltfWarnings.Num(light, "range", 0);
			if (GltfWarnings.Has(light, "spot", JsonValueKind.Object, out var spot)) {
				inner = GltfWarnings.Num(spot, "innerConeAngle", 0) * 180 / Math.PI;
				outer = GltfWarnings.Num(spot, "outerConeAngle", Math.PI / 4) * 180 / Math.PI;
			}
			this.node = node;
			(x, y, z) = (m[12], m[13], m[14]);
			double l = Math.Sqrt(m[8] * m[8] + m[9] * m[9] + m[10] * m[10]);
			if (l > 1e-12) (dx, dy, dz) = (0 - m[8] / l, 0 - m[9] / l, 0 - m[10] / l);
		}
	}

	/// <summary>a material as the model file has it, before the load options.</summary>
	public sealed class ModelMaterial {
		public readonly string name;
		public readonly double r, g, b, a;
		public readonly double metal, rough;
		public readonly string alpha;   // "opaque", "mask" or "blend"
		public readonly double cutoff;
		public readonly double emissiveR, emissiveG, emissiveB, emissiveStrength;
		public readonly bool doubleSided, unlit;
		public readonly bool baseMap, normalMap, ormMap, occlusionMap, emissiveMap;

		internal ModelMaterial(ImportedMaterial m) {
			name = m.Name;
			(r, g, b, a) = (m.Color[0], m.Color[1], m.Color[2], m.Color[3]);
			(metal, rough, cutoff) = (m.Metal, m.Rough, m.Cutoff);
			alpha = m.Alpha == 1 ? "mask" : m.Alpha == 2 ? "blend" : "opaque";
			(emissiveR, emissiveG, emissiveB, emissiveStrength) = (m.Emissive[0], m.Emissive[1], m.Emissive[2], m.EmissiveStrength);
			(doubleSided, unlit) = (m.DoubleSided, m.Unlit);
			(baseMap, normalMap, ormMap, occlusionMap, emissiveMap) = (m.Base != null, m.Normal != null, m.Orm != null, m.Occlusion != null, m.Glow != null);
		}
	}
}
