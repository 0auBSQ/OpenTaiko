using System;
using System.Diagnostics;
using System.Text.RegularExpressions;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// Multisampled target of the world pass, and the "sharp" upscale.
	internal sealed partial class GpuRasterizer {
		private sealed class SampleTarget {
			internal uint Fbo, Color, Depth;
			internal InternalFormat Format;
			internal int Samples, Used;   // Used: last frame drawn into it
			internal bool Checked;        // a resolve went through
		}
		private int _samples;   // of the running pass, 0 without msaa

		// ── sample counts, asked once per context: bit 2 and bit 4 ──
		private static GL? s_samplesGl;
		private static int s_ms8, s_ms16, s_ms11;
		private void AskSamples() {
			if (s_samplesGl == Gl) return;
			s_samplesGl = Gl;
			while (Gl.GetError() != GLEnum.NoError) { }
			int Counts(InternalFormat format) {
				Span<int> n = stackalloc int[1], list = stackalloc int[16];
				Gl.GetInternalformat(GLEnum.Renderbuffer, (GLEnum)format, GLEnum.NumSampleCounts, 1, n);
				int count = Math.Clamp(n[0], 0, 16), bits = 0;
				if (Gl.GetError() != GLEnum.NoError || count == 0) return 0;
				Gl.GetInternalformat(GLEnum.Renderbuffer, (GLEnum)format, GLEnum.Samples, (uint)count, list);
				if (Gl.GetError() != GLEnum.NoError) return 0;
				foreach (int c in list[..count]) if (c is 2 or 4) bits |= c;
				return bits;
			}
			int depth = Counts(InternalFormat.DepthComponent24);
			s_ms8 = depth & Counts(InternalFormat.Rgba8);
			s_ms16 = depth & Counts(InternalFormat.Rgba16f);
			s_ms11 = depth & Counts(InternalFormat.R11fG11fB10f);
			Trace.TraceInformation($"Multisampling: RGBA8 {s_ms8}, RGBA16F {s_ms16}, R11F {s_ms11}");
		}

		// passes that need one depth per pixel, or run inside the world pass
		private static readonly Regex s_readsDepth = new(@"\b(uDepth|linearDepth|viewPosition|viewNormal|worldPosition)\b", RegexOptions.CultureInvariant);
		private int _samplesRev = -1;
		private bool _samplesRefused;

		/// <summary>Samples per pixel SetAntialias gets for the scene now, 0 when it cannot have any.</summary>
		internal int SamplesFor(Lua3DScene s) {
			if (_samplesRev != s._postRevision) {
				_samplesRev = s._postRevision;
				_samplesRefused = s._effects.Exists(p => p.Enabled && (p.Opaque || p.Reads.Exists(r => r.From == "depth") || s_readsDepth.IsMatch(p.Source)));
			}
			if (_samplesRefused || Gl == null || s.Joins || s._blur != null) return 0;
			AskSamples();
			int have = !SceneHdr(s) ? s_ms8 : s_packed ? s_ms16 & s_ms11 : s_ms16;
			return s._aaMode == 4 && (have & 4) != 0 ? 4 : have & 2;
		}

		internal bool TaaOk => Gl != null && HdrOk;

		// after the frame's targets are chosen, before anything is drawn
		private void EnsureSamples(Lua3DScene s) {
			_samples = 0;
			if (s._rttPass) return;
			var format = _hdr ? _size.Hdr!.Format : InternalFormat.Rgba8;
			while (s.Samples is > 0 and var n) {
				if (_size.Ms == null || _size.Ms.Format != format || _size.Ms.Samples != n) {
					FreeSamples(_size);
					_size.Ms = MakeSamples(format, n);
				}
				Gl.BindFramebuffer(FramebufferTarget.Framebuffer, _size.Ms.Fbo);
				if (_size.Ms.Checked || Gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer) == GLEnum.FramebufferComplete) {
					_samples = _counts.Samples = n;
					_size.Ms.Used = _frame;
					break;
				}
				NoSamples(format, n, "target is not complete");
			}
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, _size.Fbo);
		}
		private void NoSamples(InternalFormat format, int n, string why) {
			Trace.TraceWarning($"{n} samples of {format} at {_size.W} x {_size.H}: {why}");
			if (format == InternalFormat.Rgba16f) s_ms16 &= ~n;
			else if (format == InternalFormat.R11fG11fB10f) s_ms11 &= ~n;
			else s_ms8 &= ~n;
			FreeSamples(_size);
		}
		private SampleTarget MakeSamples(InternalFormat format, int n) {
			var t = new SampleTarget { Fbo = Gl.GenFramebuffer(), Color = Gl.GenRenderbuffer(), Depth = Gl.GenRenderbuffer(), Format = format, Samples = n };
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, t.Fbo);
			void Attach(uint buffer, InternalFormat kind, FramebufferAttachment at) {
				Gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, buffer);
				Gl.RenderbufferStorageMultisample(RenderbufferTarget.Renderbuffer, (uint)n, kind, (uint)_size.W, (uint)_size.H);
				Gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, at, RenderbufferTarget.Renderbuffer, buffer);
				_counts.Targets++;
			}
			Attach(t.Color, format, FramebufferAttachment.ColorAttachment0);
			Attach(t.Depth, InternalFormat.DepthComponent24, FramebufferAttachment.DepthAttachment);
			return t;
		}
		private void FreeSamples(SizeTargets size) {
			if (size.Ms is not { } t) return;
			Gl.DeleteFramebuffer(t.Fbo);
			Gl.DeleteRenderbuffer(t.Color);
			Gl.DeleteRenderbuffer(t.Depth);
			size.Ms = null;
		}
		private void PruneSamples() {
			foreach (var size in _sizes) if (size.Ms != null && _frame - size.Ms.Used > Lua3DScene.SpareFrames) FreeSamples(size);
		}
		private static long BytesOf(SampleTarget? t, SizeTargets size) => t == null ? 0 : (4L + Layout(t.Format).Bytes) * t.Samples * size.W * size.H;

		// brighter values would leave a hard edge after the resolve; white stays in reach of the least automatic exposure
		private float HdrMax => _samples == 0 || !_hdr ? HDR_MAX
			: (float)Math.Min(HDR_MAX, (CurveOf(_scene!) == 0 ? 2 : 4) / Math.Max(_scene!._autoExposure ? _scene._autoMin : _scene._exposure, 1e-3));

		// the canvas under a display frame. covered: the sky fills it
		private void SampleBackground(Lua3DScene s, bool covered) {
			GlPass.Target(Gl, _size.Ms!.Fbo, s._w, s._h);
			if (covered) { GlPass.ClearColorDepth(Gl, 0, 0, 0); return; }
			if (s._canvas.Flat is { } c) {
				Gl.ClearColor((c & 255) / 255f, (c >> 8 & 255) / 255f, (c >> 16 & 255) / 255f, (c >> 24) / 255f);
				Gl.DepthMask(true);
				Gl.Clear((uint)(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit));
				return;
			}
			// a blit cannot write a multisampled target
			EnsurePost();
			GlPass.FullScreen(Gl);
			UseProgram(_progPost);
			Uniform1(_postTex, 0); Uniform2(_postRes, (float)s._w, (float)s._h); Uniform1(_postMode, 0);
			UseVao(_vaoPost);
			BindOn(0, s._canvas.Pointer, _dioramaSampler);
			Triangles(ref _counts.Post, 0, 3);
			BindOn(0, 0, 0);
			GlPass.ClearDepth(Gl);
		}

		// into the target the frame goes on in, left bound
		private unsafe void ResolveSamples(Lua3DScene s, bool depth) {
			var t = _size.Ms!;
			uint to = _hdr ? _size.Hdr!.Fbo : _frameInTemp ? _size.TempFbo : _size.Fbo;
			if (!t.Checked) while (Gl.GetError() != GLEnum.NoError) { }
			Gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, t.Fbo);
			Gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer, to);
			var mask = ClearBufferMask.ColorBufferBit | (depth ? ClearBufferMask.DepthBufferBit : 0);
			Gl.BlitFramebuffer(0, 0, s._w, s._h, 0, 0, s._w, s._h, (uint)mask, GLEnum.Nearest);
			var gone = stackalloc InvalidateFramebufferAttachment[] { InvalidateFramebufferAttachment.ColorAttachment0, InvalidateFramebufferAttachment.DepthAttachment };
			if (!t.Checked) {
				var error = Gl.GetError();
				t.Checked = error == GLEnum.NoError;
				if (!t.Checked) NoSamples(t.Format, t.Samples, "resolve gives " + error);
			}
			if (t.Checked) Gl.InvalidateFramebuffer(FramebufferTarget.ReadFramebuffer, 2, gone);
			GlPass.Target(Gl, to, s._w, s._h);
		}

		// ── "sharp" upscale of the finished canvas into the full size one ──
		private uint _progUp, _shownFbo;
		private int _upSrc, _upSize, _upOut, _upSharp;
		private static string UpscaleSource => ShaderSources.Full("upscale.frag");
		private void BindShown(LuaCanvas shown) {
			if (_shownFbo == 0) _shownFbo = Gl.GenFramebuffer();
			GlPass.Target(Gl, _shownFbo, shown._w, shown._h);
			Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, shown.Pointer, 0);
		}
		private void Upscale(Lua3DScene s) {
			if (UpscaleJoined(s)) return;
			if (_progUp == 0) {
				_progUp = CachedProg(Ascii(VSPOST), UpscaleSource);
				_upSrc = Gl.GetUniformLocation(_progUp, "uTex"); _upSize = Gl.GetUniformLocation(_progUp, "uSize");
				_upOut = Gl.GetUniformLocation(_progUp, "uRes"); _upSharp = Gl.GetUniformLocation(_progUp, "uSharp");
			}
			var shown = s._shown!;
			GlPass.FullScreen(Gl);
			BindShown(shown);
			UseProgram(_progUp);
			Uniform1(_upSrc, 0); Uniform2(_upSize, (float)s._w, (float)s._h); Uniform2(_upOut, (float)shown._w, (float)shown._h);
			Uniform1(_upSharp, (float)s._sharpness);
			UseVao(_vaoPost);
			BindOn(0, s._canvas.Pointer, _postLinSampler);
			Triangles(ref _counts.Post, 0, 3);
			BindOn(0, 0, 0);
			s._shownReady = true;
		}
		internal void DropShown() {
			if (_shownFbo != 0) Gl.DeleteFramebuffer(_shownFbo);
			_shownFbo = 0;
			FreeUp();
		}
	}
}
