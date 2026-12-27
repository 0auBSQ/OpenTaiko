using System;
using System.Diagnostics;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// trees, triangles and items in textures: a storage buffer ends at 128 MB on D3D11
	internal sealed partial class GpuRaytracer {
		private const int SheetW = 4096;   // texels in a row
		// texels per triangle: corner, edges, area, slot, shade / uvs
		private const int TriTexels = 3, UvTexels = 2;
		private const int SafeTris = 2_700_000;   // fit in textures of 128 MB
		private const int SafeRows = 2048;        // 128 MB
		private const int NodeUnit = 4, TriUnit = 5, UvUnit = 6, ItemUnit = 7, Units = 8;

		private struct Sheet { public uint Tex; public int Rows; }
		private Sheet _nodeSheet, _triSheet, _uvSheet, _itemSheet;
		private int _topRoom, _wideNodes;   // nodes kept free for the tree over the items; nodes in all
		private readonly float[] _tri = new float[12];
		private readonly uint[] _node = new uint[WideTree.NODE];
		private bool _told;

		private void DropSheets() {
			foreach (uint t in new[] { _nodeSheet.Tex, _triSheet.Tex, _uvSheet.Tex, _itemSheet.Tex }) if (t != 0) Gl.DeleteTexture(t);
			_nodeSheet = _triSheet = _uvSheet = _itemSheet = default;
			_topRoom = 0;
		}

		// the trees packed and placed; before the upload, as the programs depend on the depth
		private void PlaceTrees() {
			_rt.PackTrees();
			bool all = _rt.GeoFull || _topRoom == 0;
			foreach (var t in _rt.Trees) all |= t.WideCount > t.WideRoom;
			int top = _rt.NumInst + _rt.NumPrim + 1;
			if (all || top > _topRoom) {
				_topRoom = Math.Max(1024, top + top / 2); int at = _topRoom;
				foreach (var t in _rt.Trees) { t.WideBase = at; t.WideRoom = t.WideCount + t.WideCount / 16; at += t.WideRoom; }
				_wideNodes = at;
				_rt.GeoFull = true; _rt.GeoRanges.Clear();
			}
			if (_rt.GeoFull) _rt.TriLimit = int.MaxValue;
			if (_rt.GeoFull || _rt.TopChanged || _rt.MatsChanged) { _rt.PackTop(t => t.WideBase); _itemsNew = true; }
		}
		private bool _itemsNew;

		private void UploadTrees() {
			var rt = _rt;
			if (rt.GeoFull || _nodeSheet.Tex == 0) {
				int uv = rt.NumTri * UvTexels + (rt.NormOff > 0 ? rt.NumTri : 0);
				if (!Room(ref _triSheet, (long)rt.NumTri * TriTexels, false) || !Room(ref _uvSheet, uv, false)) {
					rt.TriLimit = SafeTris;
					if (!_told) { _told = true; Trace.TraceWarning($"GpuRaytracer: no graphics memory for {rt.NumTri} triangles; objects past {SafeTris} are left out."); }
					if (!Room(ref _triSheet, (long)SafeTris * TriTexels, false) || !Room(ref _uvSheet, SafeTris * (UvTexels + 1), false)) rt.TriLimit = 0;
					rt.PackTop(t => t.WideBase); _itemsNew = true;
				}
				Room(ref _nodeSheet, (long)_wideNodes * 3, true);
				foreach (var t in rt.Trees) if (t.TriBase + (long)t.TriCount <= rt.TriLimit) PutTree(t);
				FlushAll();
			} else {
				foreach (var t in rt.Touched) if (t.TriBase + (long)t.TriCount <= rt.TriLimit) { PutTree(t); FlushAll(); }
			}
			if (_itemsNew || _itemSheet.Tex == 0) {
				_itemsNew = false;
				Room(ref _itemSheet, Math.Max(1, rt.NumItem) * 4, false);
				_floats.Begin(this, _itemSheet, 0); _floats.Put(rt.Items.AsSpan(0, rt.NumItem * RtScene.ITEM)); _floats.Flush();
				_words.Begin(this, _nodeSheet, 0); _words.Put(rt.WideTop.AsSpan(0, rt.WideTopCount * WideTree.NODE)); _words.Flush();
			}
		}
		private int NormAt => (_rt.TriLimit < _rt.NumTri ? SafeTris : _rt.NumTri) * UvTexels;   // first texel of the corner normals

		private readonly Feed<float> _floats = new(), _uvs = new(), _norms = new();
		private readonly Feed<uint> _words = new();
		private void PutTree(RtScene.Tree t) {
			const int TRI = RtScene.TRI;
			_words.Begin(this, _nodeSheet, t.WideBase * 3);
			for (int i = 0; i < t.WideCount; i++) { WideTree.Copy(t.Wide.AsSpan(i * WideTree.NODE, WideTree.NODE), _node, t.WideBase, t.TriBase); _words.Put(_node); }
			_floats.Begin(this, _triSheet, t.TriBase * TriTexels); _uvs.Begin(this, _uvSheet, t.TriBase * UvTexels);
			bool smooth = _rt.NormOff > 0;
			if (smooth) _norms.Begin(this, _uvSheet, NormAt + t.TriBase);
			for (int j = 0; j < t.TriCount; j++) {
				int from = t.WideOrder[j];
				_floats.Put(t.Tris.AsSpan(from * TRI, 12)); _uvs.Put(t.Tris.AsSpan(from * TRI + 12, 8));
				if (!smooth) continue;
				if (t.Norms != null) _norms.Put(t.Norms.AsSpan(from * RtScene.NRM, 4));
				else _norms.Put(stackalloc float[4] { -1, 0, 0, 0 });
			}
		}
		private void FlushAll() { _words.Flush(); _floats.Flush(); _uvs.Flush(); _norms.Flush(); }

		// numbers for a run of texels, sent in large pieces
		private sealed class Feed<T> where T : unmanaged {
			private const int ROWS = 32;
			private T[] _buf = Array.Empty<T>();
			private GpuRaytracer _to = null!; private Sheet _sheet; private int _at, _n;   // first texel and numbers waiting
			public void Begin(GpuRaytracer to, Sheet sheet, int texel) {
				if (_n > 0 && _sheet.Tex == sheet.Tex && _at + _n / 4 == texel) return;   // goes on where it was
				Flush();
				_to = to; _sheet = sheet; _at = texel;
			}
			public void Put(ReadOnlySpan<T> data) {
				if (_buf.Length < SheetW * 4 * ROWS && _n + data.Length > _buf.Length) Array.Resize(ref _buf, Math.Min(SheetW * 4 * ROWS, Math.Max(4096, 2 * (_n + data.Length)) + 3 & ~3));
				while (data.Length > 0) {
					int n = Math.Min(data.Length, _buf.Length - _n);
					data[..n].CopyTo(_buf.AsSpan(_n)); _n += n; data = data[n..];
					if (_n == _buf.Length) Flush();
				}
			}
			public void Flush() {
				if (_n == 0) return;
				_to.Write(_sheet, _at, _buf.AsSpan(0, _n));
				_at += _n / 4; _n = 0;
			}
		}

		private unsafe void Write<T>(Sheet s, int at, ReadOnlySpan<T> data) where T : unmanaged {
			Gl.BindTexture(TextureTarget.Texture2D, s.Tex);
			bool ints = typeof(T) == typeof(uint);
			fixed (T* p = data) {
				for (int done = 0, n = data.Length / 4; done < n;) {
					int x = at % SheetW, w = x == 0 && n - done >= SheetW ? SheetW : Math.Min(SheetW - x, n - done), h = w == SheetW ? (n - done) / SheetW : 1;
					Gl.TexSubImage2D(TextureTarget.Texture2D, 0, x, at / SheetW, (uint)w, (uint)h, ints ? PixelFormat.RgbaInteger : PixelFormat.Rgba, ints ? PixelType.UnsignedInt : PixelType.Float, p + done * 4);
					done += w * h; at += w * h;
				}
			}
		}

		// a texture with at least that many texels; its contents are gone when it is a new one. False: no memory
		private bool Room(ref Sheet s, long texels, bool ints) {
			long rows = Math.Max(1, (texels + SheetW - 1) / SheetW);
			if (s.Tex != 0 && rows <= s.Rows && s.Rows <= 4 * rows + 16) return true;
			int max = Gl.GetInteger(GLEnum.MaxTextureSize);
			if (s.Tex != 0) Gl.DeleteTexture(s.Tex);
			s = default;
			if (rows > max) return false;
			s.Rows = (int)Math.Min(Math.Max(rows, Math.Min(rows + rows / 4, SafeRows)), max);
			s.Tex = Gl.GenTexture();
			Gl.BindTexture(TextureTarget.Texture2D, s.Tex);
			ForgetErrors();
			Gl.TexStorage2D(TextureTarget.Texture2D, 1, ints ? SizedInternalFormat.Rgba32ui : SizedInternalFormat.Rgba32f, SheetW, (uint)s.Rows);
			if (Gl.GetError() != GLEnum.NoError) { Gl.DeleteTexture(s.Tex); s = default; return false; }
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
			return true;
		}

		private void SetSheets(uint p) {
			Gl.Uniform1(U(p, "uNodes"), NodeUnit); Gl.Uniform1(U(p, "uTris"), TriUnit); Gl.Uniform1(U(p, "uUvs"), UvUnit); Gl.Uniform1(U(p, "uItems"), ItemUnit);
			Gl.Uniform1(U(p, "uLoose"), _rt.NumLoose); Gl.Uniform1(U(p, "uBoxed"), _rt.NumItem - _rt.NumLoose);
			Gl.Uniform1(U(p, "uNormOff"), NormAt); Gl.Uniform1(U(p, "uMips"), _anyLevels ? 1 : 0);
		}
		private void BindSheets() {
			void Bind(int unit, uint tex) { Gl.ActiveTexture(TextureUnit.Texture0 + unit); Gl.BindTexture(TextureTarget.Texture2D, tex); }
			Bind(NodeUnit, _nodeSheet.Tex); Bind(TriUnit, _triSheet.Tex); Bind(UvUnit, _uvSheet.Tex); Bind(ItemUnit, _itemSheet.Tex);
			Gl.ActiveTexture(TextureUnit.Texture0); Gl.BindTexture(TextureTarget.Texture2DArray, _pageTex);
		}
	}
}
