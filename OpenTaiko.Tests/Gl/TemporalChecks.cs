using System;
using System.Linq;
using FDK;
using OpenTaiko;
using Silk.NET.OpenGLES;
using Xunit;
using static OpenTaikoTests.Gl.HdrChecks;

namespace OpenTaikoTests.Gl {
	// temporal upscale, screen reflections, motion blur
	internal static class TemporalChecks {
		private static bool Has(Lua3DScene s, string counter) => (" " + s.GetRenderCounters()).Contains($" {counter}=1");
		private static int Red(byte[] px, int x, int y) => px[(y * Size + x) * 4];
		private static double Apart(byte[] a, byte[] b) {
			double sum = 0;
			for (int i = 0; i < a.Length; i += 4) sum += (a[i] - b[i]) * (double)(a[i] - b[i]);
			return Math.Sqrt(sum / (a.Length / 4));
		}
		// the picture that is shown, whatever its canvas
		private static unsafe byte[] Shown(Stage stage, int frames = 1, string name = "s") {
			stage.Do($"draw({name}, {frames})");
			var s = stage.Scene(name); var gl = Game.Gl;
			if (s._shown == null) return Read(s);
			var px = new byte[s._shown._w * s._shown._h * 4];
			uint fbo = gl.GenFramebuffer();
			gl.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
			gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, s.Pointer, 0);
			fixed (byte* p = px) gl.ReadPixels(0, 0, (uint)s._shown._w, (uint)s._shown._h, PixelFormat.Rgba, PixelType.UnsignedByte, p);
			gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
			gl.DeleteFramebuffer(fbo);
			return px;
		}

		private const string Lines = """
			s = new(); for i = 0, 11 do local a = card(s, -4 + i * 0.62, -3, -3.75 + i * 0.62, 3, 4); s:ObjSetTransform16(a, .97, -.24, 0, 0, .24, .97, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1) end
			""";
		public static void Upscaled() {
			NeedFloats();
			using var stage = new Stage(Lines + "; s:SetAntialias('taa')");
			var full = Shown(stage, 40);
			stage.Do("s:SetAntialias('none'); s:SetRenderScale(0.5, 'sharp', 0)");
			double sharp = Apart(full, Shown(stage, 2));
			stage.Do("s:SetRenderScale(0.5, 'temporal', 0); s:CameraCut()");
			var first = Shown(stage);
			Assert.Equal("", stage.Scene().GetShaderError());
			var px = Shown(stage, 63);
			Assert.True(Has(stage.Scene(), "upscaled"));
			double joined = Apart(full, px);
			Assert.True(joined < sharp * 0.6, $"{joined:0.0} from the full size, {sharp:0.0} with one frame");
			Assert.True(joined < Apart(full, first) * 0.7, "the first frame is as good");
			// a cut starts again
			stage.Do("s:SetCameraPosition(0, 0, 0); s:CameraCut()");
			Assert.True(Apart(px, Shown(stage)) > 5, "the cut kept the last frames");
			// a step without a cut follows the motion
			Shown(stage, 40);
			stage.Do("s:SetCameraPosition(0.5, 0, 0)");
			var moved = Shown(stage, 2);
			stage.Do("s:SetRenderScale(1); s:SetAntialias('taa'); s:CameraCut()");
			double after = Apart(Shown(stage, 40), moved);
			Assert.True(after < sharp, $"{after:0.0} after a step, {sharp:0.0} with one frame");
			Shown(stage, Lua3DScene.SpareFrames + 130);   // freed every 120 frames
			Assert.Null(Part(Renderer(stage.Scene()), "_up"));
		}

		// see-through things, sprites on the finished picture, text
		public static void UpscaledParts() {
			NeedFloats();
			using var stage = new Stage("""
				s = new(); card(s, -4, -4, 4, 4, 4, 2); s:SetRenderScale(0.5, 'temporal')
				late = s:NewObject(); s:ObjAddSprite(late, -2, -1, 3, 1, 1, 1, 0, 1); s:ObjSetAfterPost(late, true)
				pane = s:NewObject(); s:ObjAddSprite(pane, 1, -1, 3, 1, 2, 1, 1, 2)
				function place(o, x) s:ObjSetTransform16(o, 1, 0, 0, x, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1) end
				""");
			Shown(stage, 24);
			// gone from the old place soon after
			stage.Do("place(late, 0.8); place(pane, 1.2)");
			var px = Shown(stage, 8);
			stage.Do("s:CameraCut()");
			var clean = Shown(stage, 24);
			Assert.True(Apart(px, clean) < 12, $"{Apart(px, clean):0.0}: something stays behind");
			stage.Do("s:FillRect(0, 0, s.Width, s.Height, 40, 60, 90, 255); s:Render(); s:FillRect(0, 0, 8, 8, 255, 0, 0, 255); s:Upload()");
			Assert.Equal("", stage.Scene().GetShaderError());
			foreach (string set in new[] { "s:SetToneMap('aces')", "s:SetRenderScale(0.67, 'temporal', 4)", "s:SetCameraOrtho(8)", "s:SetCameraOrtho(0); s:SetAntialias('msaa4')", "s:SetRenderScale(1, 'temporal')", "s:SetRenderScale(0.5, 'sharp')", "s:SetRenderScale(1)" }) {
				stage.Do(set); Shown(stage, 3);
				Assert.Equal("", stage.Scene().GetShaderError());
			}
			Assert.False(Has(stage.Scene(), "upscaled"));
		}
		public static void UpscaledNoFloats() => WithoutFloats(() => {
			using var stage = new Stage(Lines + "; s:SetRenderScale(0.5, 'sharp')");
			var sharp = Shown(stage, 3);
			stage.Do("s:SetRenderScale(0.5, 'temporal'); s:SetScreenReflections{ quality = 'high' }; s:SetMotionBlur{}");
			Same(sharp, Shown(stage, 3), 0, "without float targets");
			Assert.False(Has(stage.Scene(), "upscaled"));
		});

		// a mirror floor below a bright wall
		private const string Mirror = """
			s = new(); s:SetLighting(true); s:SetAmbient(0.1, 0.1, 0.1); s:SetSun(0, 1, -0.4, 0, 0, 0)
			mirror = s:CreateMaterial { metalness = 1, roughness = 0.05 }
			ground = s:NewObject(); s:ObjAddQuadTex(ground, -4, -1, 1, -4, -1, 5, 4, -1, 5, 4, -1, 1, 1, 1, 1, 1); s:ObjSetMaterial(ground, mirror)
			wall = card(s, -2, -1, 2, 1.5, 4.9)
			""";
		public static void Reflected() {
			NeedFloats();
			using var stage = new Stage(Mirror);
			var plain = stage.Picture(frames: 3);
			stage.Do("s:SetScreenReflections{ length = 10, quality = 'high' }");
			stage.Picture(frames: 3);   // programs
			stage.Do("s:CameraCut()"); var first = stage.Picture();
			Same(plain, first, 1, "no last picture yet");
			var px = stage.Picture(frames: 3);
			Assert.Equal("", stage.Scene().GetShaderError());
			Assert.True(Has(stage.Scene(), "shine"));
			Assert.True(Red(px, 48, 62) > Red(plain, 48, 62) + 100, $"{Red(plain, 48, 62)} without, {Red(px, 48, 62)} with the wall in the floor");
			Near(Red(plain, 20, 62), Red(px, 20, 62), 6, "floor beside the wall");
			Near(255, Red(px, 48, 40), 1, "wall");
			stage.Do("s:CameraCut()");
			Same(plain, stage.Picture(), 1, "after a cut");
			// rough: nothing
			stage.Do("s:ObjSetMaterial(ground, s:CreateMaterial { metalness = 1, roughness = 0.9 })");
			px = stage.Picture(frames: 3);
			stage.Do("s:SetScreenReflections(nil)");
			Same(stage.Picture(frames: 3), px, 1, "rough floor");
			// on a coat, with occlusion, orthographic
			foreach (string set in new[] { "s:SetScreenReflections{ quality = 'low' }; s:SetAmbientOcclusion{ plain = true }; s:ObjSetMaterial(ground, s:CreateMaterial { roughness = 1, clearcoat = 1 })", "s:SetCameraOrtho(6)", "s:SetCameraOrtho(0); s:SetAntialias('msaa4')", "s:SetAntialias('taa')", "s:SetToneMap('aces')" }) {
				stage.Do(set); stage.Picture(frames: 4);
				Assert.Equal("", stage.Scene().GetShaderError());
			}
			stage.Do("s:SetToneMap('none'); s:SetAntialias('none'); s:SetAmbientOcclusion(nil); s:SetScreenReflections(nil); s:ObjSetMaterial(ground, mirror)");
			Same(plain, stage.Picture(frames: Lua3DScene.SpareFrames + 130), 0, "off again");
			Assert.Null(Part(Part(Renderer(stage.Scene()), "_size")!, "Screen"));
		}

		public static void Blurred() {
			NeedFloats();
			using var stage = new Stage("""
				s = new(); a = card(s, -1, -1, 1, 1, 4); function at(x) s:ObjSetTransform16(a, 1, 0, 0, x, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1) end
				at(0); s:SetTime(0)
				""");
			var plain = stage.Picture(frames: 2);
			stage.Do("s:SetMotionBlur{ amount = 1, length = 0.2, quality = 'high' }");
			Same(plain, stage.Picture(frames: 3), 0, "standing");
			// 12 pixels in 1/60 s
			stage.Do("s:SetTime(1 / 60); at(1)");
			var px = stage.Picture();
			Assert.True(Has(stage.Scene(), "blurred"));
			// the edges are at 48 and 72
			int Between(int x0, int x1) => Enumerable.Range(x0, x1 - x0).Count(x => Red(px, x, 48) is > 60 and < 235);
			Assert.True(Between(42, 54) >= 5 && Between(66, 78) >= 5, $"{Between(42, 54)} and {Between(66, 78)} soft pixels");
			Near(255, Red(px, 60, 48), 2, "middle"); Near(40, Red(px, 20, 48), 1, "background");
			stage.Do("s:SetTime(2 / 60); at(0); s:CameraCut()");
			Same(plain, stage.Picture(), 0, "after a cut");
			stage.Do("s:SetTime(3 / 60); s:SetCameraPosition(0.5, 0, 0)");
			px = stage.Picture();
			Assert.True(Between(24, 36) >= 2, "the camera does not blur");
			stage.Do("s:SetMotionBlur(nil); s:SetCameraPosition(0, 0, 0)");
			Same(plain, stage.Picture(frames: Lua3DScene.SpareFrames + 2), 0, "off");
			Assert.Equal("", stage.Scene().GetShaderError());
		}

		// two scenes with everything
		public static void Together() {
			NeedFloats();
			using var stage = new Stage("""
				for _, n in ipairs { 's', 'r' } do
					_G[n] = new(); full(_G[n]); _G[n]:SetRenderScale(0.5, 'temporal'); _G[n]:SetScreenReflections{ quality = 'high' }; _G[n]:SetMotionBlur{}; _G[n]:SetAmbientOcclusion{ plain = true }
				end
				""");
			for (int i = 0; i < 6; i++) stage.Do($"s:SetTime({i} / 60); r:SetTime({i} / 60); draw(s); draw(r)");   // the blur follows the time between frames
			Same(Shown(stage), Shown(stage, 1, "r"), 24, "two scenes");
			foreach (string set in new[] { "s:SetRenderScale(0.6, 'temporal')", "s:SetRenderScale(1)", "s:SetCameraOrtho(8)", "s:SetCameraOrtho(0); s:SetToneMap('aces')", "s:SetLighting(false)", "s:SetShadows(false)" }) {
				stage.Do(set); stage.Picture(frames: 2);
				Assert.Equal("", stage.Scene().GetShaderError());
			}
		}

		public static void Arguments() {
			using var stage = new Stage("s = new()");
			void Fails(string call, string text) { string e = stage.Error(call); Assert.True(e.Contains(text), $"{call} said: {e}"); }
			Fails("s:SetScreenReflections(1)", "a table of options"); Fails("s:SetScreenReflections{ size = 1 }", "'size'"); Fails("s:SetScreenReflections{ roughness = 2 }", "'roughness'"); Fails("s:SetScreenReflections{ quality = 'best' }", "'quality' must be");
			Fails("s:SetMotionBlur(true)", "a table of options"); Fails("s:SetMotionBlur{ amount = -1 }", "'amount'");
			var s = stage.Scene();
			Assert.Null(s._shine); Assert.Null(s._blur);
			stage.Do("s:SetScreenReflections{}; s:SetMotionBlur{ quality = 'low' }");
			Assert.Equal((20.0, 0.4, 0.5, 1.0, null), (s._shine!.Length, s._shine.Thickness, s._shine.Roughness, s._shine.Strength, s._shine.Quality));
			Assert.Equal((0.5, 0.05, "low"), (s._blur!.Amount, s._blur.Length, s._blur.Quality));
			stage.Do("s:SetScreenReflections(false); s:SetMotionBlur(nil)");
			Assert.Null(s._shine); Assert.Null(s._blur);
		}
	}
}
