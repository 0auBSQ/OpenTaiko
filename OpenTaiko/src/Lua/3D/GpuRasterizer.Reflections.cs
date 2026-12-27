using System;
using System.Collections.Generic;
using System.Diagnostics;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// Off-screen reflection and portal targets.
	internal sealed partial class GpuRasterizer {
		// ── GPU off-screen reflection/portal render — replaces the CPU RenderView for mirrors/portals ──
		// Renders the scene from the camera CURRENTLY set on `s` (Lua3DScene.RenderView positions it) into a
		// dedicated rgba8 colour texture sized rw×rh, then registers that texture as texId's GL texture so the
		// mirror/portal surface (uMode 3) samples it directly — no CPU rasterise, no pixel readback. ScreenTex
		// objects are skipped (no mirrors-in-mirrors) because s._rttPass is true while this runs. This is the
		// fix for the manor's 25fps: a 233-sector reflection re-render is now a GPU pass, not a CPU one.
		private ViewFrustum? _mirrorWindow;
		// Shift: the reflection scale it was drawn at, Used: the frame it was put aside
		private sealed class ViewTarget { internal uint Color, Fbo, Depth; internal InternalFormat Format; internal int W, H, Shift, Used; }
		private readonly Dictionary<int, ViewTarget> _views = new();   // texId -> its own target
		private readonly List<ViewTarget> _spareViews = new();         // other sizes, last used first
		private const int MaxSpareViews = 6;
		public unsafe void RenderToTexture(Lua3DScene s, int texId, int rw, int rh, int clr, int clg, int clb) {
			StartPrograms(s);
			EnsureGL();
			End2D();
			if (rw < 1) rw = 1; if (rh < 1) rh = 1;
			var pass = GlPass.Begin(Gl); ForgetVao();
			Span<int> prev = stackalloc int[4];
			BeginTiming(s);
			HoldTime(true);
			try {
				if (s._rttPass && s._clipOn && s._reflectionWindow is { } window) {
					// texture rows follow logical y, including two texels for rounding
					int x0 = Math.Max(0, (int)(window.left * rw) - 2), x1 = Math.Min(rw, (int)Math.Ceiling(window.right * rw) + 2);
					int y0 = Math.Max(0, (int)(window.top * rh) - 2), y1 = Math.Min(rh, (int)Math.Ceiling(window.bottom * rh) + 2);
					Gl.GetInteger(GLEnum.ScissorBox, prev);
					_mirrorWindow = ViewFrustum.Window(s._camX, s._camY, s._camZ, s._Rx, s._Ry, s._Rz, s._Ux, s._Uy, s._Uz, s._Fx, s._Fy, s._Fz,
						(x1 - rw * .5) / s._scale, (rw * .5 - x0) / s._scale, (rh * .5 - y0) / s._scale, (y1 - rh * .5) / s._scale, s._orthoHeight > 0);
					Gl.Scissor(x0, y0, (uint)(x1 - x0), (uint)(y1 - y0));
					Gl.Enable(EnableCap.ScissorTest);
				}
				DrawToTexture(s, texId, rw, rh, clr, clg, clb);
			} finally {
				HoldTime(false);
				if (_mirrorWindow.HasValue) {
					_mirrorWindow = null;
					Gl.Disable(EnableCap.ScissorTest);
					Gl.Scissor(prev[0], prev[1], (uint)prev[2], (uint)prev[3]);
				}
				UnbindLamps(); pass.End(Gl);
				_countedProgram = 0;
			}
		}

		private unsafe void DrawToTexture(Lua3DScene s, int texId, int rw, int rh, int clr, int clg, int clb) {
			// Each mirror/portal texId owns its OWN FBO + colour texture + DEPTH renderbuffer, built once.
			// Sharing a single FBO (attachment swapping) OR a single depth RB across FBOs corrupted the frame
			// once 2+ reflections were live (ANGLE/D3D11 mis-validates shared targets rendered in sequence).
			// Fully independent targets fix the multi-mirror/portal break.
			// display values; float ones above 1 when the scene is hdr
			var view = ViewFor(texId, rw, rh, SceneHdr(s) ? InternalFormat.Rgba16f : InternalFormat.Rgba8);
			view.Shift = s._rttShift;
			_out = 0; _samples = 0;

			PreparePass(s);
			if (LitLinear && SceneHdr(s)) _out = 3;   // no shoulder: the tone curve follows

			GlPass.Target(Gl, view.Fbo, rw, rh);
			if (s._blackSky) GlPass.ClearColorDepth(Gl, 0, 0, 0);
			else GlPass.ClearColorDepth(Gl, clr, clg, clb);
			// the reflection needs the sky behind the geometry too (water mirrors mostly sky), seen from this camera
			if (!s._blackSky) EnsureSky(s);
			GlPass.DepthTested(Gl); Gl.Disable(EnableCap.CullFace);
			BindWorldProgram(false); UseVao(_vao);   // mirror/portal RTT never casts/receives shadows
			SetFrameUniforms(s);
			DrawWorld(s, s._useLights ? 1 : 0, rw, rh, true);
			InvalidateDepth();
			// the colour texture lives in _views; DrawScreenTex's TexFor returns it directly for texId,
			// so the mirror/portal surface samples this live GPU target with no CPU pixel-upload path.
		}

		/// <summary>Delete the GPU reflection target bound to this texId, so TexFor serves the id's
		/// registered pixels (a CPU capture) again.</summary>
		public void DropRenderTarget(int id) {
			if (_views.Remove(id, out var view)) { FreeView(view); _rttRev++; }
		}

		// the id's target at this size and format: its own, a spare one, or a new one
		private ViewTarget ViewFor(int texId, int w, int h, InternalFormat format) {
			if (_views.TryGetValue(texId, out var view)) {
				if (view.W == w && view.H == h && view.Format == format) return view;
				view.Used = _frame;
				_spareViews.Insert(0, view);
			} else _rttRev++;
			int at = -1;
			for (int i = 0; i < _spareViews.Count && at < 0; i++)
				if (_spareViews[i].W == w && _spareViews[i].H == h && _spareViews[i].Format == format) at = i;
			if (at >= 0) { view = _spareViews[at]; _spareViews.RemoveAt(at); }
			else view = MakeView(texId, w, h, format);
			while (_spareViews.Count > MaxSpareViews) { FreeView(_spareViews[^1]); _spareViews.RemoveAt(_spareViews.Count - 1); }
			return _views[texId] = view;
		}

		private unsafe ViewTarget MakeView(int texId, int w, int h, InternalFormat format) {
			uint color = Gl.GenTexture();
			BindTexture(color);
			var (layout, type, _) = Layout(format);
			Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)format, (uint)w, (uint)h, 0, layout, type, null);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
			uint depth = Gl.GenRenderbuffer();
			Gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, depth);
			Gl.RenderbufferStorage(RenderbufferTarget.Renderbuffer, InternalFormat.DepthComponent24, (uint)w, (uint)h);
			uint fbo = Gl.GenFramebuffer();
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
			Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, color, 0);
			Gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, depth);
			if (Gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer) != GLEnum.FramebufferComplete)
				Trace.TraceError($"GpuRasterizer RTT FBO incomplete for texId {texId}");
			_counts.Targets += 2;
			return new ViewTarget { Color = color, Fbo = fbo, Depth = depth, W = w, H = h, Format = format };
		}

		private void FreeView(ViewTarget view) {
			Gl.DeleteFramebuffer(view.Fbo);
			Gl.DeleteTexture(view.Color);
			Gl.DeleteRenderbuffer(view.Depth);
		}
		private void ClearViews() {
			foreach (var v in _views.Values) FreeView(v);
			foreach (var v in _spareViews) FreeView(v);
			_views.Clear(); _spareViews.Clear(); _rttRev++;
		}
		// the reflection shift a surface showing texId samples with
		private int ViewShift(Lua3DScene s, int texId) => _views.TryGetValue(texId, out var view) ? view.Shift : s._rttShift;
	}
}
