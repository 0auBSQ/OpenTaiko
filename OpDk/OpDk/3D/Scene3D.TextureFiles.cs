using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace OpDk {
	// textures read from files
	public partial class Scene3D {
		internal string _dir = ".";   // stage folder
		internal bool NeedsPixels => _renderer != _gpuRasterizer;

		/// <summary>longest side of a picture file at a 3D quality level. card: limit of the graphics card, 0 unknown.</summary>
		internal static int TextureLimit(string quality, int card) {
			int side = quality switch { "low" => 512, "medium" => 1024, "high" => 2048, _ => 4096 };
			return card > 0 ? Math.Min(side, card) : side;
		}
		internal static int TextureLimit() => TextureLimit(Scenes3D.Quality(), GraphicsInfo.MaxTextureSize);

		/// <summary>Read a picture, .hdr or KTX2 file of the stage into texture <paramref name="id"/>. False with a log
		/// line when it cannot be read; the id then keeps what it had.</summary>
		public bool LoadTexture(int id, string path) => LoadTexture(id, path, null);

		/// <summary>Options: kind ("color" or "data"), wrap ("repeat", "clamp", "mirror" or {u, v}), filter (names of
		/// SetTextureFilter, default "mipmap"), maxSize (16 to 4096). An unknown option is an error.</summary>
		public bool LoadTexture(int id, string path, object? options) {
			var t = Table.Expect(options, "LoadTexture");
			var o = new TextureOptions(t);
			if (_disposedValue) return false;
			string error;
			try { error = ReadTexture(id, StageFiles.Any(_dir, path ?? ""), o); }
			catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { error = e.Message; }
			if (error.Length == 0) return true;
			Trace.TraceWarning($"LoadTexture {path}: {error}");
			return false;
		}

		private readonly struct TextureOptions {
			internal readonly bool Data;
			internal readonly int WrapU, WrapV, Filter = 2, MaxSize = 4096;

			// a map of a material file, null and 0: default
			internal TextureOptions(in MapFile f) {
				Data = f.Data;
				if (f.WrapU != null) WrapU = One("wrap", f.WrapU, Wraps);
				if (f.WrapV != null) WrapV = One("wrap", f.WrapV, Wraps);
				if (f.Filter != null) Filter = FilterCode(f.Filter);
				if (f.MaxSize > 0) MaxSize = f.MaxSize;
			}
			internal TextureOptions(Table? t) {
				if (t == null) return;
				foreach (object k in t.Keys) {
					object? v = t[k];
					switch (k as string) {
						case "kind": Data = One("kind", v, "color", "data") == 1; break;
						case "filter": Filter = FilterCode(Filters[One("filter", v, Filters)]); break;
						case "wrap":
							WrapU = One("wrap", Table.Of(v) is Table u ? u[1] : v, Wraps);
							WrapV = One("wrap", Table.Of(v) is Table w ? w[2] : v, Wraps);
							break;
						case "maxSize":
							double n = v switch { long l => l, double d => d, _ => double.NaN };
							if (double.IsNaN(n)) throw new ArgumentException("LoadTexture: 'maxSize' is not a number");
							MaxSize = (int)Math.Clamp(n, 16, 4096);
							break;
						default: throw new ArgumentException($"LoadTexture: unknown key '{k}' (kind, wrap, filter, maxSize)");
					}
				}
			}
			private static readonly string[] Filters = ["nearest", "linear", "mipmap", "aniso", "aniso2", "aniso4", "aniso8", "aniso16"], Wraps = ["repeat", "clamp", "mirror"];
			private static int One(string key, object? value, params string[] names) {
				int i = Array.IndexOf(names, value as string);
				return i >= 0 ? i : throw new ArgumentException($"LoadTexture: '{key}' has no value '{value ?? "nil"}' ({string.Join(", ", names)})");
			}
		}

		// "" or why the file was not taken
		private string ReadTexture(int id, string file, in TextureOptions o) {
			if (!File.Exists(file)) return "file not found";
			int limit = Math.Min(o.MaxSize, TextureLimit());
			var head = new byte[12];
			using (var s = File.OpenRead(file)) s.ReadAtLeast(head, head.Length, false);
			string ext = Path.GetExtension(file).ToLowerInvariant();
			bool data = o.Data;

			if (ext == ".hdr" || head.AsSpan().StartsWith("#?R"u8)) {
				var image = HdrImage.Read(file, limit, out string error);
				if (image == null) return error;
				var e = FileEntry(id, file, null, image.Width, image.Height, 2, o);
				int w = image.Width, h = image.Height;
				e.Half = image.Pixels;
				e.ReadHalf = () => HdrImage.Read(file, limit, out _) is { } i && i.Width == w && i.Height == h ? i.Pixels : null;
				e.Reload = () => (e.Half ?? e.ReadHalf?.Invoke()) is { } px ? HalfPixels(px, data) : null;
				e.Opaque = true;
				(e.AvR, e.AvG, e.AvB) = Average(image.Pixels, data);
				CacheBlocks(e, null);
			} else if (ext == ".ktx2" || Ktx2.Is(head)) {
				var image = ReadKtx(file, limit, out int read, out string error);
				if (image == null) return error;
				var f = image.Format;
				if (f.Block > 1 && _gpuRasterizer != null && !(_card ??= TextureBlocks.Probe(Game.Gl)).Contains((BlockFormat)f.Gl))
					return $"this graphics card cannot read {f.Name}";
				if (f.GlSrgb != 0 && image.Srgb == data)
					Trace.TraceWarning($"LoadTexture {file}: the file is marked {(image.Srgb ? "sRGB" : "linear")}, read as {(data ? "data" : "color")}");
				int w = image.Width, h = image.Height, levels = image.Levels, most = GraphicsInfo.MaxTextureSize;
				if (f.Block > 1 && (w % 4 != 0 || h % 4 != 0)) return $"{f.Name} needs sides that are multiples of 4, not {w}x{h}";
				if (most > 0 && Math.Max(w, h) > most) return $"{w}x{h} is over the {most} pixels of this graphics card";
				var e = FileEntry(id, file, null, w, h, f.Hdr ? 2 : 1, o);
				e.Packed = f;
				e.TwoChannel = f.TwoChannel;
				e.Opaque = f.Name is "bc1" or "bc4" or "bc5" or "bc6h" or "etc2" or "eac1" or "eac2";
				(e.AvR, e.AvG, e.AvB) = Average(image, data);
				TextureBlocks Blocks(Ktx2 k) => new((BlockFormat)f.Gl, k.Data) { Levels = levels };
				Ktx2? Again() => Ktx2.Read(file, read, out _) is { } k && k.Format == f && k.Width == w && k.Height == h && k.Levels == levels ? k : null;
				e.Blocks = Blocks(image);
				e.ReadBlocks = () => Again() is { } k ? Blocks(k) : null;
				e.Reload = () => Again() is { } k ? KtxPixels(k, data) : null;
			} else {
				var rgba = CTexture.ReadFileRGBA(file, limit, out int w, out int h);
				if (rgba == null) return "not a picture";
				bool alpha = false;
				for (int i = 3; i < rgba.Length && !alpha; i += 4) alpha = rgba[i] != 255;
				var e = FileEntry(id, file, alpha ? ImageRgba(rgba) : ImageRgb(rgba, w, h), w, h, alpha ? 1 : 0, o);
				e.Reload = () => CTexture.ReadFileRGBA(file, limit, out int rw, out int rh) is { } px && rw == w && rh == h
					? alpha ? ImageRgba(px) : ImageRgb(px, w, h) : null;
				if (_blockFolder != null) {
					using var codec = SkiaSharp.SKCodec.Create(file);
					CacheBlocks(e, null, codec?.Info.Width ?? 0, codec?.Info.Height ?? 0);
				}
			}
			var made = _tex[id];
			if (NeedsPixels && made.FileOnly && made.ReadPix()) { made.Half = null; made.Blocks = null; }
			if (made.Pix != null) KeepOnCard(made);
			StreamIn(id);
			RtEdit();
			return "";
		}
		private BlockFormat[]? _card;

		private TexEntry FileEntry(int id, string file, int[]? px, int w, int h, int fmt, in TextureOptions o) {
			SetTexPixels(id, px, w, h);
			var e = _tex[id];
			e.Fmt = fmt; e.Data = o.Data; e.WrapU = o.WrapU; e.WrapV = o.WrapV; e.Filter = o.Filter;
			e.Source = file;
			e.GpuOnly = e.Evicted = px == null;
			e.SubRev = 0;
			return e;
		}

		// block formats need a first level with sides of 4n: takes a larger one when the limit falls on another size
		private static Ktx2? ReadKtx(string file, int limit, out int read, out string error) {
			for (read = limit; ; read *= 2) {
				var image = Ktx2.Read(file, read, out error);
				if (image == null || image.Format.Block == 1 || read >= 16384 || (image.Width % 4 == 0 && image.Height % 4 == 0)) return image;
			}
		}

		internal static int[] ImageRgba(ReadOnlySpan<byte> rgba) {
			var px = new int[rgba.Length / 4];
			for (int i = 0, o = 0; i < px.Length; i++, o += 4)
				px[i] = ((rgba[o + 3] ^ 128) << 24) | (rgba[o] << 16) | (rgba[o + 1] << 8) | rgba[o + 2];
			return px;
		}

		private static ushort[]? s_display;
		/// <summary>linear rgba half floats as display values, above 1 too. alpha stays.</summary>
		internal static ushort[] DisplayHalf(ReadOnlySpan<ushort> linear) {
			if (s_display == null) {
				var table = new ushort[65536];
				for (int i = 0; i < table.Length; i++) {
					double v = (double)BitConverter.UInt16BitsToHalf((ushort)i);
					if (double.IsNaN(v)) v = 0;
					table[i] = BitConverter.HalfToUInt16Bits((Half)(v < 0.0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055));
				}
				s_display = table;
			}
			var px = linear.ToArray();
			for (int i = 0; i < px.Length; i++) if ((i & 3) != 3) px[i] = s_display[px[i]];
			return px;
		}
		private static float Unit(ushort half) { float v = (float)BitConverter.UInt16BitsToHalf(half); return v > 0 ? Math.Min(v, 1) : 0; }

		// half floats as 8 bit pixels, clamped
		internal static int[] HalfPixels(ReadOnlySpan<ushort> half, bool data) {
			var shown = data ? half : DisplayHalf(half);
			var rgba = new byte[shown.Length];
			for (int i = 0; i < rgba.Length; i++) rgba[i] = (byte)(Unit(shown[i]) * 255 + 0.5f);
			return ImageRgba(rgba);
		}
		private static (float, float, float) Average(ReadOnlySpan<ushort> half, bool data) {
			var shown = data ? half : DisplayHalf(half);
			double r = 0, g = 0, b = 0, n = Math.Max(1, shown.Length / 4);
			for (int i = 0; i + 3 < shown.Length; i += 4) { r += Unit(shown[i]); g += Unit(shown[i + 1]); b += Unit(shown[i + 2]); }
			return ((float)(r / n), (float)(g / n), (float)(b / n));
		}
		// from the smallest level, grey for block formats
		private static (float, float, float) Average(Ktx2 k, bool data) {
			if (k.Format.Block > 1 && k.Format.Name != "bc6h") return (0.5f, 0.5f, 0.5f);
			int last = k.Levels - 1;
			var px = k.Data.AsSpan(^(int)k.Format.Size(Math.Max(1, k.Width >> last), Math.Max(1, k.Height >> last))..);
			if (k.Format.Block > 1) return Average(Bc6h.Decode(px, Math.Max(1, k.Width >> last), Math.Max(1, k.Height >> last)), data);
			if (k.Format.Hdr) return Average(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ushort>(px), data);
			double r = 0, g = 0, b = 0, n = px.Length / 4 * 255.0;
			for (int i = 0; i + 3 < px.Length; i += 4) { r += px[i]; g += px[i + 1]; b += px[i + 2]; }
			return ((float)(r / n), (float)(g / n), (float)(b / n));
		}

		// no decoder for the other block formats: grey
		private static int[] KtxPixels(Ktx2 k, bool data) {
			var top = k.Data.AsSpan(0, (int)Math.Min(k.Data.Length, k.Format.Size(k.Width, k.Height)));
			if (k.Format.Name == "rgba8") return ImageRgba(top);
			if (k.Format.Name == "rgba16f") return HalfPixels(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ushort>(top), data);
			if (k.Format.Name == "bc6h") return HalfPixels(Bc6h.Decode(top, k.Width, k.Height), data);
			Trace.TraceWarning($"{k.Format.Name} pictures show grey in raster_cpu and the path tracers");
			var px = new int[k.Width * k.Height];
			Array.Fill(px, 0x808080);
			return px;
		}

		/// <summary>Use compressed copies of picture files from this folder, relative to the stage. nil turns it off.</summary>
		public void SetTextureCache(string? folder) => UseTextureCache(folder == null ? null : StageFiles.Any(_dir, folder));
		internal void UseTextureCache(string? folder) {
			_formats = folder != null && Game.Gl != null ? TextureBlocks.Probe(Game.Gl) : [];
			_blockFolder = folder;
			if (folder != null) Trace.TraceInformation("3d texture formats: " + string.Join(", ", _formats));
		}
	}
}
