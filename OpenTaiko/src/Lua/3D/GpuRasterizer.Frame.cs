using System;
using System.Collections.Generic;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// The uniforms a pass sets once per program: camera, projection, fog and lights.
	internal sealed partial class GpuRasterizer {
		private const int MAXL = 64;         // max point lights sent to the shader
		private readonly int[] _lightPick = new int[MAXL];
		private double[] _lightKey = Array.Empty<double>(); private int[] _lightIdx = Array.Empty<int>();

		private readonly float[] _lpos = new float[MAXL * 4], _lcol = new float[MAXL * 3];

		// the projection's depth terms for this pass: clip z = A * camera z + B maps [near, _far] to [-1, 1]
		private void DepthAB(Lua3DScene s, out float A, out float B) {
			double n = s._near, f = _far;
			if (s._orthoHeight > 0) { A = (float)(2.0 / (f - n)); B = (float)(-(f + n) / (f - n)); return; }
			A = (float)((f + n) / (f - n)); B = (float)(-2.0 * f * n / (f - n));
		}

		// the uniforms a pass sets once on the bound world program: camera, projection, fog, lighting and the defaults
		// of the per-object ones
		private void SetFrameUniforms(Lua3DScene s) {
			SetCamera(_uFrame, s); Uniform1(_uTex, 0);
			Uniform1(_uRsh, s._rttShift);   // mirror screen-tex sampling shift
			BindStyle(s, WorldProg);
			Uniform1(_uWet, (float)s._wetness);
			Uniform1(_uTimeW, (float)s._shaderTime);
			UEmissive(0f, 0f, 0f);       // per-object; DrawObj overrides
			UFlatCol(0f, 0f, 0f, 0f);    // per-object flat-albedo override off by default; DrawObj sets it
			Uniform3(_uRipple, 0f, 0f, 0f);     // per-surface; DrawScreenTex overrides
			// reflection clip plane: active only inside a RenderViewReflect pass
			if (s._clipOn) Uniform4(_uClip, (float)s._clipNx, (float)s._clipNy, (float)s._clipNz, (float)s._clipD);
			else Uniform4(_uClip, 0f, 0f, 0f, -1e30f);
			Uniform2(_uFres, 0f, 0f);           // per-surface; DrawScreenTex overrides
			Uniform1(_uDeepOn, 0);
			SetFog(_uFrame, s, LitLinear);
			// lighting: sun + ambient + point lights
			Uniform3(_uSunDir, (float)s._sunX, (float)s._sunY, (float)s._sunZ);
			Uniform3(_uSunCol, (float)(s._sunR * s.SunShare), (float)(s._sunG * s.SunShare), (float)(s._sunB * s.SunShare));
			Uniform3(_uAmb, (float)s._ambR, (float)s._ambG, (float)s._ambB); _probed = false;
			var lights = LightsInView(s);
			int nl = PickLights(lights, s._camX, s._camY, s._camZ, MAXL, _lightPick, ref _lightKey, ref _lightIdx);
			_passLights = nl;
			if (!s._rttPass) _counts.LightCount = nl;
			for (int i = 0; i < nl; i++) {
				var L = lights[_lightPick[i]];
				if (L.Linear && !LitLinear) L = s.DisplayLight(L);
				_lpos[i * 4] = (float)L.X; _lpos[i * 4 + 1] = (float)L.Y; _lpos[i * 4 + 2] = (float)L.Z; _lpos[i * 4 + 3] = (float)L.Range;
				_lcol[i * 3] = (float)L.R; _lcol[i * 3 + 1] = (float)L.G; _lcol[i * 3 + 2] = (float)L.B;
			}
			BuildLightGrid(s, nl);
			if (_shade != 0) SendShade(s, lights, nl);
			Uniform1(_uNumLights, nl);
			if (nl > 0) { Uniform4(_uLightPosR, (uint)nl, new ReadOnlySpan<float>(_lpos, 0, nl * 4)); Uniform3(_uLightCol, (uint)nl, new ReadOnlySpan<float>(_lcol, 0, nl * 3)); }
			if (_worldExt) SendLightGrid(WorldProg, true);
			if (_worldShadow) {
				UniformMatrix4(_uLightVP, 1, false, (ReadOnlySpan<float>)_lightVP);
				Uniform1(_uShadowTexel, 1.0f / SHADOW_SIZE);
				Gl.ActiveTexture(TextureUnit.Texture1); BindTexture(_shadowTex); Uniform1(_uShadow, 1);
				Gl.ActiveTexture(TextureUnit.Texture0);
				if (_worldExt) {
					BindShadowCmp();
					Uniform1(_uShadowCmp, UNIT_SHADOW_CMP); Uniform3(_uShadowF, s._shadowSoft, s._shadowFade, s.ShadowStep);
				}
			}
			SendScreen(WorldProg);
			_lookDirty = true;
			if (GraphicsInfo.Backend == "gl") DrawNothing();
		}
		// Intel GL: uniforms of a program that never draws spoil the ones of the next program
		private void DrawNothing() {
			Gl.Enable(EnableCap.RasterizerDiscard);
			UseVao(_vaoPost);
			Gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
			UseVao(_vao);
			Gl.Disable(EnableCap.RasterizerDiscard);
		}

		private int _passLights;
		private readonly List<SceneLight> _lightsSeen = new(64);
		// blocks: also the kinds and layers only materials know
		private List<SceneLight> LightsInView(Lua3DScene s, bool blocks = false) {
			var all = s._lights;
			_lightsSeen.Clear();
			foreach (var L in all)
				if ((blocks || L.Kind == 0 && L.Reaches(1)) && (!(L.Range > 0) || _view.SphereInView(L.X, L.Y, L.Z, L.Range)) && !s.InBake(L)) _lightsSeen.Add(L);
			return _lightsSeen.Count == all.Count ? all : _lightsSeen;
		}

		/// <summary>The uniforms every world-space program declares, located in one program: the camera and projection
		/// (uCam, uR, uU, uF, uSide, uSx, uSy, uA, uB, uW) and the distance fog (uFog, uFogCol, uFogStart, uFogInv; -1 where a
		/// program has none). <see cref="SetCamera"/> and <see cref="SetFog"/> send a pass's values to them.</summary>
		private struct FrameLoc {
			public OutLoc Out;
			public int Cam, R, U, F, Sx, Sy, A, B, W, Side, Fog, FogCol, FogStart, FogInv, FogSky, Air, AirMore, AirGrid;
			public static FrameLoc Of(GL gl, uint p) {
				int g(string n) => gl.GetUniformLocation(p, n);
				return new FrameLoc {
					Out = OutLoc.Of(gl, p),
					Cam = g("uCam"), R = g("uR"), U = g("uU"), F = g("uF"), Sx = g("uSx"), Sy = g("uSy"), A = g("uA"), B = g("uB"), W = g("uW"), Side = g("uSide"),
					Fog = g("uFog"), FogCol = g("uFogCol"), FogStart = g("uFogStart"), FogInv = g("uFogInv"), FogSky = g("uFogSky[0]"), Air = g("uAir[0]"), AirMore = g("uAirMore[0]"), AirGrid = g("uAirGrid"),
				};
			}
		}
		// this pass's camera and projection into the bound program
		private void SetCamera(in FrameLoc l, Lua3DScene s) {
			var (cam, right, up) = ShiftedCamera(s);
			Uniform3(l.Cam, cam.X, cam.Y, cam.Z);
			Uniform3(l.R, right.X, right.Y, right.Z);
			Uniform3(l.U, up.X, up.Y, up.Z);
			Uniform3(l.F, (float)s._Fx, (float)s._Fy, (float)s._Fz);
			Uniform1(l.Sx, (float)(2.0 * s._scale / s._w));
			Uniform1(l.Sy, (float)(-2.0 * s._scale / s._h));
			DepthAB(s, out float A, out float B);
			Uniform1(l.A, A); Uniform1(l.B, B);
			Uniform2(l.W, s._orthoHeight > 0 ? 0f : 1f, s._orthoHeight > 0 ? 1f : 0f);
			Uniform3(l.Side, (float)s._Lx, (float)s._Ly, (float)s._Lz);
			SetOut(l.Out, _out);
		}

		// outColor's uniforms (color.glsl), -1 in a program without it
		private struct OutLoc {
			public int Out, HdrMax, Exposure, ToneUser, ToneTime;
			public static OutLoc Of(GL gl, uint p) => new() {
				Out = gl.GetUniformLocation(p, "uOut"), HdrMax = gl.GetUniformLocation(p, "uHdrMax"), Exposure = gl.GetUniformLocation(p, "uExposure"),
				ToneUser = gl.GetUniformLocation(p, "uToneUser[0]"), ToneTime = gl.GetUniformLocation(p, "uToneTime"),
			};
		}
		private int _out;   // what the running pass's target holds: 0 display, 1 linear, 2 display through the tone curve, 3 display above white
		private const float HDR_MAX = 1000f;
		private void SetOut(in OutLoc l, int mode) {
			if (l.Out < 0) return;
			Uniform1(l.Out, mode);
			Uniform1(l.HdrMax, HdrMax);
			if (l.Exposure < 0) return;
			Uniform1(l.Exposure, (float)_scene!._exposure);
			if (l.ToneUser >= 0) Uniform4(l.ToneUser, 4u, (ReadOnlySpan<float>)_scene._toneUser);
			if (l.ToneTime >= 0) Uniform1(l.ToneTime, (float)_scene._shaderTime);
		}
		// the scene's distance fog into the bound program. The fog colour is stored in 0-255 (the CPU blends in pixel
		// space); the shaders work in 0-1. linear: the program was built with LINEAR_LIGHT
		private void SetFog(in FrameLoc l, Lua3DScene s, bool linear = false) {
			if (s._fog && linear) { Uniform1(l.Fog, 1); Uniform3(l.FogCol, (float)ToLinear(s._fogR / 255.0), (float)ToLinear(s._fogG / 255.0), (float)ToLinear(s._fogB / 255.0)); Uniform1(l.FogStart, (float)s._fogStart); Uniform1(l.FogInv, (float)s._fogInv); }
			else if (s._fog) { Uniform1(l.Fog, 1); Uniform3(l.FogCol, (float)(s._fogR / 255.0), (float)(s._fogG / 255.0), (float)(s._fogB / 255.0)); Uniform1(l.FogStart, (float)s._fogStart); Uniform1(l.FogInv, (float)s._fogInv); }
			else Uniform1(l.Fog, 0);
			if (l.FogSky >= 0) Uniform4(l.FogSky, 6u, (ReadOnlySpan<float>)(linear ? Decoded(s._fogSky, 0, 4) : s._fogSky));
			SendAir(l.Air, s, linear);
			SendGrid(l, s, linear);
		}
		private readonly float[] _decoded = new float[24];
		// six vec4, rgb of rows from..to-1 as linear light
		private float[] Decoded(float[] rows, int from, int to) {
			Array.Copy(rows, _decoded, 24);
			for (int r = from; r < to; r++) for (int k = r * 4; k < r * 4 + 3; k++) _decoded[k] = (float)ToLinear(rows[k]);
			return _decoded;
		}

		/// <summary>The point lights a pass sends: every light when there are at most <paramref name="max"/>, else the
		/// <paramref name="max"/> nearest the eye (a ranged light by the distance to the edge of its reach). Fills
		/// <paramref name="pick"/> with their indices in list order and returns how many; keys and idx are scratch.</summary>
		internal static int PickLights(List<SceneLight> lights, double ex, double ey, double ez, int max, int[] pick, ref double[] keys, ref int[] idx) {
			int n = lights.Count;
			if (n <= max) { for (int i = 0; i < n; i++) pick[i] = i; return n; }
			if (keys.Length < n) { keys = new double[n]; idx = new int[n]; }
			for (int i = 0; i < n; i++) {
				var L = lights[i];
				double dx = L.X - ex, dy = L.Y - ey, dz = L.Z - ez, d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
				keys[i] = L.Range > 0 ? d - L.Range : d;
				idx[i] = i;
			}
			Array.Sort(keys, idx, 0, n);
			Array.Copy(idx, pick, max);
			Array.Sort(pick, 0, max);
			return max;
		}
	}
}
