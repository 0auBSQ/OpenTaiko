using System;
using System.Linq;
using System.Text.RegularExpressions;
using FDK;
using OpenTaiko;
using Silk.NET.OpenGLES;
using Xunit;
using static OpenTaikoTests.Gl.HdrChecks;

namespace OpenTaikoTests.Gl {
	// prepass, ambient occlusion, contact shadows, motion, temporal antialiasing
	internal static class ScreenChecks {
		private static string Show(string input, string value) => $"\ns:SetPostPass('p', {{ source = 'uniform highp sampler2D a; void main(){{ vec4 v = texelFetch(a, ivec2(gl_FragCoord.xy), 0); frag = vec4({value}, 1.); }}', phase = 'final', inputs = {{ a = '{input}' }} }})";
		private static int Of(Lua3DScene s, string counter) => int.TryParse(Regex.Match(s.GetRenderCounters(), $@"\b{counter}=(\d+)").Groups[1].Value, out int n) ? n : 0;
		private static int[] Pixel(byte[] px, int x, int y) { int k = (y * Size + x) * 4; return new int[] { px[k], px[k + 1], px[k + 2] }; }
		private static object? Pictures(Lua3DScene s) => Part(Part(Renderer(s), "_size")!, "Screen");

		// a floor under a wall, both with a material
		private const string Corner = """
			s = new(); s:SetLighting(true); s:SetAmbient(0.7, 0.7, 0.7); s:SetSun(0, 1, -0.4, 0, 0, 0)
			m = s:CreateMaterial { roughness = 1 }
			ground = s:NewObject(); s:ObjAddQuadTex(ground, -4, -2, 0, -4, -2, 6, 4, -2, 6, 4, -2, 0, 1, 1, 1, 1)
			wall = s:NewObject(); s:ObjAddQuadTex(wall, -4, -2, 6, -4, 4, 6, 4, 4, 6, 4, -2, 6, 1, 1, 1, 1)
			s:ObjSetMaterial(ground, m); s:ObjSetMaterial(wall, m)
			""";

		// nothing is made and nothing changes without the calls
		public static void Asked() => BothWays(way => {
			using var stage = new Stage("s = new(); full(s)");
			var plain = stage.Picture(frames: 3);
			Assert.Null(Pictures(stage.Scene()));
			Assert.DoesNotContain("prepass=", stage.Scene().GetRenderCounters());
			stage.Do("s:SetAmbientOcclusion(nil); s:SetContactShadows(false)");
			Same(plain, stage.Picture(), 0, way + ": off");
			// the prepass alone leaves the picture as it is
			stage.Do("s:CreateTarget('t', { scale = 0.5 }); s:SetPostPass('side', { source = 'uniform sampler2D n; void main(){ frag = texture(n, gl_FragCoord.xy / uRes); }', output = 't', inputs = { n = 'normal' } })");
			Same(plain, stage.Picture(frames: 2), 0, way + ": with a prepass");
			Assert.Equal(1, Of(stage.Scene(), "prepass"));
			stage.Do("s:SetPostPass('side', { source = 'uniform sampler2D n, m; void main(){ frag = texture(n, gl_FragCoord.xy / uRes) + texture(m, gl_FragCoord.xy / uRes); }', output = 't', inputs = { n = 'objectId', m = 'motion' } })");
			Same(plain, stage.Picture(frames: 2), 0, way + ": with every target");
			Assert.True(stage.Scene().GetShaderError() == "", stage.Scene().GetShaderError());
			stage.Do("s:RemovePostPass('side')");
			Same(plain, stage.Picture(frames: Lua3DScene.SpareFrames + 130), 0, way + ": off again");   // freed every 120 frames
			Assert.Null(Pictures(stage.Scene()));
		});

		// hooks that move or cut world geometry
		public static void Hooks() {
			using var stage = new Stage("""
				s = new(); for i = 0, 7 do card(s, -4 + i, -4, -3 + i, 4, 4 + i % 3, 2) end
				s:SetStyleHook("worldVertex", "Bend", "wp.y += sin(wp.x * 2. + uTime) * .4;")
				""");
			string error = stage.Scene().GetShaderError();
			var plain = stage.Picture(frames: 2);
			stage.Do("s:CreateTarget('t'); s:SetPostPass('side', { source = 'uniform sampler2D n; void main(){ frag = texture(n, gl_FragCoord.xy / uRes); }', output = 't', inputs = { n = 'normal' } })");
			Same(plain, stage.Picture(frames: 2), 0, "bent world");
			Assert.Equal(error, stage.Scene().GetShaderError());
		}

		public static void Normals() {
			using var stage = new Stage(Corner + Show("normal", "surfaceNormal(v) * .5 + .5"));
			var px = stage.Picture(frames: 2);
			void Is(int x, int y, int r, int g, int b, string what) { var c = Pixel(px, x, y); Near(r, c[0], 2, what + " x"); Near(g, c[1], 2, what + " y"); Near(b, c[2], 2, what + " z"); }
			Is(48, 88, 128, 255, 128, "floor"); Is(48, 40, 128, 128, 0, "wall");
			stage.Do("s:SetCameraOrtho(6)"); px = stage.Picture(frames: 2);
			Is(48, 40, 128, 128, 0, "orthographic wall");
			stage.Do("s:SetCameraOrtho(0); " + Show("normal", "vec3(v.a)"));
			Near(255, Pixel(stage.Picture(), 48, 40)[0], 1, "roughness");
		}

		public static void Ids() {
			using var stage = new Stage("s = new(); a = card(s, -4, -4, 0, 4, 4); b = card(s, 0, -4, 4, 4, 4); " + Show("objectId", "v.rgb"));
			var px = stage.Picture(frames: 2);
			int Id(int x) { var c = Pixel(px, x, 48); return c[0] | c[1] << 8 | c[2] << 16; }
			Assert.Equal((Convert.ToInt32(stage.Get("a")), Convert.ToInt32(stage.Get("b"))), (Id(24), Id(72)));
		}

		public static void Corners() {
			using var stage = new Stage(Corner);
			var plain = stage.Picture(frames: 2);
			stage.Do("s:SetAmbientOcclusion{ radius = 1.5, strength = 1, quality = 'high' }");
			var dark = stage.Picture(frames: 2);
			// the corner is at y = 64
			Assert.True(Pixel(dark, 48, 64)[0] < Pixel(plain, 48, 64)[0] - 20, $"the corner stays bright: {Pixel(plain, 48, 64)[0]} without, {Pixel(dark, 48, 64)[0]} with occlusion");   // floor 0.18 before the wall
			Near(Pixel(plain, 48, 20)[0], Pixel(dark, 48, 20)[0], 3, "open wall");
			// direct light keeps its value
			stage.Do("s:SetAmbientOcclusion(nil); s:SetAmbient(0, 0, 0); s:SetSun(0, 1, -0.4, 1, 1, 1)");
			plain = stage.Picture(frames: 2);
			stage.Do("s:SetAmbientOcclusion{ radius = 1.5 }");
			Same(plain, stage.Picture(frames: 2), 1, "sun light");
			// old programs only when asked
			stage.Do("s:SetAmbient(0.6, 0.6, 0.6); s:ObjSetMaterial(ground, -1); s:ObjSetMaterial(wall, -1); s:SetAmbientOcclusion(nil)");
			plain = stage.Picture(frames: 2);
			stage.Do("s:SetAmbientOcclusion{ radius = 1.5 }"); Same(plain, stage.Picture(frames: 2), 0, "lit objects without a material");
			stage.Do("s:SetAmbientOcclusion{ radius = 1.5, plain = true }"); Other(plain, stage.Picture(frames: 2), "plain = true");
			stage.Do("s:SetAmbientOcclusion(false)"); Same(plain, stage.Picture(frames: 2), 0, "off again");
			Assert.True(stage.Scene().GetShaderError() == "", stage.Scene().GetShaderError());
		}

		public static void Contact() {
			using var stage = new Stage(Corner + "\ns:SetAmbient(0.1, 0.1, 0.1); s:SetSun(-0.8, 0.6, 0, 1, 1, 1); s:SetCameraPosition(0, 0, -1); step = s:NewObject(); s:ObjAddQuadTex(step, 0, -2, 3, 0, -1.8, 3, 0, -1.8, 5, 0, -2, 5, 1, 1, 1, 1); s:ObjSetMaterial(step, m)\n");
			var plain = stage.Picture(frames: 2);
			stage.Do("s:SetContactShadows{ length = 0.5, thickness = 0.5, quality = 'high' }");
			var px = stage.Picture(frames: 2);
			int darker = Enumerable.Range(0, Size * Size).Count(i => px[i * 4] < plain[i * 4] - 30), brighter = Enumerable.Range(0, Size * Size).Count(i => px[i * 4] > plain[i * 4] + 2);
			Assert.True(darker is > 4 and < 600, $"{darker} pixels are darker"); Assert.Equal(0, brighter);
			stage.Do("s:SetLighting(false)"); stage.Picture(frames: 2);
			Assert.DoesNotContain("prepass=", stage.Scene().GetRenderCounters());
		}

		// uv step of one frame, times 10, around the middle grey
		private static readonly string Motion = Show("motion", "vec3(v.xy * 10. + .5, 0.)");
		public static void Moves() {
			NeedFloats();
			using var stage = new Stage("s = new(); a = card(s, -1, -1, 1, 1, 4); s:ObjSetTransform16(a, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1); s:SetTime(0); " + Motion);
			int[] Middle(int frames = 1) => Pixel(stage.Picture(frames: frames), 48, 48);
			void Is(int[] c, double x, double y, string what) { Near((x * 10 + 0.5) * 255, c[0], 2, what + " x"); Near((y * 10 + 0.5) * 255, c[1], 2, what + " y"); }
			Is(Middle(3), 0, 0, "at rest");
			stage.Do("s:ObjSetTransform16(a, 1, 0, 0, 0.2, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1)"); Is(Middle(), 0.2 / 8, 0, "moved right");
			Is(Middle(), 0, 0, "stopped");
			stage.Do("s:SetCameraPosition(0.2, 0, 0)"); Is(Middle(), -0.2 / 8, 0, "camera moved right");
			stage.Do("s:SetCameraPosition(0, 0, 0); s:CameraCut()"); Is(Middle(), 0, 0, "after a cut");
			// sprite
			stage.Do("s:ObjSetVisible(a, false); b = s:NewObject(); s:ObjAddSprite(b, 0, -1, 4, 2, 2, 1, 1, 1); s:ObjSetTransform16(b, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1)"); Middle(3);
			stage.Do("s:ObjSetTransform16(b, 1, 0, 0, 0.2, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1)"); Is(Middle(), 0.2 / 8, 0, "sprite");
			// position hook with time
			stage.Do("s:ObjSetVisible(b, false); s:ObjSetVisible(a, true); s:SetStyleHook('worldVertex', 'Bend', 'wp.x += uTime * .2;')"); Middle(3);
			stage.Do("s:SetTime(1)"); Is(Middle(), 0.2 / 8, 0, "hook");
			Assert.True(stage.Scene().GetShaderError() == "", stage.Scene().GetShaderError());
			Is(Middle(), 0, 0, "hook, time stands still");
		}
		public static void NoFloats() => WithoutFloats(() => {
			using var stage = new Stage("s = new(); full(s); " + Motion);
			Near(127, Pixel(stage.Picture(frames: 2), 48, 48)[0], 2, "empty motion");
			Assert.Equal("fxaa", (string)stage.Get("s:SetAntialias('taa')"));
		});

		public static void Joined() {
			NeedFloats();
			using var stage = new Stage("s = new(); a = card(s, -1.3, -4, 1.1, 4, 4); s:ObjSetTransform16(a, .9, -.3, 0, 0, .3, .9, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1)");
			int Steps(byte[] px) => Enumerable.Range(0, Size * Size).Count(i => px[i * 4] is > 60 and < 235);
			int hard = Steps(stage.Picture(frames: 2));
			Assert.Equal("taa", (string)stage.Get("s:SetAntialias('taa')"));
			var px = stage.Picture(frames: 24);
			Assert.Equal(1, Of(stage.Scene(), "taa"));
			Assert.True(Steps(px) > hard + 40, $"{Steps(px)} soft pixels, {hard} before");
			Same(px, stage.Picture(frames: 8), 40, "standing picture");
			// flat places keep their colour
			Near(255, Pixel(px, 48, 48)[0], 2, "card"); Near(40, Pixel(px, 4, 48)[0], 2, "background");
			// a cut starts from the new picture alone
			stage.Do("s:SetCameraPosition(3, 0, 0); s:CameraCut()");
			px = stage.Picture();
			Assert.True(Steps(px) <= hard + 12, $"{Steps(px)} pixels of the last place are left");
			stage.Do("s:SetAntialias('none')"); stage.Picture(frames: Lua3DScene.SpareFrames + 130);   // freed every 120 frames
			Assert.Null(Pictures(stage.Scene()));
		}

		// everything together: two scenes, other sizes, mirrors, multisampling
		public static void Together() => BothWays(way => {
			using var stage = new Stage("""
				for _, n in ipairs { 's', 'r' } do
					_G[n] = new(); full(_G[n]); _G[n]:SetAmbientOcclusion{ plain = true }; _G[n]:SetContactShadows{ plain = true }; _G[n]:SetAntialias('taa')
				end
				""");
			for (int i = 0; i < 3; i++) stage.Do("draw(s); draw(r)");
			byte[] a = Read(stage.Scene()), b = Read(stage.Scene("r"));
			Same(a, b, 24, way + ": two scenes");
			foreach (string set in new[] { "s:SetRenderScale(0.5)", "s:SetRenderScale(1)", "s:SetCameraOrtho(8)", "s:SetCameraOrtho(0); s:SetAntialias('msaa4')", "s:SetToneMap('aces')", "s:SetAntialias('taa', 0.8)", "s:SetShadows(false)", "s:SetLighting(false)" }) {
				stage.Do(set); stage.Picture(frames: 2);
				Assert.True(stage.Scene().GetShaderError() == "", stage.Scene().GetShaderError());
			}
		});

		public static void Arguments() {
			using var stage = new Stage("s = new()");
			void Fails(string call, string text) { string e = stage.Error(call); Assert.True(e.Contains(text), $"{call} said: {e}"); }
			Fails("s:SetAmbientOcclusion(1)", "a table of options"); Fails("s:SetAmbientOcclusion{ size = 1 }", "'size'"); Fails("s:SetAmbientOcclusion{ quality = 'best' }", "'quality' must be"); Fails("s:SetAmbientOcclusion{ radius = 0 }", "'radius'");
			Fails("s:SetContactShadows(true)", "a table of options"); Fails("s:SetContactShadows{ length = -1 }", "'length'");
			var s = stage.Scene();
			Assert.Null(s._ao); Assert.Null(s._contact);
			stage.Do("s:SetAmbientOcclusion{}; s:SetContactShadows{ quality = 'low' }");
			Assert.Equal((0.8, 1.0, null, false), (s._ao!.Radius, s._ao.Strength, s._ao.Quality, s._ao.Plain));
			Assert.Equal((0.4, "low"), (s._contact!.Length, s._contact.Quality));
		}
	}
}
