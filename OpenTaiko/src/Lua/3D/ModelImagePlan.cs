using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Security.Cryptography;

namespace OpenTaiko {
	// immutable after the map's preload starts
	internal sealed class ModelImagePlan {
		private readonly bool _density;
		internal bool Painted { get; init; }
		internal string ImagePath(string file) {
			if (!Painted) return file;
			string alternate = Path.ChangeExtension(file, ".paint.png");
			return File.Exists(alternate) ? alternate : file;
		}
		internal string? EmbeddedPath(string file, int index) {
			if (!Painted) return null;
			string alternate = Path.ChangeExtension(file, $".{index}.paint.png");
			return File.Exists(alternate) ? alternate : null;
		}
		internal bool StreamFiles { get; init; }
		internal ModelImagePlan(bool density = false) => _density = density;
		private readonly Dictionary<string, int> _limits = new(StringComparer.OrdinalIgnoreCase);
		private readonly Dictionary<string, string> _images = new(StringComparer.OrdinalIgnoreCase);
		private readonly HashSet<string> _files = new(StringComparer.OrdinalIgnoreCase);
		private readonly string _suffix = "#" + Guid.NewGuid().ToString("N");
		internal string CacheKey(string path) => _files.Contains(path) ? path + _suffix : Painted ? path + "#paint" : path;

		// the 78 degree camera can shorten only on steep terrain, before roof clearance starts
		internal static bool NearCliff(LuaHeightfield? field, double cell, double range, double x, double z, double radius) {
			if (field == null || cell <= 0 || field.W() < 2 || field.H() < 2) return true;
			int left = Math.Max(0, (int)Math.Floor((x - radius) / cell));
			int right = Math.Min(field.W() - 2, (int)Math.Floor((x + radius) / cell));
			int top = Math.Max(0, (int)Math.Floor((z - radius) / cell));
			int bottom = Math.Min(field.H() - 2, (int)Math.Floor((z + radius) / cell));
			double step = 3.9 * cell * 65535;
			var h = field.Data;
			int w = field.W();
			for (int row = top; row <= bottom; row++) for (int col = left; col <= right; col++) {
				int i = row * w + col;
				int a = h[i], b = h[i + 1], c = h[i + w], d = h[i + w + 1];
				double dx = range * Math.Max(Math.Abs(a - b), Math.Abs(c - d));
				double dz = range * Math.Max(Math.Abs(a - c), Math.Abs(b - d));
				if (dx * dx + dz * dz >= step * step) return true;
			}
			return false;
		}

		internal static int Limit(double diameter, int height, double distance, double fov) {
			if (!(diameter > 0 && height > 0 && distance > diameter / 2 && fov > 0 && fov < 180)) return 2048;
			double focal = height / (2 * Math.Tan(fov * Math.PI / 360));
			double pixels = diameter * focal / Math.Sqrt(distance * distance - diameter * diameter / 4);
			return (int)Math.Clamp(Math.Ceiling(pixels), 16, 2048);
		}

		internal bool Contains(string path) => _files.Contains(path);

		internal string? ImageName(string hash) {
			foreach (var pair in _images) if (pair.Value == hash) return Path.GetFileName(pair.Key);
			return null;
		}

		private string? Image(string path, JsonElement root, JsonElement image, int slot, BinaryReader reader, long start) {
			if (image.TryGetProperty("uri", out var u) && u.GetString() is string uri) {
				if (uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) {
					int comma = uri.IndexOf(',');
					if (comma < 0 || !uri[..comma].EndsWith(";base64", StringComparison.OrdinalIgnoreCase)) return null;
					return Convert.ToHexString(SHA256.HashData(Convert.FromBase64String(uri[(comma + 1)..])));
				}
				string file = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, Uri.UnescapeDataString(uri)));
				file = ImagePath(file);
				if (_images.TryGetValue(file, out string? known)) return known;
				using var stream = File.OpenRead(file);
				return _images[file] = Convert.ToHexString(SHA256.HashData(stream));
			}
			if (!image.TryGetProperty("bufferView", out var index)) return null;
			if (EmbeddedPath(path, slot) is string sidecar) {
				if (_images.TryGetValue(sidecar, out string? known)) return known;
				using var stream = File.OpenRead(sidecar);
				return _images[sidecar] = Convert.ToHexString(SHA256.HashData(stream));
			}
			var view = root.GetProperty("bufferViews")[index.GetInt32()];
			if (view.TryGetProperty("buffer", out var buffer) && buffer.GetInt32() != 0) return null;
			long offset = start + (view.TryGetProperty("byteOffset", out var o) ? o.GetInt32() : 0);
			int count = view.GetProperty("byteLength").GetInt32();
			if (offset < start || count <= 0 || offset + count > reader.BaseStream.Length) return null;
			reader.BaseStream.Position = offset;
			return Convert.ToHexString(SHA256.HashData(reader.ReadBytes(count)));
		}

		// worst world units per uv unit, across all triangles and atlas islands
		internal static double Stretch(double ax, double ay, double az, double bx, double by, double bz,
			double u, double v, double s, double t) {
			double det = u * t - s * v;
			if (Math.Abs(det) < 1e-12) return double.PositiveInfinity;
			// largest singular value of the uv to world derivative
			double xx = 0, xy = 0, yy = 0;
			void Add(double a, double b) {
				double x = a * t - b * v, y = b * u - a * s;
				xx += x * x; xy += x * y; yy += y * y;
			}
			Add(ax, bx); Add(ay, by); Add(az, bz);
			return Math.Sqrt((xx + yy + Math.Sqrt((xx - yy) * (xx - yy) + 4 * xy * xy)) / 2) / Math.Abs(det);
		}

		internal static int Limit(double stretch, double scale, double diameter, int height, double distance, double fov) {
			double depth = distance - diameter * scale;
			if (!(depth > 0 && height > 0 && scale > 0 && fov > 0 && fov < 180)) return int.MaxValue;
			double pixels = stretch * scale * height / (2 * Math.Tan(fov * Math.PI / 360) * depth);
			return pixels > 0 && pixels < int.MaxValue / 2 ? Math.Max(16, (int)Math.Ceiling(pixels * 1.25)) : int.MaxValue;
		}

		private static int[]? UvLimits(JsonElement root, BinaryReader reader, long start, double scale, int height, double distance, double fov) {
			// unsupported layouts keep the original resolution
			if (root.TryGetProperty("extensionsUsed", out _) || reader.BaseStream.Length - start > 64L << 20) return null;
			var limits = new int[root.GetProperty("images").GetArrayLength()];
			var data = reader.ReadBytes(checked((int)(reader.BaseStream.Length - start)));
			(int offset, int stride, int count, int type) Access(int index, int components) {
				var a = root.GetProperty("accessors")[index];
				var view = root.GetProperty("bufferViews")[a.GetProperty("bufferView").GetInt32()];
				int type = a.GetProperty("componentType").GetInt32();
				if (view.GetProperty("buffer").GetInt32() != 0 || a.TryGetProperty("sparse", out _)
					|| (components > 1 ? type != 5126 : type is not (5121 or 5123 or 5125))) throw new InvalidDataException();
				int offset = (view.TryGetProperty("byteOffset", out var o) ? o.GetInt32() : 0)
					+ (a.TryGetProperty("byteOffset", out o) ? o.GetInt32() : 0);
				int stride = view.TryGetProperty("byteStride", out var st) ? st.GetInt32() : components * (type == 5121 ? 1 : type == 5123 ? 2 : 4);
				return (offset, stride, a.GetProperty("count").GetInt32(), type);
			}
			static double Squared(double x, double y, double z) => x * x + y * y + z * z;
			foreach (var mesh in root.GetProperty("meshes").EnumerateArray())
				foreach (var part in mesh.GetProperty("primitives").EnumerateArray()) {
					if (!part.TryGetProperty("material", out var material)) continue;
					var mat = root.GetProperty("materials")[material.GetInt32()];
					if (!mat.TryGetProperty("pbrMetallicRoughness", out var pbr) || !pbr.TryGetProperty("baseColorTexture", out var slot)) continue;
					int image = root.GetProperty("textures")[slot.GetProperty("index").GetInt32()].GetProperty("source").GetInt32();
					if (part.TryGetProperty("targets", out _) || (part.TryGetProperty("mode", out var mode) && mode.GetInt32() != 4)
						|| (slot.TryGetProperty("texCoord", out var channel) && channel.GetInt32() != 0)) return null;
					var attrs = part.GetProperty("attributes");
					var p = Access(attrs.GetProperty("POSITION").GetInt32(), 3);
					var uv = Access(attrs.GetProperty("TEXCOORD_0").GetInt32(), 2);
					var indices = part.TryGetProperty("indices", out var el) ? Access(el.GetInt32(), 1) : default;
					int count = indices.type == 0 ? p.count : indices.count;
					if (count % 3 != 0 || p.count != uv.count) return null;
					int Index(int i) {
						int k = indices.offset + i * indices.stride;
						int n = indices.type switch { 5121 => data[k], 5123 => BitConverter.ToUInt16(data, k), 5125 => BitConverter.ToInt32(data, k), _ => i };
						return n >= 0 && n < p.count ? n : throw new InvalidDataException();
					}
					double D(int i, int j, int c) {
						var a = c < 3 ? p : uv;
						int offset = a.offset + (c % 3) * 4;
						return (double)BitConverter.ToSingle(data, offset + i * a.stride) - BitConverter.ToSingle(data, offset + j * a.stride);
					}
					for (int i = 0; i < count; i += 3) {
						int a = Index(i), b = Index(i + 1), c = Index(i + 2);
						double x = D(b, a, 0), y = D(b, a, 1), z = D(b, a, 2);
						double u = D(c, a, 0), v = D(c, a, 1), w = D(c, a, 2);
						double diameter = Math.Sqrt(Math.Max(Squared(x - u, y - v, z - w), Math.Max(Squared(x, y, z), Squared(u, v, w))));
						double stretch = Stretch(x, y, z, u, v, w, D(b, a, 3), D(b, a, 4), D(c, a, 3), D(c, a, 4));
						limits[image] = Math.Max(limits[image], Limit(stretch, scale, diameter, height, distance, fov));
					}
				}
			return limits;
		}

		// shared images use the highest required density
		internal void Include(string path, double scale, int height, double distance, double fov, int cap = 2048, bool native = false) {
			try {
				path = Path.GetFullPath(path);
				using var reader = new BinaryReader(File.OpenRead(path));
				if (reader.ReadUInt32() != 0x46546C67) return;
				reader.BaseStream.Position = 12;
				int length = reader.ReadInt32();
				if (length <= 0 || length > reader.BaseStream.Length - 20 || reader.ReadUInt32() != 0x4E4F534A) return;
				using var doc = JsonDocument.Parse(reader.ReadBytes(length));
				var root = doc.RootElement;
				if (!root.TryGetProperty("images", out var images)) return;
				double diameter = Diameter(root);
				int limit = _density ? int.MaxValue : Math.Min(cap, Limit(diameter * scale, height, distance, fov));
				int[]? limits = null;
				if (_density && !native && diameter > 0 && reader.BaseStream.Length >= 28L + length) {
					reader.BaseStream.Position = 28L + length;
					try { limits = UvLimits(root, reader, 28L + length, scale, height, distance, fov); }
					catch (Exception e) when (e is InvalidDataException or InvalidOperationException or KeyNotFoundException or ArgumentException or IndexOutOfRangeException or OverflowException) { }
				}
				for (int i = 0; i < images.GetArrayLength(); i++) {
					if (Image(path, root, images[i], i, reader, 28L + length) is not string key) continue;
					int needed = limits != null && limits[i] > 0 ? limits[i] : limit;
					_limits[key] = Math.Max(needed, _limits.GetValueOrDefault(key));
					_files.Add(path);
				}
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or KeyNotFoundException or ArgumentException or IndexOutOfRangeException or FormatException) {
				// preserve the normal loader's error handling
			}
		}

		internal int Size(string hash, int max, int width, int height) {
			if (!_density) return Size(hash, max);
			int shorter = Math.Min(width, height);
			if (shorter <= 0 || !_limits.TryGetValue(hash, out int limit) || limit >= shorter) return max;
			return Math.Min(max, (int)Math.Ceiling((double)limit * Math.Max(width, height) / shorter));
		}

		internal int Size(string hash, int max) =>
			_limits.TryGetValue(hash, out int limit) ? Math.Min(max, limit) : max;

		private static double Diameter(JsonElement root) {
			if (root.TryGetProperty("animations", out _) || root.TryGetProperty("skins", out _)) return 0;
			if (root.TryGetProperty("nodes", out var nodes)) foreach (var node in nodes.EnumerateArray())
				if (node.TryGetProperty("matrix", out _) || node.TryGetProperty("translation", out _)
					|| node.TryGetProperty("rotation", out _) || node.TryGetProperty("scale", out _)) return 0;
			var accessors = root.GetProperty("accessors");
			double[] lo = { double.MaxValue, double.MaxValue, double.MaxValue };
			double[] hi = { double.MinValue, double.MinValue, double.MinValue };
			foreach (var mesh in root.GetProperty("meshes").EnumerateArray())
				foreach (var part in mesh.GetProperty("primitives").EnumerateArray()) {
					var a = accessors[part.GetProperty("attributes").GetProperty("POSITION").GetInt32()];
					if (!a.TryGetProperty("min", out var min) || !a.TryGetProperty("max", out var max)
						|| min.GetArrayLength() != 3 || max.GetArrayLength() != 3) return 0;
					for (int i = 0; i < 3; i++) {
						lo[i] = Math.Min(lo[i], min[i].GetDouble());
						hi[i] = Math.Max(hi[i], max[i].GetDouble());
					}
				}
			double x = hi[0] - lo[0], y = hi[1] - lo[1], z = hi[2] - lo[2];
			return Math.Sqrt(x * x + y * y + z * z);
		}
	}
}
