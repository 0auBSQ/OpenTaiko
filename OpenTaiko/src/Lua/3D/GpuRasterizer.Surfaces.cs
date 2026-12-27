using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// Screen-texture surfaces (mirrors, portals, water) and their custom shaders.
	internal sealed partial class GpuRasterizer {
		// ── custom SURFACE shader programs (ObjSetSurfaceShader) ──────────────────────────────────
		// One compiled program per DISTINCT fragment source (surfaces sharing a source share it). The
		// standard world VS feeds the same varyings the built-in FS gets, so a custom water/mirror
		// shader is a drop-in replacement for the built-in ripple/fresnel path.
		// a compiled surface program; Dead once freed, so an object that kept it looks it up again
		private sealed class SurfProg { public uint Prog; public FrameLoc Frame; public int Model, NormalMat, Tex, Time, User, Rsh, RttFlip, Alpha, Tint, Flat, SunDir, SunCol, Amb, SkyHor, SkyZen, Tex2, LightVP, Shadow, ShadowOn; public long Used; public bool Dead, Warm, Linear; }
		private readonly Dictionary<(string Src, bool Linear), SurfProg> _surfProgs = new();
		private const int SURF_CAP = 16;   // distinct sources kept; past this the least recently used is freed, never one drawn this frame
		private const string SURF_PRELUDE = "#version 300 es\nprecision highp float;\n" +
			"in vec2 vUV; in float vShade; in float vCamZ; in vec3 vWorld; in vec3 vNormal;\n" +
			"uniform sampler2D uTex; uniform int uRsh; uniform int uRttFlip;\n" +
			"uniform vec3 uCam, uTint, uFlat; uniform float uTime, uAlpha; uniform vec4 uUser[4];\n" +
			"out vec4 frag;\n";
		private ConditionalWeakTable<SceneObject, SurfaceSections>? _sections;

		// world-space water sheets, with room to turn before their map is needed
		internal sealed class SurfaceSections {
			private const int Quads = 8;
			private readonly record struct Box(double X, double Y, double Z, double W, double H, double D);
			private Box[] _boxes = Array.Empty<Box>();
			private int _version;
			internal bool InView(SceneObject o, in ViewFrustum view) {
				if (o.Kind != 0 || o.Transform != null || o.BoundsSet || o.SwayAmp != 0 || o.N < 1) return true;
				if (_version != o.GeomVersion || _boxes.Length == 0) {
					if (o.N > o.Data.Length / PrimLayout.TexQuadStride) return true;
					_version = o.GeomVersion;
					int count = (o.N + Quads - 1) / Quads;
					if (_boxes.Length != count) _boxes = new Box[count];
					for (int k = 0; k < count; k++) {
						int first = k * Quads, stop = Math.Min(first + Quads, o.N);
						double x0 = double.MaxValue, y0 = x0, z0 = x0, x1 = -x0, y1 = -x0, z1 = -x0;
						for (int i = first; i < stop; i++) {
							int a = i * PrimLayout.TexQuadStride;
							for (int j = a; j < a + 12; j += 3) {
								double x = o.Data[j], y = o.Data[j + 1], z = o.Data[j + 2];
								x0 = Math.Min(x0, x); x1 = Math.Max(x1, x);
								y0 = Math.Min(y0, y); y1 = Math.Max(y1, y);
								z0 = Math.Min(z0, z); z1 = Math.Max(z1, z);
							}
						}
						_boxes[k] = new((x0+x1)*.5, (y0+y1)*.5, (z0+z1)*.5, (x1-x0)*.5+16, (y1-y0)*.5+.5, (z1-z0)*.5+16);
					}
				}
				foreach (var b in _boxes)
					if (view.BoxInView(b.X, b.Y, b.Z, b.W, b.H, b.D)) return true;
				return false;
			}
		}
		private bool SurfaceVisible(SceneObject o) {
			if (o.SurfaceTex2 < 0) return true;
			_sections ??= new();
			if (_sections.GetOrCreateValue(o).InView(o, _view)) return true;
			_counts.HiddenSurfaces++;
			return false;
		}

		internal void WarmSurface(Lua3DScene s, string src, bool linear) {
			if (Gl == null) return;
			UseColor(s);
			SurfFor(src, linear);
		}
		private void ClearSurfaces() {
			foreach (var sp in _surfProgs.Values) { sp.Dead = true; if (sp.Prog != 0) Gl.DeleteProgram(sp.Prog); }
			_surfProgs.Clear();
		}

		private SurfProg SurfFor(string src, bool linear = false) {
			if (_surfProgs.TryGetValue((src, linear), out var hit)) { hit.Used = _frame; return hit; }
			if (_surfProgs.Count >= SURF_CAP) {   // full: free the least recently used source's program, unless all were drawn this frame
				(string Src, bool Linear)? oldest = null; long least = _frame;
				foreach (var kv in _surfProgs) if (!kv.Value.Warm && kv.Value.Used < least) { least = kv.Value.Used; oldest = kv.Key; }
				if (oldest is { } last && _surfProgs.Remove(last, out var old)) { old.Dead = true; if (old.Prog != 0) Gl.DeleteProgram(old.Prog); }
			}
			var sp = new SurfProg { Used = _frame, Linear = linear };
			try {
				_counts.SurfaceCompiles++;
				string fragment = SurfaceSource(src, linear);
				sp.Prog = OwnProgram(Ascii(VS), fragment);
				CheckStage("surface", fragment);
				int g(string nm) => Gl.GetUniformLocation(sp.Prog, nm);
				sp.Frame = FrameLoc.Of(Gl, sp.Prog);
				sp.Model = g("uModel"); sp.NormalMat = g("uNormalMat");
				sp.Tex = g("uTex"); sp.Time = g("uTime"); sp.User = g("uUser[0]");
				sp.Rsh = g("uRsh"); sp.RttFlip = g("uRttFlip");
				sp.Alpha = g("uAlpha"); sp.Tint = g("uTint"); sp.Flat = g("uFlat");
				sp.SunDir = g("uSunDir"); sp.SunCol = g("uSunCol"); sp.Amb = g("uAmb"); sp.SkyHor = g("uSkyHor"); sp.SkyZen = g("uSkyZen");
				sp.Tex2 = g("uTex2"); sp.LightVP = g("uLightVP"); sp.Shadow = g("uShadow"); sp.ShadowOn = g("uShadowOn");
			} catch (Exception e) {
				LastShaderError = "surface: " + e.Message;
				Trace.TraceError("ObjSetSurfaceShader: surface shader failed to compile, using the built-in path.\n" + e);
				sp.Prog = 0;
			}
			_surfProgs[(src, linear)] = sp;   // failures cache too (no per-frame recompile storm)
			return sp;
		}
		// draw one surface through its custom program, then hand the pass back to the world program
		private void DrawSurfaceCustom(Lua3DScene s, SceneObject o, ObjCache c, SurfProg sp, int texId, uint gt) {
			UseProgram(sp.Prog);
			SetCamera(sp.Frame, s);
			UniformMatrix4(sp.Model, 1, false, (ReadOnlySpan<float>)ModelMatrix(o.Transform));
			UniformMatrix3(sp.NormalMat, 1, false, (ReadOnlySpan<float>)(o.Transform == null ? _ident3 : NormalMatrix(o.Transform, _nmtx)));
			Uniform1(sp.Tex, 0);
			Uniform1(sp.Time, (float)s._shaderTime);
			if (sp.User >= 0) Uniform4(sp.User, 4u, (ReadOnlySpan<float>)s._surfUser);
			Uniform1(sp.Rsh, ViewShift(s, texId));
			bool gpuT = _views.ContainsKey(texId);
			bool trueR = s._reflectTrue.Contains(texId);
			Uniform1(sp.RttFlip, gpuT != trueR ? 1 : 0);
			Uniform1(sp.Alpha, o.A / 255.0f);
			Uniform3(sp.Tint, (float)o.TintR, (float)o.TintG, (float)o.TintB);
			Uniform3(sp.Flat, (float)(o.R / 255.0), (float)(o.G / 255.0), (float)(o.B / 255.0));
			SetFog(sp.Frame, s);
			if (sp.Linear) { SendAir(sp.Frame.Air, s, true); SendGrid(sp.Frame, s, true); }
			if (sp.SunDir >= 0) Uniform3(sp.SunDir, (float)s._sunX, (float)s._sunY, (float)s._sunZ);
			if (sp.SunCol >= 0) Uniform3(sp.SunCol, (float)(s._sunR * s.SunShare), (float)(s._sunG * s.SunShare), (float)(s._sunB * s.SunShare));
			if (sp.Amb >= 0) Uniform3(sp.Amb, (float)s._ambR, (float)s._ambG, (float)s._ambB);
			if (sp.SkyHor >= 0) Uniform3(sp.SkyHor, s._skyCol[0], s._skyCol[1], s._skyCol[2]);
			if (sp.SkyZen >= 0) Uniform3(sp.SkyZen, s._skyCol[3], s._skyCol[4], s._skyCol[5]);
			if (sp.Shadow >= 0) {   // unit 1 in a shadowed main pass
				Uniform1(sp.Shadow, 1);
				if (_worldShadow && Cascaded) { uint map = SunMap(); Gl.ActiveTexture(TextureUnit.Texture1); BindTexture(map); }
				if (sp.LightVP >= 0) UniformMatrix4(sp.LightVP, 1, false, (ReadOnlySpan<float>)_lightVP);
			}
			if (sp.ShadowOn >= 0) Uniform1(sp.ShadowOn, _worldShadow ? 1f : 0f);
			if (sp.Tex2 >= 0) {     // first texture when none
				uint t2 = o.SurfaceTex2 >= 0 ? TexFor(s, o.SurfaceTex2) : 0;
				Uniform1(sp.Tex2, UNIT_SURF_TEX2);
				Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_SURF_TEX2); BindTexture(t2 != 0 ? t2 : gt);
			}
			Gl.ActiveTexture(TextureUnit.Texture0); BindTexture(gt);
			Bind3D(c.Vbo);
			int total = 0; foreach (var bt in c.Batches) total += bt.Count;
			Triangles(ref _counts.Surfaces, 0, total);
			UseProgram(WorldProg);
		}

		// A screen-texture mirror/portal surface (uMode 3): the FS samples the live RTT texture by screen
		// pixel and blends it over the base colour by the per-channel mirror factor (the object's tint). The
		// texture is the per-frame RenderView capture, re-uploaded by TexFor when its revision changes.
		private void DrawScreenTex(Lua3DScene s, SceneObject o) {
			var c = EnsureObj(o);
			if (c.Batches.Count == 0) return;
			int texId = (int)o.D[PrimLayout.TexQuadTex];   // Kind-0 quad texId = the mirror RTT
			uint gt = TexFor(s, texId); if (gt == 0) return;
			if (o.SurfaceSrc != null) {
				// the program found for this object's source last time, unless the source changed or it was freed
				var sp = c.Surf;
				if (sp == null || sp.Dead || sp.Linear != o.SurfaceLinear || !ReferenceEquals(c.SurfSrc, o.SurfaceSrc)) { sp = SurfFor(o.SurfaceSrc, o.SurfaceLinear); c.Surf = sp; c.SurfSrc = o.SurfaceSrc; }
				else sp.Used = _frame;
				if (sp.Prog != 0) { DrawSurfaceCustom(s, o, c, sp, texId, gt); return; }
			}
			Bind3D(c.Vbo);
			UModel(o.Transform);
			UMode(3); UCutout(0); ULit(0);
			Uniform1(_uRsh, ViewShift(s, texId));
			UTint((float)o.TintR, (float)o.TintG, (float)o.TintB);                        // mirror factor (fm)
			UFlat((float)(o.R / 255.0), (float)(o.G / 255.0), (float)(o.B / 255.0));       // base colour under the mirror
			UAlpha(o.A / 255.0f);
			Uniform3(_uRipple, (float)o.RippleAmp, (float)o.RippleFreq, (float)o.RippleSpeed);   // water wobble (0 = flat mirror)
			// flip convention: legacy captures need the row-order swap only on the GPU-FBO path; TRUE
			// reflections (RenderViewReflect) are same-pixel-exact on the GPU path and need the swap
			// only for the top-down CPU upload — i.e. the two flags XOR.
			bool gpuTarget = _views.ContainsKey(texId);
			bool trueReflect = s._reflectTrue.Contains(texId);
			Uniform1(_uRttFlip, gpuTarget != trueReflect ? 1 : 0);
			Uniform2(_uFres, (float)(o.FresnelF0 < 0 ? 0 : o.FresnelF0), o.FresnelF0 < 0 ? 0f : 1f);
			if (o.DeepR >= 0) {
				Uniform1(_uDeepOn, 1);
				Uniform3(_uFlat2, (float)(o.DeepR / 255.0), (float)(o.DeepG / 255.0), (float)(o.DeepB / 255.0));
			} else Uniform1(_uDeepOn, 0);
			Gl.ActiveTexture(TextureUnit.Texture0); BindTexture(gt);
			int total = 0; foreach (var bt in c.Batches) total += bt.Count;
			Triangles(ref _counts.Surfaces, 0, total);   // single mirror texture → one contiguous draw
		}
	}
}
