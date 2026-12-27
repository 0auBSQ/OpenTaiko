using System;
using System.Runtime.InteropServices;

namespace OpenTaiko {
	// limit for the textures on the card
	public partial class Lua3DScene {
		internal const int StreamPixels = 256 * 256;   // smaller pictures always stay whole
		private const double LEAST_MB = 32, MOST_MB = 16384;
		internal long _texLimit;       // bytes, 0 off
		private bool _texAuto;

		/// <summary>Limit for the textures of this scene on the card: megabytes (32 to 16384), "auto" by the 3D quality level, nil for none.</summary>
		public void SetTextureMemory(object? mb) {
			double n = mb switch { null => 0, "auto" => -1, long l => l, int i => i, double d => d, _ => double.NaN };
			if (double.IsNaN(n) || n > 0 && n < LEAST_MB || n > MOST_MB || n < 0 && mb is not string || n == 0 && mb != null)
				throw new ArgumentException($"SetTextureMemory: {LEAST_MB} to {MOST_MB} megabytes, \"auto\" or nil expected, got '{mb}'");
			if (_disposedValue) return;
			_texAuto = n < 0;
			bool was = _texLimit > 0;
			_texLimit = _texAuto ? AutoTextures(Lua3DSceneFunc.Quality()) : (long)(n * 1048576);
			if (was && _texLimit == 0) _gpuRasterizer?.EndStreams(this);
			if (_texLimit > 0) foreach (int id in _tex.Keys) StreamIn(id);
		}
		internal static long AutoTextures(string quality) => (quality switch { "low" => 128L, "medium" => 256, "high" => 512, _ => 1024 }) << 20;
		// the quality level may change while the stage runs
		internal long TextureLimitNow() => _texAuto ? _texLimit = AutoTextures(Lua3DSceneFunc.Quality()) : _texLimit;

		internal bool _texArrays;
		/// <summary>Small opaque textures of one size and filter share an array, for fewer draw calls with merged objects and copies. Off by default.</summary>
		public void SetTextureArrays(bool on) {
			if (_disposedValue || on == _texArrays) return;
			_texArrays = on;
			if (!on) _gpuRasterizer?.FreeArrays(true);
		}

		// textures that may have fewer levels on the card than the file. The old streaming and .hdr pictures keep their own way
		internal bool Streamed(TexEntry e) => _texLimit > 0 && !_streamImages && e.Filter >= 2 && e.SubRev == 0 && !e.Outdoor && e.Reloadable
			&& (long)e.W * e.H > StreamPixels && (e.Fmt != 2 || e.Packed != null);
		internal bool StreamsModel(string? filter, int w, int h) =>
			_texLimit > 0 && !_streamImages && !NeedsPixels && filter != null && FilterCode(filter) >= 2 && (long)w * h > StreamPixels;

		/// <summary>Keeps a small copy of a texture that can be read again and drops the rest.</summary>
		internal void StreamIn(int id) {
			if (_texLimit == 0 || NeedsPixels || !_tex.TryGetValue(id, out var e)) return;
			if (!Streamed(e)) { if (e.Material != null) DropModelPixels(id, e); return; }
			if (e.Pix == null && e.Blocks == null) return;
			if (e.Blocks is { } blocks) {
				e.Small = StreamPicture.TailOf(blocks, e.W, e.H, e.Opaque);
				if (e.Small == null) return;   // one level: nothing to leave out
			} else e.Small = StreamPicture.SmallOf(e.Pix!, e.W, e.H, e.Fmt);
			if (e.Pix is { } px) {
				e.Opaque = !Array.Exists(px, p => p < 0);
				(e.AvR, e.AvG, e.AvB) = AverageOf(px);
				e.OnDemand |= !e.FileOnly;
				if (e.Material != null) GltfModel.HandOver(px);
			}
			e.EvictPixels();
		}
		// a model picture that a worker reads later
		internal void RegisterLater(int id, int w, int h) {
			SetTexPixels(id, null, w, h);
			var e = _tex[id];
			e.GpuOnly = e.Evicted = e.OnDemand = true;
			RtEdit();
		}
		/// <summary>Average of the opaque texels, 0 to 1.</summary>
		internal static (float, float, float) AverageOf(int[] px) {
			long r = 0, g = 0, b = 0, n = 0;
			foreach (int p in px) { if (p < 0) continue; r += (p >> 16) & 255; g += (p >> 8) & 255; b += p & 255; n++; }
			if (n == 0) n = 1;
			return (r / (255f * n), g / (255f * n), b / (255f * n));
		}
		// model pictures that stay whole, with a limit only: another scene with the model reads the file again
		private void DropModelPixels(int id, TexEntry e) {
			if (e.Pix is not { } px || e.SubRev != 0) return;
			KeepOnCard(e);
			if (!e.OnDemand) return;
			GltfModel.HandOver(px);
			if (_gpuRasterizer?.OnCard(id, e.Rev) == true) e.EvictPixels();
		}
		// a stage picture that can be read again needs no copy beside the one on the card. Solid ones stay for the palette
		private void KeepOnCard(TexEntry e) {
			if (_streamImages || _gpuOnlyMin > 0 || NeedsPixels || !e.Reloadable || e.Pix == null || (long)e.W * e.H < 128 * 128 || GpuRasterizer.ColorPalette.SolidColour(e.Pix, e.W * e.H) >= 0) return;
			e.OnDemand = true;
			e.Opaque ??= !Array.Exists(e.Pix, p => p < 0);
			(e.AvR, e.AvG, e.AvB) = AverageOf(e.Pix);
		}
	}

	/// <summary>Levels of a texture on their way to the card, largest first from byte At of Data. Info null: rgba pixels, one level.</summary>
	internal sealed class StreamPicture {
		internal const int SMALL = 64;   // longest side of the copy kept in memory
		internal byte[] Data = Array.Empty<byte>();
		internal int At, W, H, Skip, Levels = 1;
		internal KtxFormat? Info;
		internal bool Shown;             // half floats turned into display values already
		internal bool? Opaque;
		internal StreamPicture? Small;
		internal bool Whole;             // the file has one level

		// levels to leave out for a longest side of at most `side`; block formats need sides of 4n
		internal static int SkipTo(int w, int h, int side, bool blocks, int levels = 32) {
			int k = 0;
			while (Math.Max(w, h) >> k > side && k + 1 < levels && Math.Min(w, h) >> (k + 1) > 0
				&& (!blocks || (w >> (k + 1)) % 4 == 0 && (h >> (k + 1)) % 4 == 0)) k++;
			return k;
		}
		internal static int LevelsOf(int w, int h) => System.Numerics.BitOperations.Log2((uint)Math.Max(w, h)) + 1;
		internal static int LevelsOf(TextureBlocks b, int w, int h) => b.Levels > 0 ? b.Levels : LevelsOf(w, h);
		/// <summary>Bytes of the levels from `skip` on.</summary>
		internal static long BytesOf(KtxFormat? info, int w, int h, int skip, int levels) {
			long sum = 0;
			for (int i = skip; i < (info == null ? LevelsOf(w, h) : levels); i++) {
				int x = Math.Max(1, w >> i), y = Math.Max(1, h >> i);
				sum += info == null ? 4L * x * y : TextureBlocks.Bytes((BlockFormat)info.Gl, x, y);
			}
			return sum;
		}

		internal static StreamPicture? CutOf(TextureBlocks b, int w, int h, int skip, bool? opaque) {
			int levels = LevelsOf(b, w, h);
			if (levels < 2) return null;
			skip = Math.Min(skip, SkipTo(w, h, 1, b.Info.Block > 1, levels));
			int at = 0;
			for (int i = 0; i < skip; i++) at += TextureBlocks.Bytes(b.Format, Math.Max(1, w >> i), Math.Max(1, h >> i));
			return new() { Data = b.Data, At = at, W = w >> skip, H = h >> skip, Skip = skip, Levels = levels - skip, Info = b.Info, Opaque = opaque };
		}
		internal static StreamPicture? TailOf(TextureBlocks b, int w, int h, bool? opaque) {
			int levels = LevelsOf(b, w, h), skip = SkipTo(w, h, SMALL, b.Info.Block > 1, levels);
			if (skip == 0 || CutOf(b, w, h, skip, opaque) is not { } p) return null;
			p.Data = p.Data[p.At..]; p.At = 0;
			return p;
		}

		// ── pixels ──
		private static byte Alpha(int p, int fmt) => fmt == 1 ? (byte)((p >> 24) ^ 128) : p < 0 ? (byte)0 : (byte)255;
		/// <summary>A copy of at most 64 texels a side, from up to 8 x 8 texels each.</summary>
		internal static StreamPicture SmallOf(int[] px, int w, int h, int fmt) {
			int skip = SkipTo(w, h, SMALL, false), tw = w >> skip, th = h >> skip, step = Math.Max(1, (1 << skip) / 8);
			var to = new byte[4 * tw * th];
			for (int y = 0, o = 0; y < th; y++)
				for (int x = 0; x < tw; x++, o += 4) {
					int r = 0, g = 0, b = 0, a = 0, n = 0;
					for (int j = step / 2; j < 1 << skip; j += step)
						for (int i = step / 2, at = ((y << skip) + j) * w + (x << skip); i < 1 << skip; i += step) {
							int p = px[at + i];
							r += (p >> 16) & 255; g += (p >> 8) & 255; b += p & 255; a += Alpha(p, fmt); n++;
						}
					to[o] = (byte)(r / n); to[o + 1] = (byte)(g / n); to[o + 2] = (byte)(b / n); to[o + 3] = (byte)(a / n);
				}
			return new() { Data = to, W = tw, H = th, Skip = skip };
		}
		/// <summary>The pixels without their first `skip` levels.</summary>
		internal static StreamPicture Of(int[] px, int w, int h, int fmt, int skip, bool srgb) {
			var to = new byte[4 * w * h];
			bool opaque = true;
			for (int i = 0, o = 0; i < w * h; i++, o += 4) {
				int p = px[i];
				to[o] = (byte)(p >> 16); to[o + 1] = (byte)(p >> 8); to[o + 2] = (byte)p; to[o + 3] = Alpha(p, fmt);
				if (p < 0) opaque = false;
			}
			for (int k = 0; k < skip; k++) { to = Halved(to, w, h, srgb); w = Math.Max(1, w / 2); h = Math.Max(1, h / 2); }
			return new() { Data = to, W = w, H = h, Skip = skip, Opaque = opaque };
		}
		private static readonly Lazy<ushort[]> s_light = new(() => {
			var t = new ushort[256];
			for (int i = 0; i < 256; i++) { double v = i / 255.0; t[i] = (ushort)Math.Round(65535 * (v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4))); }
			return t;
		});
		private static readonly Lazy<byte[]> s_code = new(() => {
			var t = new byte[65536];
			for (int i = 0; i < t.Length; i++) { double v = i / 65535.0; t[i] = (byte)Math.Round(255 * (v <= 0.0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055)); }
			return t;
		});
		/// <summary>The next level of rgba bytes, averaged in linear light with srgb.</summary>
		internal static byte[] Halved(byte[] px, int w, int h, bool srgb) {
			int tw = Math.Max(1, w / 2), th = Math.Max(1, h / 2);
			var to = new byte[4 * tw * th];
			var light = srgb ? s_light.Value : null; var code = srgb ? s_code.Value : null;
			for (int y = 0, o = 0; y < th; y++) {
				int r0 = 4 * w * Math.Min(h - 1, 2 * y), r1 = 4 * w * Math.Min(h - 1, 2 * y + 1);
				for (int x = 0; x < tw; x++, o += 4) {
					int c0 = 4 * Math.Min(w - 1, 2 * x), c1 = 4 * Math.Min(w - 1, 2 * x + 1);
					for (int k = 0; k < 4; k++) {
						byte a = px[r0 + c0 + k], b = px[r0 + c1 + k], c = px[r1 + c0 + k], d = px[r1 + c1 + k];
						to[o + k] = light == null || k == 3 ? (byte)((a + b + c + d + 2) >> 2) : code![(light[a] + light[b] + light[c] + light[d] + 2) >> 2];
					}
				}
			}
			return to;
		}

		// ── worker ──
		/// <summary>What a worker needs of a texture. Its fields change on the main thread only.</summary>
		internal sealed record Source(int W, int H, int Fmt, bool Numbers, Func<int[]?>? Pixels, Func<TextureBlocks?>? Blocks, bool? Opaque, bool Small) {
			internal static Source Of(TexEntry e) {
				var read = e.Reload;
				if (e.Material is { } m) { var sizes = e.Sizes; read = () => new GltfModel.MaterialBatch(single: true).Read(m.Key, m.Index, sizes); }
				return new(e.W, e.H, e.Fmt, e.Data, e.Packed == null ? read : null, e.ReadBlocks, e.Opaque, e.Small == null);
			}
		}
		/// <summary>Reads the file of a texture. null: it cannot be read.</summary>
		internal static StreamPicture? Read(Source s, int skip, bool srgb) {
			if (s.Blocks?.Invoke() is { } b) {
				if (CutOf(b, s.W, s.H, skip, s.Opaque) is not { } p) return new() { Whole = true };
				if (s.Small) p.Small = TailOf(b, s.W, s.H, s.Opaque);
				if (s.Small && p.Small == null) return new() { Whole = true };
				if (b.Format == BlockFormat.rgba16f && !srgb && !s.Numbers) p.Show();
				return p;
			}
			var px = s.Pixels?.Invoke();
			if (px == null || px.LongLength != (long)s.W * s.H) return null;
			var made = Of(px, s.W, s.H, s.Fmt, Math.Min(skip, SkipTo(s.W, s.H, SMALL, false)), srgb);
			if (s.Small) { made.Small = SmallOf(px, s.W, s.H, s.Fmt); made.Small.Opaque = made.Opaque; }
			return made;
		}
		/// <summary>Linear half floats as display values.</summary>
		internal void Show() {
			if (Shown || Info?.Name != "rgba16f") return;
			Data = MemoryMarshal.AsBytes<ushort>(Lua3DScene.DisplayHalf(MemoryMarshal.Cast<byte, ushort>(Data.AsSpan(At)))).ToArray();
			At = 0; Shown = true;
		}
	}
}
