using System;
using System.Collections.Generic;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// light grid: ranged point lights per ground cell
	internal sealed partial class GpuRasterizer {
		private const int LG_CELLS = 64;        // cells per side
		private const float LG_CELL = 8f;       // world units
		private const int LG_SLOTS = 8;         // two RGBA texels: top, bottom half
		private const int LG_MIN = 6;           // fewer ranged lights: plain loop
		private const int UNIT_LIGHT_GRID = 13;
		private uint _lgTex;
		private readonly byte[] _lgBuf = new byte[LG_CELLS * LG_CELLS * 2 * 4];
		private readonly byte[] _lgCount = new byte[LG_CELLS * LG_CELLS];
		private bool _lgOn;
		private float _lgX0, _lgZ0, _lgCell = LG_CELL;
		private float[]? _lgLast;
		private int _lgLength, _lgActive, _lgSlots;
		private float _lgLastX, _lgLastZ, _lgLastCell;
		private int _lgGlobal;                  // leading unranged lights
		private int _lgOverflow;
		private struct LgLoc { public int Grid, Xf, Global; }
		private readonly Dictionary<uint, LgLoc> _lgLocs = new();
		private readonly float[] _lgPos = new float[MAXL * 4], _lgCol = new float[MAXL * 3];

		// aligned subdivisions keep every cell inside an original cell
		internal static float FitLightCells(ReadOnlySpan<float> lights, ref float x0, ref float z0) {
			float x1 = float.MaxValue, z1 = float.MaxValue, x2 = float.MinValue, z2 = float.MinValue;
			for (int i = 0; i < lights.Length; i += 4) {
				float x = lights[i], z = lights[i + 2], r = lights[i + 3];
				x1 = Math.Min(x1, x - r); z1 = Math.Min(z1, z - r);
				x2 = Math.Max(x2, x + r); z2 = Math.Max(z2, z + r);
			}
			if (lights.IsEmpty || x1 < x0 || z1 < z0 || x2 >= x0 + LG_CELLS * LG_CELL || z2 >= z0 + LG_CELLS * LG_CELL) return LG_CELL;
			for (float cell = .5f; cell < LG_CELL; cell *= 2) {
				float x = MathF.Floor(x1 / cell) * cell, z = MathF.Floor(z1 / cell) * cell;
				if (x2 >= x + LG_CELLS * cell || z2 >= z + LG_CELLS * cell) continue;
				x0 = x; z0 = z;
				return cell;
			}
			return LG_CELL;
		}

		// after SetFrameUniforms; moves unranged lights first (shaders take them by count)
		private unsafe void BuildLightGrid(Lua3DScene s, int nl) {
			_lgOn = false; _lgGlobal = 0;
			if (!s._lightGrid || nl < LG_MIN) return;
			int ranged = 0;
			for (int i = 0; i < nl; i++) if (_lpos[i * 4 + 3] > 0f) ranged++;
			if (ranged < LG_MIN) return;
			int at = 0;
			for (int pass = 0; pass < 2; pass++)
				for (int i = 0; i < nl; i++) {
					bool hasRange = _lpos[i * 4 + 3] > 0f;
					if (hasRange != (pass == 1)) continue;
					Array.Copy(_lpos, i * 4, _lgPos, at * 4, 4); Array.Copy(_lcol, i * 3, _lgCol, at * 3, 3);
					at++;
				}
			Array.Copy(_lgPos, _lpos, nl * 4); Array.Copy(_lgCol, _lcol, nl * 3);
			_lgGlobal = nl - ranged;

			// grid ahead of the eye, world-fixed cell borders
			double fx = s._Fx, fz = s._Fz, fl = Math.Sqrt(fx * fx + fz * fz);
			if (fl > 1e-6) { fx /= fl; fz /= fl; } else { fx = 0; fz = 0; }
			double half = LG_CELLS * LG_CELL * 0.5, ahead = half - 146.0;
			_lgX0 = (float)(Math.Floor((s._camX + fx * ahead - half) / LG_CELL) * LG_CELL);
			_lgZ0 = (float)(Math.Floor((s._camZ + fz * ahead - half) / LG_CELL) * LG_CELL);
			var pos = _lpos.AsSpan(0, nl * 4);
			_lgCell = s._localLightCells ? FitLightCells(pos[(_lgGlobal * 4)..], ref _lgX0, ref _lgZ0) : LG_CELL;
			bool fresh = _lgTex == 0;
			if (fresh) _lgTex = Gl.GenTexture();
			Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_LIGHT_GRID);
			BindTexture(_lgTex);
			if (fresh || !s._localLightCells || _lgLast == null || _lgLength != pos.Length ||
				_lgX0 != _lgLastX || _lgZ0 != _lgLastZ || _lgCell != _lgLastCell || !pos.SequenceEqual(_lgLast.AsSpan(0, _lgLength))) {
				FillLightGrid(nl, fresh);
				if (s._localLightCells) {
					_lgLast ??= new float[MAXL * 4];
					pos.CopyTo(_lgLast);
					_lgLength = pos.Length;
					_lgLastX = _lgX0; _lgLastZ = _lgZ0; _lgLastCell = _lgCell;
				} else _lgLength = 0;
			}
			Gl.ActiveTexture(TextureUnit.Texture0);
			if (!s._rttPass) {
				_counts.Cells = _lgActive; _counts.Overflow = _lgOverflow;
				_counts.LightSlots = _lgSlots; _counts.CellCm = (int)(_lgCell * 100);
			}
			_lgOn = true;
		}

		private unsafe void FillLightGrid(int nl, bool fresh) {
			Array.Clear(_lgBuf); Array.Clear(_lgCount);
			int over = 0, active = 0, slots = 0;
			for (int i = _lgGlobal; i < nl; i++) {
				float x = _lpos[i * 4], z = _lpos[i * 4 + 2], r = _lpos[i * 4 + 3];
				int c0 = (int)Math.Floor((x - r - _lgX0) / _lgCell), c1 = (int)Math.Floor((x + r - _lgX0) / _lgCell);
				int r0 = (int)Math.Floor((z - r - _lgZ0) / _lgCell), r1 = (int)Math.Floor((z + r - _lgZ0) / _lgCell);
				if (c1 < 0 || r1 < 0 || c0 >= LG_CELLS || r0 >= LG_CELLS) continue;
				if (c0 < 0) c0 = 0; if (r0 < 0) r0 = 0; if (c1 >= LG_CELLS) c1 = LG_CELLS - 1; if (r1 >= LG_CELLS) r1 = LG_CELLS - 1;
				for (int cz = r0; cz <= r1; cz++)
					for (int cx = c0; cx <= c1; cx++) {
						float nx = Math.Clamp(x, _lgX0 + cx * _lgCell, _lgX0 + (cx + 1) * _lgCell), nz = Math.Clamp(z, _lgZ0 + cz * _lgCell, _lgZ0 + (cz + 1) * _lgCell);
						if ((nx - x) * (nx - x) + (nz - z) * (nz - z) >= r * r) continue;
						int cell = cz * LG_CELLS + cx, n = _lgCount[cell];
						if (n >= LG_SLOTS) { over++; continue; }
						if (n == 0) active++;
						slots++;
						_lgCount[cell] = (byte)(n + 1);
						_lgBuf[((cz + (n >= 4 ? LG_CELLS : 0)) * LG_CELLS + cx) * 4 + (n & 3)] = (byte)(i + 1);
					}
			}
			if (over > 0 && _lgOverflow == 0)
				System.Diagnostics.Trace.TraceWarning("GpuRasterizer: the light grid had cells with more than " + LG_SLOTS + " lights; the extra ones are not drawn there");
			_lgOverflow = over;
			_lgActive = active; _lgSlots = slots;
			_counts.TextureBytes += _lgBuf.Length;
			fixed (byte* p = _lgBuf) {
				if (fresh) {
					Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)InternalFormat.Rgba8, LG_CELLS, LG_CELLS * 2, 0, PixelFormat.Rgba, PixelType.UnsignedByte, p);
					Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
					Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
					Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
					Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
				} else Gl.TexSubImage2D(TextureTarget.Texture2D, 0, 0, 0, LG_CELLS, LG_CELLS * 2, PixelFormat.Rgba, PixelType.UnsignedByte, p);
			}
		}

		// bound program; no-op without the uniforms
		private void SendLightGrid(uint prog, bool lit) {
			if (!_lgLocs.TryGetValue(prog, out var l)) {
				l = new LgLoc { Grid = Gl.GetUniformLocation(prog, "uLightGrid"), Xf = Gl.GetUniformLocation(prog, "uLightGridXf"), Global = Gl.GetUniformLocation(prog, "uLightGlobal") };
				_lgLocs[prog] = l;
			}
			if (l.Xf < 0) return;
			Gl.Uniform1(l.Grid, UNIT_LIGHT_GRID);
			if (_lgOn && lit) { Gl.Uniform4(l.Xf, _lgX0, _lgZ0, 1f / _lgCell, (float)LG_CELLS); Gl.Uniform1(l.Global, _lgGlobal); }
			else { Gl.Uniform4(l.Xf, 0f, 0f, 0f, 0f); Gl.Uniform1(l.Global, 0); }
		}

		private void ClearLightGrid() {
			if (_lgTex != 0) { Gl.DeleteTexture(_lgTex); _lgTex = 0; }
			_lgLocs.Clear(); _lgOn = false; _lgLength = 0;
		}
	}

	public partial class Lua3DScene {
		internal bool _lightGrid, _localLightCells;
		/// <summary>Fit and reuse the grid for bounded light sets. Off by default.</summary>
		public void SetLocalLightCells(bool on) { _localLightCells = on; }
		/// <summary>Per-cell ranged point lights for terrain, EXT world program and grass tile. Off by default.
		/// Exact up to 8 lights per 8-unit cell.</summary>
		public void SetLightGrid(bool on) { _lightGrid = on; }
	}
}
