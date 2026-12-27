using System.Collections.Generic;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// render targets, one set per canvas
	internal sealed partial class GpuRasterizer {
		private sealed class SizeTargets {
			internal LuaCanvas? Canvas;
			internal uint Color;                 // the canvas texture Fbo draws into
			internal int W, H;
			internal uint Fbo, DepthRb, Depth;   // Depth: a texture in place of DepthRb when effects read it
			internal uint Temp, TempFbo;         // the post chain's other target, with the same depth
			internal PassTarget? Hdr;            // linear picture of an hdr frame, with the same depth
			internal PassTarget? HdrTemp;        // the other target of linear passes, turned over with Hdr
			internal PassTarget? DispA, DispB;   // its display copies for the opaque passes
			internal bool Alpha;                 // Hdr keeps alpha, once needed
			internal int HdrUsed, TempUsed, DispUsed;      // last frame drawn into them
			internal readonly List<PassTarget> Passes = new();
			internal SampleTarget? Ms;
			internal uint SoftDepth, SoftFbo;    // depth of the opaque world, for soft edges
			internal int SoftUsed;
			internal PassTarget? Scene;          // solid scene with the sky, mips
			internal int SceneUsed;
			internal ScreenTargets? Screen;
		}
		private readonly List<SizeTargets> _sizes = new();
		private SizeTargets _size = new();
		private int _targetsMade;

		// compare the canvas, not the texture number: GL reuses deleted numbers
		private unsafe void EnsureTargets(Lua3DScene s) {
			var canvas = s._canvas;
			if (_size.Canvas != canvas) {
				SizeTargets? found = null;
				foreach (var z in _sizes) if (z.Canvas == canvas) { found = z; break; }
				if (found == null) { _sizes.Add(found = new SizeTargets { Canvas = canvas, W = canvas._w, H = canvas._h }); _counts.Targets++; }
				_size = found;
			}
			uint color = canvas.Pointer;
			if (_size.Fbo != 0 && _size.Color == color && (_size.Depth != 0 || !NeedsDepth)) return;
			if (_size.Fbo == 0) _size.Fbo = Gl.GenFramebuffer();
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, _size.Fbo);
			Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, color, 0);
			_size.Color = color;
			if (NeedsDepth || _size.Depth != 0) {   // a depth texture stays, passes go on and off
				if (_size.DepthRb != 0) { Gl.DeleteRenderbuffer(_size.DepthRb); _size.DepthRb = 0; }
				if (_size.Depth == 0) {
					_size.Depth = Gl.GenTexture();
					_counts.Targets++;
					Gl.ActiveTexture(TextureUnit.Texture0);
					BindTexture(_size.Depth);
					Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)InternalFormat.DepthComponent24, (uint)_size.W, (uint)_size.H, 0, PixelFormat.DepthComponent, PixelType.UnsignedInt, (void*)0);
					Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
					Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
					BindTexture(0);
				}
			} else {
				if (_size.DepthRb == 0) {
					_size.DepthRb = Gl.GenRenderbuffer();
					_counts.Targets++;
					Gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, _size.DepthRb);
					Gl.RenderbufferStorage(RenderbufferTarget.Renderbuffer, InternalFormat.DepthComponent24, (uint)_size.W, (uint)_size.H);
				}
			}
			AttachDepth();
			if (_size.TempFbo != 0) {
				Gl.BindFramebuffer(FramebufferTarget.Framebuffer, _size.TempFbo);
				AttachDepth();
				Gl.BindFramebuffer(FramebufferTarget.Framebuffer, _size.Fbo);
			}
			foreach (var t in new[] { _size.Hdr, _size.HdrTemp }) {
				if (t == null) continue;
				Gl.BindFramebuffer(FramebufferTarget.Framebuffer, t.Fbo);
				AttachDepth();
				Gl.BindFramebuffer(FramebufferTarget.Framebuffer, _size.Fbo);
			}
		}

		private void AttachDepth() {
			if (_size.Depth != 0)
				Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, TextureTarget.Texture2D, _size.Depth, 0);
			else
				Gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, _size.DepthRb);
		}

		private unsafe void EnsureTemp() {
			if (_size.Temp != 0) return;
			_size.Temp = Gl.GenTexture();
			_counts.Targets++;
			BindTexture(_size.Temp);
			Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)InternalFormat.Rgba8, (uint)_size.W, (uint)_size.H, 0, PixelFormat.Rgba, PixelType.UnsignedByte, (void*)0);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
			BindTexture(0);   // the 3D may draw into it next: a target left bound for sampling is a feedback loop
			_size.TempFbo = Gl.GenFramebuffer();
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, _size.TempFbo);
			Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, _size.Temp, 0);
			// the main depth buffer too, for the frames whose 3D is drawn here
			AttachDepth();
		}

		/// <summary>Free the targets made for a canvas. Call before the canvas goes.</summary>
		internal void DropCanvas(LuaCanvas canvas) {
			int at = _sizes.FindIndex(z => z.Canvas == canvas);
			if (at < 0) return;
			var size = _sizes[at];
			_sizes.RemoveAt(at);
			FreeSize(size);
			if (_size == size) _size = new();
		}
		private void ClearSizes() {
			foreach (var size in _sizes) FreeSize(size);
			_sizes.Clear();
			_size = new();
			ClearNamed();
		}
		private void FreeSize(SizeTargets size) {
			ReleaseTargets(size);
			FreeSamples(size);
			FreeSoftDepth(size);
			FreeSceneCopy(size);
			FreeScreen(size);
			foreach (var t in new[] { size.Hdr, size.HdrTemp, size.DispA, size.DispB }) if (t != null) FreeTarget(t);
			if (size.Fbo != 0) Gl.DeleteFramebuffer(size.Fbo);
			if (size.TempFbo != 0) Gl.DeleteFramebuffer(size.TempFbo);
			if (size.Temp != 0) Gl.DeleteTexture(size.Temp);
			if (size.Depth != 0) Gl.DeleteTexture(size.Depth);
			if (size.DepthRb != 0) Gl.DeleteRenderbuffer(size.DepthRb);
		}
	}
}
