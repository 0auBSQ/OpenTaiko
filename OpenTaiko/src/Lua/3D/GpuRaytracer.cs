using System;
using System.Collections.Generic;
using System.Diagnostics;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	/// <summary>
	/// Path tracer for <see cref="Lua3DScene"/> on GLES 3.1 compute shaders, same integrator as <see cref="Raytracer"/>.
	/// </summary>
	internal sealed partial class GpuRaytracer : IRenderer {
		private GL Gl => Game.Gl;

		/// <summary>Samples per pixel after which a still view stops tracing and only presents.</summary>
		internal const int MaxSamples = Raytracer.MaxSamples;
		// floats per texture slot: x, y, w, h, cut mode, normal-map slot, page, 1 = linear + 2 * smaller copies
		internal const int RECT = 8;
		// floats per emissive sphere: centre, radius, emission, unused(1)
		private const int GLOW = 8;
		private const int FirstPaths = 1 << 15;       // per dispatch until the cost is known

		private uint _vaoPresent;
		private uint _fbo;
		private readonly uint[] _sums = new uint[4];  // r32f: red, green and blue sums, and the samples in them
		private int _aw, _ah;

		private readonly RtScene _rt = new() { NoGeo = true, Wait = false };
		private uint _topSsbo, _raysSsbo;             // the last: rays traced so far, by type
		private int _topCap;                         // floats
		private float[] _aux = new float[1];         // [materials][lights][rects][emissive spheres][emissive triangles], in front of RtScene.Top
		private int _auxLen = -1, _lightOff, _rectOff, _nRect, _glowOff, _numGlow, _triGlowOff;

		private int _lastRevision = -1, _w, _h, _samples, _band, _step = 1, _blocks = 1;   // _blocks: the step of the last pass after a reset
		private bool _reset = true, _linear;
		private double _budget = 9.0;   // ms of GPU time per frame

		// programs failed to build: CPU path tracer
		private bool _broken;
		private Raytracer? _cpuFallback;

		private string _status = "GPU compute (initialising)";
		/// <summary>Human-readable backend state for an on-screen readout: "GPU compute …", "preparing ray tracing …" or
		/// "CPU fallback: …".</summary>
		public string Status {
			get {
				if (_status != "") return _status;
				double all = (double)_w * _h, each = _perPath * all;
				return (_perPath < 0 ? "GPU compute: measuring" : _target >= all ? $"GPU compute: {each:F2} ms/spp → {Math.Clamp((int)(_target / all), 1, MaxSpp)} spp/fr"
					: $"GPU compute: {each:F2} ms/spp → 1 spp per {Math.Ceiling(all / _target)} frames") + $" ({_rt.NumTri} tris, {_rt.NumPrim} prims)";
			}
		}

		/// <summary>Samples-per-pixel accumulated since the last reset (drives the convergence readout).</summary>
		public int SampleCount => _broken ? (_cpuFallback?.SampleCount ?? 0) : _samples;
		public string Name => "GPU path tracer";
		public bool DrawsOrtho => true;
		public string Mode => "raytrace";
		public string TracerStatus(string fallbackNote) => Status;

		public void Invalidate() {
			_lastRevision = -1; _samples = 0; _band = 0; _reset = true;
			_previewed = false;
			ForgetCost(); FreeTimers();
			_cpuFallback?.Invalidate();
			FreeFrameTargets();
			Drop(ref _topSsbo); Drop(ref _raysSsbo);
			FreeTables(); DropSheets();
			_topCap = 0; _auxLen = -1; _traced = false;
			if (_pageTex != 0) { Gl.DeleteTexture(_pageTex); _pageTex = 0; }
			_spots = Array.Empty<Spot>();
			_rt.MarkAllChanged();   // every array goes up again
		}
		private void Drop(ref uint buffer) { if (buffer != 0) { Gl.DeleteBuffer(buffer); buffer = 0; } }
		private void FreeFrameTargets() {
			for (int i = 0; i < 4; i++) if (_sums[i] != 0) { Gl.DeleteTexture(_sums[i]); _sums[i] = 0; }
			if (_fbo != 0) { Gl.DeleteFramebuffer(_fbo); _fbo = 0; }
			_aw = _ah = 0;
		}

		public void Dispose() {
			Invalidate();
			if (_vaoPresent != 0) { Gl.DeleteVertexArray(_vaoPresent); _vaoPresent = 0; }
		}

		private bool _logged;
		public unsafe void Render(Lua3DScene s) {
			if (!_logged) { _logged = true; Trace.TraceInformation("GpuRaytracer ACTIVE (GLES 3.1 compute path tracer)"); }
			if (!_broken) {
				try {
					if (!Prepare(s)) { Preview(s); return; }
				} catch (Exception e) { Broken(e); }
			}
			if (_broken) {
				if (_previewed) { _previewed = false; s.EndPreview(); }
				s._gpuOwnsCanvas = false; (_cpuFallback ??= new Raytracer()).Render(s); return;
			}

			// the caller's GL state, put back after the frame; the buffer and image bindings of the trace are released
			Span<int> vp = stackalloc int[4];
			Gl.GetInteger(GLEnum.Viewport, vp);
			uint prevFbo = (uint)Gl.GetInteger(GLEnum.FramebufferBinding);
			uint prevProg = (uint)Gl.GetInteger(GLEnum.CurrentProgram);
			uint prevVao = (uint)Gl.GetInteger(GLEnum.VertexArrayBinding);
			int prevUnit = Gl.GetInteger(GLEnum.ActiveTexture);
			Span<uint> prevTex = stackalloc uint[Units];
			for (int i = Units - 1; i >= 0; i--) { Gl.ActiveTexture(TextureUnit.Texture0 + i); prevTex[i] = (uint)Gl.GetInteger(GLEnum.TextureBinding2D); }
			uint prevArray = (uint)Gl.GetInteger(GLEnum.TextureBinding2DArray);   // of unit 0
			bool blend = Gl.IsEnabled(EnableCap.Blend), depthTest = Gl.IsEnabled(EnableCap.DepthTest);
			bool cull = Gl.IsEnabled(EnableCap.CullFace), scissor = Gl.IsEnabled(EnableCap.ScissorTest);
			bool depthMask = Gl.GetBoolean(GLEnum.DepthWritemask);
			Gl.Disable(EnableCap.ScissorTest);   // a UI clip is in screen space: it must not cut the present pass
			try { TraceFrame(s); }
			finally {
				Gl.BindFramebuffer(FramebufferTarget.Framebuffer, prevFbo);
				Gl.Viewport(vp[0], vp[1], (uint)vp[2], (uint)vp[3]);
				for (uint i = 0; i < 4; i++) {
					Gl.BindBufferBase(BufferTargetARB.ShaderStorageBuffer, i, 0);
					Gl.BindImageTexture(i, 0, 0, false, 0, GLEnum.ReadOnly, GLEnum.R32f);
				}
				Gl.BindBuffer(BufferTargetARB.ShaderStorageBuffer, 0);
				Gl.UseProgram(prevProg); Gl.BindVertexArray(prevVao);
				for (int i = Units - 1; i >= 0; i--) { Gl.ActiveTexture(TextureUnit.Texture0 + i); Gl.BindTexture(TextureTarget.Texture2D, prevTex[i]); }
				Gl.BindTexture(TextureTarget.Texture2DArray, prevArray);
				Gl.ActiveTexture((TextureUnit)prevUnit);
				SetCap(EnableCap.Blend, blend); SetCap(EnableCap.DepthTest, depthTest);
				SetCap(EnableCap.CullFace, cull); SetCap(EnableCap.ScissorTest, scissor);
				Gl.DepthMask(depthMask);
			}
			s._gpuOwnsCanvas = true;   // Upload() will skip the (stale) CPU buffer
		}
		private void SetCap(EnableCap cap, bool on) { if (on) Gl.Enable(cap); else Gl.Disable(cap); }

		// the scene snapshot (CPU side) and its programs; false while they build
		private bool Prepare(Lua3DScene s) {
			_budget = s._rtBudget;
			bool resize = _w != s._w || _h != s._h;
			if (resize) { _w = s._w; _h = s._h; }
			bool linear = (ColorOf(s) & 2) != 0;
			if (resize || s._rtRevision != _lastRevision || linear != _linear || _rt.TreesReady) {
				if (_previewed) { _previewed = false; s.EndPreview(); }   // pixels and geometry the rasterizer let go of
				_lastRevision = s._rtRevision;
				int tris = _rt.NumTri, prims = _rt.NumPrim, lights = _rt.NumLight;
				_linear = linear;
				_rt.Update(s, linear); _env.Update(s);
				// another scene: its cost is unknown
				if (Far(tris, _rt.NumTri) || Far(prims, _rt.NumPrim) || Far(lights, _rt.NumLight)) ForgetCost();
				_reset = true; _samples = 0; _band = 0; _fresh = _frame + 1;
				PlaceTrees();
				if (ReadShapes(s)) _ready = 0;
			}
			bool done = Programs(s);
			if (!_traced && _rt.Building) return false;   // later ones show up when they are done
			_traced |= done;
			return done;
		}
		private bool _traced;
		private bool Programs(Lua3DScene s) {
			try { return BuildPrograms(s); }
			catch (Exception e) when (DropShapes(e)) { return BuildPrograms(s); }
		}
		private static bool Far(int a, int b) => a > 2 * b + 8 || b > 2 * a + 8;

		// the frame's samples into the sums, then the present pass into the canvas texture
		private void TraceFrame(Lua3DScene s) {
			EnsureSums();   // a new size restarts the accumulation
			EnsureRays();
			UploadScene();
			PollTimers();
			if (s._rtCostView) { if (_reset) CostView(s); }
			else if (_reset || _samples < MaxSamples) TraceSamples(s);
			Present(s);
		}

		private void TraceSamples(Lua3DScene s) {
			// moving: 1 sample per pixel or per block of 4, 16, 64 pixels
			// still: as many samples as fit, or row bands
			double all = (double)_w * _h;
			int spp = 1, y0 = 0, y1 = _h;
			if (_reset) _blocks = _step = _target >= all ? 1 : _target >= all / 8 ? 2 : _target >= all / 32 ? 4 : 8;
			else {
				_step = 1;
				if (_band > 0 || _target < all) {
					y0 = _band;
					y1 = Math.Min(_h, y0 + Math.Max(8, (int)Math.Min(_target / _w, _h) / 8 * 8));
				} else if (Known) spp = Math.Clamp((int)(_target / all), 1, Math.Min(MaxSpp, MaxSamples - _samples));
			}
			BeginTiming();
			long paths = TraceRows(s, y0, y1, spp);
			EndTiming(paths);
			if (_step > 1) { }   // no full pass yet
			else if (y1 < _h) _band = y1;
			else { _samples += spp; _band = 0; }
			_reset = false;
			_status = "";
		}

		// spp samples in every _step-th pixel of rows y0..y1; returns the paths started
		private long TraceRows(Lua3DScene s, int y0, int y1, int spp) {
			int gw = (_w + _step - 1) / _step, tilesX = (gw + 7) / 8, row = tilesX * 64;   // row: paths in a row of tiles
			double most = Known && _perPath > 0 ? DispatchMs / _perPath : FirstPaths;
			long paths = 0;
			SetUniforms(s, tilesX);
			uint p = _prog[Rays];
			Gl.UseProgram(p);
			for (int y = y0; y < y1;) {
				int left = (y1 - y + 8 * _step - 1) / (8 * _step), rows = (int)Math.Clamp(most / row, 1, Math.Min(left, Math.Max(1, 65535 / tilesX))), pix = rows * row;   // 65535: groups in one dispatch
				int per = (int)Math.Clamp(most / pix, 1, spp);
				Gl.Uniform1(U(p, "uRowOff"), y); Gl.Uniform1(U(p, "uPix"), pix);
				for (int n = 0; n < spp; n += per) {
					Gl.Uniform1(U(p, "uSPP"), Math.Min(per, spp - n));
					Gl.DispatchCompute((uint)(pix / 64), 1, 1);
					Gl.MemoryBarrier((uint)(MemoryBarrierMask.ShaderImageAccessBarrierBit | MemoryBarrierMask.TextureFetchBarrierBit));
					Gl.Flush();   // each one reaches the GPU on its own
				}
				paths += (long)gw * Math.Min(rows * 8, (y1 - y + _step - 1) / _step) * spp;
				y += rows * 8 * _step;
			}
			return paths;
		}

		private void SetUniforms(Lua3DScene s, int tilesX) {
			foreach (int job in _jobs) {
				if (job == Show) continue;
				uint p = _prog[job];
				Gl.UseProgram(p);
				Gl.Uniform1(U(p, "uW"), _w); Gl.Uniform1(U(p, "uH"), _h); Gl.Uniform1(U(p, "uStep"), _step); Gl.Uniform1(U(p, "uTilesX"), tilesX);
				Gl.Uniform1(U(p, "uMaxD"), s._rtBounces); Gl.Uniform1(U(p, "uReset"), _reset ? 1 : 0);
				Gl.Uniform1(U(p, "uAtlas"), 0); SetTables(p); SetSheets(p);
				Gl.Uniform1(U(p, "uPrimOff"), _auxLen / 4); Gl.Uniform1(U(p, "uInstOff"), (_auxLen + _rt.InstOff) / 4);
				Gl.Uniform1(U(p, "uNumPrim"), _rt.NumPrim); Gl.Uniform1(U(p, "uNumMat"), _rt.NumMat); Gl.Uniform1(U(p, "uNumLight"), _rt.NumLight);
				Gl.Uniform1(U(p, "uNumRect"), _nRect); Gl.Uniform1(U(p, "uNumGlow"), _numGlow); Gl.Uniform1(U(p, "uGlowOff"), _glowOff / 4); Gl.Uniform1(U(p, "uLightOff"), _lightOff / 4); Gl.Uniform1(U(p, "uRectOff"), _rectOff / 4);
				Gl.Uniform1(U(p, "uTriGlowOff"), _triGlowOff / 4); Gl.Uniform1(U(p, "uNumTriGlow"), _rt.NumGlow);
				if (job == Rays) {
					Gl.Uniform3(U(p, "uSkyB"), (float)s._skyBR, (float)s._skyBG, (float)s._skyBB);
					Gl.Uniform3(U(p, "uSkyT"), (float)s._skyTR, (float)s._skyTG, (float)s._skyTB);
					Gl.Uniform1(U(p, "uSkyStrength"), (float)s._skyStrength);
					Gl.Uniform3(U(p, "uAmb"), (float)s._ambR, (float)s._ambG, (float)s._ambB);
				}
				Gl.Uniform1(U(p, "uOne"), s._rtOneLight ? 1 : 0);
				Gl.Uniform3(U(p, "uEye"), (float)s._camX, (float)s._camY, (float)s._camZ);
				Gl.Uniform3(U(p, "uR"), (float)s._Rx, (float)s._Ry, (float)s._Rz);
				Gl.Uniform3(U(p, "uU"), (float)s._Ux, (float)s._Uy, (float)s._Uz);
				Gl.Uniform3(U(p, "uF"), (float)s._Fx, (float)s._Fy, (float)s._Fz);
				Gl.Uniform1(U(p, "uScale"), (float)s._scale); Gl.Uniform1(U(p, "uOrtho"), s._orthoHeight > 0 ? 1 : 0);
				Gl.Uniform3(U(p, "uSunDir"), (float)s._sunX, (float)s._sunY, (float)s._sunZ);
				Gl.Uniform3(U(p, "uSunCol"), (float)s._sunR, (float)s._sunG, (float)s._sunB);
			}
			Gl.BindBufferBase(BufferTargetARB.ShaderStorageBuffer, 1, _topSsbo);
			Gl.BindBufferBase(BufferTargetARB.ShaderStorageBuffer, 2, _raysSsbo);
			BindTables(); BindSheets();
			for (uint i = 0; i < 4; i++) Gl.BindImageTexture(i, _sums[i], 0, false, 0, GLEnum.ReadWrite, GLEnum.R32f);
		}

		// box and triangle tests per pixel
		private void CostView(Lua3DScene s) {
			_blocks = _step = 1;
			int tilesX = (_w + 7) / 8, rows = 0;
			SetUniforms(s, tilesX);
			uint p = _prog[Cost];
			Gl.UseProgram(p);
			for (int y = 0; y < _h; y += rows * 8) {
				rows = Math.Min(16, (_h - y + 7) / 8);
				Gl.Uniform1(U(p, "uRowOff"), y); Gl.Uniform1(U(p, "uPix"), rows * tilesX * 64);
				Gl.DispatchCompute((uint)(rows * tilesX), 1, 1);
				Gl.Flush();
			}
			Gl.MemoryBarrier((uint)MemoryBarrierMask.TextureFetchBarrierBit);
			_samples = 1; _band = 0; _reset = false;
			_status = $"BVH cost view ({_rt.NumTri} tris, {_rt.NumPrim} prims)";
		}

		// ── present: sums / samples → tone curve → canvas texture ───────────────────
		private void Present(Lua3DScene s) {
			if (_fbo == 0) _fbo = Gl.GenFramebuffer();
			if (_vaoPresent == 0) _vaoPresent = Gl.GenVertexArray();
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, _fbo);
			// attach every time: GL reuses texture numbers
			Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, s._canvas.Pointer, 0);
			Gl.Viewport(0, 0, (uint)s._w, (uint)s._h);
			Gl.Disable(EnableCap.DepthTest); Gl.DepthMask(false); Gl.Disable(EnableCap.Blend); Gl.Disable(EnableCap.CullFace);
			uint p = _prog[Show];
			Gl.UseProgram(p); Gl.BindVertexArray(_vaoPresent);
			string[] names = PresentInputs;
			for (int i = 0; i < 4; i++) {
				Gl.ActiveTexture(TextureUnit.Texture0 + i); Gl.BindTexture(TextureTarget.Texture2D, _sums[i]);
				Gl.Uniform1(U(p, names[i]), i);
			}
			Gl.Uniform1(U(p, "uStep"), _blocks); Gl.Uniform1(U(p, "uExposure"), s._rtCostView ? 1f : (float)s._exposure);
			Gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
		}
		private static readonly string[] PresentInputs = { "uSumR", "uSumG", "uSumB", "uSumN" };

		private void EnsureSums() {
			if (_sums[0] != 0 && _aw == _w && _ah == _h) return;
			for (int i = 0; i < 4; i++) {
				if (_sums[i] != 0) Gl.DeleteTexture(_sums[i]);
				uint t = _sums[i] = Gl.GenTexture();
				Gl.BindTexture(TextureTarget.Texture2D, t);
				Gl.TexStorage2D(TextureTarget.Texture2D, 1, SizedInternalFormat.R32f, (uint)_w, (uint)_h);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
			}
			_aw = _w; _ah = _h;
			_samples = 0; _band = 0; _reset = true;   // size changed → restart accumulation
		}

		private void EnsureRays() {
			if (_raysSsbo != 0) return;
			_raysSsbo = Gl.GenBuffer();
			Gl.BindBuffer(BufferTargetARB.ShaderStorageBuffer, _raysSsbo);
			Gl.BufferData<uint>(BufferTargetARB.ShaderStorageBuffer, stackalloc uint[4] { 0, 0, 0, 0 }, BufferUsageARB.DynamicCopy);
		}
	}
}
