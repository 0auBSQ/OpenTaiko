using System;
using System.Collections;
using System.Linq;
using FDK;
using OpenTaiko;
using Silk.NET.OpenGLES;
using Xunit;

namespace OpenTaikoTests.Gl {
	// sun cascades and lamp shadows
	internal static unsafe partial class GlShadowChecks {
		private static int Dark(byte[] shadow, byte[] none) => Enumerable.Range(0, W * H).Count(i => none[i * 4] - shadow[i * 4] > 12);
		private static Lua3DScene Walls(int count = 3) {
			var s = Scene();
			for (int i = 0; i < count; i++) Place(s, Wall(s, i * 3 - 5, i - 2, i % 2 == 0 ? Stone : Holes), 0);
			return s;
		}
		private static uint Handle(Lua3DScene s, string name) => (uint)Field(Raster(s), name)!;

		public static void CascadesOff() {
			using var s = Walls();
			var single = Draw(s, 70);
			Assert.Equal((0u, 0u, 0u), (Handle(s, "_shadeBuf"), Handle(s, "_cascadeTex"), Handle(s, "_atlasTex")));
			s.SetShadowCascades(3);
			Draw(s, 3);
			Assert.True(Handle(s, "_cascadeTex") != 0 && Handle(s, "_shadowTex") == 0);
			s.SetShadowCascades(null);
			Same(Draw(s, 3), single, "back to the single map");
			Assert.Equal(0u, Handle(s, "_cascadeTex"));
			s.SetShadowCascades("auto"); s.ClearRenderCaches();
			Draw(s, 2);
			s.SetShadows(false);
			Draw(s, 2);
		}

		public static void CascadesReceive() {
			foreach (string kind in new[] { "plain", "filtered", "material" }) {
				using var s = Walls();
				if (kind == "filtered") s.SetShadowFilter(1, 0);
				if (kind == "material") foreach (int id in s._objects.Keys.ToArray()) s.ObjSetMaterial(id, s.CreateMaterial(new System.Collections.Generic.Dictionary<string, object?>()));
				s.SetShadows(false); Draw(s, 3); Settle(s); var none = Draw(s, 4);
				s.SetShadows(true); Draw(s, 3); Settle(s); int one = Dark(Draw(s, 4), none);
				Assert.True(one > 300, $"{kind}: {one} pixels with the single map");
				foreach (var setup in new Lua3DScene.CascadeSetup[] { new(1, 40), new(2, 60), new(4), new(3, Contact: 1), new(3, Size: 512) }) {
					s._cascades = setup; Draw(s, 3); Settle(s);
					int many = Dark(Draw(s, 4), none);
					Assert.True(Math.Abs(many - one) < one * .25, $"{kind}: {many} pixels with {setup}, {one} with the single map");
				}
				// orthographic, and a view a mirror could have
				s._cascades = new(2, 40);
				s.SetCameraOrtho(14); s.SetShadows(false); none = Draw(s, 3); s.SetShadows(true);
				Assert.True(Dark(Draw(s, 3), none) > 200, kind + ", orthographic");
			}
		}

		public static void CascadesCached() {
			using var s = Walls();
			s._cascades = new(4);
			Draw(s, 1); Assert.Equal(4, Counter(s, "cascadeDraws"));
			Draw(s, 3); Assert.Equal(0, Counter(s, "cascadeDraws"));
			// a moved caster: both near maps at once, one far map a frame
			int box = Wall(s, 1, -3, Stone); Place(s, box, 0);
			Draw(s, 1); Assert.InRange(Counter(s, "cascadeDraws"), 1, 3);
			Draw(s, 4); Assert.Equal(0, Counter(s, "cascadeDraws"));
			// a small step of the eye keeps the far ones
			s.SetCameraPosition(0.4, 9, -9);
			Draw(s, 1); Assert.InRange(Counter(s, "cascadeDraws"), 0, 2);
			s.SetSun(.6, .7, .2, .8, .8, .7);
			Draw(s, 1); Assert.Equal(4, Counter(s, "cascadeDraws"));
		}

		// the texels stay where they are in the world
		public static void CascadesGrid() {
			using var s = Walls();
			s._cascades = new(3, 80);
			double[] Corner() {
				Draw(s, 1);
				double size = (int)Field(Raster(s), "_cascadeSize")!;
				return ((IEnumerable)Field(Raster(s), "_cascades")!).Cast<object>().SelectMany(c => {
					var m = (float[])Field(c, "Vp")!;
					return new[] { m[0] * size, m[1] * size, (m[12] * .5 + .5) * size, (m[13] * .5 + .5) * size };
				}).ToArray();
			}
			var first = Corner();
			for (int step = 1; step < 6; step++) {
				s.SetCameraPosition(step * .137, 9, -9 + step * .291); s.SetCameraAngles(step * 7, -45);
				var now = Corner();
				for (int k = 0; k < now.Length; k += 4) {
					Assert.Equal(first[k], now[k], 3); Assert.Equal(first[k + 1], now[k + 1], 3);
					foreach (int i in new[] { k + 2, k + 3 }) {
						double off = Math.Abs(now[i] - first[i] - Math.Round(now[i] - first[i]));
						Assert.True(off < .02, $"map {k / 4} moved by a part of a texel: {off}");
					}
				}
			}
		}

		public static void CascadesHooks() {
			using var moved = Casters(Push); using var there = Casters(Push, true, 3, 6); using var rest = Casters(Push, false);
			foreach (var s in new[] { moved, there, rest }) s._cascades = new(2, 40);
			var picture = Draw(moved);
			Same(picture, Draw(there), "moved by the hook and moved", 3);
			Differ(picture, Draw(rest), "shadow left behind");
		}

		private static void Lamp(Lua3DScene s, double x, double y, double z, double range = 9) {
			s.AddLightRanged(x, y, z, 1, .8, .5, 1.6, range);
			var l = s._lights[^1]; l.Shadow = true; s._lights[^1] = l;
		}
		private static Lua3DScene Night(int walls = 3) { var s = Walls(walls); s.SetSun(0, 1, 0, 0, 0, 0); s.SetAmbient(.2, .2, .25); s._lampShadows = new(12, 1024, 6); return s; }

		// material programs are built beside the frames
		private static void Settle(Lua3DScene s) { for (int i = 0; i < 3000 && HdrChecks.Stage.Builds(s); i++) { System.Threading.Thread.Sleep(5); Draw(s, 1); } }

		public static void LampShadows() {
			foreach (string kind in new[] { "plain", "filtered", "contact" }) {
				using var s = Night();
				if (kind == "filtered") s.SetShadowFilter(1, 0);
				if (kind == "contact") s._lampShadows = s._lampShadows with { Contact = 1 };
				Lamp(s, -1, 4, -4, 30);
				var l = s._lights[0]; l.Shadow = false; s._lights[0] = l;
				var none = Draw(s, 3);
				Assert.Equal(0u, Handle(s, "_atlasTex"));
				l.Shadow = true; s._lights[0] = l;
				Draw(s, 3); Settle(s);
				var dark = Draw(s, 3);
				Assert.True(Dark(dark, none) > 150, $"{kind}: {Dark(dark, none)} darker pixels");
				Assert.Equal((6, 0), (Counter(s, "lampViews"), Counter(s, "lampTiles")));
				// a caster that moves
				int id = Wall(s, 1, -3, Stone); Place(s, id, 0);
				Draw(s, 1); Assert.InRange(Counter(s, "lampTiles"), 1, 6);
				Draw(s, 1); Assert.Equal(0, Counter(s, "lampTiles"));
				s.ObjSetVisible(id, false);
				Same(Draw(s, 2), dark, kind + ": the caster is gone");
				// a spot from above, out to the side it lights nothing
				l = s._lights[0]; (l.Kind, l.Dx, l.Dy, l.Dz, l.CosIn, l.CosOut) = (1, 0, -1, 0, .8, .7); s._lights[0] = l;
				Draw(s, 2); Assert.Equal(1, Counter(s, "lampViews"));
				// next to the sun and its cascades
				s.SetSun(-.5, .8, .5, .4, .4, .4); s._cascades = new(2, 40);
				Draw(s, 3); s._cascades = null; Draw(s, 3);
			}
		}

		public static void LampLimits() {
			using var s = Night();
			for (int i = 0; i < 4; i++) Lamp(s, i * 3 - 4, 3, -3, 7);
			Draw(s, 1); Assert.Equal((6, 6), (Counter(s, "lampViews"), Counter(s, "lampTiles")));
			Draw(s, 1); Assert.Equal(12, Counter(s, "lampViews"));
			Assert.Equal(2, s._lights.Count(l => l.ShadowTile > 0));
			s._lampShadows = s._lampShadows with { Tiles = 0 };
			Draw(s, 1);
			Assert.True(Handle(s, "_atlasTex") == 0 && s._lights.All(l => l.ShadowTile == 0));
			// more lamps than the atlas has room for
			s._lampShadows = new(48, 256, 48);
			for (int i = 0; i < 4; i++) Lamp(s, i * 3 - 4, 3, 2, 7);
			Draw(s, 4);
			int with = s._lights.Count(l => l.ShadowTile > 0);
			Assert.InRange(with, 1, 2);
			Draw(s, 1); Assert.Equal(0, Counter(s, "lampTiles"));
			s.ClearLights(); Draw(s, 2);
		}

		public static void LampScenes() {
			using var a = Night(); using var b = Night(1);
			Lamp(a, -1, 4, -4); Lamp(b, 2, 5, -2); b.SetSun(-.5, .8, .5, .8, .8, .7); b._cascades = new(3, 60);
			var one = Draw(a, 3); var two = Draw(b, 3);
			for (int i = 0; i < 2; i++) { Same(Draw(a, 1), one, "first scene", 1); Same(Draw(b, 1), two, "second scene", 1); }
			using (var plain = Walls()) Draw(plain, 3);
			Same(Draw(a, 1), one, "after a scene without the calls", 1);
		}
	}
}
