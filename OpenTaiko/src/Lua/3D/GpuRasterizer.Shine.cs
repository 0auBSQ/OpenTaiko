using System;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// reflections found in the last picture, read by the materials
	internal sealed partial class GpuRasterizer {
		// the array behind uScreen: layer 0 occlusion and contact shadow, layer 1 reflected light and its share
		private sealed class ScreenLayers {
			internal uint Texture;
			internal readonly uint[] Fbo = new uint[2];
			internal int Width, Height;
			internal long Bytes => 16L * Width * Height;
		}
		private const Screen LOOKUP = LIGHTING | Screen.Shine;   // what the lit programs read
		private const MatBits SCREEN = MatBits.ScreenAo | MatBits.Shine;
		private MatBits ScreenBits => !Screens(LOOKUP) ? 0 : Screens(Screen.Shine) ? SCREEN : MatBits.ScreenAo;
		private bool _plainShine;    // the old programs read the array

		private bool WantsShine(Lua3DScene s) => s._shine is { Strength: > 0 } o && s._useLights && HdrOk && (o.Quality ?? Lua3DSceneFunc.Quality() switch { "low" or "medium" => null, var q => q }) != null;

		private unsafe void KeepShine(ScreenTargets t) {
			bool on = Screens(Screen.Shine);
			Keep(ref t.Ray, on, InternalFormat.Rgba16f, half: true);
			Keep(ref t.RayWide, on, InternalFormat.Rgba16f, half: true);
			if (!on) { Keep(ref t.Seen, false, 0); FreeLayers(t); return; }
			if (t.Layers != null) return;
			var l = t.Layers = new() { Texture = Gl.GenTexture(), Width = _size.W, Height = _size.H };
			_counts.Targets++;
			Gl.ActiveTexture(TextureUnit.Texture0);
			Gl.BindTexture(TextureTarget.Texture2DArray, l.Texture);
			Gl.TexImage3D(TextureTarget.Texture2DArray, 0, (int)InternalFormat.Rgba16f, (uint)l.Width, (uint)l.Height, 2, 0, PixelFormat.Rgba, PixelType.HalfFloat, (void*)0);
			Gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
			Gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
			Gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
			Gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
			Gl.BindTexture(TextureTarget.Texture2DArray, 0);
			for (int i = 0; i < 2; i++) {
				l.Fbo[i] = Gl.GenFramebuffer();
				Gl.BindFramebuffer(FramebufferTarget.Framebuffer, l.Fbo[i]);
				Gl.FramebufferTextureLayer(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, l.Texture, 0, i);
			}
		}
		private void FreeLayers(ScreenTargets t) {
			if (t.Layers is not { } l) return;
			foreach (uint fbo in l.Fbo) Gl.DeleteFramebuffer(fbo);
			Gl.DeleteTexture(l.Texture);
			t.Layers = null;
		}

		private void BindScreen() {
			Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_SCREEN);
			Gl.BindSampler(UNIT_SCREEN, 0);
			_counts.Binds++;
			var t = _size.Screen!;
			if (t.Layers != null) Gl.BindTexture(TextureTarget.Texture2DArray, t.Layers.Texture);
			else Gl.BindTexture(TextureTarget.Texture2D, t.Light!.Texture);
			Gl.ActiveTexture(TextureUnit.Texture0);
		}

		// steps of a ray
		private static int ShineSteps(string quality) => quality switch { "low" => 12, "high" => 32, "ultra" => 48, _ => 20 };
		private const int SEEN_MIPS = 5;

		// in the prepass, after the occlusion
		private void DrawShine(Lua3DScene s, ScreenTargets t) {
			var o = s._shine!;
			var layers = t.Layers!;
			GlPass.FullScreen(Gl);
			Gl.Disable(EnableCap.CullFace);
			void Fill(int layer, float v) {
				GlPass.Target(Gl, layers.Fbo[layer], layers.Width, layers.Height);
				Gl.ClearColor(v, v, v, v);
				Gl.Clear((uint)ClearBufferMask.ColorBufferBit);
			}
			if (!Screens(LIGHTING)) Fill(0, 1f);
			var seen = _wasOk ? LastSeen(t) : null;
			if (seen == null && !RayOn(Lua3DScene.RAY_SHINE)) { Fill(1, 0f); return; }

			var ray = t.Ray!; var wide = t.RayWide!;
			uint p;
			if (seen == null) ClearTarget(wide);
			else {
				GlPass.Target(Gl, ray.Fbo, ray.Width, ray.Height);
				p = ScreenProgram("shine_trace");
				ScreenView(p, s);
				Uniform4(Location(p, "uRay"), (float)o.Length, (float)o.Thickness, ShineSteps(o.Quality ?? Lua3DSceneFunc.Quality()), (float)o.Roughness);
				Uniform4(Location(p, "uTurn"), _shiftX, _shiftY, _taa ? _frame % 8 : 0f, SEEN_MIPS);
				ScreenInput(p, "uDepth", 0, _size.Depth, _dioramaSampler);
				ScreenInput(p, "uNormal", 1, t.Normal!.Texture, _dioramaSampler);
				ScreenInput(p, "uMotion", 2, t.Motion!.Texture, _dioramaSampler);
				ScreenInput(p, "uSeen", 3, seen.Texture, 0);
				ScreenDraw(4);

				GlPass.Target(Gl, wide.Fbo, wide.Width, wide.Height);
				p = ScreenProgram("shine_blur");
				ScreenView(p, s);
				Uniform1(Location(p, "uRough"), (float)o.Roughness);
				ScreenInput(p, "uDepth", 0, _size.Depth, _dioramaSampler);
				ScreenInput(p, "uNormal", 1, t.Normal.Texture, _dioramaSampler);
				ScreenInput(p, "uTex", 2, ray.Texture, _dioramaSampler);
				ScreenDraw(3);
			}
			AddRayShine(s, t, wide.Fbo, wide.Width, wide.Height);
			GlPass.FullScreen(Gl);

			GlPass.Target(Gl, layers.Fbo[1], layers.Width, layers.Height);
			p = ScreenProgram("shine_up");
			ScreenView(p, s);
			Uniform2(Location(p, "uPower"), (float)o.Strength, (float)o.Roughness);
			ScreenInput(p, "uDepth", 0, _size.Depth, _dioramaSampler);
			ScreenInput(p, "uNormal", 1, t.Normal.Texture, _dioramaSampler);
			ScreenInput(p, "uTex", 2, wide.Texture, _dioramaSampler);
			ScreenDraw(3);
			_counts.Shine = 1;
		}

		// the picture of the last frame, also in another size
		private PassTarget? LastSeen(ScreenTargets t) {
			if (t.Seen != null && t.SeenFrame == _frame - 1) return t.Seen;
			foreach (var z in _sizes) if (z.Screen is { Seen: not null } x && x.SeenFrame == _frame - 1) return x.Seen;
			return null;
		}

		// half the size with mips, before the see-through draws (with samples: at the end)
		private void KeepSeen(Lua3DScene s) {
			if (!Screens(Screen.Shine) || _size.Screen is not { } t || t.Used != _frame) return;
			Gl.ActiveTexture(TextureUnit.Texture0);
			bool made = t.Seen != null;
			Keep(ref t.Seen, true, s_packed ? InternalFormat.R11fG11fB10f : InternalFormat.Rgba16f, half: true);
			var seen = t.Seen!;
			if (!made) {
				SetSampling(seen, (int)GLEnum.LinearMipmapLinear, (int)GLEnum.Linear);
				BindTexture(seen.Texture);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMaxLevel, SEEN_MIPS);
				BindTexture(0);
			}
			GlPass.FullScreen(Gl);
			GlPass.Target(Gl, seen.Fbo, seen.Width, seen.Height);
			uint p = ScreenProgram("shine_keep");
			Uniform2(Location(p, "uRes"), (float)seen.Width, (float)seen.Height);
			Uniform1(Location(p, "uDisplay"), _hdr ? 0f : 1f);
			ScreenInput(p, "uTex", 0, SceneTexture(s), _postLinSampler);
			ScreenDraw(1);
			BindTexture(seen.Texture);
			Gl.GenerateMipmap(TextureTarget.Texture2D);
			BindTexture(0);
			t.SeenFrame = _frame;
			BackToWorld(s);
			UseProgram(WorldProg);
		}
	}
}
