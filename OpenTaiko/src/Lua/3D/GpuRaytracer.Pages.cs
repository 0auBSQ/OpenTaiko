using System;
using System.Collections.Generic;
using System.Diagnostics;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// pictures of the textures and sprites in one texture array
	internal sealed partial class GpuRaytracer {
		private struct Spot {
			public int Page, X, Y, W, H, Shift, Levels, Filter;   // W 0: no place. Levels: smaller copies beside it
			public int[]? Pix; public int Rev, SrcW, SrcH;
		}
		private const long PageTexels = 64L << 20;   // of all pages
		private const int PageLimit = 4096;
		private uint _pageTex;
		private readonly RtPages _pages = new();
		private Spot[] _spots = Array.Empty<Spot>();
		private bool _smaller, _anyLevels;
		/// <summary>Times every picture got a new place.</summary>
		internal int Repacks;

		private static int LevelsOf(int filter, int w, int h) => filter < 2 ? 0 : (int)Math.Log2(Math.Max(1, Math.Min(w, h)));
		private static int RoomOf(int w, int levels) => levels > 0 ? w + Math.Max(1, w / 2) : w;

		// true when a place changed
		private bool UpdatePages() {
			int n = _rt.SlotCount;
			if (_spots.Length < n) Array.Resize(ref _spots, n + 16);
			bool moved = false;
			List<int>? fresh = null;
			for (int k = 0; k < _spots.Length; k++) {
				ref var p = ref _spots[k];
				var px = _rt.SlotPixels(k, out int w, out int h);
				if (px == null) { moved |= p.W != 0; p = default; continue; }
				int rev = _rt.SlotRev(k), filter = _rt.SlotFilter(k);
				if (p.W > 0 && p.SrcW == w && p.SrcH == h && p.Filter == filter) {
					if (ReferenceEquals(p.Pix, px) && p.Rev == rev) continue;
					p.Pix = px; p.Rev = rev;
					Paint(k);
					continue;
				}
				p = new Spot { Pix = px, Rev = rev, SrcW = w, SrcH = h, Filter = filter };
				(fresh ??= new()).Add(k);
			}
			if (_pageTex == 0) { NewPages(); return true; }
			if (fresh == null) return moved;
			Tallest(fresh);
			foreach (int k in fresh) if (!Place(k)) { NewPages(); return true; }
			foreach (int k in fresh) Paint(k);
			return true;
		}
		private void Tallest(List<int> slots) => slots.Sort((a, b) => _spots[b].SrcH != _spots[a].SrcH ? _spots[b].SrcH.CompareTo(_spots[a].SrcH) : _spots[b].SrcW.CompareTo(_spots[a].SrcW));
		private bool Place(int k) {
			ref var p = ref _spots[k];
			int w = Math.Max(1, p.SrcW >> p.Shift), h = Math.Max(1, p.SrcH >> p.Shift), levels = LevelsOf(p.Filter, w, h);
			if (!_pages.Place(RoomOf(w, levels), h, out p.Page, out p.X, out p.Y)) { p.W = 0; return false; }
			p.W = w; p.H = h; p.Levels = levels;
			return true;
		}

		// every picture on new pages, with some room left. The largest are halved until all fit
		private unsafe void NewPages() {
			Repacks++;
			var slots = new List<int>();
			for (int k = 0; k < _spots.Length; k++) if (_spots[k].Pix != null) { _spots[k].Shift = 0; slots.Add(k); }
			Tallest(slots);
			int max = Math.Max(2048, Gl.GetInteger(GLEnum.MaxTextureSize)), layers = Math.Max(1, Gl.GetInteger(GLEnum.MaxArrayTextureLayers));
			bool halved = false;
			for (int turn = 0; turn < 40; turn++) {
				long area = 0; int big = 1, size = 64;
				foreach (int k in slots) {
					ref var p = ref _spots[k];
					int w = Math.Max(1, p.SrcW >> p.Shift), h = Math.Max(1, p.SrcH >> p.Shift), room = RoomOf(w, LevelsOf(p.Filter, w, h));
					area += (long)room * h; big = Math.Max(big, Math.Max(room, h));
				}
				int limit = Math.Min(max, Math.Max(PageLimit, Math.Min(big, 2 * PageLimit)));
				while (size < big || (long)size * size < area + area / 4 && size < limit) size *= 2;
				if (slots.Count == 0) size = 1;
				for (int pages = 1; size <= limit && pages <= layers && (long)size * size * pages <= PageTexels;) {
					_pages.Clear(size, pages);
					if (slots.TrueForAll(Place)) {
						if (!Allocate(size, pages)) break;
						foreach (int k in slots) Paint(k);
						if (halved && !_smaller) { _smaller = true; Trace.TraceWarning("GpuRaytracer: the textures take too much room; the largest are read at a reduced size."); }
						return;
					}
					if (size * 2 <= limit) size *= 2; else pages++;
				}
				int most = 0;
				foreach (int k in slots) most = Math.Max(most, Math.Max(_spots[k].SrcW >> _spots[k].Shift, _spots[k].SrcH >> _spots[k].Shift));
				if (most <= 1) break;
				foreach (int k in slots) if (Math.Max(_spots[k].SrcW >> _spots[k].Shift, _spots[k].SrcH >> _spots[k].Shift) == most) _spots[k].Shift++;
				halved = true;
			}
			foreach (int k in slots) _spots[k].W = 0;
			_pages.Clear(1, 1); Allocate(1, 1);
			Trace.TraceError($"GpuRaytracer: no room for {slots.Count} textures; the path tracer draws them untextured.");
		}

		private bool Allocate(int size, int pages) {
			if (_pageTex != 0) Gl.DeleteTexture(_pageTex);
			_pageTex = Gl.GenTexture();
			Gl.BindTexture(TextureTarget.Texture2DArray, _pageTex);
			ForgetErrors();
			Gl.TexStorage3D(TextureTarget.Texture2DArray, 1, SizedInternalFormat.Rgba8, (uint)size, (uint)size, (uint)pages);
			if (Gl.GetError() != GLEnum.NoError) return false;
			Gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
			Gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
			return true;
		}
		private void ForgetErrors() { for (int i = 0; i < 8 && Gl.GetError() != GLEnum.NoError; i++) { } }   // of earlier calls

		private void Paint(int k) {
			ref var p = ref _spots[k];
			if (p.W == 0) return;
			byte[] px = SlotBytes(k, p.Shift, p.W, p.H); int w = p.W, h = p.H;
			Put(px, p.X, p.Y, p.Page, w, h);
			for (int l = 1; l <= p.Levels; l++) {
				px = Half(px, ref w, ref h);
				Put(px, p.X + p.W, p.Y + p.H - (p.H >> l - 1), p.Page, w, h);
			}
		}
		private unsafe void Put(byte[] px, int x, int y, int page, int w, int h) {
			Gl.BindTexture(TextureTarget.Texture2DArray, _pageTex);
			fixed (byte* d = px) Gl.TexSubImage3D(TextureTarget.Texture2DArray, 0, x, y, page, (uint)w, (uint)h, 1, PixelFormat.Rgba, PixelType.UnsignedByte, d);
		}

		/// <summary>The picture at half its size, the colour weighted by alpha.</summary>
		internal static byte[] Half(byte[] px, ref int w, ref int h) {
			int nw = Math.Max(1, w >> 1), nh = Math.Max(1, h >> 1); var o = new byte[nw * nh * 4];
			for (int y = 0; y < nh; y++) for (int x = 0; x < nw; x++) {
				int x0 = Math.Min(2 * x, w - 1), x1 = Math.Min(2 * x + 1, w - 1), y0 = Math.Min(2 * y, h - 1), y1 = Math.Min(2 * y + 1, h - 1), q = (y * nw + x) * 4;
				int a = (y0 * w + x0) * 4, b = (y0 * w + x1) * 4, c = (y1 * w + x0) * 4, d = (y1 * w + x1) * 4, all = px[a + 3] + px[b + 3] + px[c + 3] + px[d + 3];
				for (int i = 0; i < 3; i++) o[q + i] = (byte)(all > 0 ? (px[a + i] * px[a + 3] + px[b + i] * px[b + 3] + px[c + i] * px[c + 3] + px[d + i] * px[d + 3] + all / 2) / all : (px[a + i] + px[b + i] + px[c + i] + px[d + i] + 2) / 4);
				o[q + 3] = (byte)((all + 2) / 4);
			}
			w = nw; h = nh;
			return o;
		}
	}
}
