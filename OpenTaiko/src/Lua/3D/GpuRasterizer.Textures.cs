using System;
using System.Collections.Generic;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// GL copies of the scene's textures and sprites.
	internal sealed partial class GpuRasterizer {
		// one GL texture per scene texture/sprite id, kept for the id's life: a changed revision re-uploads into the
		// same handle, so batches hold ids and resolve the handle at draw time
		private struct GlTex { public uint Tex; public int Rev, W, H, Levels, BlockBase, BlockTotal; public bool Opaque;   // Opaque: no cut-out texel
			public uint Format;    // internal format, 0 rgba8
			public int Filter;     // the sampling it has
			public bool Display;   // srgb copy that still holds display values
			public bool Fixed;     // storage that cannot be made anew in place
		}
		// copies as stored, beside them the srgb ones of material maps
		private sealed class TexCopies : Dictionary<int, GlTex> {
			internal readonly Dictionary<int, GlTex> Srgb = new();
			internal bool Holds(int id) => ContainsKey(id) || Srgb.ContainsKey(id);
			internal bool Holds(int id, int rev) => (TryGetValue(id, out var a) && a.Rev == rev) || (Srgb.TryGetValue(id, out var b) && b.Rev == rev);
			internal new int Count => base.Count + Srgb.Count;
			internal new IEnumerable<GlTex> Values { get { foreach (var t in base.Values) yield return t; foreach (var t in Srgb.Values) yield return t; } }
			internal new void Clear() { base.Clear(); Srgb.Clear(); }
			// one row per id with the bytes of both copies
			public new IEnumerator<KeyValuePair<int, GlTex>> GetEnumerator() {
				var plain = base.GetEnumerator();
				while (plain.MoveNext()) {
					var (id, t) = plain.Current;
					if (Srgb.TryGetValue(id, out var m)) t = new GlTex { Tex = t.Tex, W = t.W, H = t.H, BlockBase = (int)(BaseBytes(t) + BaseBytes(m)), BlockTotal = (int)(Storage(t) + Storage(m)) };
					yield return new(id, t);
				}
				foreach (var row in Srgb) if (!ContainsKey(row.Key)) yield return row;
			}
		}
		private readonly TexCopies _glTex = new();
		private readonly Dictionary<int, GlTex> _glSprite = new();
		private readonly List<GlTex> _spareTextures = new();
		private long _spareBytes;
		private int _reuseCount;

		private const uint SRGB8 = (uint)InternalFormat.Srgb8Alpha8, HALF4 = (uint)InternalFormat.Rgba16f;
		private static long BaseBytes(GlTex t) => t.BlockBase > 0 ? t.BlockBase : (t.Format == HALF4 ? 8L : 4L) * t.W * t.H;
		private static long Mips(GlTex t) => t.BlockBase > 0 ? t.BlockTotal - t.BlockBase : MipBytes(t.W, t.H, t.Levels) * (t.Format == HALF4 ? 2 : 1);
		private static long Storage(GlTex t) => BaseBytes(t) + Mips(t);

		internal void TrimTexturePool(long limit) {
			while ((_spareBytes > limit || _spareTextures.Count > 64) && _spareTextures.Count > 0) {
				var old = _spareTextures[0];
				_spareTextures.RemoveAt(0);
				_spareBytes -= Storage(old);
				Gl.DeleteTexture(old.Tex);
			}
		}

		private void Retire(GlTex t) {
			const long limit = 24 << 20;
			if (t.BlockBase > 0 || t.Format == HALF4 || _scene?._reuseTextures != true || Storage(t) > limit) { Gl.DeleteTexture(t.Tex); return; }
			_spareTextures.Add(t);
			_spareBytes += Storage(t);
			TrimTexturePool(limit);
		}

		private uint TakeTexture(int w, int h, int levels, uint format) {
			for (int i = _spareTextures.Count - 1; i >= 0; i--) {
				var item = _spareTextures[i];
				if (item.W != w || item.H != h || item.Levels != levels || item.Format != format) continue;
				_spareTextures.RemoveAt(i);
				_spareBytes -= Storage(item);
				_reuseCount++;
				return item.Tex;
			}
			return 0;
		}

		private static byte[]? _uploadBuf;   // RGBA staging for uploads, shared by every renderer (all GL work runs on one thread)
		private static byte[]? _mipBuf;
		private static bool[]? _spreadA, _spreadB;
		private GlTex _atlas;
		private (int id, int cut, int cols, int rows) _atlasKey;

		internal static T[] Scratch<T>(ref T[]? buffer, int length, int limit) {
			if (length > limit) return new T[length];
			if (buffer == null || buffer.Length < length) buffer = new T[length];
			return buffer;
		}

		internal static long MipBytes(int w, int h, int levels) {
			long bytes = 0;
			while (levels-- > 0 && (w > 1 || h > 1)) {
				w = Math.Max(1, w / 2); h = Math.Max(1, h / 2);
				bytes += (long)w * h * 4;
			}
			return bytes;
		}

		internal unsafe string ProbeTextureMemory() {
			const int side = 4096, bytes = side * side * 4;
			if (!_init || Gl.GetInteger(GLEnum.MaxTextureSize) < side) return "texture probe unavailable";
			using var process = System.Diagnostics.Process.GetCurrentProcess();
			long Sample() { Gl.Finish(); process.Refresh(); return process.PrivateMemorySize64; }
			uint prior = (uint)Gl.GetInteger(GLEnum.TextureBinding2D);
			int unpack = Gl.GetInteger(GLEnum.PixelUnpackBufferBinding);
			int row = Gl.GetInteger(GLEnum.UnpackRowLength), skipRows = Gl.GetInteger(GLEnum.UnpackSkipRows);
			int skipPixels = Gl.GetInteger(GLEnum.UnpackSkipPixels);
			var data = (byte*)System.Runtime.InteropServices.NativeMemory.Alloc(bytes);
			try {
				// commit source pages before the baseline
				new Random(31).NextBytes(new Span<byte>(data, bytes));
				uint tex = Gl.GenTexture();
				long before, uploaded;
				try {
					Gl.BindBuffer(BufferTargetARB.PixelUnpackBuffer, 0);
					Gl.PixelStore(GLEnum.UnpackRowLength, 0);
					Gl.PixelStore(GLEnum.UnpackSkipRows, 0);
					Gl.PixelStore(GLEnum.UnpackSkipPixels, 0);
					Gl.BindTexture(TextureTarget.Texture2D, tex);
					Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Linear);
					if (Gl.GetError() != GLEnum.NoError) return "texture probe invalid baseline";
					Sample();
					before = Sample();
					Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)InternalFormat.Rgba8, side, side, 0, PixelFormat.Rgba, PixelType.UnsignedByte, data);
					uploaded = Sample();
					var error = Gl.GetError();
					if (error != GLEnum.NoError) return $"texture probe failed {error}";
				} finally {
					Gl.PixelStore(GLEnum.UnpackRowLength, row);
					Gl.PixelStore(GLEnum.UnpackSkipRows, skipRows);
					Gl.PixelStore(GLEnum.UnpackSkipPixels, skipPixels);
					Gl.BindTexture(TextureTarget.Texture2D, prior);
					Gl.BindBuffer(BufferTargetARB.PixelUnpackBuffer, (uint)unpack);
					Gl.DeleteTexture(tex);
				}
				long after = Sample();
				return FormattableString.Invariant($"texture probe bytes={bytes} before={before} uploaded={uploaded} deleted={after} privateFactor={(uploaded - before) / (double)bytes:F3} releasedFactor={(uploaded - after) / (double)bytes:F3}");
			} finally { System.Runtime.InteropServices.NativeMemory.Free(data); }
		}

		private int _uploadedLevels;
		private bool _uploadOpaque;          // cleared by an upload with a cut-out texel (TexFor sets it before uploading)

		// upload into `tex` (a new texture when 0); an upload at the texture's current size replaces the pixels in place.
		// map: entry of a texture, for its alpha and wrap. srgb: the card decodes the colours
		private unsafe uint UploadTexture(uint tex, bool sameSize, int[] px, int w, int h, bool sprite, int filter = 0, int cut = 128, int cols = 1, int rows = 1, PendingImage? pending = null, TexEntry? map = null, bool srgb = false) {
			int n = w * h;
			CountTexture((long)n * 4);
			if (tex == 0) NewUpload();
			var b = Scratch(ref _uploadBuf, n * 4, 16 << 20);
			if (pending != null) {
				pending.Expand(b.AsSpan(0, n * 4));
				_uploadOpaque = pending.Opaque;
			} else for (int i = 0; i < n; i++) {
				int p = px[i];
				b[i * 4] = (byte)(p >> 16); b[i * 4 + 1] = (byte)(p >> 8); b[i * 4 + 2] = (byte)p;
				b[i * 4 + 3] = sprite ? (byte)(p >> 24) : map?.Fmt == 1 ? (byte)((p >> 24) ^ 128) : (p < 0 ? (byte)0 : (byte)255);
				if (p < 0) _uploadOpaque = false;
			}
			int aniso = AnisoOf(filter);
			if (filter > 2) filter = 2;
			bool ownMips = sprite && filter == 2;
			if (!AtlasLevelFits(w, h, cols, rows)) cols = rows = 1;
			if (ownMips) SpreadColour(b, w, h, cols, rows);
			bool reuseMips = false;
			if (tex == 0 && _scene?._reuseTextures == true) {
				int levels = filter == 2 ? 32 : 0;
				if (ownMips) {
					levels = 0;
					for (int x = w, y = h; (x > 1 || y > 1) && ((cols == 1 && rows == 1) || AtlasLevelFits(x, y, cols, rows));
						x = Math.Max(1, x / 2), y = Math.Max(1, y / 2)) levels++;
				}
				tex = TakeTexture(w, h, levels, srgb ? SRGB8 : 0);
				sameSize = reuseMips = tex != 0;
			}
			if (tex == 0) { tex = Gl.GenTexture(); sameSize = false; }
			BindTexture(tex);
			fixed (byte* dp = b) {
				if (sameSize) Gl.TexSubImage2D(TextureTarget.Texture2D, 0, 0, 0, (uint)w, (uint)h, PixelFormat.Rgba, PixelType.UnsignedByte, dp);
				else Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)(srgb ? InternalFormat.Srgb8Alpha8 : InternalFormat.Rgba8), (uint)w, (uint)h, 0, PixelFormat.Rgba, PixelType.UnsignedByte, dp);
			}
			// sprites are whole images (billboards, grass blades, splat weights): clamp so a linear edge never
			// samples the opposite border; textures tile
			int wrap = sprite ? (int)GLEnum.ClampToEdge : (int)GLEnum.Repeat;
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, map == null ? wrap : WrapMode(map.WrapU));
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, map == null ? wrap : WrapMode(map.WrapV));
			// SetTextureFilter opt-in: 1 linear, 2 trilinear mipmap (photo textures); default stays nearest (pixel art)
			_uploadedLevels = 0;
			SetAniso(aniso);
			if (filter == 2) {
				if (ownMips) SpriteMips(b, w, h, cut, cols, rows, reuseMips);
				else { Gl.GenerateMipmap(TextureTarget.Texture2D); _uploadedLevels = 32; }
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.LinearMipmapLinear);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Linear);
			} else if (filter == 1) {
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Linear);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Linear);
			} else {
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
			}
			return tex;
		}
		private static int WrapMode(int wrap) => (int)(wrap == 1 ? GLEnum.ClampToEdge : wrap == 2 ? GLEnum.MirroredRepeat : GLEnum.Repeat);
		private void Wrap(TexEntry e) {
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, WrapMode(e.WrapU));
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, WrapMode(e.WrapV));
		}

		private unsafe GlTex UploadHalf(ushort[] px, TexEntry e) {
			var t = new GlTex { Tex = Gl.GenTexture(), W = e.W, H = e.H, Format = HALF4, Filter = e.Filter, Opaque = e.Opaque != false };
			BindTexture(t.Tex);
			CountTexture(BaseBytes(t));
			NewUpload();
			fixed (ushort* p = px) Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)HALF4, (uint)e.W, (uint)e.H, 0, PixelFormat.Rgba, PixelType.HalfFloat, p);
			bool mips = e.Filter >= 2 && GraphicsInfo.HalfFloatTargets;   // glGenerateMipmap needs a format one can draw to
			if (mips) { Gl.GenerateMipmap(TextureTarget.Texture2D); t.Levels = 32; }
			int mag = (int)(e.Filter == 0 ? GLEnum.Nearest : GLEnum.Linear);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, mips ? (int)GLEnum.LinearMipmapLinear : mag);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, mag);
			Wrap(e);
			SetAniso(AnisoOf(e.Filter));
			return t;
		}
		// needs a bound texture. D3D11 filters any texture whose level is above 1, nearest ones too
		private void SetAniso(int level) {
			float max = GraphicsInfo.MaxAnisotropy;
			if (max > 1f) Gl.TexParameter(TextureTarget.Texture2D, (TextureParameterName)0x84FE, Math.Clamp((float)level, 1f, max));
		}
		// anisotropy of a filter code: 3 is 8x, 30 + n is n times
		private static int AnisoOf(int filter) => filter == 3 ? 8 : filter >= 30 ? filter - 30 : 1;
		// transparent texels take nearby opaque colours (filtered cut-out edges)
		internal static void SpreadColour(byte[] b, int w, int h, int cols, int rows) {
			int n = w * h;
			var have = Scratch(ref _spreadA, n, 4 << 20);
			var next = Scratch(ref _spreadB, n, 4 << 20);
			int cw = Math.Max(1, w / cols), ch = Math.Max(1, h / rows);
			bool any = false, all = true;
			for (int i = 0; i < n; i++) { have[i] = b[i * 4 + 3] != 0; any |= have[i]; all &= have[i]; }
			if (!any || all) return;
			for (int pass = 0; pass < 12; pass++) {
				bool grew = false;
				Array.Copy(have, next, n);
				for (int y = 0; y < h; y++)
					for (int x = 0; x < w; x++) {
						int i = y * w + x;
						if (have[i]) continue;
						int r = 0, g = 0, bl = 0, c = 0;
						if (x > 0 && (cols == 1 || x % cw != 0) && have[i - 1]) { r += b[(i - 1) * 4]; g += b[(i - 1) * 4 + 1]; bl += b[(i - 1) * 4 + 2]; c++; }
						if (x < w - 1 && (cols == 1 || (x + 1) % cw != 0) && have[i + 1]) { r += b[(i + 1) * 4]; g += b[(i + 1) * 4 + 1]; bl += b[(i + 1) * 4 + 2]; c++; }
						if (y > 0 && (rows == 1 || y % ch != 0) && have[i - w]) { r += b[(i - w) * 4]; g += b[(i - w) * 4 + 1]; bl += b[(i - w) * 4 + 2]; c++; }
						if (y < h - 1 && (rows == 1 || (y + 1) % ch != 0) && have[i + w]) { r += b[(i + w) * 4]; g += b[(i + w) * 4 + 1]; bl += b[(i + w) * 4 + 2]; c++; }
						if (c == 0) continue;
						b[i * 4] = (byte)(r / c); b[i * 4 + 1] = (byte)(g / c); b[i * 4 + 2] = (byte)(bl / c);
						next[i] = true; grew = true;
					}
				(have, next) = (next, have);
				if (!grew) break;
			}
		}
		internal static bool AtlasLevelFits(int w, int h, int cols, int rows)
			=> w % (2 * cols) == 0 && h % (2 * rows) == 0 && w / cols >= 16 && h / rows >= 16;

		private unsafe void SpriteMips(byte[] b, int w, int h, int threshold, int cols, int rows, bool reuse) {
			long pass0 = 0; int n0 = w * h;
			for (int i = 0; i < n0; i++) if (b[i * 4 + 3] >= threshold) pass0++;
			double cover = pass0 / (double)n0;
			var cur = Scratch(ref _mipBuf, Math.Max(1, w / 2) * Math.Max(1, h / 2) * 4, 4 << 20);
			byte[] prev = b; int pw = w, ph = h, level = 0;
			Span<int> hist = stackalloc int[256];
			while (pw > 1 || ph > 1) {
				int cw = Math.Max(1, pw / 2), ch = Math.Max(1, ph / 2);
				if ((cols > 1 || rows > 1) && !AtlasLevelFits(pw, ph, cols, rows)) break;
				for (int y = 0; y < ch; y++) {
					int y0 = Math.Min(ph - 1, y * 2), y1 = Math.Min(ph - 1, y * 2 + 1);
					for (int x = 0; x < cw; x++) {
						int x0 = Math.Min(pw - 1, x * 2), x1 = Math.Min(pw - 1, x * 2 + 1);
						int a = (y0 * pw + x0) * 4, c = (y0 * pw + x1) * 4, d = (y1 * pw + x0) * 4, e = (y1 * pw + x1) * 4, o = (y * cw + x) * 4;
						for (int k = 0; k < 4; k++) cur[o + k] = (byte)((prev[a + k] + prev[c + k] + prev[d + k] + prev[e + k] + 2) >> 2);
					}
				}
				hist.Clear();
				int n = cw * ch;
				for (int i = 0; i < n; i++) hist[cur[i * 4 + 3]]++;
				int want = (int)Math.Round(cover * n), cut = 255, sum = 0;
				for (; cut > 1; cut--) { sum += hist[cut]; if (sum >= want) break; }
				double scale = Math.Clamp((double)threshold / Math.Max(cut, 1), 1.0, 6.0);
				var up = cur;
				if (scale > 1.001) {
					up = prev;   // preserve unscaled alpha for the next level
					Array.Copy(cur, up, n * 4);
					for (int i = 0; i < n; i++) up[i * 4 + 3] = (byte)Math.Min(255, (int)(cur[i * 4 + 3] * scale + 0.5));
				}
				level++;
				CountTexture((long)n * 4);
				fixed (byte* dp = up) {
					if (reuse) Gl.TexSubImage2D(TextureTarget.Texture2D, level, 0, 0, (uint)cw, (uint)ch, PixelFormat.Rgba, PixelType.UnsignedByte, dp);
					else Gl.TexImage2D(TextureTarget.Texture2D, level, (int)InternalFormat.Rgba8, (uint)cw, (uint)ch, 0, PixelFormat.Rgba, PixelType.UnsignedByte, dp);
				}
				(prev, cur) = (cur, prev); pw = cw; ph = ch;
			}
			_uploadedLevels = level;
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMaxLevel, level);
		}
		// replace the texels of rectangle (x0, y0)-(x1, y1), inclusive, of texture `tex` (w texels wide) with those of px
		private unsafe void UploadRect(uint tex, int[] px, int w, int x0, int y0, int x1, int y1, ref bool opaque) {
			int rw = x1 - x0 + 1, rh = y1 - y0 + 1;
			if (rw <= 0 || rh <= 0) return;
			CountTexture((long)rw * rh * 4);
			var b = Scratch(ref _uploadBuf, rw * rh * 4, 16 << 20);
			int k = 0;
			for (int y = y0; y <= y1; y++)
				for (int i = y * w + x0, end = y * w + x1; i <= end; i++, k += 4) {
					int p = px[i];
					b[k] = (byte)(p >> 16); b[k + 1] = (byte)(p >> 8); b[k + 2] = (byte)p; b[k + 3] = p < 0 ? (byte)0 : (byte)255;
					if (p < 0) opaque = false;
				}
			BindTexture(tex);
			fixed (byte* dp = b) Gl.TexSubImage2D(TextureTarget.Texture2D, 0, x0, y0, (uint)rw, (uint)rh, PixelFormat.Rgba, PixelType.UnsignedByte, dp);
		}
		internal static void LimitPacked(List<TexEntry> entries, long limit) {
			long total = 0;
			foreach (var e in entries) total += e.Pending?.Bytes ?? 0;
			if (total <= limit) return;
			entries.Sort((a, b) => a.LastUse.CompareTo(b.LastUse));
			foreach (var e in entries) {
				if (!e.Reloadable || e.Pending == null) continue;
				total -= e.Pending.Bytes;
				e.EvictPixels();
				if (total <= limit) break;
			}
		}

		internal void PackColdImages(Lua3DScene s) {
			TrimTexturePool(4 << 20);
			List<TexEntry>? cold = s._packedLimit > 0 ? new() : null;
			void Pack(Dictionary<int, TexEntry> entries, bool sprite) {
				foreach (var (id, e) in entries) {
					if (e.Pending != null) cold?.Add(e);
					if (e.Fmt != 0 || e.Packed != null || e.Pix == null || e.Pix.Length < (cold != null ? s._gpuOnlyMin : 65536) || e.SubRev != 0 || e.Dormant || e.Pix.Length != e.W * e.H
						|| (e.Material == null && e.Source == null) || !e.CanRelease(s._gpuOnlyMin, true)) continue;
					if (sprite ? id == s._gtAtlas || _glSprite.ContainsKey(id) : _glTex.Holds(id) || _views.ContainsKey(id)) continue;
					bool canRead = cold != null && e.Reloadable;
					if (s._boundPackedImages && !canRead) continue;
					e.Blocks = null;
					bool cheap = canRead && (s._decodes != null || (e.Source != null && e.Pix.Length <= 256 * 256)
						|| (s._streamImages && e.ReadBlocks != null));
					var packed = cheap ? null : PendingImage.Pack(e.Pix, sprite, canRead ? s._packedLimit : 0);
					if (packed == null && !canRead) continue;
					if (!sprite) {
						(e.AvR, e.AvG, e.AvB) = TexAverage(s, id);
						e.Opaque = packed?.Opaque ?? !Array.Exists(e.Pix, p => p < 0);
					}
					if (packed == null) e.EvictPixels();
					else {
						e.Pending = packed;
						e.Pix = null;
						cold?.Add(e);
					}
				}
			}
			Pack(s._tex, false);
			Pack(s._sprites, true);
			if (cold != null) LimitPacked(cold, s._packedLimit);
		}

		internal static bool RestoreOutdoor(TexEntry? entry) =>
			entry is { Outdoor: true, GpuOnly: true, Reload: not null } && entry.Restore();

		// the GL texture for a scene texture id, (re)uploaded when its revision changed (new pixels, a live mirror
		// capture, a filter change); 0 while the id has no pixels. An upload binds on the active texture unit.
		// Colours are display values.
		internal uint TexFor(Lua3DScene s, int id) => CopyFor(s, id, false);

		/// <summary>The texture of a material map: colours linear, numbers of kind data unchanged. display: the copy
		/// still holds display values (live views, formats without an srgb twin).</summary>
		internal uint MapFor(Lua3DScene s, int id, out bool display) {
			if (id >= Lua3DScene.TargetTextureFirst && NamedOf(id) is { } target) { display = !target.Linear; return target.Texture; }
			if (id >> 28 == Lua3DScene.CardTextureFirst >> 28) { display = false; return CardOf(id)?.Color ?? 0; }
			display = _views.ContainsKey(id);
			if (display || !s._tex.TryGetValue(id, out var te)) return CopyFor(s, id, false);
			if (te.Data) {
				if (_glTex.Srgb.Remove(id, out var old)) Retire(old);   // was a colour map before
				return CopyFor(s, id, false);
			}
			if (te.Packed is { GlSrgb: 0, Name: not ("rgba16f" or "bc6h") } only) { display = !only.Hdr; return CopyFor(s, id, false); }
			uint tex = CopyFor(s, id, true);
			display = tex != 0 && (!_glTex.Srgb.TryGetValue(id, out var e) || e.Display);
			return tex;
		}

		/// <summary>For the alpha alone: the copy that is loaded already, else TexFor.</summary>
		internal uint AlphaFor(Lua3DScene s, int id) =>
			!_views.ContainsKey(id) && s._tex.TryGetValue(id, out var te) && _glTex.Srgb.TryGetValue(id, out var e) && e.Rev == te.Rev ? e.Tex : TexFor(s, id);

		private uint CopyFor(Lua3DScene s, int id, bool srgb) {
			if (_views.TryGetValue(id, out var view)) return view.Color;   // live GPU reflection/portal target (RenderToTexture)
			if (id >= Lua3DScene.TargetTextureFirst && NamedOf(id) is { } target) return target.Texture;
			s._tex.TryGetValue(id, out var te);
			int rev = te?.Rev ?? 0;
			var copies = srgb ? _glTex.Srgb : _glTex;
			if (te != null && s._texLimit > 0 && s.Streamed(te) && StreamFor(s, id, te, srgb, out uint streamed)) return streamed;
			bool had = copies.TryGetValue(id, out var e);
			if (had && e.Rev == rev) return e.Tex;
			if (te?.FileOnly == true) return FileCopy(s, id, te, srgb, had, e);
			// the other copy used up the blocks and maybe the pixels
			bool other = (srgb ? _glTex : _glTex.Srgb).TryGetValue(id, out var twin) && twin.Rev == rev;
			bool cached = te != null && (te.Pix != null || te.Opaque.HasValue) && te.SubRev == 0 && s._blockFolder != null;
			if (other && cached && te is { Blocks: null, ReadBlocks: not null }) te.Blocks = te.ReadBlocks();
			if ((!had || te?.OnDemand == true) && !(other && cached && te?.Blocks != null) && te is { GpuOnly: true, Reloadable: true }) {
				if (s._streamImages && !other && te.Fmt == 0) RequestImage(s, id, te, false);
				else if (te.Outdoor && s._retryOnCover) {
					if (!te.Dormant) te.Restore(cover: s._imageCover);
				} else if (te.Outdoor) RestoreOutdoor(te);
				else if (te.Evicted || other) te.Restore(te.Material != null ? new GltfModel.MaterialBatch(single: true, pool: s._decodes, travel: s._travel) : null);
			}
			if (te?.Blocks is { } blocks && (te.Pix != null || te.Opaque.HasValue) && te.SubRev == 0 && s._blockFolder != null) {
				te.Blocks = null;
				if (UploadBlocks(blocks, te, srgb, out var compressed)) {
					if (had) Retire(e);
					copies[id] = compressed;
					te.Evicted = false;
					if (te.Pix != null && te.CanRelease(s._gpuOnlyMin, s._releasePixels)) _gpuOnlyDue.Add((false, id, rev, _frame));
					return compressed.Tex;
				}
				if (te.Pix == null) {
					te.ReadBlocks = null;
					RequestImage(s, id, te, false);
					return 0;
				}
			}
			if (te == null || (te.Pix == null && te.Pending == null)) {
				if (te == null || !te.GpuOnly || !had) return other ? twin.Tex : 0;
				if (e.Filter != te.Filter) Resample(ref e, te);
				e.Rev = rev; copies[id] = e;   // GPU holds the only copy
				return e.Tex;
			}
			int w = te.W, h = te.H;
			uint format = srgb ? SRGB8 : 0;
			if (had && (e.BlockBase > 0 || e.Format != format || e.Fixed)) { Retire(e); e = default; had = false; }
			if (had && e.Rev == rev - 1 && te.SubRev == rev && e.W == w && e.H == h) {
				// a view capture changed one rectangle since the copy here: upload that part only
				UploadRect(e.Tex, te.Pix!, w, te.SubX0, te.SubY0, te.SubX1, te.SubY1, ref e.Opaque);
				e.Rev = rev; copies[id] = e;
				return e.Tex;
			}
			_uploadOpaque = true;
			e.Tex = UploadTexture(had ? e.Tex : 0, had && e.W == w && e.H == h, te.Pix!, w, h, false, te.Filter, pending: te.Pending, map: te, srgb: srgb);
			te.TwoChannel = false;
			if (te.Pending != null) te.ReleaseUploaded();
			if (s._decodes != null && te.Material != null) te.Opaque = _uploadOpaque;
			e.Levels = _uploadedLevels; e.Rev = rev; e.W = w; e.H = h; e.Opaque = _uploadOpaque; e.Format = format; e.Filter = te.Filter; copies[id] = e;
			// without a file the pixels stay until a plain copy exists
			if (te.CanRelease(s._gpuOnlyMin, s._releasePixels) && (!srgb || other || te.Reloadable)) _gpuOnlyDue.Add((false, id, rev, _frame));
			if (te.OnDemand && !s.NeedsPixels) te.EvictPixels();
			return e.Tex;
		}

		// .hdr and KTX2: read again for each copy, nothing stays in memory
		private uint FileCopy(Lua3DScene s, int id, TexEntry te, bool srgb, bool had, GlTex e) {
			var copies = srgb ? _glTex.Srgb : _glTex;
			// bc6h holds linear light, as wanted by materials and data
			var blocks = te.Packed != null || srgb || te.Data ? te.Blocks ?? te.ReadBlocks?.Invoke() : null;
			// the plain copy of a colour is in display values, no card writes that format
			ushort[]? shown = blocks?.Format == BlockFormat.bc6h && !srgb && !te.Data ? Lua3DScene.DisplayHalf(Bc6h.Decode(blocks.Data, te.W, te.H)) : null;
			GlTex made;
			if (shown != null) made = UploadHalf(shown, te);
			else if (blocks == null || !UploadBlocks(blocks, te, srgb, out made)) {
				var px = te.Packed == null ? te.Half ?? te.ReadHalf?.Invoke() : null;
				if (px == null) {
					te.ReadBlocks = null; te.ReadHalf = null;
					te.Fail(-1, "no picture");
					e.Rev = te.Rev; copies[id] = e;   // the old copy or none, no further try
					return e.Tex;
				}
				made = UploadHalf(srgb || te.Data ? px : Lua3DScene.DisplayHalf(px), te);
			}
			if (had) Retire(e);
			made.Rev = te.Rev; copies[id] = made;
			if (!s.NeedsPixels) te.EvictPixels();
			te.Blocks = null; te.Half = null;
			return made.Tex;
		}
		private readonly List<(bool sprite, int id, int rev, int frame)> _gpuOnlyDue = new();
		// drops CPU copies after two frames while still the entry's pixels
		private void ReleaseGpuOnly(Lua3DScene s) {
			if (_gpuOnlyDue.Count == 0) return;
			if (s._gpuOnlyMin == 0) { _gpuOnlyDue.Clear(); return; }
			for (int i = _gpuOnlyDue.Count - 1; i >= 0; i--) {
				var d = _gpuOnlyDue[i];
				if (_frame - d.frame < 2) continue;
				_gpuOnlyDue.RemoveAt(i);
				TexEntry? te;
				if (d.sprite) { if (!s._sprites.TryGetValue(d.id, out te) || ((!_glSprite.TryGetValue(d.id, out var gs) || gs.Rev != d.rev)
					&& (_atlas.Tex == 0 || _atlasKey.id != d.id || _atlas.Rev != d.rev))) continue; }
				else { if (!s._tex.TryGetValue(d.id, out te) || !_glTex.Holds(d.id, d.rev) || _views.ContainsKey(d.id)) continue; }
				if (te.Pix == null || te.Rev != d.rev) continue;
				if (!d.sprite) { var (r, g, b) = TexAverage(s, d.id); te.AvR = r; te.AvG = g; te.AvB = b; }
				te.ReleaseUploaded();
			}
		}
		// whether a draw with this texture id shows anything (registered pixels or a live GPU target)
		private bool HasTex(Lua3DScene s, int id) {
			if (_views.ContainsKey(id)) return true;
			if (!s._tex.TryGetValue(id, out var e)) return IsArray(id);
			if (s._texLimit > 0 && e.Small == null && e.Evicted && s.Streamed(e) && !_glTex.Holds(id)) return false;   // no hole until the worker is through
			if (s._packedLimit > 0 && e.Pending != null) e.Touch();
			if (e.Pix != null || e.Pending != null || e.Blocks != null || (e.GpuOnly && _glTex.Holds(id)) || e.FileOnly) return true;
			if (!e.GpuOnly) return false;
			if (s._streamImages && e.Fmt == 0) {
				RequestImage(s, id, e, false);
				return false;
			}
			return (e.Evicted && e.Reloadable) || (!s._retryOnCover && RestoreOutdoor(e));
		}
		// whether texture id shows and has no cut-out texel, so an alpha test with it discards nothing (uploads it when needed)
		private bool OpaqueTex(Lua3DScene s, int id) {
			if (_views.ContainsKey(id)) return false;
			if (NamedOf(id) != null) return true;   // casts whole: its alpha changes unseen by the shadow map
			if (s._deferUploads && s._tex.TryGetValue(id, out var te) && te.Material != null) {
				if (te.Opaque is bool known) return known;
				if (te.Pix != null) {
					te.Opaque = !Array.Exists(te.Pix, p => p < 0);
					return te.Opaque.Value;
				}
			}
			if (TexFor(s, id) == 0) return false;
			return _glTex.TryGetValue(id, out var e) && e.Opaque;
		}

		// ── solid-colour palette ──────────────────────────────────────────────────────────────
		// A texture whose texels are all one opaque colour (a model material's colour) samples to that colour at any
		// uv. Its primitives take the uv of that colour's texel in one shared palette texture instead, so an object's
		// runs of such materials draw as one batch, and its shadow as one draw.
		/// <summary>The colours of the palette texture: one texel per colour, never moved once given.</summary>
		internal sealed class ColorPalette {
			public const int Side = 64;
			private readonly Dictionary<int, int> _slot = new();
			public readonly byte[] Rgba = new byte[Side * Side * 4];
			public bool Dirty;
			public int Count => _slot.Count;
			/// <summary>The uv of the centre of colour <paramref name="rgb"/>'s texel, given one when new; false when the
			/// palette is full.</summary>
			public bool UvOf(int rgb, out float u, out float v) {
				if (!_slot.TryGetValue(rgb, out int i)) {
					u = v = 0;
					if (_slot.Count >= Side * Side) return false;
					i = _slot.Count; _slot[rgb] = i;
					Rgba[i * 4] = (byte)(rgb >> 16); Rgba[i * 4 + 1] = (byte)(rgb >> 8); Rgba[i * 4 + 2] = (byte)rgb; Rgba[i * 4 + 3] = 255;
					Dirty = true;
				}
				u = (i % Side + 0.5f) / Side; v = (i / Side + 0.5f) / Side;
				return true;
			}
			public void Clear() { _slot.Clear(); Array.Clear(Rgba); Dirty = true; }
			/// <summary>The colour (0xRRGGBB) of a texture whose <paramref name="n"/> texels are one opaque colour, else -1.</summary>
			public static int SolidColour(int[] px, int n) {
				if (n <= 0 || px.Length < n) return -1;
				int p0 = px[0];
				if (p0 < 0) return -1;
				for (int i = 1; i < n; i++) if (px[i] != p0) return -1;
				return p0 & 0xFFFFFF;
			}
		}
		private readonly ColorPalette _palette = new();
		private uint _palTex;
		private readonly Dictionary<int, (int rev, int rgb)> _solid = new();   // texture id -> the revision checked and its solid colour (-1: none)
		private int _rttRev;   // bumped whenever the set of live GPU targets (_views) changes

		// the palette uv of texture id when it is solid: registered, one opaque colour, no normal map, not a live GPU target.
		// rev and pix identify the pixels folded (a re-registered id counts its revisions from the start again, with a new
		// pixel array).
		private bool SolidUv(Lua3DScene s, int id, out float u, out float v, out int rev, out int[]? pix) {
			u = v = 0; rev = 0; pix = null;
			if (_views.ContainsKey(id) || !s._tex.TryGetValue(id, out var te) || te.Pix == null || te.Normal >= 0 || te.Fmt != 0) return false;
			rev = te.Rev; pix = te.Pix;
			if (!_solid.TryGetValue(id, out var so) || so.rev != te.Rev) { so = (te.Rev, ColorPalette.SolidColour(te.Pix, te.W * te.H)); _solid[id] = so; }
			return so.rgb >= 0 && _palette.UvOf(so.rgb, out u, out v);
		}
		// whether texture id still holds what SolidUv folded: the same pixel array at the same revision
		private bool StillSolid(Lua3DScene s, int id, int rev, int[]? pix) =>
			!_views.ContainsKey(id) && s._tex.TryGetValue(id, out var te) && te.Pix != null && ReferenceEquals(te.Pix, pix) && te.Rev == rev && te.Normal < 0;
		// the palette's GL texture, uploaded when colours were added (binds on the active unit then)
		private unsafe uint PaletteTex() {
			if (_palTex != 0 && !_palette.Dirty) return _palTex;
			bool make = _palTex == 0;
			if (make) _palTex = Gl.GenTexture();
			BindTexture(_palTex);
			int n = ColorPalette.Side;
			CountTexture(n * n * 4);
			fixed (byte* p = _palette.Rgba) {
				if (make) Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)InternalFormat.Rgba8, (uint)n, (uint)n, 0, PixelFormat.Rgba, PixelType.UnsignedByte, p);
				else Gl.TexSubImage2D(TextureTarget.Texture2D, 0, 0, 0, (uint)n, (uint)n, PixelFormat.Rgba, PixelType.UnsignedByte, p);
			}
			if (make) {
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
			}
			_palette.Dirty = false;
			return _palTex;
		}
		// forget the palette and every fold made from it (the caller drops the object caches with it)
		private void ClearPalette() {
			if (_palTex != 0) { Gl.DeleteTexture(_palTex); _palTex = 0; }
			_palette.Clear(); _solid.Clear();
		}
		// a textured draw's normal map (SetTextureNormalMap) on unit 6, or none. Call it BEFORE binding the
		// colour texture on unit 0: a first use uploads the map, which binds it on the active unit.
		private void BindNormalFor(Lua3DScene s, int texId) {
			uint n = 0;
			if (s._tex.TryGetValue(texId, out var te) && te.Normal >= 0) {
				n = TexFor(s, te.Normal);
				if (n != 0) { Gl.ActiveTexture(TextureUnit.Texture6); BindTexture(n); }
			}
			UNormOn(n != 0 ? 1 : 0);
		}
		private uint GrassAtlas(Lua3DScene s) {
			int id = s._gtAtlas;
			if (!s._sprites.TryGetValue(id, out var se) || se.W <= 0 || se.H <= 0) return 0;
			int cut = Math.Clamp((int)Math.Ceiling(s._gtP[18] * 255f), 0, 255);
			int cols = Math.Clamp((int)s._gtP[24], 1, se.W), rows = Math.Clamp((int)s._gtP[25], 1, se.H);
			if (_atlas.Tex != 0 && _atlas.Rev == se.Rev && _atlasKey == (id, cut, cols, rows)) return _atlas.Tex;
			if (se.Pix == null) {
				if (se is { Reloadable: false, Pending: null } && _atlas.Tex != 0 && _atlasKey == (id, cut, cols, rows)) {   // only the filter changed
					if (_atlas.Filter != se.Filter) Resample(ref _atlas, se);
					_atlas.Rev = se.Rev;
					return _atlas.Tex;
				}
				if (s._streamImages && se.Pending == null) { RequestImage(s, id, se, true); return 0; }
				if ((s._retryOnCover && se.Dormant) || !se.Restore()) return 0;
			}
			_gtMargin = s._measureGrass ? CardMargins(se.Pix!, se.W, se.H, cols, rows) : null;
			_atlas.Tex = UploadTexture(_atlas.Tex, _atlas.W == se.W && _atlas.H == se.H, se.Pix!, se.W, se.H, true, se.Filter, cut, cols, rows);
			_atlas.Levels = _uploadedLevels; _atlas.W = se.W; _atlas.H = se.H; _atlas.Rev = se.Rev; _atlas.Filter = se.Filter;
			_atlasKey = (id, cut, cols, rows);
			if (se.CanRelease(s._gpuOnlyMin, s._releasePixels)) _gpuOnlyDue.Add((true, id, se.Rev, _frame));
			return _atlas.Tex;
		}

		private uint SpriteFor(Lua3DScene s, int id) {
			s._sprites.TryGetValue(id, out var se);
			int rev = se?.Rev ?? 0;
			bool had = _glSprite.TryGetValue(id, out var e);
			if (had && e.Rev == rev) return e.Tex;
			if (!had && se?.GpuOnly == true && se.Reload != null) {
				if (s._streamImages) RequestImage(s, id, se, true);
				else if (!s._retryOnCover || !se.Dormant) se.Restore();
			}
			if (se == null || (se.Pix == null && se.Pending == null)) {
				if (se == null || !se.GpuOnly || !had) return 0;
				if (e.Filter != se.Filter) Resample(ref e, se);
				e.Rev = rev; _glSprite[id] = e;
				return e.Tex;
			}
			int w = se.W, h = se.H;
			// per-sprite filter opt-in (SetSpriteFilter): particles/foam/grass want LINEAR soft edges,
			// while the pixel-art character billboards stay crisp NEAREST (the diorama look)
			e.Tex = UploadTexture(had ? e.Tex : 0, had && e.W == w && e.H == h, se.Pix!, w, h, true, se.Filter, pending: se.Pending);
			if (se.Pending != null) se.ReleaseUploaded();
			e.Levels = _uploadedLevels; e.Rev = rev; e.W = w; e.H = h; e.Filter = se.Filter; _glSprite[id] = e;
			if (se.CanRelease(s._gpuOnlyMin, s._releasePixels)) _gpuOnlyDue.Add((true, id, rev, _frame));
			return e.Tex;
		}

		// ── per-map cache release (Lua3DScene.ClearRenderCaches / UnregisterTexture) ──────────────
		/// <summary>Delete this texId's GL upload and any reflection RTT target bound to it. The next
		/// TexFor for a (re-registered) id re-uploads lazily.</summary>
		public void DropTexture(int id) {
			ForgetStream(id);
			if (_glTex.Remove(id, out var e)) Retire(e);
			if (_glTex.Srgb.Remove(id, out var m)) Retire(m);
			_solid.Remove(id);
			if (_scene?._clearMapCaches == true) _texAvg.Remove(id);
			DropRenderTarget(id);
		}

		/// <summary>Delete this sprite id's GL upload (re-uploads lazily if re-registered).</summary>
		public void DropSprite(int id) {
			if (_atlas.Tex != 0 && id == _atlasKey.id) { Retire(_atlas); _atlas = default; }
			if (_glSprite.Remove(id, out var e)) Retire(e);
		}
	}
}
