using System;
using System.Collections.Generic;
using System.Diagnostics;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// terrain program, shared opt-in state
	internal sealed partial class GpuRasterizer {
		private static string FSTERRAIN => ShaderSources.Get("terrain.frag");
		// above the world program's units 0..6
		private const int UNIT_SHADOW_CMP = 7, UNIT_TERR_NORMAL = 8, UNIT_TERR_TINT = 9, UNIT_SURF_TEX2 = 12;

		private sealed class TerrProg {
			public uint Prog; public FrameLoc Frame; public int Stamp = -1;
			public int Model, NormalMat, Tex, Tex2, Tex3, Tex4, Splat, NormalMap, TintMap, SplatSize, MapSize, TexScale, Avg, Terr, Tint, Alpha;
			public int Tag, SunDir, SunCol, Amb, NumLights, LightPosR, LightCol, Wet, Time, Clip, LightVP, ShadowCmp, ShadowTexel, ShadowF;
		}
		private TerrProg? _terr, _terrSh, _terrDry, _terrDrySh;
		private bool _terrFailed, _terrDryFailed;
		private int _passSerial;   // bumped per PreparePass
		private uint _shadowCmpSampler, _neutralNormal, _neutralTint;
		private bool _shadowCmpBound;
		private readonly Dictionary<int, (int rev, float r, float g, float b)> _texAvg = new();
		private readonly float[] _avg4 = new float[12];

		private TerrProg? TerrFor(bool shadow, bool dry, bool cells = false) {
			if (_terrFailed) return null;
			dry &= !_terrDryFailed;
			int slot = (dry ? 2 : 0) + (shadow ? 1 : 0);
			var have = cells ? _cellPrograms[slot] : dry ? (shadow ? _terrDrySh : _terrDry) : (shadow ? _terrSh : _terr);
			if (have != null) return have;
			try {
				var tp = new TerrProg { Prog = StyleProgram(_scene!, "terrain", Ascii(cells ? CellVertex : VS), Ascii("#version 300 es\n" + (shadow ? "#define SHADOWS\n" : "") + (dry ? "#define DRY_TERRAIN\n" : "") + FSTERRAIN)) };
				int g(string n) => Gl.GetUniformLocation(tp.Prog, n);
				tp.Frame = FrameLoc.Of(Gl, tp.Prog);
				tp.Model = g("uModel"); tp.NormalMat = g("uNormalMat");
				tp.Tex = g("uTex"); tp.Tex2 = g("uTex2"); tp.Tex3 = g("uTex3"); tp.Tex4 = g("uTex4"); tp.Splat = g("uSplat");
				tp.NormalMap = g("uNormalMap"); tp.TintMap = g("uTintMap");
				tp.SplatSize = g("uSplatSize"); tp.MapSize = g("uMapSize"); tp.TexScale = g("uTexScale");
				tp.Avg = g("uAvg[0]"); tp.Terr = g("uTerr[0]"); tp.Tint = g("uTint"); tp.Alpha = g("uAlpha");
				tp.SunDir = g("uSunDir"); tp.SunCol = g("uSunCol"); tp.Amb = g("uAmb");
				tp.NumLights = g("uNumLights"); tp.LightPosR = g("uLightPosR[0]"); tp.LightCol = g("uLightCol[0]");
				tp.Wet = g("uWet"); tp.Time = g("uTime"); tp.Clip = g("uClip");
				tp.LightVP = g("uLightVP"); tp.ShadowCmp = g("uShadowCmp"); tp.ShadowTexel = g("uShadowTexel"); tp.ShadowF = g("uShadowF"); tp.Tag = g("uTag");
				if (cells) _cellPrograms[slot] = tp;
				else if (dry) {
					if (shadow) _terrDrySh = tp; else _terrDry = tp;
				} else if (shadow) _terrSh = tp; else _terr = tp;
				return tp;
			} catch (Exception e) {
				if (cells) {
					_cellsFailed = true;
					Trace.TraceWarning("terrain cells fallback: " + e.Message);
					return null;
				}
				if (dry) {
					_terrDryFailed = true;
					Trace.TraceWarning("dry terrain fallback: " + e.Message);
					return TerrFor(shadow, false);
				}
				_terrFailed = true; LastShaderError = "terrain: " + e.Message;
				Trace.TraceError("The terrain program failed to compile, using the splat shading: " + e);
				return null;
			}
		}

		private void SetSunAndLights(Lua3DScene s, int sunDir, int sunCol, int amb, int numLights, int lightPosR, int lightCol) {
			Gl.Uniform3(sunDir, (float)s._sunX, (float)s._sunY, (float)s._sunZ);
			Gl.Uniform3(sunCol, (float)s._sunR, (float)s._sunG, (float)s._sunB);
			Gl.Uniform3(amb, (float)s._ambR, (float)s._ambG, (float)s._ambB);
			int nl = s._useLights ? _passLights : 0;
			Gl.Uniform1(numLights, nl);
			if (nl > 0) { Gl.Uniform4(lightPosR, (uint)nl, new ReadOnlySpan<float>(_lpos, 0, nl * 4)); Gl.Uniform3(lightCol, (uint)nl, new ReadOnlySpan<float>(_lcol, 0, nl * 3)); }
		}

		// sampler2DShadow unit, until UnbindShadowCmp
		private void BindShadowCmp() {
			if (_shadowCmpBound) return;
			if (_shadowCmpSampler == 0) {
				_shadowCmpSampler = Gl.GenSampler();
				Gl.SamplerParameter(_shadowCmpSampler, SamplerParameterI.MinFilter, (int)GLEnum.Linear);
				Gl.SamplerParameter(_shadowCmpSampler, SamplerParameterI.MagFilter, (int)GLEnum.Linear);
				Gl.SamplerParameter(_shadowCmpSampler, SamplerParameterI.WrapS, (int)GLEnum.ClampToEdge);
				Gl.SamplerParameter(_shadowCmpSampler, SamplerParameterI.WrapT, (int)GLEnum.ClampToEdge);
				Gl.SamplerParameter(_shadowCmpSampler, (SamplerParameterI)GLEnum.TextureCompareMode, (int)GLEnum.CompareRefToTexture);
				Gl.SamplerParameter(_shadowCmpSampler, (SamplerParameterI)GLEnum.TextureCompareFunc, (int)GLEnum.Lequal);
			}
			Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_SHADOW_CMP); BindTexture(_shadowTex);
			Gl.BindSampler(UNIT_SHADOW_CMP, _shadowCmpSampler);
			Gl.ActiveTexture(TextureUnit.Texture0);
			_shadowCmpBound = true;
		}
		private void UnbindShadowCmp() {
			if (!_shadowCmpBound) return;
			_shadowCmpBound = false;
			Gl.BindSampler(UNIT_SHADOW_CMP, 0);
		}

		private unsafe uint OneTexel(byte r, byte g, byte b) {
			uint t = Gl.GenTexture();
			BindTexture(t);
			_counts.TextureBytes += 4;
			byte* px = stackalloc byte[4]; px[0] = r; px[1] = g; px[2] = b; px[3] = 255;
			Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)InternalFormat.Rgba8, 1, 1, 0, PixelFormat.Rgba, PixelType.UnsignedByte, px);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
			return t;
		}

		// opaque texels only, cached per revision
		private (float r, float g, float b) TexAverage(Lua3DScene s, int id) {
			if (!s._tex.TryGetValue(id, out var te)) return (0.5f, 0.5f, 0.5f);
			if (te.Pix == null) return te.GpuOnly || te.Pending != null ? (te.AvR, te.AvG, te.AvB) : (0.5f, 0.5f, 0.5f);
			if (_texAvg.TryGetValue(id, out var a) && a.rev == te.Rev) return (a.r, a.g, a.b);
			long r = 0, g = 0, b = 0, n = 0;
			var px = te.Pix; int len = Math.Min(px.Length, te.W * te.H);
			for (int i = 0; i < len; i++) { int p = px[i]; if (p < 0) continue; r += (p >> 16) & 255; g += (p >> 8) & 255; b += p & 255; n++; }
			if (n == 0) n = 1;
			a = (te.Rev, r / (255f * n), g / (255f * n), b / (255f * n));
			_texAvg[id] = a;
			return (a.r, a.g, a.b);
		}

		// false: no terrain program; rebinds the world program
		private bool DrawTerrainObj(Lua3DScene s, SceneObject o, ObjCache c, uint t1, uint t2, uint t3, uint t4, uint sp) {
			bool dry = s._dryTerrain && s._wetness == 0 && !s._clipOn;
			var tp = TerrFor(_worldShadow, dry, c.Cells);
			if (tp == null && c.Cells) {
				c = EnsureObj(o);
				Bind3D(c.Vbo);
				tp = TerrFor(_worldShadow, dry);
			}
			if (dry && !_terrDryFailed && !s._rttPass) _counts.DryTerrain = 1;
			if (tp == null) return false;
			// resolve first: uploads bind on the active unit
			uint nm = o.TerrNormalTex >= 0 ? TexFor(s, o.TerrNormalTex) : 0, tm = o.TerrTintTex >= 0 ? TexFor(s, o.TerrTintTex) : 0;
			if (nm == 0) nm = _neutralNormal != 0 ? _neutralNormal : (_neutralNormal = OneTexel(128, 255, 128));
			if (tm == 0) tm = _neutralTint != 0 ? _neutralTint : (_neutralTint = OneTexel(128, 128, 128));
			UseProgram(tp.Prog);
			Gl.Uniform1(tp.Tag, o.Tag);
			BindStyle(s, tp.Prog);
			if (tp.Stamp != _passSerial) {
				tp.Stamp = _passSerial;
				SetCamera(tp.Frame, s); SetFog(tp.Frame, s);
				SetSunAndLights(s, tp.SunDir, tp.SunCol, tp.Amb, tp.NumLights, tp.LightPosR, tp.LightCol);
				SendLightGrid(tp.Prog, s._useLights);
				Gl.Uniform1(tp.Wet, (float)s._wetness); Gl.Uniform1(tp.Time, (float)s._shaderTime);
				if (s._clipOn) Gl.Uniform4(tp.Clip, (float)s._clipNx, (float)s._clipNy, (float)s._clipNz, (float)s._clipD);
				else Gl.Uniform4(tp.Clip, 0f, 0f, 0f, -1e30f);
				Gl.Uniform4(tp.Terr, 6u, (ReadOnlySpan<float>)s._terrP);
				Gl.Uniform1(tp.Tex, 0); Gl.Uniform1(tp.Tex2, 2); Gl.Uniform1(tp.Tex3, 3); Gl.Uniform1(tp.Tex4, 4); Gl.Uniform1(tp.Splat, 5);
				Gl.Uniform1(tp.NormalMap, UNIT_TERR_NORMAL); Gl.Uniform1(tp.TintMap, UNIT_TERR_TINT);
				if (_worldShadow) {
					BindShadowCmp();
					Gl.UniformMatrix4(tp.LightVP, 1, false, (ReadOnlySpan<float>)_lightVP);
					Gl.Uniform1(tp.ShadowCmp, UNIT_SHADOW_CMP); Gl.Uniform1(tp.ShadowTexel, 1.0f / SHADOW_SIZE);
					Gl.Uniform3(tp.ShadowF, s._shadowSoft, s._shadowFade, s.ShadowStep);
				}
			}
			Gl.UniformMatrix4(tp.Model, 1, false, (ReadOnlySpan<float>)ModelMatrix(o.Transform));
			Gl.UniformMatrix3(tp.NormalMat, 1, false, (ReadOnlySpan<float>)(o.Transform == null ? _ident3 : NormalMatrix(o.Transform, _nmtx)));
			Gl.Uniform3(tp.Tint, (float)o.TintR, (float)o.TintG, (float)o.TintB);
			Gl.Uniform1(tp.Alpha, o.A / 255.0f);
			Gl.Uniform2(tp.SplatSize, o.SplatW, o.SplatH);
			Gl.Uniform1(tp.MapSize, o.TerrMapSize);
			Gl.Uniform1(tp.TexScale, o.LayerUvScale);
			for (int i = 0; i < 4; i++) {
				int lid = i == 0 || (i == 1 ? t2 : i == 2 ? t3 : t4) == 0 ? o.LayerTex1 : i == 1 ? o.LayerTex2 : i == 2 ? o.LayerTex3 : o.LayerTex4;
				var (r, g, b) = TexAverage(s, lid); _avg4[i * 3] = r; _avg4[i * 3 + 1] = g; _avg4[i * 3 + 2] = b;
			}
			Gl.Uniform3(tp.Avg, 4u, (ReadOnlySpan<float>)_avg4);
			Gl.ActiveTexture(TextureUnit.Texture2); BindTexture(t2 != 0 ? t2 : t1);
			Gl.ActiveTexture(TextureUnit.Texture3); BindTexture(t3 != 0 ? t3 : t1);
			Gl.ActiveTexture(TextureUnit.Texture4); BindTexture(t4 != 0 ? t4 : t1);
			Gl.ActiveTexture(TextureUnit.Texture5); BindTexture(sp);
			Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_TERR_NORMAL); BindTexture(nm);
			Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_TERR_TINT); BindTexture(tm);
			Gl.ActiveTexture(TextureUnit.Texture0); BindTexture(t1);
			if (!c.Cells) Bind3D(c.Vbo);
			DrawTerrainRanges(o, c, false);
			UseProgram(WorldProg);
			return true;
		}

		private const int CELL_FLOATS = 15;
		private static string CellVertex => ShaderSources.Get("terrain_cells.vert");
		private readonly TerrProg?[] _cellPrograms = new TerrProg?[4];
		private uint _cellVao, _cellDepth;
		private int _cellModel, _cellLight;
		private bool _cellsFailed;

		private bool CellDepthReady() {
			if (_cellsFailed || _terrFailed) return false;
			if (_cellDepth != 0) return true;
			try {
				_cellDepth = CachedProg(Ascii(CellVertex.Replace("#version 300 es", "#version 300 es\n#define CELL_DEPTH")), Ascii(FSD));
				_cellModel = Gl.GetUniformLocation(_cellDepth, "uModel");
				_cellLight = Gl.GetUniformLocation(_cellDepth, "uLightVP");
				return true;
			} catch (Exception e) {
				_cellsFailed = true;
				Trace.TraceWarning("terrain cells depth fallback: " + e.Message);
				return false;
			}
		}

		private void BindCells(SceneObject o, bool shadow) {
			if (_cellVao == 0) {
				_cellVao = Gl.GenVertexArray();
				Gl.BindVertexArray(_cellVao);
				for (uint i = 0; i < 5; i++) {
					Gl.EnableVertexAttribArray(i);
					Gl.VertexAttribFormat(i, 3, VertexAttribType.Float, false, i * 3 * sizeof(float));
					Gl.VertexAttribBinding(i, 0);
				}
				Gl.VertexBindingDivisor(0, 1);
			} else Gl.BindVertexArray(_cellVao);
			if (shadow) {
				UseProgram(_cellDepth);
				Gl.UniformMatrix4(_cellLight, 1, false, (ReadOnlySpan<float>)_lightVP);
				Gl.UniformMatrix4(_cellModel, 1, false, (ReadOnlySpan<float>)ModelMatrix(o.Transform));
			}
		}

		// keep the same positions, normal and triangle order as WalkQuads
		internal static void BuildTerrainCells(SceneObject o, List<float> dst, List<TerrainRegion> regions) {
			int w = o.TerrainColumns, h = o.N / w;
			var d = o.D;
			regions.Clear();
			dst.EnsureCapacity(o.N * CELL_FLOATS);
			for (int z = 0; z < h; z += TERRAIN_SIDE)
				for (int x = 0; x < w; x += TERRAIN_SIDE) {
					int start = dst.Count / CELL_FLOATS;
					double x0 = double.MaxValue, y0 = x0, z0 = x0, x1 = double.MinValue, y1 = x1, z1 = x1;
					for (int row = z; row < Math.Min(z + TERRAIN_SIDE, h); row++)
						for (int col = x; col < Math.Min(x + TERRAIN_SIDE, w); col++) {
							int k = (row * w + col) * PrimLayout.TexQuadStride;
							Nrm(o, d[k], d[k + 1], d[k + 2], d[k + 3], d[k + 4], d[k + 5], d[k + 9], d[k + 10], d[k + 11], out double nx, out double ny, out double nz);
							for (int i = k; i < k + 12; i += 3) {
								float a = (float)d[i], b = (float)d[i + 1], c = (float)d[i + 2];
								dst.Add(a); dst.Add(b); dst.Add(c);
								x0 = Math.Min(x0, a); x1 = Math.Max(x1, a);
								y0 = Math.Min(y0, b); y1 = Math.Max(y1, b);
								z0 = Math.Min(z0, c); z1 = Math.Max(z1, c);
							}
							dst.Add((float)nx); dst.Add((float)ny); dst.Add((float)nz);
						}
					regions.Add(new TerrainRegion(start * 6, (dst.Count / CELL_FLOATS - start) * 6,
						(x0 + x1) * 0.5, (y0 + y1) * 0.5, (z0 + z1) * 0.5, (x1 - x0) * 0.5, (y1 - y0) * 0.5, (z1 - z0) * 0.5));
				}
		}

		private const int TERRAIN_SIDE = 32;
		internal readonly record struct TerrainRegion(int First, int Count, double X, double Y, double Z, double Hx, double Hy, double Hz);

		internal static void BuildTerrainRegions(SceneObject o, ref Batcher b, List<TerrainRegion> regions) {
			const int side = TERRAIN_SIDE;
			int w = o.TerrainColumns, h = o.N / w;
			regions.Clear();
			b.Dst.EnsureCapacity(o.N * 6 * STRIDE);
			for (int z = 0; z < h; z += side)
				for (int x = 0; x < w; x += side) {
					int start = b.Dst.Count;
					for (int row = z; row < Math.Min(z + side, h); row++)
						WalkQuads(o, row * w + x, row * w + Math.Min(x + side, w), ref b);
					double x0 = double.MaxValue, y0 = x0, z0 = x0, x1 = double.MinValue, y1 = x1, z1 = x1;
					for (int i = start; i < b.Dst.Count; i += STRIDE) {
						x0 = Math.Min(x0, b.Dst[i]); x1 = Math.Max(x1, b.Dst[i]);
						y0 = Math.Min(y0, b.Dst[i + 1]); y1 = Math.Max(y1, b.Dst[i + 1]);
						z0 = Math.Min(z0, b.Dst[i + 2]); z1 = Math.Max(z1, b.Dst[i + 2]);
					}
					regions.Add(new TerrainRegion(start / STRIDE, (b.Dst.Count - start) / STRIDE,
						(x0 + x1) * 0.5, (y0 + y1) * 0.5, (z0 + z1) * 0.5, (x1 - x0) * 0.5, (y1 - y0) * 0.5, (z1 - z0) * 0.5));
				}
		}

		private void DrawTerrainRanges(SceneObject o, ObjCache c, bool shadow) {
			void Draw(int at, int n) {
				if (c.Cells) {
					if (shadow) { _counts.ShadowTerrain.Add(n); CountDraw(ref _counts.Shadows, n); }
					else CountDraw(ref _counts.Terrain, n);
					Gl.BindVertexBuffer(0, c.Vbo, (nint)(at / 6 * CELL_FLOATS * sizeof(float)), CELL_FLOATS * sizeof(float));
					Gl.DrawArraysInstanced(PrimitiveType.Triangles, 0, 6, (uint)(n / 6));
				} else if (shadow) { _counts.ShadowTerrain.Add(n); Triangles(ref _counts.Shadows, at, n); }
				else Triangles(ref _counts.Terrain, at, n);
			}
			if (c.Regions == null) {
				Draw(0, c.Bytes / (STRIDE * sizeof(float)));
				return;
			}
			if (c.Cells) BindCells(o, shadow);
			int first = 0, count = 0;
			foreach (var r in c.Regions) {
				var t = o.Transform;
				XfPt(t, r.X, r.Y, r.Z, out double x, out double y, out double z);
				double hx = r.Hx, hy = r.Hy, hz = r.Hz;
				if (t != null) {
					hx = Math.Abs(t[0]) * r.Hx + Math.Abs(t[1]) * r.Hy + Math.Abs(t[2]) * r.Hz;
					hy = Math.Abs(t[4]) * r.Hx + Math.Abs(t[5]) * r.Hy + Math.Abs(t[6]) * r.Hz;
					hz = Math.Abs(t[8]) * r.Hx + Math.Abs(t[9]) * r.Hy + Math.Abs(t[10]) * r.Hz;
				}
				if (shadow ? !BoxInLight(x, y, z, hx, hy, hz) : !_view.BoxInView(x, y, z, hx, hy, hz)) continue;
				if (count > 0 && first + count != r.First) {
					Draw(first, count);
					count = 0;
				}
				if (count == 0) first = r.First;
				count += r.Count;
			}
			if (count > 0) Draw(first, count);
			if (c.Cells) {
				Gl.BindVertexBuffer(0, 0, 0, CELL_FLOATS * sizeof(float));
				Gl.BindVertexArray(_vao);
				if (shadow) UseProgram(_progDepth);
			}
		}

		// programs stay in the shared cache
		private void ClearOptIn() {
			Array.Clear(_cellPrograms);
			if (_cellVao != 0) Gl.DeleteVertexArray(_cellVao);
			_cellVao = _cellDepth = 0; _cellsFailed = false;
			_terr = _terrSh = _terrDry = _terrDrySh = null; _terrFailed = _terrDryFailed = false;
			_extMade = false; _extOk = true;
			if (_shadowCmpSampler != 0) { Gl.DeleteSampler(_shadowCmpSampler); _shadowCmpSampler = 0; }
			if (_neutralNormal != 0) { Gl.DeleteTexture(_neutralNormal); _neutralNormal = 0; }
			if (_neutralTint != 0) { Gl.DeleteTexture(_neutralTint); _neutralTint = 0; }
			_texAvg.Clear();
			ClearGrassTile();
			ClearLightGrid();
		}
	}
}
