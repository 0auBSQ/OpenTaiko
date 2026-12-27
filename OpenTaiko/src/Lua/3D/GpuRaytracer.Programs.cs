using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// programs, built while the scene keeps drawing
	internal sealed partial class GpuRaytracer {
		private const int Show = 0, Rays = 1, Cost = 2;
		private static readonly string[] JobNames = { "", "JOB_TRACE", "JOB_COST" };
		private static readonly int[] TraceJobs = { Show, Rays };
		private static readonly int[] CostJobs = { Show, Cost };

		// shared by every scene: a program is built once per GL context
		private static readonly Dictionary<string, uint> s_programs = new();
		private static readonly Dictionary<string, PendingProgram> s_pending = new();
		private static readonly Dictionary<(uint, string), int> s_uniforms = new();
		private static GL? s_gl;

		private readonly uint[] _prog = new uint[3];
		private int[] _jobs = TraceJobs;
		private int _features = -1, _ready, _shows = -1;
		private bool _previewed;
		internal bool Previewed => _previewed;

		/// <summary>Programs this scene still waits for.</summary>
		internal int PendingPrograms => _broken || _features < 0 ? 0 : _jobs.Length - _ready;
		internal double BuildProgress => PendingPrograms == 0 ? 1 : (double)_ready / _jobs.Length;

		private const int CountRays = 32, GlowLights = 512, LinearLight = 2048, Coat = 8192, Moved = 32768;
		private int FeaturesOf(Lua3DScene s) {
			return (_rt.HasSdf ? 1 : 0) | (_rt.HasNormalMaps ? 2 : 0) | (_rt.HasCutout ? 4 : 0) | (_rt.HasTextures ? 8 : 0) | (_rt.NumPrim > 0 ? 16 : 0)
				| (_rt.HasPatterns ? 64 : 0) | (_rt.HasGlass ? 128 : 0) | (_rt.HasRoughMetal ? 256 : 0) | (_rt.NumGlow > 0 ? GlowLights : 0) | (_rt.NormOff > 0 ? 1024 : 0)
				| ((ColorOf(s) & 2) != 0 ? LinearLight : 0) | (_rt.HasMaps ? 4096 : 0) | (_rt.HasCoat ? Coat : 0) | (_env.On ? 16384 : 0) | (_rt.HasMoves ? Moved : 0);
		}
		// bit 1 linear light, bits 2-4 tone curve + 1, as in the rasterizer
		// a curve of the stage's own is not drawn; "none" counts with hdr
		internal static int ColorOf(Lua3DScene s) => GpuRasterizer.TestColor | (s._linearLight ? 2 : 0) | (s._tone is > 0 and < Lua3DScene.CustomCurve || s._forceHdr && s._tone == 0 ? s._tone + 1 << 2 : 0);

		/// <summary>Move the builds on without waiting. True once every program is there.</summary>
		private bool BuildPrograms(Lua3DScene s) {
			if (s_gl != Game.Gl) { s_programs.Clear(); s_pending.Clear(); s_uniforms.Clear(); s_gl = Game.Gl; }   // new context
			int features = FeaturesOf(s);
			var jobs = s._rtCostView ? CostJobs : TraceJobs;
			// programs with unused parts still fit, one without the light list is right but noisier
			if (jobs != _jobs || (features & ~_features & ~GlowLights) != 0 || ((features ^ _features) & LinearLight) != 0 || _ready < jobs.Length && features != _features) { _features = features; _jobs = jobs; _ready = 0; }
			int shows = jobs == CostJobs ? -2 : ColorOf(s);
			if (shows != _shows) { _shows = shows; _ready = 0; }
			bool step = true;
			if (_ready < jobs.Length || !Gl.IsProgram(_prog[jobs[0]])) {
				_ready = 0;
				foreach (int job in jobs) if (Build(job, _features, ref step)) _ready++;
			} else if (jobs == TraceJobs) {
				int more = _features | features | (_counting ? CountRays : 0);
				if (more != _features && Build(Rays, more, ref step)) _features = more;
			}
			return _ready == jobs.Length;
		}

		// one program: true once _prog has it. step: whether another build may start this frame
		private bool Build(int job, int features, ref bool step) {
			string show = job == Show ? PresentSource(_shows) : "", cs = job == Show ? VS_PRESENT + show : (features & 1) != 0 ? WithShapes(Source(job, features), _shapes) : Source(job, features);
			if (s_programs.TryGetValue(cs, out uint p) && Gl.IsProgram(p)) { _prog[job] = p; return true; }
			if (!step) return false;
			if (!s_pending.TryGetValue(cs, out var build)) {
				s_pending[cs] = build = job == Show ? ShaderHelper.BeginProgram(VS_PRESENT, show) : ShaderHelper.BeginComputeProgram(cs);
				if (!GraphicsInfo.ParallelCompile && !build.FromCache) step = false;   // no parallel compile: one build per frame
			}
			if (!build.Ready || (!step && !_previewed)) return false;
			s_pending.Remove(cs);
			_prog[job] = s_programs[cs] = build.Finish();
			return true;
		}

		private int U(uint prog, string name) {
			if (!s_uniforms.TryGetValue((prog, name), out int at)) s_uniforms[(prog, name)] = at = Gl.GetUniformLocation(prog, name);
			return at;
		}

		// the normal picture while the programs build
		private void Preview(Lua3DScene s) {
			_status = $"preparing ray tracing ({_ready}/{_jobs.Length})";
			_previewed = true;
			try { s.RenderPreview(); }
			catch (Exception e) {
				if (!_previewFailed) Trace.TraceError("GpuRaytracer: no picture while the shaders build.\n" + e);
				_previewFailed = true; s._gpuOwnsCanvas = false;
			}
		}
		private bool _previewFailed;

		private void Broken(Exception e) {
			_broken = true;   // the CPU path tracer takes over
			string msg = e.Message ?? "build error";
			if (msg.Length > 120) msg = msg.Substring(0, 120);
			_status = "CPU fallback: " + msg;
			Trace.TraceError("GpuRaytracer compute shader build failed, using the CPU raytracer.\n" + e);
		}

		private static string VS_PRESENT => ShaderSources.Get("rt_present.vert");
		// color as in ColorOf, -2 for the cost view
		internal static string PresentSource(int color) {
			string src = ShaderSources.Get("rt_present.frag"), defs = color == -2 ? "#define COST\n" : ((color & 2) != 0 ? "#define LINEAR_LIGHT\n" : "") + (color >> 2 > 0 ? $"#define TONE {(color >> 2 & 7) - 1}\n" : "");
			return ShaderSources.Expand(src.Insert(src.IndexOf('\n') + 1, defs));
		}

		private static readonly string[] FeatureNames = { "HAS_SDF", "HAS_NMAP", "HAS_CUT", "HAS_TEX", "HAS_PRIM", "HAS_COUNT", "HAS_PATTERN", "HAS_GLASS", "HAS_METAL", "HAS_GLOW", "HAS_SMOOTH", "LINEAR_LIGHT", "HAS_MAPS", "HAS_COAT", "HAS_ENV", "HAS_UVX" };
		private static readonly Dictionary<(int, int), string> s_sources = new();
		/// <summary>Test switch: another kernel text for (job, features).</summary>
		internal static Func<int, int, string>? TestKernel;
		/// <summary>One job of Shaders/raytrace.comp with the parts its scene uses. Features: 1 SDF shapes, 2 normal maps,
		/// 4 texture holes, 8 textures, 16 primitives, 32 ray counts, 64 patterns, 128 glass, 256 highlights,
		/// 512 emissive triangles, 1024 smooth normals, 2048 linear light, 4096 roughness and glow maps, 8192 clear coat,
		/// 16384 environment, 32768 moved maps.</summary>
		internal static string Source(int job, int features) {
			if (TestKernel != null) return TestKernel(job, features);
			return PlainSource(job, features);
		}
		internal static string PlainSource(int job, int features) {
			if ((features & 4) != 0) features |= 8;   // holes are read from the textures
			if ((features & Coat) != 0) features |= 256;
			if (job == Cost) { features &= 1 | 4 | 8 | 16 | Moved; if ((features & 4) == 0) features &= ~(8 | Moved); }
			if (s_sources.TryGetValue((job, features), out var src)) return src;
			var defs = new StringBuilder("#define " + JobNames[job] + "\n");
			for (int i = 0; i < FeatureNames.Length; i++) if ((features >> i & 1) != 0) defs.Append("#define ").Append(FeatureNames[i]).Append('\n');
			string kernel = ShaderSources.Full("raytrace.comp");
			return s_sources[(job, features)] = kernel.Insert(kernel.IndexOf('\n') + 1, defs.ToString());   // after the #version line
		}
		/// <summary>The compute jobs.</summary>
		internal static readonly int[] ComputeJobs = { Rays, Cost };
	}
}
