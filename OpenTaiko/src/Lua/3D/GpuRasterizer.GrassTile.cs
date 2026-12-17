using System;
using System.Collections.Generic;
using System.Diagnostics;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// grass tile pass: card buffer wrapped around the focus
	internal sealed partial class GpuRasterizer {
		private static string VSGT => ShaderSources.Get("grasstile.vert");
		private static string FSGT => ShaderSources.Get("grasstile.frag");
		private const int UNIT_GT_GROUND = 2, UNIT_GT_SPLAT = 5, UNIT_GT_HEIGHT = 10, UNIT_GT_MASK = 11;
		private const int GT_STRIDE = 4;          // x, z, r1, r2
		private const float GT_CELL = 12f;        // world units
		private const int GT_MAX = 600_000;
		private const int GT_BLOCK = 4;           // heightfield cells per block side

		private sealed class GtProg {
			public uint Prog; public FrameLoc Frame;
			public int Roots, Bounds, Margin, Pad, Time, Vegetation, Tile, Field, SplatP, P, Cell, AvgGround, AvgAtlas, Terr, SunDir, SunCol, Amb, NumLights, LightPosR, LightCol;
			public int Height, Splat, Ground, TintMap, Mask, AtlasTex, LightVP, ShadowCmp, ShadowTexel, ShadowF;
		}
		private GtProg? _gt, _gtSh, _gtRoot, _gtRootSh;
		private bool _gtFailed, _gtRootFailed;
		private uint _gtVao, _gtVbo, _gtHeightTex;
		private int _gtBufSeen = -1, _gtHeightSeen = -1;
		private float _gtSize; private int _gtGrid;
		private struct GtCell { public int Start, Count; public int[] Q; }   // Q[i]: cards with thinning number < i / 16
		private GtCell[] _gtCellList = Array.Empty<GtCell>();
		private readonly List<(int start, int count, double depth)> _gtRuns = new();
		private float[] _gtLo = Array.Empty<float>(), _gtHi = Array.Empty<float>();
		private int _gtBW, _gtBH;

		// shared on the render thread, up to 384k cards
		private const int GRASS_RETAIN = 384 * 1024;
		private static double[]? _grassKeys;
		private static int[]? _grassOrder, _grassStart, _grassNext;
		private static float[]? _grassRaw, _grassSorted;

		private float[]? _gtMargin;
		internal static float[]? CardMargins(int[] pixels, int w, int h, int cols, int rows) {
			if (cols < 1 || rows < 1 || cols > 16 || rows > 16 || cols * rows > 16 || w < cols || h < rows ||
				w % cols != 0 || h % rows != 0 || pixels.LongLength != (long)w * h) return null;
			var inset = new float[64];
			int width = w / cols, height = h / rows;
			for (int i = 0; i < cols * rows; i++) {
				int x0 = width, y0 = height, x1 = 0, y1 = 0;
				int offset = (i % cols) * width + (i / cols) * height * w;
				for (int y = 0; y < height; y++) {
					int line = offset + y * w;
					for (int x = 0; x < width; x++) {
						if ((pixels[line + x] >> 24) == 0) continue;
						x0 = Math.Min(x0, x); x1 = Math.Max(x1, x + 1);
						y0 = Math.Min(y0, y); y1 = Math.Max(y1, y + 1);
					}
				}
				if (x1 <= x0 || y1 <= y0) continue;
				inset[i * 4] = (float)Math.Max(0, x0 - 1) / width;
				inset[i * 4 + 1] = (float)Math.Max(0, height - y1 - 1) / height;
				inset[i * 4 + 2] = (float)Math.Max(0, width - x1 - 1) / width;
				inset[i * 4 + 3] = (float)Math.Max(0, y0 - 1) / height;
			}
			return inset;
		}

		private GtProg? GtFor(bool shadow, bool root) {
			if (_gtFailed) return null;
			root &= !_gtRootFailed;
			var have = root ? (shadow ? _gtRootSh : _gtRoot) : (shadow ? _gtSh : _gt);
			if (have != null) return have;
			try {
				string head = "#version 300 es\n" + (shadow ? "#define SHADOWS\n" : "");
				if (root) head += "#define ROOT_LIGHT\n";
				var gp = new GtProg { Prog = StyleProgram(_scene!, "card", Ascii(head + VSGT), Ascii(head + FSGT)) };
				int g(string n) => Gl.GetUniformLocation(gp.Prog, n);
				gp.Frame = FrameLoc.Of(Gl, gp.Prog);
				gp.Margin = g("uMargin[0]"); gp.Pad = g("uPad");
				gp.Bounds = g("uBounds"); gp.Roots = g("uRoots"); gp.Vegetation = g("uVegetation"); gp.Time = g("uTime"); gp.Tile = g("uTile"); gp.Field = g("uField"); gp.SplatP = g("uSplatP");
				gp.P = g("uP[0]"); gp.Cell = g("uCell[0]"); gp.AvgGround = g("uAvgGround"); gp.AvgAtlas = g("uAvgAtlas"); gp.Terr = g("uTerr[0]");
				gp.SunDir = g("uSunDir"); gp.SunCol = g("uSunCol"); gp.Amb = g("uAmb");
				gp.NumLights = g("uNumLights"); gp.LightPosR = g("uLightPosR[0]"); gp.LightCol = g("uLightCol[0]");
				gp.Height = g("uHeight"); gp.Splat = g("uSplat"); gp.Ground = g("uGround"); gp.TintMap = g("uTintMap"); gp.Mask = g("uMask");
				gp.AtlasTex = g("uAtlasTex"); gp.LightVP = g("uLightVP"); gp.ShadowCmp = g("uShadowCmp"); gp.ShadowTexel = g("uShadowTexel"); gp.ShadowF = g("uShadowF");
				if (root) {
					if (shadow) _gtRootSh = gp; else _gtRoot = gp;
				} else if (shadow) _gtSh = gp; else _gt = gp;
				return gp;
			} catch (Exception e) {
				if (root) {
					_gtRootFailed = true;
					Trace.TraceWarning("grass lighting fallback: " + e.Message);
					return GtFor(shadow, false);
				}
				_gtFailed = true; LastShaderError = "grass tile: " + e.Message;
				Trace.TraceError("The grass tile program failed to compile; no grass tile: " + e);
				return null;
			}
		}

		private unsafe void EnsureGrassTile(Lua3DScene s) {
			if (_gtVao == 0) {
				_gtVao = Gl.GenVertexArray(); _gtVbo = Gl.GenBuffer();
				Gl.BindVertexArray(_gtVao);
				Gl.EnableVertexAttribArray(0); Gl.VertexAttribFormat(0, 4, VertexAttribType.Float, false, 0); Gl.VertexAttribBinding(0, 0);
				Gl.VertexBindingDivisor(0, 1);
				Gl.BindVertexArray(0);
				_gtBufSeen = -1;
			}
			if (_gtBufSeen != s._gtBufRev) {
				_gtBufSeen = s._gtBufRev;
				float density = Math.Clamp(s._gtP[0], 0f, 40f) * Math.Clamp(s._gtP[1], 0.05f, 4f);
				float end = Math.Clamp(s._gtP[5], 8f, 250f);
				int grid = (int)Math.Ceiling((end * 2 + GT_CELL * 2) / GT_CELL);
				float size = grid * GT_CELL;
				// jittered grid: no rows
				int m = (int)Math.Ceiling(Math.Sqrt(Math.Min(density * size * (double)size, GT_MAX)));
				int group = s._grassClusters ? 4 : 1;
				if (group > 1) m /= 2;
				int n = m * m * group;
				_gtSize = size; _gtGrid = grid; s._gtCount = n;
				_gtCellList = new GtCell[grid * grid];
				if (n == 0) { for (int i = 0; i < _gtCellList.Length; i++) _gtCellList[i].Q = new int[17]; return; }
				var rnd = new Random(20261115);
				var keys = Scratch(ref _grassKeys, n, GRASS_RETAIN);
				var raw = Scratch(ref _grassRaw, n * GT_STRIDE, GRASS_RETAIN * GT_STRIDE);
				var order = Scratch(ref _grassOrder, n, GRASS_RETAIN);
				double step = size / (double)m;
				for (int j = 0; j < m * m; j++) {
					float x = (float)((j % m + rnd.NextDouble()) * step), z = (float)((j / m + rnd.NextDouble()) * step);
					float r1 = (float)rnd.NextDouble();
					int c = Math.Min(grid - 1, (int)(z / GT_CELL)) * grid + Math.Min(grid - 1, (int)(x / GT_CELL));
					// shared centre and culling key, one sample per quadrant
					for (int k = 0; k < group; k++) {
						int i = j * group + k;
						keys[i] = c + (double)r1; order[i] = i;
						raw[i * 4] = x; raw[i * 4 + 1] = z; raw[i * 4 + 2] = r1;
						raw[i * 4 + 3] = (float)((k + rnd.NextDouble()) / group);
					}
				}
				Array.Sort(keys, order, 0, n);
				var inst = Scratch(ref _grassSorted, n * GT_STRIDE, GRASS_RETAIN * GRASS_STRIDE);
				for (int i = 0; i < n; i++) Array.Copy(raw, order[i] * 4, inst, i * 4, 4);
				for (int i = 0; i < _gtCellList.Length; i++) _gtCellList[i] = new GtCell { Start = -1, Q = new int[17] };
				for (int i = 0; i < n; i++) {
					int c = (int)keys[i]; ref var cell = ref _gtCellList[c];
					if (cell.Start < 0) cell.Start = i;
					cell.Count++;
					int q = (int)((keys[i] - c) * 16);
					for (int j = q + 1; j <= 16; j++) cell.Q[j]++;
				}
				Gl.BindBuffer(BufferTargetARB.ArrayBuffer, _gtVbo);
				UploadBuffer<float>(BufferTargetARB.ArrayBuffer, new ReadOnlySpan<float>(inst, 0, n * GT_STRIDE), BufferUsageARB.StaticDraw);
			}
			if (_gtHeightSeen != s._gtHeightRev) {
				_gtHeightSeen = s._gtHeightRev;
				var hts = s._gtHeights;
				if (hts == null) { _gtLo = _gtHi = Array.Empty<float>(); _gtBW = _gtBH = 0; return; }
				int w = s._gtHW, h = s._gtHH;
				if (_gtHeightTex == 0) _gtHeightTex = Gl.GenTexture();
				BindTexture(_gtHeightTex);
				_counts.TextureBytes += (long)w * h * 4;
				fixed (float* p = hts) Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)InternalFormat.R32f, (uint)w, (uint)h, 0, PixelFormat.Red, PixelType.Float, p);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
				_gtBW = (w - 1 + GT_BLOCK - 1) / GT_BLOCK; _gtBH = (h - 1 + GT_BLOCK - 1) / GT_BLOCK;
				_gtLo = new float[_gtBW * _gtBH]; _gtHi = new float[_gtBW * _gtBH];
				for (int bz = 0; bz < _gtBH; bz++)
					for (int bx = 0; bx < _gtBW; bx++) {
						float lo = float.MaxValue, hi = float.MinValue;
						int z1 = Math.Min(h - 1, (bz + 1) * GT_BLOCK), x1 = Math.Min(w - 1, (bx + 1) * GT_BLOCK);
						for (int z = bz * GT_BLOCK; z <= z1; z++)
							for (int x = bx * GT_BLOCK; x <= x1; x++) { float v = hts[z * w + x]; if (v < lo) lo = v; if (v > hi) hi = v; }
						_gtLo[bz * _gtBW + bx] = lo; _gtHi[bz * _gtBW + bx] = hi;
					}
			}
		}

		private void GroundRange(Lua3DScene s, double x0, double z0, double x1, double z1, out double lo, out double hi) {
			double k = 1.0 / (s._gtHCell * GT_BLOCK);
			int bx0 = Math.Clamp((int)Math.Floor(x0 * k), 0, _gtBW - 1), bx1 = Math.Clamp((int)Math.Floor(x1 * k), 0, _gtBW - 1);
			int bz0 = Math.Clamp((int)Math.Floor(z0 * k), 0, _gtBH - 1), bz1 = Math.Clamp((int)Math.Floor(z1 * k), 0, _gtBH - 1);
			lo = double.MaxValue; hi = double.MinValue;
			for (int bz = bz0; bz <= bz1; bz++)
				for (int bx = bx0; bx <= bx1; bx++) {
					int i = bz * _gtBW + bx;
					if (_gtLo[i] < lo) lo = _gtLo[i];
					if (_gtHi[i] > hi) hi = _gtHi[i];
				}
		}

		internal sealed class GrassCells(LuaSplatmap map) {
			private readonly (int x, int z, bool? empty)[] _cells = new (int, int, bool?)[256];
			private float _w, _h;

			internal bool Empty(double wx, double wz, float w, float h, float[] p) {
				if (map.W() < 1 || map.H() < 1 || w < 1 || h < 1 || p[36] < 0.35f || p[36] >= 1
					|| p[40] > 1 || p[41] != 0 || p[42] != 0 || p[43] != 0) return false;
				if (w != _w || h != _h) { _w = w; _h = h; Array.Clear(_cells); }
				int x = (int)Math.Floor(wx / GT_CELL), z = (int)Math.Floor(wz / GT_CELL);
				ref var cell = ref _cells[(x + z * 19) & 255];
				if (cell.x == x && cell.z == z && cell.empty is bool empty) return empty;
				// one extra texel per side for filtering and tile wrap
				double sx = GT_CELL * map.W() / w, sz = GT_CELL * map.H() / h;
				int x0 = Math.Clamp((int)Math.Floor(x * sx) - 1, 0, map.W() - 1);
				int x1 = Math.Clamp((int)Math.Floor((x + 1) * sx) + 1, 0, map.W() - 1);
				int z0 = Math.Clamp((int)Math.Floor(z * sz) - 1, 0, map.H() - 1);
				int z1 = Math.Clamp((int)Math.Floor((z + 1) * sz) + 1, 0, map.H() - 1);
				cell = (x, z, false);
				for (int j = z0; j <= z1; j++)
					for (int i = x0; i <= x1; i++)
						if (map.Weight(1, i, j) >= .20) return false;
				cell.empty = true;
				return true;
			}
		}

		private void GatherGrassTile(Lua3DScene s) {
			_gtRuns.Clear();
			if (!s._gtOn || s._rttPass || s._gtHeights == null || s._gtAtlas < 0 || s._gtSplat < 0 || s._gtGround < 0) return;
			if (s._gtOwner > 0 && (!s._objects.TryGetValue(s._gtOwner, out var owner) || !owner.Visible)) return;
			EnsureGrassTile(s);
			s._gtDrawn = 0;
			if (_gtBW == 0 || s._gtCount == 0) return;
			double fx = s._gtFx, fz = s._gtFz, size = _gtSize, half = size * 0.5, hc = GT_CELL * 0.5;
			double start = s._gtP[4], end = Math.Max(Math.Clamp(s._gtP[5], 8f, 250f), start + 1);
			const double PAD = 1.3, TALL = 1.6;   // card reach: side, up
			int grid = _gtGrid;
			for (int cz = 0; cz < grid; cz++)
				for (int cx = 0; cx < grid; cx++) {
					ref var c = ref _gtCellList[cz * grid + cx];
					if (c.Count == 0) continue;
					double wx = fx + Wrap((cx + 0.5) * GT_CELL - fx + half, size) - half;
					double wz = fz + Wrap((cz + 0.5) * GT_CELL - fz + half, size) - half;
					double dx = Math.Max(Math.Abs(wx - fx) - hc, 0), dz = Math.Max(Math.Abs(wz - fz) - hc, 0);
					double d = Math.Sqrt(dx * dx + dz * dz);
					if (d >= end) continue;   // also drops wrap-split cells
					double t = Math.Clamp((d - start) / (end - start), 0, 1);
					double thr = 1 - t * t * (3 - 2 * t);
					int n = c.Q[Math.Min(16, (int)Math.Ceiling(thr * 16))];
					if (n <= 0) continue;
					GroundRange(s, wx - hc, wz - hc, wx + hc, wz + hc, out double lo, out double hi);
					double cy = (lo + hi + TALL) * 0.5, hy = (hi + TALL - lo) * 0.5 + 0.2;
					if (!_view.BoxInView(wx, cy, wz, hc + PAD, hy, hc + PAD)) continue;
					Reach(_view.FarDepth(wx, cy, wz, hc + PAD, hy, hc + PAD));
					// keep reach and silhouette pass order
					if (s._grassCells != null && s._grassCells.Empty(wx, wz, s._gtSplatW, s._gtSplatH, s._gtP)) n = 0;
					_gtRuns.Add((c.Start, n, _view.Depth(wx, cy, wz)));
					s._gtDrawn += n;
				}
			_gtRuns.Sort(_gtNearFirst);   // cut-out cards fill depth early
		}
		private static readonly Comparison<(int start, int count, double depth)> _gtNearFirst = (a, b) => a.depth.CompareTo(b.depth);
		private static double Wrap(double v, double m) { v %= m; return v < 0 ? v + m : v; }

		private void DrawGrassTile(Lua3DScene s) {
			if (_gtRuns.Count == 0) return;
			bool root = s._grassLight && s._blendGrass;
			var gp = GtFor(_worldShadow, root);
			if (root && !_gtRootFailed && !s._rttPass) _counts.GrassLight = 1;
			if (gp == null || _gtHeightTex == 0) return;
			Gl.ActiveTexture(TextureUnit.Texture0);
			uint atlas = GrassAtlas(s), splat = SpriteFor(s, s._gtSplat), ground = TexFor(s, s._gtGround);
			if (atlas == 0 || splat == 0 || ground == 0) return;
			uint tint = s._gtTint >= 0 ? TexFor(s, s._gtTint) : 0;
			uint mask = s._gtMaskSpr >= 0 ? SpriteFor(s, s._gtMaskSpr) : s._gtMask >= 0 ? TexFor(s, s._gtMask) : 0;
			if (_neutralTint == 0) _neutralTint = OneTexel(128, 128, 128);
			if (tint == 0) tint = _neutralTint;
			if (mask == 0) mask = _neutralTint;
			UseProgram(gp.Prog);
			SetCamera(gp.Frame, s); SetFog(gp.Frame, s);
			SetSunAndLights(s, gp.SunDir, gp.SunCol, gp.Amb, gp.NumLights, gp.LightPosR, gp.LightCol);
			SendLightGrid(gp.Prog, s._useLights);
			Gl.Uniform1(gp.Time, (float)s._shaderTime);
			if (s._grassTrim && s._blendGrass && _gtMargin != null) {
				Gl.Uniform4(gp.Margin, 16u, (ReadOnlySpan<float>)_gtMargin);
				Gl.Uniform1(gp.Pad, (float)(2.6 / s._scale));
				if (!s._rttPass) _counts.GrassTrim = 1;
			} else Gl.Uniform1(gp.Pad, 0f);
			Gl.Uniform1(gp.Bounds, s._grassBounds ? 1 : 0);
			Gl.Uniform3(gp.Roots, s._blendGrass ? 1f : 0f, 0f, (float)s._wetness);
			BindStyle(s, gp.Prog);
			Gl.Uniform4(gp.Vegetation, s._fieldWind ? 1f : 0f, 0f, s._heldFlutter ? 1f : 0f, s._grassClusters ? 1f : 0f);
			Gl.Uniform4(gp.Tile, (float)s._gtFx, (float)s._gtFz, _gtSize, 1f / s._gtMapSize);
			Gl.Uniform4(gp.Field, (float)(s._gtHW - 1), (float)(s._gtHH - 1), 1f / s._gtHCell, s._gtTexScale);
			Gl.Uniform4(gp.SplatP, 1f / s._gtSplatW, 1f / s._gtSplatH, s._gtP[36], s._gtP[37]);
			Gl.Uniform4(gp.P, 12u, (ReadOnlySpan<float>)s._gtP);
			Gl.Uniform4(gp.Cell, 16u, (ReadOnlySpan<float>)s._gtCells);
			Gl.Uniform4(gp.Terr, 6u, (ReadOnlySpan<float>)s._terrP);
			var (ar, ag, ab) = TexAverage(s, s._gtGround);
			Gl.Uniform3(gp.AvgGround, ar, ag, ab);
			Gl.Uniform3(gp.AvgAtlas, s._gtAtlasAvg[0], s._gtAtlasAvg[1], s._gtAtlasAvg[2]);
			Gl.Uniform1(gp.AtlasTex, 0); Gl.Uniform1(gp.Ground, UNIT_GT_GROUND); Gl.Uniform1(gp.Splat, UNIT_GT_SPLAT);
			Gl.Uniform1(gp.TintMap, UNIT_TERR_TINT); Gl.Uniform1(gp.Height, UNIT_GT_HEIGHT); Gl.Uniform1(gp.Mask, UNIT_GT_MASK);
			if (_worldShadow) {
				BindShadowCmp();
				Gl.UniformMatrix4(gp.LightVP, 1, false, (ReadOnlySpan<float>)_lightVP);
				Gl.Uniform1(gp.ShadowCmp, UNIT_SHADOW_CMP); Gl.Uniform1(gp.ShadowTexel, 1.0f / SHADOW_SIZE);
				Gl.Uniform3(gp.ShadowF, s._shadowSoft, s._shadowFade, s.ShadowStep);
			}
			Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_GT_GROUND); BindTexture(ground);
			Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_GT_SPLAT); BindTexture(splat);
			Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_TERR_TINT); BindTexture(tint);
			Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_GT_HEIGHT); BindTexture(_gtHeightTex);
			Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_GT_MASK); BindTexture(mask);
			Gl.ActiveTexture(TextureUnit.Texture0); BindTexture(atlas);
			Gl.BindVertexArray(_gtVao);
			if (s._blendGrass) { Gl.Enable(EnableCap.Blend); GlPass.BlendOver(Gl); }
			else Gl.Disable(EnableCap.Blend);
			Gl.DepthMask(true);
			foreach (var (start, count, _) in _gtRuns) {
				if (count == 0) continue;
				Gl.BindVertexBuffer(0, _gtVbo, (nint)(start * GT_STRIDE * sizeof(float)), (uint)(GT_STRIDE * sizeof(float)));
				CountDraw(ref _counts.Grass, count * 4);
				Gl.DrawArraysInstanced(PrimitiveType.TriangleStrip, 0, 4, (uint)count);
			}
			if (s._blendGrass) Gl.Disable(EnableCap.Blend);
			UseProgram(WorldProg); Gl.BindVertexArray(_vao);
		}

		private void ClearGrassTile() {
			if (_atlas.Tex != 0) { Gl.DeleteTexture(_atlas.Tex); _atlas = default; }
			_gtMargin = null;
			_gt = _gtSh = _gtRoot = _gtRootSh = null; _gtFailed = _gtRootFailed = false;
			if (_gtVao != 0) { Gl.DeleteVertexArray(_gtVao); _gtVao = 0; }
			if (_gtVbo != 0) { Gl.DeleteBuffer(_gtVbo); _gtVbo = 0; }
			if (_gtHeightTex != 0) { Gl.DeleteTexture(_gtHeightTex); _gtHeightTex = 0; }
			_gtBufSeen = _gtHeightSeen = -1;
			_gtCellList = Array.Empty<GtCell>(); _gtRuns.Clear();
		}
	}
}
