using System;
using System.Collections.Generic;
using System.Diagnostics;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	internal sealed partial class GpuRasterizer {
		internal const string PassPrelude = """
			#version 300 es
			precision highp float;
			uniform highp sampler2D uScene, uTex, uDepth, uShadow;
			uniform vec2 uRes, uSceneRes;
			uniform float uTime, uShadowOn, uHistory, uOrtho;
			uniform vec3 uProjection, uCam, uR, uU, uF;
			uniform mat4 uLightVP;
			out vec4 frag;
			float linearDepth(vec2 uv){
			    float d = textureLod(uDepth,uv,0.).r;
			    return uOrtho>.5 ? (2.*d-1.-uProjection.y)/uProjection.x : uProjection.y/(2.*d-1.-uProjection.x);
			}
			vec3 viewPosition(vec2 uv){
			    vec2 p = (uv-.5)*uSceneRes*vec2(1.,-1.)/uProjection.z;
			    float d = linearDepth(uv);
			    return uOrtho>.5 ? vec3(p,d) : vec3(p,1.)*d;
			}
			vec3 viewNormal(vec2 uv){
			    // other sizes: from texel to texel
			    if (uRes != uSceneRes) uv = (floor(uv*uSceneRes+.01)+.5)/uSceneRes;
			    vec2 dx = vec2(1./uSceneRes.x,0.), dy = vec2(0.,1./uSceneRes.y);
			    vec3 p = viewPosition(uv);
			    vec3 l = p-viewPosition(uv-dx), r = viewPosition(uv+dx)-p;
			    vec3 a = p-viewPosition(uv-dy), b = viewPosition(uv+dy)-p;
			    vec3 n = cross(abs(l.z)<abs(r.z)?l:r, abs(a.z)<abs(b.z)?a:b);
			    return dot(n,n)>0. ? normalize(n) : vec3(0.,0.,-1.);
			}
			vec3 worldPosition(vec2 uv){
			    vec3 p = viewPosition(uv);
			    return uCam + uR*p.x + uU*p.y + uF*p.z;
			}

			""";

		private sealed class PassTarget {
			internal uint Texture, Fbo;
			internal int Width, Height;
			internal InternalFormat Format, Asked;   // Asked: before a fallback, of MakeComplete
		}

		private readonly record struct Pass(Lua3DScene.PostEffect Effect, uint Program);
		private readonly List<Pass> _opaquePasses = new(), _linearPasses = new(), _finalPasses = new();   // linear: before the resolve
		private readonly Dictionary<(string Name, string Source, bool Limited), uint> _passPrograms = new();
		private int _postRevision = -1;
		private bool _passesLimited, _passesFloat;
		private bool _postShadows;
		private bool HasOpaque => _opaquePasses.Count != 0;
		private bool NeedsDepth => HasOpaque || _finalPasses.Count != 0 || _linearPasses.Count != 0 || _screen != 0;
		private bool Runs(Lua3DScene.PostEffect p) => _hdr || !p.Linear;
		// the last pass that writes the scene, -1 when all write targets
		private int LastInChain(List<Pass> passes) {
			for (int i = passes.Count - 1; i >= 0; i--) if (passes[i].Effect.Output == "" && Runs(passes[i].Effect)) return i;
			return -1;
		}
		private bool Chains(List<Pass> passes) => LastInChain(passes) >= 0;

		private void PrepareEffects(Lua3DScene s) {
			bool floats = s._linearPass && HdrOk;
			if (_postRevision == s._postRevision && _passesLimited == LimitPasses && _passesFloat == floats) return;
			_postRevision = s._postRevision; _passesLimited = LimitPasses; _passesFloat = floats;
			if (s._linearPass && !floats) Trace.TraceInformation("No float targets: passes in linear space are skipped");
			_opaquePasses.Clear();
			_linearPasses.Clear();
			_finalPasses.Clear();
			foreach (var (key, program) in _passPrograms) {
				if (s._effects.Exists(p => p.Name == key.Name && p.Source == key.Source)) continue;
				if (program != 0) Gl.DeleteProgram(program);
				_passPrograms.Remove(key);
				_locations.Clear();
			}
			foreach (var p in s._effects) {
				if (!p.Enabled || p.Linear && !floats) continue;
				var key = PassKey(p);
				if (!_passPrograms.TryGetValue(key, out uint program)) {
					try {
						long start = Stopwatch.GetTimestamp();
						program = OwnProgram(Ascii(VSPOST), PassSource(key.Source, key.Limited));
						Trace.TraceInformation($"post {p.Name} linked in {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F2} ms");
					} catch (Exception e) {
						LastShaderError = $"post '{p.Name}' skipped: {e.Message}";
						Trace.TraceError(LastShaderError);
					}
					_passPrograms.Add(key, program);
				}
				if (program != 0) (p.Opaque ? _opaquePasses : p.Linear ? _linearPasses : _finalPasses).Add(new(p, program));
			}
			ReleaseTargets();
		}

		// float targets do not cut what a pass writes into the scene
		private bool LimitPasses => (_color & 1) != 0;
		private (string Name, string Source, bool Limited) PassKey(Lua3DScene.PostEffect p) => (p.Name, p.Source, (p.Opaque || p.Linear) && p.Output == "" && LimitPasses);

		private void ReleaseTargets() {
			foreach (var size in _sizes) ReleaseTargets(size);
		}
		private void ReleaseTargets(SizeTargets size) {
			foreach (var t in size.Passes) FreeTarget(t);
			size.Passes.Clear();
		}
		private void FreeTarget(PassTarget t) {
			Gl.DeleteFramebuffer(t.Fbo);
			Gl.DeleteTexture(t.Texture);
		}

		private void ReleaseEffects() {
			ReleaseTargets();
			foreach (uint program in _passPrograms.Values) if (program != 0) Gl.DeleteProgram(program);
			_passPrograms.Clear();
			_postRevision = -1;
			ResetStyles(null);
		}

		private PassTarget Intermediate(uint source, int w, int h, InternalFormat format) {
			foreach (var existing in _size.Passes)
				if (existing.Fbo != source && existing.Width == w && existing.Height == h && existing.Format == format) return existing;
			var t = MakeTarget(w, h, format);
			_size.Passes.Add(t);
			return t;
		}
		// pixel format and type a colour target is made with, and its bytes per pixel
		private static (PixelFormat Layout, PixelType Type, int Bytes) Layout(InternalFormat format) => format switch {
			InternalFormat.Rgba16f => (PixelFormat.Rgba, PixelType.HalfFloat, 8),
			InternalFormat.R11fG11fB10f => (PixelFormat.Rgb, PixelType.HalfFloat, 4),
			InternalFormat.RG16f => (PixelFormat.RG, PixelType.HalfFloat, 4),
			InternalFormat.RG8 => (PixelFormat.RG, PixelType.UnsignedByte, 2),
			InternalFormat.R16f => (PixelFormat.Red, PixelType.HalfFloat, 2),
			InternalFormat.R8 => (PixelFormat.Red, PixelType.UnsignedByte, 1),
			_ => (PixelFormat.Rgba, PixelType.UnsignedByte, 4),
		};
		private static long BytesOf(PassTarget? t) => t == null ? 0 : (long)Layout(t.Format).Bytes * t.Width * t.Height;
		// left bound as the framebuffer
		private unsafe PassTarget MakeTarget(int w, int h, InternalFormat format) {
			var t = new PassTarget { Texture = Gl.GenTexture(), Fbo = Gl.GenFramebuffer(), Width = w, Height = h, Format = format };
			_counts.Targets++;
			BindTexture(t.Texture);
			var (layout, type, _) = Layout(format);
			Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)format, (uint)w, (uint)h, 0, layout, type, (void*)0);
			BindTexture(0);
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, t.Fbo);
			Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, t.Texture, 0);
			return t;
		}

		private void CopyColor(uint source, int sw, int sh, uint dest, int dw, int dh) {
			Gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, source);
			Gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer, dest);
			Gl.BlitFramebuffer(0, 0, sw, sh, 0, 0, dw, dh, (uint)ClearBufferMask.ColorBufferBit, GLEnum.Linear);
		}

		// a pass chain's two full-size targets: it reads A and ends in B. Depth: both have the scene's depth attached
		private readonly record struct EffectTargets(uint A, uint AFbo, uint B, uint BFbo, InternalFormat Format, bool Depth);
		private bool _restoreShadow, _restoreGrid;   // world units the passes borrowed

		// display passes on the canvas and the temp target
		private void RunFinal(Lua3DScene s) {
			uint canvas = s._canvas.Pointer;
			if (RunEffects(s, _finalPasses, FrameTargets(canvas))) _frameInTemp = !_frameInTemp;
		}
		private EffectTargets FrameTargets(uint canvas) => _frameInTemp ? new(_size.Temp, _size.TempFbo, canvas, _size.Fbo, InternalFormat.Rgba8, true)
			: new(canvas, _size.Fbo, _size.Temp, _size.TempFbo, InternalFormat.Rgba8, true);
		// inside the world pass, which goes on afterwards
		private void RunOpaque(Lua3DScene s) {
			_restoreShadow = _restoreGrid = false;
			if (_hdr) HdrGroups(s, _opaquePasses);
			else if (RunEffects(s, _opaquePasses, FrameTargets(s._canvas.Pointer))) _frameInTemp = !_frameInTemp;
			GlPass.DepthTested(Gl);
			GlPass.Opaque(Gl);
			UseProgram(WorldProg);
			UseVao(_vao);
			if (_worldShadow) { Gl.ActiveTexture(TextureUnit.Texture1); BindTexture(_shadowTex); Gl.ActiveTexture(TextureUnit.Texture0); }
			if (_restoreShadow) BindShadowCmp();
			if (_restoreGrid) {
				Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_LIGHT_GRID);
				BindTexture(_lgTex);
				Gl.ActiveTexture(TextureUnit.Texture0);
			}
			BindStyle(s, WorldProg);
		}

		// false: every pass wrote a target and the scene is still in A. The target with the scene is left bound
		private bool RunEffects(Lua3DScene s, List<Pass> passes, in EffectTargets io) {
			GlPass.FullScreen(Gl);
			UseVao(_vaoPost);
			Gl.ActiveTexture(TextureUnit.Texture0);
			uint scene = io.A, previous = scene, from = io.AFbo, output = io.BFbo;
			int pw = s._w, ph = s._h, last = LastInChain(passes);
			DepthAB(s, out float a, out float b);
			// depth is shared by both full-size targets
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, last >= 0 ? output : from);
			if (io.Depth && last >= 0) Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, TextureTarget.Texture2D, 0, 0);
			for (int i = 0; i < passes.Count; i++) {
				var (p, program) = passes[i];
				var named = p.Output == "" ? null : NamedOf(p.Output);
				if (!Runs(p) || named == null && p.Output != "") continue;
				bool blended = p.Blend != "replace";
				int w = named?.W ?? Math.Max(1, (int)Math.Round(s._w * p.Scale)), h = named?.H ?? Math.Max(1, (int)Math.Round(s._h * p.Scale));
				var target = named != null || i == last && w == s._w && h == s._h ? null : Intermediate(from, w, h, io.Format);
				uint dest = named != null ? WriteTo(named, blended, p.Linear) : target?.Fbo ?? output;
				if (blended) {
					if (named == null) CopyColor(from, pw, ph, dest, w, h);   // a named target keeps its content
					Gl.Enable(EnableCap.Blend);
					Gl.BlendEquation(BlendEquationModeEXT.FuncAdd);
					if (p.Blend == "alpha") GlPass.BlendOver(Gl);
					else if (p.Blend == "add") GlPass.BlendAdd(Gl);
					else Gl.BlendFuncSeparate(BlendingFactor.DstColor, BlendingFactor.Zero, BlendingFactor.Zero, BlendingFactor.One);
				}
				GlPass.Target(Gl, dest, w, h);
				UseProgram(program);
				int L(string name) => Location(program, name);
				Uniform2(L("uRes"), (float)w, (float)h);
				Uniform2(L("uSceneRes"), (float)s._w, (float)s._h);
				Uniform3(L("uProjection"), a, b, (float)s._scale);
				Uniform1(L("uOrtho"), s._orthoHeight > 0 ? 1f : 0f);
				Uniform1(L("uTime"), (float)s._shaderTime);
				Uniform3(L("uCam"), (float)s._camX, (float)s._camY, (float)s._camZ);
				Uniform3(L("uR"), (float)s._Rx, (float)s._Ry, (float)s._Rz);
				Uniform3(L("uU"), (float)s._Ux, (float)s._Uy, (float)s._Uz);
				Uniform3(L("uF"), (float)s._Fx, (float)s._Fy, (float)s._Fz);
				Uniform1(L("uShadowOn"), _postShadows ? 1f : 0f);
				UniformMatrix4(L("uLightVP"), 1, false, (ReadOnlySpan<float>)_lightVP);
				// extra samplers may borrow the world units until the chain ends
				int lastUnit = 3 + p.Reads.Count + p.Inputs.Textures.Count;
				if (lastUnit >= UNIT_SHADOW_CMP && _shadowCmpBound) {
					UnbindShadowCmp();
					_restoreShadow = true;
				}
				if (lastUnit >= UNIT_LIGHT_GRID && _lgOn) _restoreGrid = true;
				BindInputs(s, program, p.Inputs, 4 + p.Reads.Count);
				Uniform1(L("uHistory"), BindReads(program, p.Reads, scene) ? 1f : 0f);
				void Sample(string name, int unit, uint texture, uint sampler) {
					int loc = L(name);
					if (loc < 0) return;
					Uniform1(loc, unit);
					Gl.ActiveTexture(TextureUnit.Texture0 + unit);
					Gl.BindSampler((uint)unit, sampler);
					BindTexture(texture);
				}
				uint sun = _postShadows && L("uShadow") >= 0 ? SunMap() : 0;   // binds a new copy on the active unit
				Sample("uTex", 0, previous, pw == w && ph == h ? _dioramaSampler : _postLinSampler);
				Sample("uScene", 1, scene, _dioramaSampler);
				Sample("uDepth", 2, _size.Depth, _dioramaSampler);
				Sample("uShadow", 3, sun, _dioramaSampler);
				Triangles(ref _counts.Post, 0, 3);
				Gl.Disable(EnableCap.Blend);
				for (int unit = lastUnit; unit >= 0; unit--) {
					Gl.ActiveTexture(TextureUnit.Texture0 + unit);
					Gl.BindSampler((uint)unit, 0);
					BindTexture(0);
				}
				if (named != null) continue;
				from = dest; pw = w; ph = h;
				previous = target?.Texture ?? io.B;
			}
			if (last < 0) { GlPass.Target(Gl, io.AFbo, s._w, s._h); return false; }
			if (from != output) CopyColor(from, pw, ph, output, s._w, s._h);
			GlPass.Target(Gl, output, s._w, s._h);
			if (io.Depth) AttachDepth();
			return true;
		}
	}
}
