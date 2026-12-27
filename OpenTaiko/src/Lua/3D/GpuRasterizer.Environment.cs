using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// Environment light of materials: the picture around the scene, filtered by roughness, and the reflection table.
	internal sealed partial class GpuRasterizer {
		private const int ENV_LAYERS = 8;        // 0 to 6: roughness / 6, 7: diffuse
		private const int ENV_ROWS = 16;         // rows of a sharp layer drawn in one step
		private const int ENV_SMALL = 128;       // width the soft layers are filtered at
		private const int ENV_IMAGE = 2048;      // widest copy of an image

		private sealed class EnvState {
			internal bool Fold;                  // no float targets: rgba8, display values
			internal InternalFormat Format;      // of the arrays
			internal uint Front, Back;           // finished array, the one in work
			internal int FrontSize, BackSize;
			internal uint Fbo, FaceFbo, FaceDepth, Faces;
			internal int FaceSize;
			internal uint Panorama; internal int PanoW, PanoH, PanoLevelW;   // PanoLevelW: width its mip levels count from
			internal PassTarget? Small;
			internal int SourceRev = -1, RefreshRev;
			internal EnvSource Source;           // of the round
			internal bool Late;                  // started over once already
			internal bool Running;
			internal int Step;
			internal bool Drawn;                 // the round starts with drawn faces
			internal double X, Y, Z;             // where the faces are drawn from
			internal Vector4 FrontAt;            // the same for the finished picture, w: 1 when it shows the scene
			internal long Started;
			internal float[] Seen = new float[SEEN], Now = new float[SEEN];   // what the round shows
			internal string Told = "";
		}
		private EnvState? _env;
		private int _envFailed = -1;             // source that could not be drawn
		private bool _envFace;                   // a face is being drawn
		private uint _reflectionLut;
		private int _lutLayers;

		/// <summary>The scene's environment for material programs (ENV; ENV8 without float targets): the array for uEnv and
		/// uEnvP = cos, sin of the turn, strength, diffuse share. False: draw without ENV.</summary>
		internal bool EnvironmentFor(Lua3DScene s, out uint texture, out Vector4 parameters) {
			texture = 0; parameters = default;
			if (_envFace || s._environment is not { Strength: > 0 } e || _env is not { Front: not 0 } env) return false;
			texture = env.Front;
			var (sin, cos) = Math.SinCos(e.Rotation * Math.PI / 180);
			parameters = new((float)cos, (float)sin, (float)e.Strength, (float)e.Diffuse);
			return true;
		}

		/// <summary>The array for uLut, layer 0 from ReflectionTable, layer 1 for area lights. Made at the first call, on unit 0.</summary>
		internal unsafe uint ReflectionLut(bool area = false) {
			if (_reflectionLut != 0 && (!area || _lutLayers > 1)) return _reflectionLut;
			const int n = ReflectionTable.SIZE;
			Gl.ActiveTexture(TextureUnit.Texture0);
			if (_reflectionLut != 0) Gl.DeleteTexture(_reflectionLut);
			_lutLayers = area ? 2 : 1;
			fixed (Half* p = area ? AreaLightTable.Behind(ReflectionTable.Get()) : ReflectionTable.Get()) _reflectionLut = MakeArray(n, n, _lutLayers, InternalFormat.Rgba16f, GLEnum.ClampToEdge, p);
			CountTexture(8 * n * n * _lutLayers);
			return _reflectionLut;
		}

		private unsafe uint MakeArray(int w, int h, int layers, InternalFormat format, GLEnum wrap, void* data = null) {
			uint tex = Gl.GenTexture();
			var (layout, type, _) = Layout(format);
			Gl.BindTexture(TextureTarget.Texture2DArray, tex);
			Gl.TexImage3D(TextureTarget.Texture2DArray, 0, (int)format, (uint)w, (uint)h, (uint)layers, 0, layout, type, data);
			Gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)GLEnum.Linear);
			Gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)GLEnum.Linear);
			Gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapS, (int)wrap);
			Gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
			Gl.BindTexture(TextureTarget.Texture2DArray, 0);
			return tex;
		}

		// ── one step a frame, the first picture at once ──
		private void StepEnvironment(Lua3DScene s) {
			if (s._environment is not { } want) {
				if (_env != null) FreeEnvironment();
				_envFailed = -1;
				return;
			}
			if (_envFailed == s._envSourceRev) return;
			if (_env != null && _env.Fold == HdrOk) FreeEnvironment();
			_scene = s;
			var e = _env ??= new() { Fold = !HdrOk, Format = !HdrOk ? InternalFormat.Rgba8 : s_packed ? InternalFormat.R11fG11fB10f : InternalFormat.Rgba16f };
			// a source that changes every frame starts a round over once, then waits for its end
			bool mid = e.Running && e.Front != 0;
			if (e.SourceRev != s._envSourceRev && !(mid && e.Late && SameWork(e.Source, want.Source))) { Start(s, want, e); e.Late = mid; }
			else if (!e.Running) {
				bool due = e.RefreshRev != s._envRefreshRev || want.Refresh > 0 && Stopwatch.GetElapsedTime(e.Started).TotalSeconds >= want.Refresh;
				if (!due && want.Refresh < 0) { Look(s, want, e.Now); due = !e.Now.AsSpan().SequenceEqual(e.Seen); }
				if (due) { Start(s, want, e); e.Late = false; }
			}
			if (!e.Running) return;

			HoldTime(true);
			Gl.ActiveTexture(TextureUnit.Texture0);
			try {
				do {
					if (!DrawStep(s, want, e)) break;   // waits for its image
					e.Step++; _counts.EnvSteps++;
					if (e.Step == StepCount(want.Source.Size)) Finish(s, want, e);
				} while (e.Running && e.Front == 0);
			} catch (Exception x) {
				_envFailed = s._envSourceRev;
				LastShaderError = "environment: " + x.Message;
				Trace.TraceError("SetEnvironment: the picture could not be made, materials use the ambient light.\n" + x);
				FreeEnvironment();
			} finally {
				Gl.BindTexture(TextureTarget.Texture2DArray, 0); BindTexture(0);
				HoldTime(false);
			}
		}
		private static bool SameWork(in EnvSource a, in EnvSource b) => a.From == b.From && a.Texture == b.Texture && a.Size == b.Size;
		private void Start(Lua3DScene s, EnvSettings want, EnvState e) {
			e.Source = want.Source; e.SourceRev = s._envSourceRev; e.RefreshRev = s._envRefreshRev;
			e.Started = Stopwatch.GetTimestamp();
			e.Running = true;
			Look(s, want, e.Seen);
			bool sky = false;
			if (want.Source.From == EnvFrom.Sky && !s._blackSky) { EnsureSky(s); sky = _skyOk; }
			e.Drawn = sky || want.Source.From == EnvFrom.Scene;
			e.Step = e.Drawn ? 0 : FACES;
			(e.X, e.Y, e.Z) = want.Source.Fixed ? (want.Source.X, want.Source.Y, want.Source.Z) : (s._camX, s._camY, s._camZ);
		}
		private void Finish(Lua3DScene s, EnvSettings want, EnvState e) {
			(e.Front, e.Back) = (e.Back, e.Front);
			(e.FrontSize, e.BackSize) = (e.BackSize, e.FrontSize);
			e.FrontAt = new((float)e.X, (float)e.Y, (float)e.Z, e.Source.From == EnvFrom.Scene ? 1 : 0);
			e.Running = false;
			if (want.Refresh == 0 && e.SourceRev == s._envSourceRev) FreeWork(e);
		}

		// refresh "auto": sun, ambient, sky uniforms without the camera part, background
		private const int SKY_FROM = 11, SEEN = 32 - SKY_FROM + 13;
		private static void Look(Lua3DScene s, EnvSettings want, float[] v) {
			int n = 0;
			void Add(double x) => v[n++] = (float)x;
			for (int i = SKY_FROM; i < 32; i++) Add(s._skyUser[i]);
			Add(s._sunX); Add(s._sunY); Add(s._sunZ); Add(s._sunR); Add(s._sunG); Add(s._sunB);
			Add(s._ambR); Add(s._ambG); Add(s._ambB);
			Add(s._skySrcRev); Add(s._blackSky ? 1 : 0);
			Add(s._canvas.Flat is { } c ? c & 0xffffff : -1);
			Add(want.Source.From == EnvFrom.Image && s._tex.TryGetValue(want.Source.Texture, out var t) ? t.Rev : 0);
		}

		// ── steps: 6 faces, panorama, layer 0, layers 1 and 2 in strips, layers 3 to 7 small and then enlarged ──
		private const int FACES = 6;
		private static int Strips(int size) => size / 2 / ENV_ROWS;
		internal static int StepCount(int size) => FACES + 2 + 2 * Strips(size) + 2 * (ENV_LAYERS - 3);

		// false: nothing to draw from yet
		private bool DrawStep(Lua3DScene s, EnvSettings want, EnvState e) {
			int size = want.Source.Size, step = e.Step;
			if (step < FACES) { DrawEnvFace(s, want, e, step); return true; }
			step -= FACES;
			if (step == 0) return DrawPanorama(s, want, e);
			step--;
			if (e.Fbo == 0) e.Fbo = Gl.GenFramebuffer();
			if (e.Back != 0 && e.BackSize != size) { Gl.DeleteTexture(e.Back); e.Back = 0; }
			if (e.Back == 0) unsafe {
				e.Back = MakeArray(size, size / 2, ENV_LAYERS, e.Format, GLEnum.Repeat);
				e.BackSize = size;
				_counts.Targets++;
			}
			if (step == 0) { Into(e, 0, size); Filter(e, e.Panorama, Sharp(e, size), size); return true; }
			step--;
			int strips = Strips(size);
			if (step < 2 * strips) {
				int layer = 1 + step / strips;
				Into(e, layer, size);
				Gl.Viewport(0, step % strips * ENV_ROWS, (uint)size, ENV_ROWS);
				Filter(e, e.Panorama, Rays(layer, 32, e.PanoLevelW), size);
				return true;
			}
			step -= 2 * strips;
			if (e.Small == null) {
				e.Small = MakeTarget(ENV_SMALL, ENV_SMALL / 2, e.Format);
				BindTexture(e.Small.Texture);
				Sampling(GLEnum.Linear);
			}
			int soft = 3 + step / 2;
			if (step % 2 == 0) {
				GlPass.Target(Gl, e.Small.Fbo, ENV_SMALL, ENV_SMALL / 2);
				Filter(e, e.Panorama, Rays(soft, soft == ENV_LAYERS - 1 ? 64 : 32, e.PanoLevelW), ENV_SMALL);
			} else { Into(e, soft, size); Filter(e, e.Small.Texture, s_copy, size); }
			return true;
		}
		private void Into(EnvState e, int layer, int size) {
			GlPass.Target(Gl, e.Fbo, size, size / 2);
			Gl.FramebufferTextureLayer(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, e.Back, 0, layer);
		}
		private void Sampling(GLEnum min) {
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)min);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Linear);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.Repeat);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
		}

		// ── faces ──
		private unsafe void DrawEnvFace(Lua3DScene s, EnvSettings want, EnvState e, int face) {
			int size = want.Source.Size / 2;
			if (e.FaceSize != size) {
				FreeFaces(e);
				e.FaceSize = size;
				e.Faces = MakeArray(size, size, FACES, e.Fold ? InternalFormat.Rgba8 : InternalFormat.Rgba16f, GLEnum.ClampToEdge);
				e.FaceDepth = Gl.GenRenderbuffer();
				Gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, e.FaceDepth);
				Gl.RenderbufferStorage(RenderbufferTarget.Renderbuffer, InternalFormat.DepthComponent24, (uint)size, (uint)size);
				e.FaceFbo = Gl.GenFramebuffer();
				Gl.BindFramebuffer(FramebufferTarget.Framebuffer, e.FaceFbo);
				Gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, e.FaceDepth);
				_counts.Targets += 2;
			}
			_envFace = true;
			_out = LitLinear && !e.Fold ? 3 : 0;   // 3: no shoulder
			_samples = 0;
			try {
				s.DrawFace(face, size, e.X, e.Y, e.Z, () => {
					bool scene = want.Source.From == EnvFrom.Scene;
					if (scene) PreparePass(s);
					GlPass.Target(Gl, e.FaceFbo, size, size);
					Gl.FramebufferTextureLayer(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, e.Faces, 0, face);
					var back = s._blackSky ? Vector3.Zero : Background(s) * 255;
					GlPass.ClearColorDepth(Gl, (int)back.X, (int)back.Y, (int)back.Z);
					if (!s._blackSky) EnsureSky(s);
					GlPass.DepthTested(Gl); Gl.Disable(EnableCap.CullFace);
					if (!scene) { if (_skyOk) DrawSky(s, size, size, true); return; }
					BindWorldProgram(false); UseVao(_vao);
					SetFrameUniforms(s);
					DrawWorld(s, s._useLights ? 1 : 0, size, size, true);
				});
				InvalidateDepth();
			} finally { _envFace = false; }
		}
		// display values behind the scene when no sky shader draws: the canvas' fill, else the ambient light
		private static Vector3 Background(Lua3DScene s) => s._canvas.Flat is { } c ? new Vector3(c & 255, c >> 8 & 255, c >> 16 & 255) / 255
			: Vector3.Clamp(new((float)s._ambR, (float)s._ambG, (float)s._ambB), Vector3.Zero, Vector3.One);

		// ── panorama: 2:1, up at the top, +x in the middle ──
		private bool DrawPanorama(Lua3DScene s, EnvSettings want, EnvState e) {
			var source = want.Source;
			if (e.Drawn) {
				Panorama(e, source.Size, source.Size / 2, source.Size);
				var p = EnvProgramOf("env_pano", e.Fold ? "ENV8" : "");
				GlPass.FullScreen(Gl);
				GlPass.Target(Gl, e.Fbo, source.Size, source.Size / 2);
				Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, e.Panorama, 0);
				UseProgram(p.Id); UseVao(_vaoPost);
				Uniform1(p.Source, 0); Uniform2(p.Size, (float)source.Size, source.Size / 2f);
				UniformMatrix3(p.Rays, 6, false, s_basis);
				Gl.BindTexture(TextureTarget.Texture2DArray, e.Faces);
				Triangles(ref _counts.Post, 0, 3);
			} else if (source.From == EnvFrom.Image) {
				bool display = true;
				var made = NamedOf(source.Texture);
				bool empty = source.Texture >= Lua3DScene.TargetTextureFirst && made?.Ready != true;   // no pass has filled it
				uint tex = empty ? 0 : e.Fold ? TexFor(s, source.Texture) : MapFor(s, source.Texture, out display);
				if (tex == 0) {
					string told = $"environment: texture {source.Texture} is not there yet";
					if (e.Told != told) Trace.TraceWarning(e.Told = told);
					return false;
				}
				int w = _views.TryGetValue(source.Texture, out var view) ? view.W : made != null ? made.W : s._tex.TryGetValue(source.Texture, out var te) ? te.W : 0, wide = 64;
				while (wide < w && wide < ENV_IMAGE) wide *= 2;
				Panorama(e, wide, wide / 2, wide);
				GlPass.Target(Gl, e.Fbo, wide, wide / 2);
				Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, e.Panorama, 0);
				Gl.BindSampler(0, _postLinSampler);
				Filter(e, tex, s_copy, wide, !e.Fold && display);
				Gl.BindSampler(0, 0);
			} else {
				var (top, horizon, bottom) = (source.Top, source.Horizon, source.Bottom);
				if (source.From != EnvFrom.Gradient) top = horizon = bottom = s._blackSky ? Vector3.Zero : Background(s);
				Column(e, top, horizon, bottom);
			}
			BindTexture(e.Panorama);
			Gl.GenerateMipmap(TextureTarget.Texture2D);
			return true;
		}
		// left bound
		private unsafe void Panorama(EnvState e, int w, int h, int levelW) {
			if (e.Fbo == 0) e.Fbo = Gl.GenFramebuffer();
			if (e.Panorama != 0 && e.PanoW == w && e.PanoH == h) return;
			if (e.Panorama != 0) Gl.DeleteTexture(e.Panorama);
			var format = e.Fold ? InternalFormat.Rgba8 : InternalFormat.Rgba16f;
			var (layout, type, _) = Layout(format);
			e.Panorama = Gl.GenTexture(); e.PanoW = w; e.PanoH = h; e.PanoLevelW = levelW;
			BindTexture(e.Panorama);
			Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)format, (uint)w, (uint)h, 0, layout, type, null);
			Sampling(GLEnum.LinearMipmapLinear);
			_counts.Targets++;
		}
		// one column is enough: the colour only follows the height, mixed in linear light
		private unsafe void Column(EnvState e, Vector3 top, Vector3 horizon, Vector3 bottom) {
			const int h = 256;
			Panorama(e, 1, h, 2 * h);
			static Vector3 Linear(Vector3 c) => new((float)LightConvert.ToLinear(c.X), (float)LightConvert.ToLinear(c.Y), (float)LightConvert.ToLinear(c.Z));
			(top, horizon, bottom) = (Linear(top), Linear(horizon), Linear(bottom));
			var half = new Half[h * 4]; var bytes = new byte[h * 4];
			for (int y = 0; y < h; y++) {
				float up = MathF.Cos((y + 0.5f) / h * MathF.PI);
				var c = Vector3.Lerp(horizon, up > 0 ? top : bottom, MathF.Abs(up));
				for (int k = 0; k < 4; k++) {
					float v = k == 3 ? 1 : Math.Min(c[k], 64512);
					half[y * 4 + k] = (Half)v;
					bytes[y * 4 + k] = (byte)Math.Round(Math.Clamp(LightConvert.ToDisplay(v), 0, 1) * 255);
				}
			}
			BindTexture(e.Panorama);
			var (layout, type, _) = Layout(e.Fold ? InternalFormat.Rgba8 : InternalFormat.Rgba16f);
			fixed (Half* a = half) fixed (byte* b = bytes) Gl.TexSubImage2D(TextureTarget.Texture2D, 0, 0, 0, 1, h, layout, type, e.Fold ? (void*)b : a);
			CountTexture(h * (e.Fold ? 4 : 8));
		}

		// ── env_filter ──
		private sealed class EnvProgram { internal uint Id; internal int Source, Rays, Count, Size; }
		private readonly Dictionary<string, EnvProgram> _envPrograms = new();
		internal static string EnvironmentSource(string name, string define) {
			string src = ShaderSources.Full(name + ".frag");
			return Ascii(define == "" ? src : src.Insert(src.IndexOf('\n') + 1, $"#define {define}\n"));
		}
		private EnvProgram EnvProgramOf(string name, string define) {
			string key = name + " " + define;
			if (_envPrograms.TryGetValue(key, out var have)) return have;
			uint p = CachedProg(Ascii(VSPOST), EnvironmentSource(name, define));
			int g(string n) => Gl.GetUniformLocation(p, n);
			bool pano = name == "env_pano";
			return _envPrograms[key] = new() { Id = p, Source = g(pano ? "uFaces" : "uSrc"), Rays = g(pano ? "uBasis[0]" : "uRay[0]"), Count = g("uCount"), Size = g("uSize") };
		}
		// into the bound target, a panorama of width w. decode: the source holds display values
		private void Filter(EnvState e, uint texture, float[] rays, int w, bool decode = false) {
			var p = EnvProgramOf("env_filter", e.Fold ? "ENV8" : decode ? "DECODE" : "");
			GlPass.FullScreen(Gl);
			UseProgram(p.Id); UseVao(_vaoPost);
			Uniform1(p.Source, 0); Uniform2(p.Size, (float)w, w / 2f);
			Uniform4(p.Rays, (uint)rays.Length / 4, rays); Uniform1(p.Count, rays.Length / 4);
			BindTexture(texture);
			Triangles(ref _counts.Post, 0, 3);
		}
		private static readonly float[] s_copy = { 0, 0, 1, 0 };
		private static float[] Sharp(EnvState e, int size) => new[] { 0, 0, 1, (float)Math.Max(Math.Log2(e.PanoLevelW / (double)size), 0) };
		private static readonly float[] s_basis = Lua3DScene.EnvFaces.SelectMany(f => new[] { f.R.X, f.R.Y, f.R.Z, f.U.X, f.U.Y, f.U.Z, f.F.X, f.F.Y, f.F.Z }).ToArray();

		private static readonly Dictionary<(int, int, int), float[]> s_rays = new();
		/// <summary>Directions around +z for a layer, w = mip level of a panorama of this width. Layer 7: even over the
		/// hemisphere, the shader weighs with z.</summary>
		internal static float[] Rays(int layer, int count, int width) {
			if (s_rays.TryGetValue((layer, count, width), out var have)) return have;
			var v = new List<float>(count * 4);
			double texel = 2 * Math.PI * Math.PI / (width * (width / 2.0)), a2 = Math.Pow(layer / 6.0, 4);
			for (int i = 0; i < count; i++) {
				double u = (i + 0.5) / count, z, s, pdf;
				if (layer == ENV_LAYERS - 1) { z = 1 - u; s = Math.Sqrt(1 - z * z); pdf = 1 / (2 * Math.PI); }
				else {
					double c = Math.Sqrt((1 - u) / (1 + (a2 - 1) * u)), d = c * c * (a2 - 1) + 1;
					s = 2 * c * Math.Sqrt(1 - c * c); z = 2 * c * c - 1; pdf = a2 / (4 * Math.PI * d * d);
				}
				if (z <= 0) continue;
				var (sin, cos) = Math.SinCos(2 * Math.PI * Radical((uint)i));
				v.Add((float)(s * cos)); v.Add((float)(s * sin)); v.Add((float)z);
				v.Add((float)Math.Max(0.5 * Math.Log2(1 / (count * pdf) / texel), 0));
			}
			return s_rays[(layer, count, width)] = v.ToArray();
		}
		private static double Radical(uint i) {
			uint r = 0;
			for (int k = 0; k < 32; k++) r |= (i >> k & 1) << 31 - k;
			return r / 4294967296.0;
		}

		// ── loading ahead ──
		private bool _envWanted;
		private void WantEnvironment(Lua3DScene s) {
			if (s._environment is not { } e) return;
			_envWanted = true;
			_ = Task.Run(ReflectionTable.Get);
			string fold = HdrOk ? "" : "ENV8";
			Want(Ascii(VSPOST), EnvironmentSource("env_filter", fold));
			if (e.Source.From is EnvFrom.Sky or EnvFrom.Scene) Want(Ascii(VSPOST), EnvironmentSource("env_pano", fold));
		}
		private void StartEnvironment(Lua3DScene s) {
			if (_envWanted || s._environment == null) return;
			_wanted.Clear();
			WantEnvironment(s);
			foreach (var build in _wanted) build.Start();
			_wanted.Clear();
		}

		// ── freeing ──
		private void FreeFaces(EnvState e) {
			if (e.Faces == 0) return;
			Gl.DeleteFramebuffer(e.FaceFbo); Gl.DeleteRenderbuffer(e.FaceDepth); Gl.DeleteTexture(e.Faces);
			e.Faces = e.FaceFbo = e.FaceDepth = 0; e.FaceSize = 0;
		}
		// all but the finished array
		private void FreeWork(EnvState e) {
			FreeFaces(e);
			if (e.Fbo != 0) Gl.DeleteFramebuffer(e.Fbo);
			if (e.Back != 0) Gl.DeleteTexture(e.Back);
			if (e.Panorama != 0) Gl.DeleteTexture(e.Panorama);
			if (e.Small != null) FreeTarget(e.Small);
			e.Fbo = e.Back = e.Panorama = 0; e.PanoW = 0; e.Small = null;
		}
		// the next frame makes it again while the scene asks for it
		private void FreeEnvironment() {
			if (_env == null) return;
			FreeWork(_env);
			if (_env.Front != 0) Gl.DeleteTexture(_env.Front);
			_env = null;
		}
		private void DropEnvironment() {
			FreeEnvironment();
			_envPrograms.Clear();
			_envWanted = false; _envFailed = -1;
			if (_reflectionLut != 0) { Gl.DeleteTexture(_reflectionLut); _reflectionLut = 0; }
		}
		private long EnvironmentBytes() {
			long table = _reflectionLut == 0 ? 0 : 8L * ReflectionTable.SIZE * ReflectionTable.SIZE * _lutLayers;
			if (_env is not { } e) return table;
			long Array(uint tex, int size) => tex == 0 ? 0 : (long)Layout(e.Format).Bytes * size * (size / 2) * ENV_LAYERS;
			int wide = e.Fold ? 4 : 8;
			return table + Array(e.Front, e.FrontSize) + Array(e.Back, e.BackSize) + BytesOf(e.Small)
				+ (e.Panorama == 0 ? 0 : wide * 4L * e.PanoW * e.PanoH / 3) + (e.Faces == 0 ? 0 : (wide * FACES + 4L) * e.FaceSize * e.FaceSize);
		}
	}
}
