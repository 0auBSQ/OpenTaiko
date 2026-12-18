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
			uniform float uTime, uShadowOn;
			uniform vec3 uProjection, uCam, uR, uU, uF;
			uniform mat4 uLightVP;
			out vec4 frag;
			float linearDepth(vec2 uv){
			    float d = textureLod(uDepth,uv,0.).r;
			    return uProjection.y/(2.*d-1.-uProjection.x);
			}
			vec3 viewPosition(vec2 uv){
			    return vec3((uv-.5)*uSceneRes*vec2(1.,-1.)/uProjection.z,1.)*linearDepth(uv);
			}
			vec3 viewNormal(vec2 uv){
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
		}

		private readonly record struct Pass(Lua3DScene.PostEffect Effect, uint Program);
		private readonly List<Pass> _opaquePasses = new(), _finalPasses = new();
		private readonly Dictionary<(string Name, string Source), uint> _passPrograms = new();
		private readonly List<PassTarget> _targets = new();
		private int _postRevision = -1, _targetWidth, _targetHeight;
		private bool _postShadows;
		private bool HasOpaque => _opaquePasses.Count != 0;
		private bool NeedsDepth => HasOpaque || _finalPasses.Count != 0;

		private void PrepareEffects(Lua3DScene s) {
			if (_targetWidth != s._w || _targetHeight != s._h) {
				ReleaseTargets();
				_targetWidth = s._w; _targetHeight = s._h;
			}
			if (_postRevision == s._postRevision) return;
			_postRevision = s._postRevision;
			_opaquePasses.Clear();
			_finalPasses.Clear();
			foreach (var (key, program) in _passPrograms) {
				if (s._effects.Exists(p => p.Name == key.Name && p.Source == key.Source)) continue;
				if (program != 0) Gl.DeleteProgram(program);
				_passPrograms.Remove(key);
				_locations.Clear();
			}
			foreach (var p in s._effects) {
				if (!p.Enabled) continue;
				var key = (p.Name, p.Source);
				if (!_passPrograms.TryGetValue(key, out uint program)) {
					try {
						_counts.Compiles++;
						long start = Stopwatch.GetTimestamp();
						string src = p.Source.Contains("#version") ? p.Source : PassPrelude + "#line 1\n" + p.Source;
						program = ShaderHelper.CreateShaderProgramFromSource(Ascii(VSPOST), Ascii(src));
						Trace.TraceInformation($"post {p.Name} linked in {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F2} ms");
					} catch (Exception e) {
						LastShaderError = $"post '{p.Name}' skipped: {e.Message}";
						Trace.TraceError(LastShaderError);
					}
					_passPrograms.Add(key, program);
				}
				if (program != 0) (p.Opaque ? _opaquePasses : _finalPasses).Add(new(p, program));
			}
			ReleaseTargets();
		}

		private void ReleaseTargets() {
			foreach (var t in _targets) {
				Gl.DeleteFramebuffer(t.Fbo);
				Gl.DeleteTexture(t.Texture);
			}
			_targets.Clear();
		}

		private void ReleaseEffects() {
			ReleaseTargets();
			foreach (uint program in _passPrograms.Values) if (program != 0) Gl.DeleteProgram(program);
			_passPrograms.Clear();
			_postRevision = -1;
			ResetStyles(null);
		}

		private unsafe PassTarget Intermediate(uint source, int w, int h) {
			foreach (var existing in _targets)
				if (existing.Fbo != source && existing.Width == w && existing.Height == h) return existing;
			var t = new PassTarget { Texture = Gl.GenTexture(), Fbo = Gl.GenFramebuffer(), Width = w, Height = h };
			_targets.Add(t);
			BindTexture(t.Texture);
			Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)InternalFormat.Rgba8, (uint)w, (uint)h, 0, PixelFormat.Rgba, PixelType.UnsignedByte, (void*)0);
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

		private void RunEffects(Lua3DScene s, List<Pass> passes) {
			GlPass.FullScreen(Gl);
			Gl.BindVertexArray(_vaoPost);
			Gl.ActiveTexture(TextureUnit.Texture0);
			uint scene = _frameInTemp ? _fxaaTex : s._canvas.Pointer;
			uint previous = scene, from = _frameInTemp ? _fxaaFbo : _fbo;
			uint output = _frameInTemp ? _fbo : _fxaaFbo;
			int pw = s._w, ph = s._h;
			bool restoreShadow = false, restoreGrid = false;
			DepthAB(s, out float a, out float b);
			// depth is shared by both full-size targets
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, output);
			Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, TextureTarget.Texture2D, 0, 0);
			for (int i = 0; i < passes.Count; i++) {
				var (p, program) = passes[i];
				int w = Math.Max(1, (int)Math.Round(s._w * p.Scale)), h = Math.Max(1, (int)Math.Round(s._h * p.Scale));
				var target = i == passes.Count - 1 && w == s._w && h == s._h ? null : Intermediate(from, w, h);
				uint dest = target?.Fbo ?? output;
				if (p.Blend != "replace") {
					CopyColor(from, pw, ph, dest, w, h);
					Gl.Enable(EnableCap.Blend);
					Gl.BlendEquation(BlendEquationModeEXT.FuncAdd);
					if (p.Blend == "alpha") GlPass.BlendOver(Gl);
					else if (p.Blend == "add") GlPass.BlendAdd(Gl);
					else Gl.BlendFuncSeparate(BlendingFactor.DstColor, BlendingFactor.Zero, BlendingFactor.Zero, BlendingFactor.One);
				}
				GlPass.Target(Gl, dest, w, h);
				UseProgram(program);
				int L(string name) => Location(program, name);
				Gl.Uniform2(L("uRes"), (float)w, (float)h);
				Gl.Uniform2(L("uSceneRes"), (float)s._w, (float)s._h);
				Gl.Uniform3(L("uProjection"), a, b, (float)s._scale);
				Gl.Uniform1(L("uTime"), (float)s._shaderTime);
				Gl.Uniform3(L("uCam"), (float)s._camX, (float)s._camY, (float)s._camZ);
				Gl.Uniform3(L("uR"), (float)s._Rx, (float)s._Ry, (float)s._Rz);
				Gl.Uniform3(L("uU"), (float)s._Ux, (float)s._Uy, (float)s._Uz);
				Gl.Uniform3(L("uF"), (float)s._Fx, (float)s._Fy, (float)s._Fz);
				Gl.Uniform1(L("uShadowOn"), _postShadows ? 1f : 0f);
				Gl.UniformMatrix4(L("uLightVP"), 1, false, (ReadOnlySpan<float>)_lightVP);
				// extra samplers may borrow the world units until the chain ends
				int lastUnit = 3 + p.Inputs.Textures.Count;
				if (lastUnit >= UNIT_SHADOW_CMP && _shadowCmpBound) {
					UnbindShadowCmp();
					restoreShadow = true;
				}
				if (lastUnit >= UNIT_LIGHT_GRID && _lgOn) restoreGrid = true;
				BindInputs(s, program, p.Inputs, 4);
				void Sample(string name, int unit, uint texture, uint sampler) {
					int loc = L(name);
					if (loc < 0) return;
					Gl.Uniform1(loc, unit);
					Gl.ActiveTexture(TextureUnit.Texture0 + unit);
					Gl.BindSampler((uint)unit, sampler);
					BindTexture(texture);
				}
				Sample("uTex", 0, previous, pw == w && ph == h ? _dioramaSampler : _postLinSampler);
				Sample("uScene", 1, scene, _dioramaSampler);
				Sample("uDepth", 2, _sceneDepth, _dioramaSampler);
				Sample("uShadow", 3, _postShadows ? _shadowTex : 0, _dioramaSampler);
				Triangles(ref _counts.Post, 0, 3);
				Gl.Disable(EnableCap.Blend);
				for (int unit = lastUnit; unit >= 0; unit--) {
					Gl.ActiveTexture(TextureUnit.Texture0 + unit);
					if (unit <= 3) Gl.BindSampler((uint)unit, 0);
					BindTexture(0);
				}
				from = dest; pw = w; ph = h;
				previous = target?.Texture ?? 0;
			}
			if (from != output) CopyColor(from, pw, ph, output, s._w, s._h);
			GlPass.Target(Gl, output, s._w, s._h);
			AttachDepth();
			_frameInTemp = !_frameInTemp;
			if (passes == _finalPasses) return;
			GlPass.DepthTested(Gl);
			GlPass.Opaque(Gl);
			UseProgram(WorldProg);
			Gl.BindVertexArray(_vao);
			if (_worldShadow) { Gl.ActiveTexture(TextureUnit.Texture1); BindTexture(_shadowTex); Gl.ActiveTexture(TextureUnit.Texture0); }
			if (restoreShadow) BindShadowCmp();
			if (restoreGrid) {
				Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_LIGHT_GRID);
				BindTexture(_lgTex);
				Gl.ActiveTexture(TextureUnit.Texture0);
			}
			BindStyle(s, WorldProg);
		}
	}
}
