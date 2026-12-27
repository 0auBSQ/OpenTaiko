using System;
using System.Collections.Generic;
using System.Linq;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests.Gl {
	// terrain of CreateTerrain
	internal static partial class GlMaterialChecks {
		private const string WhiteLook = "s = new(); white = s:CreateMaterial { model = 'unlit' }";
		private static LuaHeightfield Hills(int n, Func<int, int, double> y) {
			var d = new ushort[n * n];
			for (int z = 0; z < n; z++) for (int x = 0; x < n; x++) d[z * n + x] = (ushort)(65535 * Math.Clamp(y(x, z), 0, 1));
			return new LuaHeightfield(d, n, n);
		}
		private static double Wave(int x, int z) => .5 + .3 * Math.Sin(x * .13) * Math.Cos(z * .11) + .1 * Math.Sin(x * .7 + z * .5);
		private static Dictionary<string, object?> Given(params (string, object?)[] values) => values.ToDictionary(v => v.Item1, v => v.Item2);
		private static object?[] Items(params object?[] values) => values;
		private static int Terrain(Stage stage, params (string, object?)[] values) {
			int id = stage.Scene.CreateTerrain(Given(values));
			stage.Do($"land = {id}");
			return id;
		}
		private static int Holes(byte[] px) => Count(px, (r, g, b) => r < 200);

		// white ground under the eye: every other pixel is a crack
		public static void GroundIsClosed() {
			using var stage = new Stage(WhiteLook);
			Terrain(stage, ("heights", Hills(513, Wave)), ("cell", 1.0), ("maxY", 12.0), ("detail", .1));
			stage.Do("s:ObjSetMaterial(land, white); s:SetCameraFov(60)");
			foreach (string view in new[] { "s:SetCameraPosition(256, 40, 40); s:SetCameraAngles(0, -38)", "s:SetCameraPosition(256, 120, 60); s:SetCameraAngles(20, -62)", "s:SetCameraPosition(140, 16, 140); s:SetCameraAngles(45, -40)",
				"s:SetCameraAngles(45, -65); s:SetCameraRoll(35)", "s:SetCameraRoll(0); s:SetCameraOrtho(120); s:SetCameraPosition(256, 200, 200); s:SetCameraAngles(10, -70)", "s:SetCameraOrtho(240)" }) {
				stage.Do(view);
				var px = stage.Ready().Picture();
				Assert.True(Holes(px) == 0, $"{Holes(px)} pixels show through: {view}");
				Assert.InRange(stage.Counter("groundNodes"), 1, 900);
			}
			// the coarse levels are in use
			stage.Do("s:SetCameraOrtho(0); s:SetCameraPosition(256, 120, 60); s:SetCameraAngles(20, -62)");
			stage.Picture();
			Assert.True(((List<GroundNode>)Part(stage.Scene, "_nodes")).Select(n => n.Step).Distinct().Count() > 1);
		}

		// the same outline as the quads of a height map
		public static void GroundLikeQuads() {
			const int N = 40;
			var field = Hills(N, Wave);
			byte[] Outline(bool quads) {
				using var stage = new Stage(WhiteLook);
				if (quads) {
					int id = stage.Scene.NewObject(); double Y(int x, int z) => field.At(x, z) * 9;
					for (int z = 0; z < N - 1; z++) for (int x = 0; x < N - 1; x++) stage.Scene.ObjAddQuadTex(id, x, Y(x, z), z, x, Y(x, z + 1), z + 1, x + 1, Y(x + 1, z + 1), z + 1, x + 1, Y(x + 1, z), z, 1, 1, 1, 1);
					stage.Do($"land = {id}");
				} else Terrain(stage, ("heights", field), ("maxY", 9.0));
				stage.Do("s:ObjSetMaterial(land, white); s:ObjSetTransform16(land, .8, 0, .6, -30, 0, 1, 0, -8, -.6, 0, .8, 14, 0, 0, 0, 1)");
				return stage.Ready().Picture();
			}
			var a = Outline(true); var b = Outline(false);
			Assert.InRange(Holes(a), W * H / 20, W * H * 19 / 20);
			Same(a, b, 8, 60, "outline");
		}

		public static void GroundLayers() {
			using var stage = new Stage("s = new(); s:SetSun(0, 1, 0, 0, 0, 0); s:SetAmbient(1, 1, 1); s:SetCameraFov(60); matte = s:CreateMaterial { specular = 0 }");
			// left red, right green, a cliff in blue, the top in white
			var paint = new LuaSplatmap(new byte[4], new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 0, 255, 0, 0, 0, 255, 0, 0 }, 4, 1);
			double Step(int x, int z) => z < 40 ? 0 : z > 44 ? 1 : (z - 40) / 4.0;
			var red = Given(("color", 1.0), ("tint", Items(1.0, 0.0, 0.0))); var green = Given(("color", 1.0), ("tint", Items(0.0, 1.0, 0.0)));
			var blue = Given(("color", 1.0), ("tint", Items(0.0, 0.0, 1.0)), ("slope", Items(40.0, 90.0)), ("steep", true));
			Terrain(stage, ("heights", Hills(65, Step)), ("maxY", 12.0), ("weights", paint), ("blend", .2), ("layers", Items(red, green, blue, Given(("altitude", Items(11.0, 99.0, .5))))));
			stage.Do("s:ObjSetMaterial(land, matte); s:SetCameraPosition(32, 26, 16); s:SetCameraAngles(0, -30)");
			var px = stage.Ready().Picture();
			void Is(int[] c, int r, int g, int b, string what) => Assert.True(Math.Abs(c[0] - r) + Math.Abs(c[1] - g) + Math.Abs(c[2] - b) < 12, $"{what}: {c[0]} {c[1]} {c[2]}");
			Is(At(px, .1, .95), 255, 0, 0, "left"); Is(At(px, .9, .95), 0, 255, 0, "right");
			Assert.True(Count(px, (r, g, b) => b > 240 && r < 12 && g < 12) > 200, "no cliff");
			Assert.True(Count(px, (r, g, b) => r > 240 && g > 240 && b > 240) > 200, "no top");

			// a change keeps the rest
			stage.Do("s:SetTerrain(land, { layers = { { color = 1, tint = { 0, 0, 1 } } } })");
			Is(At(stage.Ready().Picture(), .1, .95), 0, 0, 255, "one layer");
			// picture, normal and height in the arrays
			stage.Do("s:SetTerrain(land, { layers = { { color = 4, normal = 3, orm = 1, height = 4, size = 2 }, { color = 2, size = 3 } } })");
			stage.Ready().Picture(125);
			Assert.Equal(3, Held(stage.Scene, "_groundArrays"));
		}

		public static void GroundInTheLight() {
			// a wall of ground between the sun and the flat part
			double Wall(int x, int z) => z is > 30 and < 34 ? 1 : 0;
			using var stage = new Stage("s = new(); s:SetAmbient(.2, .2, .2); s:SetSun(0, .6, .8, .8, .8, .8); s:SetShadows(true); s:SetShadowFocus(32, 0, 26); s:SetCameraFov(60); matte = s:CreateMaterial { specular = 0 }");
			Terrain(stage, ("heights", Hills(65, Wall)), ("maxY", 8.0));
			stage.Do("s:ObjSetMaterial(land, matte); s:SetCameraPosition(32, 20, 10); s:SetCameraAngles(0, -60)");
			void Falls(string on, string off, string what) {
				stage.Do(on); var with = stage.Ready().Picture();
				stage.Do(off); var without = stage.Ready().Picture();
				Assert.True(Darker(with, without, 30) > 400, $"{what}: {Darker(with, without, 30)} pixels");
			}
			Falls("s:ObjSetCastShadow(land, true)", "s:ObjSetCastShadow(land, false)", "one map");
			stage.Do("s:SetShadowCascades { count = 3, distance = 80 }");
			Falls("s:ObjSetCastShadow(land, true)", "s:ObjSetCastShadow(land, false)", "cascades");
			stage.Do("s:SetSun(0, 1, 0, 0, 0, 0); s:SetLampShadows { tiles = 6 }; lamp = s:CreateLight { position = { 32, 4, 38 }, intensity = 400, range = 40, shadow = true }");
			Falls("s:ObjSetCastShadow(land, true)", "s:ObjSetCastShadow(land, false)", "lamp");
			// decal
			stage.Do("lamp:Dispose()");
			Falls("mark = s:CreateDecal { texture = 4, position = { 32, 0, 22 }, size = { 10, 10, 4 } }; s:SetAmbient(.8, .8, .8)", "mark:Dispose()", "decal");
		}

		// prepass, occlusion, motion, a mirror
		public static void GroundPasses() {
			using var stage = new Stage(WhiteLook + "; s:SetCameraFov(60); s:SetReflectionGpu(true)");
			Terrain(stage, ("heights", Hills(257, Wave)), ("maxY", 10.0));
			stage.Do("s:SetCameraPosition(128, 22, 100); s:SetCameraAngles(0, -40)");
			var bare = stage.Ready().Picture();
			stage.Do("s:SetAmbientOcclusion { radius = 2, strength = 2 }");
			var closed = stage.Ready().Picture();
			Assert.Equal(1, stage.Counter("prepass"));
			Assert.True(Darker(closed, bare, 3) > 500, "no occlusion on the ground");
			stage.Do("s:SetAntialias('taa')");
			stage.Ready().Picture(12);
			stage.Do("s:SetAntialias('none'); s:SetAmbientOcclusion(nil); s:ObjSetMaterial(land, white)");
			stage.Ready().Picture();
			stage.Do("s:SetCameraPosition(0, 500, 0); s:SetCameraAngles(0, 0); view = card(s, -9, 491, 9, 509, 5, 21); s:ObjSetMaterial(view, white); function look() for _ = 1, 4 do s:RenderView(21, 128, 30, 100, 0, -45, 60, 0, 0, 0, 0); draw(s) end end; look()");
			stage.Ready(); stage.Do("look()");
			Assert.Equal(0, Holes(stage.Picture(1)));
		}

		// nothing is made without a terrain, nothing is left after it
		public static void GroundLife() {
			using var stage = new Stage(WhiteLook + "; card(s, -1, -1, 1, 1, 3)");
			var before = stage.Ready().Picture();
			void Empty(string when) {
				foreach (string name in new[] { "_grounds", "_groundArrays" }) Assert.True(Held(stage.Scene, name) == 0, $"{name} {when}");
				foreach (string name in new[] { "_groundVao", "_groundNodes" }) Assert.True(Part<uint>(stage, name) == 0, $"{name} {when}");
			}
			Empty("before");
			long bytes = ((GpuRasterizer)Renderer(stage.Scene)).Asked().textures;
			int id = Terrain(stage, ("heights", Hills(65, Wave)), ("layers", Items(Given(("color", 1.0)), Given(("color", 4.0), ("slope", Items(20.0, 90.0))))));
			stage.Do("s:ObjSetTransform16(land, 1, 0, 0, -30, 0, 1, 0, -5, 0, 0, 1, -5, 0, 0, 0, 1)");
			stage.Ready().Picture();
			Assert.Equal(1, Held(stage.Scene, "_grounds")); Assert.Equal(1, Held(stage.Scene, "_groundArrays"));
			Assert.True(((GpuRasterizer)Renderer(stage.Scene)).Asked().textures > bytes + 2 * 65 * 65);
			// two of them share the pictures
			Terrain(stage, ("heights", Hills(33, Wave)), ("layers", Items(Given(("color", 1.0)), Given(("color", 4.0)))));
			stage.Ready().Picture();
			Assert.Equal(2, Held(stage.Scene, "_grounds")); Assert.Equal(1, Held(stage.Scene, "_groundArrays"));
			stage.Do($"s:DeleteObject(land); s:DeleteObject({id})");
			var after = stage.Picture(125);
			Empty("after");
			Same(before, after, 0, 0, "without the terrain");
		}
	}
}
