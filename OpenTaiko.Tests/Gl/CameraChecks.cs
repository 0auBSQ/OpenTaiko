using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using FDK;
using OpenTaiko;
using Silk.NET.OpenGLES;
using Xunit;
using static OpenTaikoTests.Gl.HdrChecks;

namespace OpenTaikoTests.Gl {
	// roll, orthographic view, far plane, multisampling and the sharp upscale
	internal static class CameraChecks {
		private const int Size = 96;
		private static int Red(byte[] px, double x, double y) => px[((int)y * Size + (int)x) * 4];
		private static bool White(byte[] px, double x, double y) => Red(px, x, y) > 250;

		public static void Roll() {
			using var stage = new Stage("s = new(); card(s, 1, -1, 3, 1, 4)");
			var level = stage.Picture();
			Assert.True(White(level, 72, 48) && !White(level, 48, 24));
			stage.Do("s:SetCameraRoll(90); s:SetCameraAngles(0, 0)");
			var turned = stage.Picture();
			Assert.True(White(turned, 48, 24) && !White(turned, 72, 48), "clockwise camera: right goes up");
			stage.Do("s:SetCameraRoll(0)");
			Same(level, stage.Picture(), 0, "level again");
		}

		public static void Ortho() {
			using var stage = new Stage("s = new(); card(s, -3, -1, -1, 1, 4); card(s, 1, -1, 3, 1, 12); s:SetCameraOrtho(8)");
			var px = stage.Picture();
			int Run(int from) => Enumerable.Range(from, Size / 2).Count(x => White(px, x, 48));
			Assert.Equal((24, 24), (Run(0), Run(Size / 2)));
			var s = stage.Scene();
			var (sx, sy, depth) = s.WorldToScreen(1, 1, 12);
			Near(60, (int)Math.Round(sx), 0, "x"); Near(36, (int)Math.Round(sy), 0, "y"); Near(12, (int)Math.Round(depth), 0, "depth");
			// depth for the passes
			stage.Do("s:SetPostPass('d', 'void main(){ frag = vec4(vec3(linearDepth(gl_FragCoord.xy / uRes) / 16.), 1.); }', 1, 'replace', 'final')");
			px = stage.Picture();
			Near(64, Red(px, 24, 48), 2, "near card"); Near(191, Red(px, 72, 48), 2, "far card");
			// every call together
			stage.Do("s:RemovePostPass('d'); s:SetCameraRoll(30); s:SetCameraFar(40); s:SetCameraAngles(12, -8); s:SetCameraPosition(1, 1, -3)");
			px = stage.Picture();
			foreach (var (x, z) in new[] { (-2, 4), (2, 12) }) {
				var (cx, cy, ahead) = s.Project(x, 0, z);
				Assert.True(ahead && White(px, cx, cy), $"card at z = {z}");
				var (ex, ey, _) = s.Project(x + 1.15, 0, z);
				Assert.False(White(px, ex, ey), $"beside the card at z = {z}");
			}
		}

		public static void Far() {
			using var stage = new Stage("s = new(); card(s, -4, -4, 4, 4, 20)");
			bool Shows(string set) { stage.Do(set); return White(stage.Picture(), 48, 48); }
			Assert.True(Shows(""));
			Assert.False(Shows("s:SetCameraFar(10)"));
			Assert.True(Shows("s:SetCameraFar(30)"));
			Assert.True(Shows("s:SetCameraFar(0)"));
			Assert.True(Shows("s = new(); card(s, -4000, -4000, 4000, 4000, 5000); s:SetCameraFar(10000)"));
		}

		public static void Plain() {
			using var stage = new Stage("s = new(); full(s)");
			var before = stage.Picture(frames: 3);
			stage.Do("s:SetCameraRoll(0); s:SetCameraOrtho(0); s:SetCameraFar(0); s:SetAntialias(false); s:SetAntialias('none'); s:SetRenderScale(1, 'sharp')");
			Same(before, stage.Picture(), 0, "default values");
			object r = Renderer(stage.Scene());
			Assert.Null(Part(Part(r, "_size")!, "Ms"));
			Assert.Equal(0u, Part(r, "_progUp"));
			Assert.Null(stage.Scene()._shown);
		}

		private static int Drawn(Stage stage) => int.TryParse(Regex.Match(stage.Scene().GetRenderCounters(), @"\bmsaa=(\d)").Groups[1].Value, out int n) ? n : 0;
		private static void NeedSamples(Stage stage) { if ((string)stage.Get("s:SetAntialias('msaa4')") != "msaa4") throw new GlSkip("no 4 samples"); }

		public static void Modes() {
			using var stage = new Stage("s = new(); full(s); s:RemovePostPass('tint'); s:RemovePostPass('line')");
			string Set(string mode) { string got = (string)stage.Get($"s:SetAntialias({mode})"); stage.Picture(); Assert.Equal(got.StartsWith("msaa") ? got[4] - '0' : 0, Drawn(stage)); return got; }
			Assert.Equal("none", Set("false"));
			Assert.Equal("fxaa", Set("true"));
			Assert.Equal("fxaa", Set("'fxaa'"));
			Assert.Equal("none", Set("nil"));
			Assert.Contains("unknown mode", stage.Error("s:SetAntialias('msaa3')"));
			NeedSamples(stage);
			Set("'msaa2'");
			Assert.Equal("msaa4", Set("'msaa4'"));
			stage.Do("s:SetPostPass('c', 'void main(){ frag = texelFetch(uTex, ivec2(gl_FragCoord.xy), 0); }', 1, 'replace', 'final')");
			Assert.Equal("msaa4", Set("'msaa4'"));
			stage.Do("s:SetPostPass('c', 'void main(){ frag = vec4(linearDepth(vec2(.5))); }', 1, 'replace', 'final')");
			Assert.Equal("fxaa", Set("'msaa4'"));
			stage.Do("s:SetPostPass('c', 'void main(){ frag = texelFetch(uTex, ivec2(gl_FragCoord.xy), 0); }', 1, 'replace', 'opaque')");
			Assert.Equal("fxaa", Set("'msaa4'"));
			stage.Do("s:SetPostPass('c', {inputs = {uMine = 'depth'}, source = 'uniform highp sampler2D uMine; void main(){ frag = texture(uMine, vec2(.5)); }'})");
			Assert.Equal("fxaa", Set("'msaa4'"));
			stage.Do("s:RemovePostPass('c'); s:SetToneMap('aces')");
			Set("'msaa4'");
			stage.Do("s:SetMode('raster_cpu')");
			Assert.Equal("fxaa", stage.Get("s:SetAntialias('msaa4')"));
		}

		public static void Edges() {
			using var stage = new Stage("s = new(); b = card(s, 0, -9, 9, 9, 4); s:SetCameraRoll(10)");
			NeedSamples(stage);
			var px = stage.Picture();
			var steps = Enumerable.Range(0, 5).Select(k => 40 + k * 215 / 4.0).ToArray();
			var seen = new HashSet<int>();
			for (int i = 0; i < px.Length; i += 4) {
				int k = Array.FindIndex(steps, v => Math.Abs(v - px[i]) <= 1.5);
				Assert.True(k >= 0, $"{px[i]} is not a quarter step");
				seen.Add(k);
			}
			Assert.Equal(5, seen.Count);
			// far brighter than white: the edge still has steps
			stage.Do("s:SetToneMap{hdr = true}; local d = display(50); s:ObjSetTint(b, d, d, d)");
			if ((string)stage.Get("s:SetAntialias('msaa4')") != "msaa4") return;
			px = stage.Picture();
			Assert.Contains(Enumerable.Range(0, Size * Size), i => px[i * 4] is > 100 and < 250);
			// automatic exposure sees all of the light
			stage.Do("local d = display(10); s:ObjSetTint(b, d, d, d); s:SetExposure{auto = true, min = .05, speed = 100}");
			int smooth = Red(stage.Picture(frames: 4), 80, 48);
			stage.Do("s:SetAntialias('none')");
			Near(Red(stage.Picture(frames: 4), 80, 48), smooth, 3, "automatic exposure");
		}

		public static void AfterPost() {
			using var stage = new Stage("s = new(); card(s, 0, -4, 4, 4, 4, 2); c = s:NewObject(); s:ObjAddSprite(c, 0, -2, 6, 6, 4, 1, 0, 1); s:ObjSetAfterPost(c, true)");
			var plain = stage.Picture();
			NeedSamples(stage);
			var smooth = stage.Picture();
			Assert.True(White(plain, 36, 48) && !White(plain, 60, 48));
			foreach (int x in new[] { 36, 60 }) Near(Red(plain, x, 48), Red(smooth, x, 48), 0, $"x = {x}");
		}

		public static void Sharp() {
			using var stage = new Stage("s = new(); card(s, 0, -9, 9, 9, 4); s:SetCameraRoll(10); s:SetRenderScale(0.5, 'sharp')");
			stage.Do("draw(s); s:FillRect(0, 0, s.Width, s.Height, 40, 60, 90, 255); s:Render(); s:FillRect(0, 0, 8, 8, 255, 0, 0, 255); s:Upload()");
			var s = stage.Scene();
			Assert.Equal((48, 48), (s._canvas._w, s._canvas._h));
			Assert.True(s._shownReady);
			Assert.Equal((Size, Size), (s._shown!._w, s._shown._h));
			Assert.Equal(s._shown.Pointer, s.Pointer);
			var px = Shown(s);
			Assert.True(White(px, 80, 48));
			Near(40, Red(px, 16, 48), 1, "background");
			Assert.Equal(new byte[] { 255, 0, 0, 255 }, px[..4]);
			// drawn on the small canvas after Upload
			stage.Do("s:FillRect(0, 0, 8, 8, 0, 255, 0, 255); s:Upload()");
			Assert.Equal(s._canvas.Pointer, s.Pointer);
			stage.Do("s:SetRenderScale(0.5)");
			Assert.Null(s._shown);
			// the second canvas takes over how the scene is drawn
			stage.Do("s:SetScale(2, 3); s:SetOpacity(0.5); s:SetRenderScale(0.5, 'sharp')");
			Assert.Equal((2f, 3f, 127), (s._shown!._texture!.vcScaleRatio.X, s._shown._texture.vcScaleRatio.Y, s._shown._texture.Opacity));
			stage.Do("s:SetRenderScale(0.5)");
			stage.Picture();
			Assert.Equal(s._canvas.Pointer, s.Pointer);
			Assert.Contains("unknown filter", stage.Error("s:SetRenderScale(0.5, 'best')"));
		}
		private static unsafe byte[] Shown(Lua3DScene s) {
			var gl = Game.Gl;
			var px = new byte[Size * Size * 4];
			uint fbo = gl.GenFramebuffer();
			gl.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
			gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, s.Pointer, 0);
			fixed (byte* p = px) gl.ReadPixels(0, 0, Size, Size, PixelFormat.Rgba, PixelType.UnsignedByte, p);
			gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
			gl.DeleteFramebuffer(fbo);
			return px;
		}
	}
}
