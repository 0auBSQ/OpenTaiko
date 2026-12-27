using System;
using System.Diagnostics;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	/// <summary>
	/// GPU rasterizer for <see cref="Lua3DScene"/> on the hardware graphics pipeline (GLES 3.0
	/// vertex/fragment shaders + HW triangle raster, depth, blending) — replacing the CPU
	/// <see cref="Rasterizer"/>. The per-pixel fill runs on the GPU; the CPU only assembles vertices,
	/// and that work is RETAINED so a static scene re-uploads nothing per frame.
	///
	/// Draw-call reduction is the key to matching/beating the CPU: static opaque geometry (textured, no
	/// transform, white tint, full alpha, lit) is MERGED by texture into a few big buffers, so e.g. a 500+
	/// object voxel world draws in ~one call per block texture. Everything else (transparent, transformed,
	/// tinted, flat, unlit) draws per object from its own retained VBO; billboard sprites rebuild per frame.
	///
	/// Forward lighting matches the CPU: per-vertex normal + per-fragment sqrt(shade)·(ambient +
	/// max(0,N·sun)·sun) + Σ point-lights (range or inverse-square). Cutout transparency: a negative texel
	/// (packed&lt;0) uploads as alpha 0 and is alpha-tested away. Output goes into the scene's canvas GL
	/// texture via an FBO over the Lua-drawn background; projection matches the CPU (vertically flipped to
	/// match the 2D draw).
	///
	/// The class is split by pass over the GpuRasterizer.*.cs files.
	/// </summary>
	internal sealed partial class GpuRasterizer : IRenderer, IRenderTargets, ICanvasOverlay {
		private GL Gl => Game.Gl;
		private const int STRIDE = 9;        // pos(3) uv(2) shade(1) normal(3)
		// Largest projection far plane. Each pass pulls its far plane (_far) in to the farthest camera depth that anything
		// it draws reaches (bounds of the drawn objects, buckets, sprites, particles and grass cells), so nothing drawn is
		// ever clipped by it; this cap keeps one huge object from stretching the range.
		private const double FAR = 3000.0;
		private double _far = FAR;           // this pass's far plane
		private double _reach;               // farthest camera depth reached by what this pass draws
		private ViewFrustum _view;           // this pass's camera, for culling and _reach

		private bool _init;
		private uint _prog, _vao, _spriteVbo;

		private int _frame, _pruneAt;

		private void EnsureGL() {
			if (_init) return;
			// without parallel compile, all of them now and none during play
			if (!GraphicsInfo.ParallelCompile) {
				EnsurePlain(false); Ensure2D(); EnsurePlain(true); EnsureDepth();
				EnsureParticles(); EnsurePost(); EnsureDiorama(); EnsureOutline();
			}
			_vbo2d = Gl.GenBuffer();
			_splitFormat = GraphicsInfo.AtLeast(3, 1);
			_vao = MakeVao(MeshFormat, 0);
			_vaoMesh = MakePackedVao(true); _vaoMeshPos = MakePackedVao(false);
			_vao2d = Gl.GenVertexArray();   // 2D overlay (classic attrib pointers, set in Begin2D)
			_spriteVbo = Gl.GenBuffer();
			// particles: pos3, uv2, rgba4
			_vaoP = Gl.GenVertexArray(); _partVbo = Gl.GenBuffer();
			Gl.BindVertexArray(_vaoP); Gl.BindBuffer(BufferTargetARB.ArrayBuffer, _partVbo);
			unsafe {
				Gl.EnableVertexAttribArray(0); Gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, 9 * sizeof(float), (void*)0);
				Gl.EnableVertexAttribArray(1); Gl.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, 9 * sizeof(float), (void*)(3 * sizeof(float)));
				Gl.EnableVertexAttribArray(2); Gl.VertexAttribPointer(2, 4, VertexAttribPointerType.Float, false, 9 * sizeof(float), (void*)(5 * sizeof(float)));
			}
			Gl.BindVertexArray(0);
			// empty: the full-screen triangle comes from gl_VertexID
			_vaoPost = Gl.GenVertexArray();
			_postSampler = Gl.GenSampler();
			Gl.SamplerParameter(_postSampler, SamplerParameterI.MinFilter, (int)GLEnum.Nearest);
			Gl.SamplerParameter(_postSampler, SamplerParameterI.MagFilter, (int)GLEnum.Nearest);
			Gl.SamplerParameter(_postSampler, SamplerParameterI.WrapS, (int)GLEnum.Repeat);
			Gl.SamplerParameter(_postSampler, SamplerParameterI.WrapT, (int)GLEnum.Repeat);
			_dioramaSampler = Gl.GenSampler();
			Gl.SamplerParameter(_dioramaSampler, SamplerParameterI.MinFilter, (int)GLEnum.Nearest);
			Gl.SamplerParameter(_dioramaSampler, SamplerParameterI.MagFilter, (int)GLEnum.Nearest);
			Gl.SamplerParameter(_dioramaSampler, SamplerParameterI.WrapS, (int)GLEnum.ClampToEdge);
			Gl.SamplerParameter(_dioramaSampler, SamplerParameterI.WrapT, (int)GLEnum.ClampToEdge);
			_postLinSampler = Gl.GenSampler();
			Gl.SamplerParameter(_postLinSampler, SamplerParameterI.MinFilter, (int)GLEnum.Linear);
			Gl.SamplerParameter(_postLinSampler, SamplerParameterI.MagFilter, (int)GLEnum.Linear);
			Gl.SamplerParameter(_postLinSampler, SamplerParameterI.WrapS, (int)GLEnum.ClampToEdge);
			Gl.SamplerParameter(_postLinSampler, SamplerParameterI.WrapT, (int)GLEnum.ClampToEdge);
			// one instance per blade
			_grassVbo = Gl.GenBuffer();
			_vaoGrass = MakeVao(BladeFormat, 1);
			_init = true;
		}

		/// <summary>Last sky/post shader compile error ("" when clean) — surfaced to Lua so a broken
		/// stage shader is debuggable in-game instead of silently degrading.</summary>
		public string LastShaderError = "";
		public string ShaderError => LastShaderError;
		public string Name => "GPU rasterizer";
		public string Mode => "raster";
		public bool DrawsSkyShader => true;
		public bool DrawsOrtho => true;

		private bool _logged;
		public unsafe void Render(Lua3DScene s) {
			if (!_logged) { _logged = true; Trace.TraceInformation("GpuRasterizer ACTIVE (hardware pipeline, merged + lit)"); }
			StartPrograms(s);
			EnsureGL();
			End2D();   // 2D drawn after an earlier Render goes back to its target first
			_frame++;
			_stUploads = 0; _stUploadVerts = 0;
			ReleaseGpuOnly(s);
			var pass = GlPass.Begin(Gl); ForgetVao();
			BeginTiming(s);
			try { StepBakes(s); StepEnvironment(s); StepImpostors(s); StepRays(s); DrawFrame(s); if (s._shown != null && !s._rttPass) Upscale(s); }
			finally { EndVolume(); EndTiming(); UnbindLamps(); pass.End(Gl); _countedProgram = 0; CloseCounts(); }
			s._canvas.Replaced(KeepsOpaque(s));
			s._gpuOwnsCanvas = true;
			if (_waitMs + _startMs > 5) Trace.TraceInformation($"shaders: {_waits} taken, {_waitMs:F0} ms waited, {_startMs:F0} ms to start");
			_waits = 0; _waitMs = _startMs = 0;

			if (_frame >= _pruneAt) {
				_pruneAt = _frame + 120;
				Prune(s);
				PruneHdr();
				PruneSamples();
				PruneSoftDepth();
				PruneSceneCopy();
				PruneScreen();
				PruneVolume();
				PruneRays();
				for (int i = _spareViews.Count - 1; i >= 0; i--)
					if (_frame - _spareViews[i].Used > Lua3DScene.SpareFrames) { FreeView(_spareViews[i]); _spareViews.RemoveAt(i); }
			}
		}

		// every pass of one frame into the canvas; the caller restores its GL state around it
		private void DrawFrame(Lua3DScene s) {
			if (s._profile) _profT0 = _profT = Stopwatch.GetTimestamp();
			Time(Timed.Prepare);
			long sent = s._canvas._sentBytes;
			s._canvas.Upload();
			_counts.CanvasBytes += s._canvas._sentBytes - sent;
			PrepareEffects(s);
			EnsureTargets(s);
			EnsureNamed(s);
			_approaching.Clear();
			_nearSprites.Clear();
			if (!s._rttPass) {
				if (_reads.Count > 0 || _readyImages.Count > 0) FinishReads(s);
				if (s._texLimit > 0) StepStreams(s);
				if (s._streamImages) {
					var view = ViewFrustum.Of(s);
					_fringe = _resetFringe ? 4 : Fringe(_lastView, view);
					_resetFringe = false;
					_lastView = view;
				} else _fringe = 1;
			}
			PreparePass(s);
			Mark(s, 0);

			// ── SUN SHADOW MAP: depth from the light's POV. Casters = merged terrain, splat terrain, the other lit
			// opaque objects (models, props) + the character sprites (alpha-tested silhouette). Skipped unless the
			// scene opted in + is lit + has a sun, and redrawn only when what it shows changed.
			_streamQuiet = true;
			bool shadows = CastsShadows(s) && !s._rttPass && (Cascaded ? EnsureCascades(s) : EnsureShadows(s));
			if ((_shade != 0) && !s._rttPass) Time(Timed.Shadow);
			if (shadows && Cascaded) UpdateCascades(s);
			else if (shadows) {
				Time(Timed.Shadow);
				BuildLightVP(s);
				bool timing = s._profile && s._worldTimings;
				long at = timing ? Stopwatch.GetTimestamp() : 0;
				GatherCasters(s);
				if (timing) _counts.PrepShadow = PrepTime(ref at);
				UpdateShadowMap(s);
			}
			if ((_shade & SHADE_LAMPS) != 0 && !s._rttPass) UpdateLampShadows(s);
			_streamQuiet = false;
			Mark(s, 1);
			Time(Timed.World);

			GlPass.Target(Gl, _size.Fbo, s._w, s._h);
			// procedural SKY pass (replaces the 2D gradient fill): DrawWorld draws it behind the opaque world, and the frame
			// under it starts opaque black
			if (!s._blackSky) EnsureSky(s);
			bool opaque = s._blackSky || _skyOk;
			_postShadows = shadows;
			_hdr = WantsHdr(s) && EnsureHdr(s, opaque);
			_out = _hdr ? 1 : ToneInShaders ? 2 : 0;
			EnsureSamples(s);
			if (_hdr) {
				// the resolve writes the target that lets the display passes end in the canvas
				_frameInTemp = FrameInTemp(s) != Chains(_finalPasses);
				if (Chains(_finalPasses) || _frameInTemp) EnsureTemp();
				HdrBackground(s, opaque);
			} else {
				_frameInTemp = opaque && FrameInTemp(s);
				bool first = Chains(_opaquePasses), then = Chains(_finalPasses);
				if ((first || then) && !s._rttPass) {
					EnsureTemp();
					if (opaque && first != then) _frameInTemp = !_frameInTemp;
					GlPass.Target(Gl, _size.Fbo, s._w, s._h);
				}
				if (_frameInTemp) { EnsureTemp(); GlPass.Target(Gl, _size.TempFbo, s._w, s._h); }
				if (_samples > 0) SampleBackground(s, opaque);
				else if (opaque) GlPass.ClearColorDepth(Gl, 0, 0, 0);
				else GlPass.ClearDepth(Gl);
			}
			AimScreen(s);
			AimVolume(s);
			GlPass.DepthTested(Gl); Gl.DepthMask(true); Gl.Disable(EnableCap.CullFace);
			BindWorldProgram(shadows, main: true); UseVao(_vao);
			SetFrameUniforms(s);
			if (_airPhase != 0) FillVolume(s);
			if (_screen != 0 && !s._rttPass) RunPrepass(s, shadows);

			int litScene = s._useLights ? 1 : 0;
			DrawWorld(s, litScene, s._w, s._h, false);
			UnbindShadowCmp();
			_airPhase = 0;
			JoinWorld(s);
			if (_screen != 0 && !s._rttPass) KeepFrame(s);

			// overlay pass: viewmodels over a freshly-cleared depth buffer → always on top of the world
			if (_overlay.Count > 0) {
				Time(Timed.World);
				BindWorldProgram(false); UseVao(_vao);   // viewmodels: no world shadows
				SetFrameUniforms(s);                                 // this program may still hold another pass's camera
				GlPass.ClearDepth(Gl);
				Gl.Enable(EnableCap.DepthTest); Gl.Enable(EnableCap.Blend); GlPass.BlendCover(Gl);
				foreach (var o in _overlay) DrawObj(s, o, litScene);
				MarkOverlay(s);
			}
			Mark(s, 2);
			Time(Timed.Post);
			bool afterPost = AnyAfterPost(s);
			if (_samples > 0) { ResolveSamples(s, afterPost); KeepSeen(s); }
			if (_hdr) {
				if (_linearPasses.Count > 0) LinearGroup(s, _linearPasses);
				if (s._autoExposure) Meter(s);
				Resolve(s);
			}
			if (!s._rttPass && _finalPasses.Count > 0) RunFinal(s);
			if (!afterPost) InvalidateDepth();   // nothing reads this frame's depth again: a tiler need not store it
			PostChain(s);
			if (afterPost) { KeepFinished(s); DrawAfterPost(s); MarkFinished(s); }
			if (s._deferUploads && !s._rttPass) {
				Time(Timed.Prepare);
				long start = s._travel != null ? TravelAllocations.Now : 0;
				UploadApproaching(s);
				if (s._travel != null) s._travel.Deferred += TravelAllocations.Now - start;
			}
			Mark(s, 3);
		}

		// SetProfile: ms since the last mark, queued GPU work included
		private long _profT0, _profT;
		private void Mark(Lua3DScene s, int i) {
			if (!s._profile) return;
			if (s._profileSync) Gl.Finish();
			long n = Stopwatch.GetTimestamp();
			s._prof[i] = (n - _profT) * 1000.0 / Stopwatch.Frequency; _profT = n;
			if (i == 3) s._prof[4] = (n - _profT0) * 1000.0 / Stopwatch.Frequency;
		}

		// What a pass draws, gathered from its camera: the view, the sprites, the current merge, the objects, merge
		// buckets and grass cells in view, the transparent queue with the particles placed in it, and the far plane that
		// holds everything drawn.
		private void PreparePass(Lua3DScene s) {
			_scene = s;
			ResetStyles(s);
			_view = ViewFrustum.Of(s);
			_reach = 0;
			_passSerial++;
			_indexed = !s._deferUploads && s._index.Update(_frame) && s._index.Count == s._objects.Count;
			bool timing = s._profile && s._worldTimings && !s._rttPass;
			long at = timing ? Stopwatch.GetTimestamp() : 0;
			BuildSprites(s);
			if (timing) _counts.PrepSprites = PrepTime(ref at);
			if (s._texArrays) UpdateArrays(s);
			UpdateMerged(s);   // synchronous, per-bucket → no spike
			if (timing) _counts.PrepMerged = PrepTime(ref at);
			PrepareSkins(s);
			GatherObjects(s);
			NoteUses(s);
			if (timing) _counts.PrepObjects = PrepTime(ref at);
			BuildQueue(s);
			if (timing) _counts.PrepQueue = PrepTime(ref at);
			BuildParticles(s);
			BuildEmitters(s);
			GatherGrass(s);
			GatherGrassTile(s);
			GatherScatters(s);
			if (timing) {
				_counts.PrepField = PrepTime(ref at);
				_counts.Objects = s._objects.Count;
				_counts.Candidates = _casters.Count;
			}
			// rounded up to a quarter octave, so the depth mapping (and any coplanar z-fight pattern) holds still while
			// a particle or a walking sprite moves the farthest point a little
			double far = Math.Max(_reach * 1.02 + 1.0, s._near + 1.0);
			_far = s._farSet > 0 ? Math.Max(s._farSet, s._near + 0.01) : Math.Min(FAR, Math.Pow(2, Math.Ceiling(Math.Log2(far) * 4) / 4));
		}
		private void Reach(double depth) { if (depth > _reach) _reach = depth; }
		private void ReachPt(double x, double y, double z) => Reach(_view.Depth(x, y, z));

		// the bound target's depth is not needed any more: the driver may drop it instead of storing it
		private unsafe void InvalidateDepth() {
			var att = InvalidateFramebufferAttachment.DepthAttachment;
			Gl.InvalidateFramebuffer(FramebufferTarget.Framebuffer, 1, &att);
		}

		/// <summary>Free every REBUILDABLE buffer: per-object VBOs, merged static buffers, reflection
		/// RTT targets and the grass VBO state. Programs, the main FBO, the shadow map and uploaded
		/// textures/sprites survive (per-stage). Everything re-creates lazily next frame.</summary>
		public void ClearTransient() {
			if (_scene?._clearMapCaches == true) _texAvg.Clear();
			foreach (var c in _cache.Values) FreeBuffers(c);
			_cache.Clear();
			DropCopies(false);
			FreePlants();
			FreeMeshes();
			ClearSpriteCasters();
			ClearPalette();
			ClearSurfaces();
			ClearMerge();
			_tmp.Clear(); _tmp.TrimExcess();
			ReleaseScratch();
			_sprVerts.Clear(); _sprVerts.TrimExcess(); _sprBatches.Clear();
			ClearScreen(false);
			FreeRays();
			_partGroup.Clear(); _partGroupTex.Clear(); _partRunOf.Clear(); _partRuns.Clear(); _partAll.Clear(); _partAll.TrimExcess();
			_pRec = new PartRec[256]; _pFar = new uint[256]; _pOrd = new int[256]; _pN = 0; _runRank = new int[32];
			ClearViews();
			FreeEnvironment();
			ForgetBakes(true);
			ClearGrass();
			FreeGrounds();
			_peakUploadBytes = _peakUploads = 0;
		}

		/// <summary>Cache counts for the memory readout.</summary>
		public string Stats => $"glTex={_glTex.Count} glSprite={_glSprite.Count} rtt={_views.Count} vbo={_cache.Count} merge={_merge.Count}";

		private static void ReleaseScratch() {
			_uploadBuf = _mipBuf = null;
			_spreadA = _spreadB = null;
			_grassKeys = null;
			_grassOrder = _grassStart = _grassNext = null;
			_grassRaw = _grassSorted = null;
		}

		public void Invalidate() {
			DropBuilds();
			DropTimers();
			ClearSurfaces();
			ClearResolves(true);
			DropShown(); _progUp = 0;
			if (_progUser != 0) { Gl.DeleteProgram(_progUser); _progUser = 0; }
			_userPostRev = -1; _userPostOk = false;   // force a recompile against the (possibly new) GL context
			ClearSky();
			if (_noiseTex != 0) { Gl.DeleteTexture(_noiseTex); _noiseTex = 0; }
			ClearGrass();                             // grass VBO re-uploads on next use
			ReleaseEffects();
			DropEnvironment();
			ForgetBakes(true);
			ClearOptIn();
			ClearScreen(true);
			FreeRays();
			ClearSizes();
			FreeShade();
			if (_shadowFbo != 0) { Gl.DeleteFramebuffer(_shadowFbo); _shadowFbo = 0; }
			if (_shadowTex != 0) { Gl.DeleteTexture(_shadowTex); _shadowTex = 0; }
			if (_shadowStaticFbo != 0) { Gl.DeleteFramebuffer(_shadowStaticFbo); _shadowStaticFbo = 0; }
			if (_shadowStaticTex != 0) { Gl.DeleteTexture(_shadowStaticTex); _shadowStaticTex = 0; }
			ClearSpriteCasters();
			ClearViews();
			foreach (var c in _cache.Values) FreeBuffers(c);
			_cache.Clear();
			DropCopies(true);
			FreePlants(); FreeCards();
			FreeMeshes();
			ClearPalette();
			ClearMerge();
			FreeLooks();
			FreeAir();
			FreeVolume(); _volFailed = false;
			FreeEmitters();
			ForgetStreams(); FreeArrays(false);
			foreach (var e in _glTex.Values) Gl.DeleteTexture(e.Tex);
			foreach (var e in _glSprite.Values) Gl.DeleteTexture(e.Tex);
			TrimTexturePool(0);
			_reads.Clear(); _readyImages.Clear();
			_glTex.Clear(); _glSprite.Clear(); _gpuOnlyDue.Clear(); ReleaseScratch();
		}

		// Free EVERY GL resource, including the one-time programs/VAOs/buffers EnsureGL creates. Called
		// from Lua3DScene.Dispose so a stage exit doesn't leak the renderer's GL objects.
		public void Dispose() {
			ForgetBakes(false);
			if (!_init) { Invalidate(); return; }
			Invalidate();
			if (_vao != 0) Gl.DeleteVertexArray(_vao);
			FreeArrays(false);
			if (_vaoBaked != 0) { Gl.DeleteVertexArray(_vaoBaked); _vaoBaked = 0; }
			if (_vaoMesh != 0) Gl.DeleteVertexArray(_vaoMesh);
			if (_vaoMeshPos != 0) Gl.DeleteVertexArray(_vaoMeshPos);
			if (_vao2d != 0) Gl.DeleteVertexArray(_vao2d);
			if (_vaoP != 0) Gl.DeleteVertexArray(_vaoP);
			if (_vaoPost != 0) Gl.DeleteVertexArray(_vaoPost);
			if (_vaoGrass != 0) Gl.DeleteVertexArray(_vaoGrass);
			if (_grassVbo != 0) Gl.DeleteBuffer(_grassVbo);
			if (_spriteVbo != 0) Gl.DeleteBuffer(_spriteVbo);
			if (_vbo2d != 0) Gl.DeleteBuffer(_vbo2d);
			if (_partVbo != 0) Gl.DeleteBuffer(_partVbo);
			if (_dioramaSampler != 0) { Gl.DeleteSampler(_dioramaSampler); _dioramaSampler = 0; }
			if (_postSampler != 0) { Gl.DeleteSampler(_postSampler); _postSampler = 0; }
			if (_postLinSampler != 0) { Gl.DeleteSampler(_postLinSampler); _postLinSampler = 0; }
			// NOTE: the shader PROGRAMS (_prog/_progShadow/_progDepth/_progDepthSpr/_prog2d/_progP/_progPost/
			// _progDiorama/_progOutline) are SHARED via s_progCache (compiled once for the whole
			// context) — do NOT delete them here or the next scene's cache hit would be a dangling handle.
			_vaoGrass = _grassVbo = _progGrass = 0;
			_vaoMesh = _vaoMeshPos = 0;
			_vao = _vao2d = _vaoP = _vaoPost = _spriteVbo = _vbo2d = _partVbo = 0;
			_prog = _progShadow = _progDepth = _progDepthSpr = _prog2d = _progP = _progPost = _progDiorama = _progOutline = 0;
			_bent = _depthMade = false; _restDepth = 0;
			ResetSkins(); _skinOn = _worldSkin = false;
			_init = false;
		}
	}
}
