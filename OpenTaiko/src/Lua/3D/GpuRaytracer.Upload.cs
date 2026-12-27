using System;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// scene snapshot to GL
	internal sealed partial class GpuRaytracer {
		// ── snapshot → GL (only what changed) ────────────────────────────
		private void UploadScene() {
			var rt = _rt;
			UploadTrees();
			bool aux = rt.MatsChanged || rt.LightsChanged || rt.SlotInfoChanged || rt.TopChanged || rt.GlowChanged || _topSsbo == 0;
			if (rt.TexLayoutChanged || rt.SlotInfoChanged || rt.TexDirty.Count > 0 || _pageTex == 0) {
				aux |= UpdatePages();
				_anyLevels = Array.Exists(_spots, p => p.Levels > 0);
			}
			bool top = rt.TopChanged || _topSsbo == 0;
			if (aux) {
				int nm = rt.NumMat * RtScene.MTL, nl = rt.NumLight * RtScene.LGT, nr = rt.SlotCount * RECT;
				_lightOff = nm; _rectOff = nm + nl; _nRect = rt.SlotCount;
				_glowOff = _rectOff + nr; _numGlow = 0;
				int room = _glowOff + rt.NumPrim * GLOW + rt.NumGlow * RtScene.TGLOW;
				if (_aux.Length < room) _aux = new float[room];
				Array.Copy(rt.Mats, 0, _aux, 0, nm);
				Array.Copy(rt.Lights, 0, _aux, _lightOff, nl);
				for (int k = 0; k < rt.SlotCount; k++) {
					int b = _rectOff + k * RECT;
					var at = k < _spots.Length ? _spots[k] : default;
					_aux[b] = at.X; _aux[b + 1] = at.Y; _aux[b + 2] = at.W; _aux[b + 3] = at.H;
					_aux[b + 4] = rt.SlotCut(k); _aux[b + 5] = rt.SlotNormal(k); _aux[b + 6] = at.Page; _aux[b + 7] = (at.Filter > 0 ? 1 : 0) + 2 * at.Levels;
				}
				for (int i = 0; i < rt.NumPrim; i++) {
					int p = i * RtScene.PRM, m = (int)rt.Top[p + 7], b = _glowOff + _numGlow * GLOW;
					if (rt.Top[p] != 0 || m < 0 || m >= rt.NumMat || rt.Mats[m * RtScene.MTL + 3] != RtMaterial.Glow) continue;
					Array.Copy(rt.Top, p + 1, _aux, b, 4);   // centre and radius
					Array.Copy(rt.Mats, m * RtScene.MTL + 8, _aux, b + 4, 3);
					_aux[b + 7] = 0; _numGlow++;
				}
				_triGlowOff = _glowOff + _numGlow * GLOW;
				Array.Copy(rt.Glow, 0, _aux, _triGlowOff, rt.NumGlow * RtScene.TGLOW);
				int len = _triGlowOff + rt.NumGlow * RtScene.TGLOW;
				if (len != _auxLen) { _auxLen = len; top = true; }   // the rest moves
			}
			if (top && Reserve(ref _topSsbo, ref _topCap, _auxLen + rt.TopLen)) aux = true;
			if (aux) SubUpload(_topSsbo, _aux, 0, 0, _auxLen);
			if (top) SubUpload(_topSsbo, rt.Top, 0, _auxLen, rt.TopLen);
			rt.ClearChanges();
			UploadTables();
		}

		// room for len floats; reallocated only to grow or to shrink a lot. True when the old contents are gone
		private unsafe bool Reserve(ref uint ssbo, ref int cap, int len) {
			if (ssbo != 0 && len <= cap && cap <= 4 * len + 65536) return false;
			if (ssbo == 0) ssbo = Gl.GenBuffer();
			cap = Math.Max(len + len / 4, 64);
			Gl.BindBuffer(BufferTargetARB.ShaderStorageBuffer, ssbo);
			Gl.BufferData(BufferTargetARB.ShaderStorageBuffer, (nuint)(cap * sizeof(float)), null, BufferUsageARB.DynamicDraw);
			return true;
		}
		private void SubUpload(uint ssbo, float[] data, int from, int to, int len) {
			if (len <= 0) return;
			Gl.BindBuffer(BufferTargetARB.ShaderStorageBuffer, ssbo);
			Gl.BufferSubData<float>(BufferTargetARB.ShaderStorageBuffer, (nint)to * sizeof(float), new ReadOnlySpan<float>(data, from, len));
		}

		// a slot's RGBA bytes at its packed size: each texel the average of its 2^shift square, the colour weighted by
		// alpha (a texture's negative texels have alpha 0, a sprite keeps its own)
		private byte[] SlotBytes(int k, int shift, int pw, int ph) {
			var src = _rt.SlotPixels(k, out int w, out int h)!;
			bool sprite = _rt.SlotIsSprite(k);
			var o = new byte[pw * ph * 4];
			int s = 1 << shift;
			for (int y = 0; y < ph; y++) {
				for (int x = 0; x < pw; x++) {
					long r = 0, g = 0, bl = 0, ar = 0, ag = 0, ab = 0, asum = 0; int c = 0;
					for (int yy = y * s; yy < Math.Min(h, y * s + s); yy++)
						for (int xx = x * s; xx < Math.Min(w, x * s + s); xx++) {
							int p = src[yy * w + xx];
							int pr = (p >> 16) & 255, pg = (p >> 8) & 255, pb = p & 255, a = sprite ? (p >> 24) & 255 : (p < 0 ? 0 : 255);
							r += pr; g += pg; bl += pb; ar += pr * a; ag += pg * a; ab += pb * a; asum += a; c++;
						}
					c = Math.Max(c, 1);
					int q = (y * pw + x) * 4;
					if (asum > 0) { o[q] = (byte)(ar / asum); o[q + 1] = (byte)(ag / asum); o[q + 2] = (byte)(ab / asum); }
					else { o[q] = (byte)(r / c); o[q + 1] = (byte)(g / c); o[q + 2] = (byte)(bl / c); }
					o[q + 3] = (byte)(asum / c);
				}
			}
			return o;
		}
	}
}
