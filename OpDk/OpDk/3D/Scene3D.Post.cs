using System;

namespace OpDk {
	// Fog, outline, antialiasing, the diorama grade, and the sky, post and surface shaders.
	public partial class Scene3D {
		// Distance fog: pixels fade toward (_fogR,_fogG,_fogB) from _fogStart to _fogEnd
		// (camera-space depth). _fogInv = 1/(end-start). Off by default.
		internal bool _fog;
		internal double _fogR, _fogG, _fogB, _fogStart, _fogInv;
		// Distance BLUR (deprecated — too costly + the depth-texture FBO slowed the main pass). Kept as a no-op
		// stub so older stage scripts don't error; the diorama pass below replaces it.
		internal bool _distBlur;
		internal double _blurNear = 60, _blurFar = 200;
		// 'Diorama' grade (GPU rasterizer): a cheap screen-space tilt-shift + saturation/contrast/vignette
		// (diorama-style). No depth sample. Off by default.
		internal bool _diorama;
		internal double _hdTilt = 3.0, _hdSat = 1.25, _hdVig = 0.35, _hdBloom = 0.0;

		// 0 none, 1 fxaa, 2 or 4 samples per pixel, TAA
		internal int _aaMode;
		internal int Samples => _aaMode is 2 or 4 && _renderer is GpuRasterizer g ? g.SamplesFor(this) : 0;
		// fxaa runs, also in place of samples that cannot be used
		internal bool _aa => _aaMode != 0 && Samples == 0 && !Taa && !Upscales;
		internal bool _roomSolids;
		/// <summary>Use early depth testing for fully opaque room passes. Off by default.</summary>
		public void SetRoomSolids(bool on) { _roomSolids = on; }
		internal bool _roomShader;
		/// <summary>Specialize dry untagged geometry. Tagged objects use the full program. Off by default.</summary>
		public void SetRoomShader(bool on) { _roomShader = on; }
		/// <summary>Compile the requested room and surface programs during a loading cover.</summary>
		public void WarmRoomPrograms(bool world, string window, string shaft, string marker) {
			if (!_disposedValue && _renderer == _gpuRasterizer)
				_gpuRasterizer.WarmRoomPrograms(this, world, window, shaft, marker);
		}
		/// <summary>Compile a surface shader during loading before its first visible draw.</summary>
		public void WarmSurface(int id) {
			if (!_disposedValue && _renderer == _gpuRasterizer && Obj(id)?.SurfaceSrc is { } src)
				_gpuRasterizer.WarmSurface(this, src, Obj(id)!.SurfaceLinear);
		}
		internal bool _surfaceBounds = true;
		/// <summary>Check world-space quad groups before submitting two-texture surfaces. On by default, same picture.</summary>
		public void SetSurfaceBounds(bool on) { _surfaceBounds = on; }
		internal bool _dryTerrain;
		/// <summary>Specialize dry terrain without clip planes.</summary>
		public void SetDryTerrain(bool on) => _dryTerrain = on;
		internal bool _earlyXray;
		/// <summary>Test silhouettes before grass cards write depth.</summary>
		public void SetXrayBeforeGrass(bool enabled) => _earlyXray = enabled;

		/// <summary>Edge smoothing: false or "none", true or "fxaa", "msaa2", "msaa4", "taa". sharpness 0 to 1, for "taa".
		/// Returns the mode in use.</summary>
		// one object argument: NLua turns a string into true when the last call passed a boolean
		public string SetAntialias(object? mode, double sharpness = 0.3) {
			_taaSharp = Math.Clamp(sharpness, 0, 1);
			_aaMode = mode switch {
				null or false or "none" => 0, true or "fxaa" => 1, "msaa2" => 2, "msaa4" => 4, "taa" => TAA,
				_ => throw new ArgumentException($"SetAntialias: unknown mode '{mode}'"),
			};
			if (_aaMode == 0 || _renderer is not (GpuRasterizer or Rasterizer)) return "none";
			if (Taa || Upscales) return "taa";
			return Samples is > 0 and var n ? "msaa" + n : "fxaa";
		}

		internal int _outlineR, _outlineG, _outlineB; internal double _outlineTh = 0;

		/// <summary>Toon OUTLINE for the rendered scene: silhouette ink of the given colour and pixel
		/// thickness with an anti-aliased rim. GPU scenes run it as a post shader; CPU scenes fall back
		/// to ApplyOutline after the raster. 0 thickness = off.</summary>
		public void SetOutline(int r, int g, int b, double thicknessPx) {
			_outlineR = r; _outlineG = g; _outlineB = b; _outlineTh = thicknessPx < 0 ? 0 : thicknessPx;
		}

		// ── custom SURFACE shaders (GPU rasterizer) ─────────────────────────────────────────────
		// The sky (SetSkyShader) and post pass (SetPostShader) already take raw GLSL; this extends
		// the same principle to screen-tex SURFACES (water, mirrors, portals) so stages can replace
		// the built-in ripple/fresnel look outright instead of tweaking baked-in parameters.
		internal readonly float[] _surfUser = new float[16];

		/// <summary>Attach a CUSTOM fragment shader to a screen-tex surface. Pass full GLSL ES 3.00
		/// source, or just a main() body — the prelude is prepended when no #version is present:
		///   in vec2 vUV; in float vShade; in float vCamZ; in vec3 vWorld; in vec3 vNormal;
		///   uniform sampler2D uTex;       // the live reflection RTT (sample by gl_FragCoord >> uRsh;
		///   uniform int uRsh, uRttFlip;   //  flip rows when uRttFlip == 1)
		///   uniform vec3 uCam, uTint, uFlat; uniform float uTime, uAlpha; uniform vec4 uUser[4];
		///   out vec4 frag;
		/// Optional, filled when declared: int uFog; vec3 uFogCol; float uFogStart, uFogInv
		///   (fog = clamp((vCamZ - uFogStart) * uFogInv, 0, 1)); vec3 uSunDir (toward the sun), uSunCol, uAmb,
		///   uSkyHor, uSkyZen; vec4 uFogSky[6]; sampler2D uTex2; mat4 uLightVP; highp sampler2D uShadow; float uShadowOn
		///   (1 = map bound: p = uLightVP * world pos, p.xyz / p.w * 0.5 + 0.5, lit where p.z - bias is under the texel)
		/// Compile failure traces, surfaces GetShaderError, and falls back to the built-in path.
		/// nil/"" detaches. Programs are cached per distinct source and freed with the render caches.</summary>
		public void ObjSetSurfaceShader(int id, string fragSrc) => ObjSetSurfaceShader(id, fragSrc, null);
		/// <summary>With options: space = "display" (default) or "linear", what the shader gives.</summary>
		public void ObjSetSurfaceShader(int id, string fragSrc, object? options) {
			var t = Table.Expect(options, "ObjSetSurfaceShader");
			bool linear = t != null && new OptionReader("ObjSetSurfaceShader", t, "space").Linear();
			var o = Obj(id); if (o == null) return;
			o.SurfaceSrc = string.IsNullOrWhiteSpace(fragSrc) ? null : fragSrc;
			o.SurfaceLinear = linear;
		}

		/// <summary>uTex2 of a custom surface shader; negative = none.</summary>
		public void ObjSetSurfaceTexture2(int id, int texId) { var o = Obj(id); if (o != null) o.SurfaceTex2 = texId < 0 ? -1 : texId; }

		/// <summary>Set uUser[slot] (slot 0..3) shared by every custom surface shader.</summary>
		public void SetSurfaceUniform(int slot, double x, double y, double z, double w) {
			if (slot < 0 || slot > 3) return;
			int k = slot * 4;
			_surfUser[k] = (float)x; _surfUser[k + 1] = (float)y; _surfUser[k + 2] = (float)z; _surfUser[k + 3] = (float)w;
		}

		/// <summary>Distance fog: pixels fade to (r,g,b) (0-255) between camera depths
		/// <paramref name="start"/> and <paramref name="end"/>. <paramref name="on"/>=false disables.</summary>
		public void SetFog(bool on, double r, double g, double b, double start, double end) {
			_fog = on;
			_fogR = r; _fogG = g; _fogB = b; _fogStart = start;
			_fogInv = end > start ? 1.0 / (end - start) : 0.0;
		}
		/// <summary>Deprecated no-op (the old distance blur). Kept so older scripts don't break — use SetDiorama.</summary>
		public void SetDistanceBlur(bool on, double near, double far) { _distBlur = false; }
		/// <summary>diorama 'diorama' post grade (GPU rasterizer): a cheap screen-space tilt-shift (sharp middle band,
		/// blur to the top/bottom) + saturation/contrast/vignette + bloom. <paramref name="tilt"/> = max blur px
		/// (0 = none), <paramref name="sat"/> = saturation (1 = none), <paramref name="vig"/> = vignette strength,
		/// <paramref name="bloom"/> = glow strength (0 = off; the diorama-style highlight halo).</summary>
		public void SetDiorama(bool on, double tilt, double sat, double vig, double bloom = 0.0) {
			_diorama = on; _hdTilt = tilt; _hdSat = sat; _hdVig = vig; _hdBloom = bloom;
		}

		// ── stylized-render extensions (GPU rasterizer; ObjSetEmissive applies on every renderer) ──
		internal double _wetness;
		internal double _shaderTime;
		internal bool _clocked;   // SetTime was called
		internal double _gradeExp = 1.0, _gradeR = 1.0, _gradeG = 1.0, _gradeB = 1.0;
		internal string? _postSrc; internal int _postSrcRev;
		internal readonly float[] _postUser = new float[16];

		/// <summary>Global surface wetness 0..1 (rain look): darkens lit diffuse and adds a sun
		/// specular sheen. 0 = dry (default, costs nothing).</summary>
		public void SetWetness(double w) { _wetness = w < 0 ? 0 : (w > 1 ? 1 : w); }

		/// <summary>Shader clock in seconds — drives the screen-tex ripple and the custom post pass
		/// (uTime). Feed your stage clock once per frame.</summary>
		public void SetTime(double t) { _shaderTime = t; _clocked = true; }

		/// <summary>Colour grade folded into the diorama post pass: exposure multiply + per-channel
		/// tint (day/night mood — dusk oranges, night blues). 1,1,1,1 = neutral. Needs SetDiorama on.</summary>
		public void SetColorGrade(double exposure, double r, double g, double b) {
			_gradeExp = exposure < 0 ? 0 : exposure; _gradeR = r; _gradeG = g; _gradeB = b;
		}

		/// <summary>Attach a CUSTOM full-screen post-process fragment shader (GPU rasterizer). Pass either a
		/// full GLSL ES 3.00 fragment source, or just a body containing <c>void main()</c> — the standard
		/// prelude (uTex = the rendered frame, uRes, uTime, uUser[4], out vec4 frag) is prepended when no
		/// #version line is present. Runs after the diorama grade. Compile failure traces and disables the
		/// pass (the frame renders ungraded rather than dying). nil/"" detaches.</summary>
		public void SetPostShader(string fragSrc) {
			_postSrc = string.IsNullOrWhiteSpace(fragSrc) ? null : fragSrc;
			_postSrcRev++;
		}

		/// <summary>Set uUser[slot] (slot 0..3) for the custom post shader.</summary>
		public void SetPostUniform(int slot, double x, double y, double z, double w) {
			if (slot < 0 || slot > 3) return;
			int k = slot * 4;
			_postUser[k] = (float)x; _postUser[k + 1] = (float)y; _postUser[k + 2] = (float)z; _postUser[k + 3] = (float)w;
		}

		// ── procedural SKY pass (GPU rasterizer) ─────────────────────────────────────────────────
		internal bool _blackSky;
		private bool _resumeSky;
		/// <summary>Clear to black and suspend the GPU sky until restored or replaced. Off by default.</summary>
		public void SetBlackSky(bool on) {
			_blackSky = on;
			if (on) _resumeSky = true;
		}

		internal string? _skySrc; internal int _skySrcRev;
		internal readonly float[] _skyUser = new float[32];
		/// <summary>Attach a full-screen SKY fragment shader, drawn into the canvas before the 3D pass
		/// (same source rules as <see cref="SetPostShader"/>: full GLSL ES 3.00 source, or a main() body
		/// that uses the prelude's uRes/uTime/uUser[8] — no uTex; the sky has no input image). While
		/// attached it replaces the stage's 2D sky fill. nil/"" detaches. Compile failure disables it.</summary>
		public void SetSkyShader(string fragSrc) => SetSkyShader(fragSrc, null);
		internal bool _skyLinear, _skyOpaque;
		/// <summary>With options: space = "display" (default) or "linear", what the shader gives; opaque = true when it
		/// always writes alpha 1.</summary>
		public void SetSkyShader(string fragSrc, object? options) {
			var t = Table.Expect(options, "SetSkyShader");
			bool linear = false, opaque = false;
			if (t != null) {
				var o = new OptionReader("SetSkyShader", t, "space", "opaque");
				linear = o.Linear(); opaque = o.Flag("opaque", false);
			}
			_blackSky = false;
			_skyOpaque = opaque;
			if (_resumeSky) {
				_resumeSky = false;
				if (fragSrc == _skySrc && linear == _skyLinear && _skyCompiled == true) return;
			}
			_skyLinear = linear;
			_skySrc = string.IsNullOrWhiteSpace(fragSrc) ? null : fragSrc;
			_skySrcRev++;
		}
		/// <summary>Set uUser[slot] (slot 0..7) for the sky shader.</summary>
		public void SetSkyUniform(int slot, double x, double y, double z, double w) {
			if (slot < 0 || slot > 7) return;
			int k = slot * 4;
			_skyUser[k] = (float)x; _skyUser[k + 1] = (float)y; _skyUser[k + 2] = (float)z; _skyUser[k + 3] = (float)w;
		}
		/// <summary>Last sky/post shader compile error from the GPU renderer ("" when clean).</summary>
		public string GetShaderError() {
			foreach (var r in _made) if (r.ShaderError.Length > 0) return r.ShaderError;
			return "";
		}
		internal bool? _skyCompiled;   // set by the renderer after the (re)compile attempt
		/// <summary>True when the GPU renderer will draw the attached sky shader this frame — the stage
		/// can skip its 2D gradient fill then. False before attach, on the CPU renderer, or after a
		/// compile failure (the stage's band fallback takes over on the next frame).</summary>
		public bool SkyShaderActive() => _renderer.DrawsSkyShader && (_blackSky || (_skySrc != null && _skyCompiled != false));
	}
}
