using System;
using System.Linq;
using Xunit;

namespace OpenTaikoTests.Gl {
	// spots, rectangles, layers and decals of materials
	internal static partial class GlMaterialChecks {
		// a white matte wall in front of the eye, without other light. Linear light: the picture is read back exactly
		private const string Wall = """
			s = new(); s:SetSun(0, 1, 0, 0, 0, 0); s:SetAmbient(0, 0, 0)
			matte = s:CreateMaterial { specular = 0 }
			wall = card(s, -6, -4, 6, 4, 4); s:ObjSetMaterial(wall, matte)
			""";
		private static double Linear(int v) { double c = v / 255.0; return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }

		/// <summary>The same lamps from the old block and from the blocks of the view.</summary>
		public static void LightBlocks() {
			using var stage = new Stage("""
				s = new(); s:SetSun(0, 1, 0, 0, 0, 0); s:SetAmbient(.1, .1, .1)
				local m = s:CreateMaterial { roughness = .4 }
				s:ObjSetMaterial(floor(s, -1.5), m)
				local mesh = ball(s)
				for i = 0, 11 do s:ObjSetMaterial(put(s, mesh, i % 4 * 2 - 3, -.8 + i // 4, 3 + i // 4 * 2, .6), m) end
				lamps = {}
				local r = 7
				local function n(a, b) r = (r * 1103515245 + 12345) % 2147483648; return a + (b - a) * (r // 65536 % 1000) / 999 end
				for i = 1, 40 do lamps[i] = s:CreateLight { position = { n(-6, 6), n(-1.4, 2), n(0, 9) }, color = { n(0, 1), n(0, 1), n(0, 1) }, intensity = n(.1, .5), range = i % 9 == 0 and 0 or n(1, 5) } end
				""");
			foreach (string view in new[] { "s:SetCameraPosition(0, .5, -2)", "s:SetCameraRoll(30)", "s:SetCameraRoll(0); s:SetCameraOrtho(6)" }) {
				stage.Do(view);
				var old = stage.Ready().Picture();
				if (view.Contains("Position")) Assert.Equal(0u, Part<uint>(stage, "_blockTex"));
				stage.Do("extra = s:CreateLight { type = 'spot', position = { 900, 0, 0 }, range = 1 }");
				var now = stage.Ready().Picture();
				Assert.True(Part<uint>(stage, "_blockTex") != 0, "no blocks");
				Assert.True(stage.Counter("passLights") > 10);
				Same(old, now, 2, 40, view);
				stage.Do("extra:Dispose()");
			}
		}
		private static T Part<T>(Stage stage, string name) => (T)Part(stage.Scene, name);

		public static void LightKinds() {
			using var stage = new Stage(Wall);
			stage.Do("s:SetLinearLight(true); a = s:CreateLight { position = { 0, 0, 0 }, intensity = 4, range = 0 }");
			var point = stage.Ready().Picture();
			// 45 degrees around the view: the wall is lit up to 4 from the middle
			stage.Do("a:Set { type = 'spot', direction = { 0, 0, 1 }, inner = 20, outer = 30 }");
			var spot = stage.Ready().Picture();
			for (int k = 0; k < 3; k++) Assert.InRange(At(spot, .5)[k] - At(point, .5)[k], -1, 1);
			Assert.True(At(point, .97)[0] > 40 && At(spot, .97)[0] == 0 && At(spot, .5, .96)[0] == 0, "light outside of the cone");
			Assert.True(At(spot, .5 + .5 * .47 * H / W)[0] is > 0 and var edge && edge < At(point, .5 + .5 * .47 * H / W)[0], "the cone has no soft edge");

			// a rectangle 3 in front of the wall: the light at its foot is the formula of two parallel plates
			stage.Do("a:Set { type = 'rect', position = { 0, 0, 1 }, size = { 2, 1 }, intensity = 2 }");
			static double Corner(double x, double y) { double p = Math.Sqrt(1 + x * x), q = Math.Sqrt(1 + y * y); return (x / p * Math.Atan(y / p) + y / q * Math.Atan(x / q)) / (2 * Math.PI); }
			double want = 2 * 4 * Corner(1 / 3.0, .5 / 3);
			var rect = stage.Ready().Picture();
			Assert.InRange(Linear(At(rect, .5)[0]), want * .95 - .002, want * 1.05 + .002);
			stage.Do("a:Set('direction', { 0, 0, -1 })");
			Assert.Equal(0, stage.Picture().Where((_, i) => i % 4 != 3).Max(v => (int)v));

			// in a mirror the rectangle shows with its own colour
			stage.Do("s:ObjSetMaterial(wall, s:CreateMaterial { metalness = 1, roughness = 0 }); a:Set { position = { 0, 0, -1 }, direction = { 0, 0, 1 }, size = { 4, 2 }, intensity = .5 }");
			var mirror = stage.Ready().Picture();
			Assert.InRange(Linear(At(mirror, .5)[0]), .45, .55);
			Assert.InRange(Linear(At(mirror, .9)[0]), 0, .02);
		}

		public static void LightImages() {
			using var stage = new Stage(Wall + """

				-- left red, right green, the lower half dark
				local p = {} for y = 0, 63 do for x = 0, 63 do p[#p + 1] = (x < 32 and 0xFF0000 or 0x00FF00) // (y < 32 and 1 or 4) & 0xFFFF00 end end
				s:RegisterTexture(8, p, 64, 64)
				s:SetLinearLight(true)
				a = s:CreateLight { type = 'spot', direction = { 0, 0, 1 }, inner = 40, outer = 44, intensity = 9, range = 0, image = 8 }
				""");
			var spot = stage.Ready().Picture();
			Assert.True(At(spot, .4, .4) is [> 60, < 20, _] && At(spot, .6, .4) is [< 20, > 60, _], $"left {string.Join('/', At(spot, .4, .4))} right {string.Join('/', At(spot, .6, .4))}");
			Assert.True(At(spot, .4, .4)[0] > At(spot, .4, .6)[0] + 20, "the picture is upside down");
			// seen in a mirror behind which nothing is: left and right are swapped, the top stays
			stage.Do("s:ObjSetMaterial(wall, s:CreateMaterial { metalness = 1, roughness = 0 }); a:Set { type = 'rect', position = { 0, 0, -1 }, size = { 6, 4 }, intensity = 1 }");
			var rect = stage.Ready().Picture();
			Assert.True(At(rect, .4, .4) is [< 40, > 60, _] && At(rect, .6, .4) is [> 60, < 40, _], $"left {string.Join('/', At(rect, .4, .4))} right {string.Join('/', At(rect, .6, .4))}");
			Assert.True(At(rect, .4, .4)[1] > At(rect, .4, .6)[1] + 20, "the reflection is upside down");
		}

		public static void LightLayers() {
			using var stage = new Stage("""
				s = new(); s:SetSun(0, 1, 0, 0, 0, 0); s:SetAmbient(0, 0, 0)
				local m = s:CreateMaterial { specular = 0 }
				left = card(s, -4, -2, 0, 2, 4); right = card(s, 0, -2, 4, 2, 4)
				s:ObjSetMaterial(left, m); s:ObjSetMaterial(right, m)
				a = s:CreateLight { position = { 0, 0, 2 }, intensity = 1, range = 12, layers = 1 }
				""");
			var both = stage.Ready().Picture();
			Assert.True(At(both, .35)[0] > 40 && At(both, .65)[0] > 40);
			foreach (var o in stage.Scene._objects.Values.TakeLast(1)) o.Layers = 2;
			var one = stage.Picture();
			Assert.True(At(one, .35)[0] == At(both, .35)[0] && At(one, .65)[0] == 0, "layer 2 is lit by a lamp for layer 1");
			stage.Do("a:Set('layers', 3)"); Same(both, stage.Picture(), 1, 0, "layers 1 and 2");
			stage.Do("a:Set('layers', 2)");
			var other = stage.Picture();
			Assert.True(At(other, .35)[0] == 0 && At(other, .65)[0] > 40, "layer 1 is lit by a lamp for layer 2");
		}

		public static void LightDecals() {
			using var stage = new Stage(Wall + """

				-- top left red, top right green, below blue, no hole
				local p = {} for y = 0, 63 do for x = 0, 63 do p[#p + 1] = y >= 32 and 0x0000FF or x < 32 and 0xFF0000 or 0x00FF00 end end
				s:RegisterTexture(8, p, 64, 64)
				s:SetAmbient(.5, .5, .5)
				""");
			var none = stage.Ready().Picture();
			stage.Do("d = s:CreateDecal { texture = 8, position = { 0, 0, 4 }, rotation = { 90, 0, 0 }, size = { 4, 4, .5 } }");
			var on = stage.Ready().Picture();
			// 4 of the 8 the view is high
			int[] tl = At(on, .45, .4), tr = At(on, .55, .4), low = At(on, .45, .6);
			Assert.True(tl[0] > 60 && tl[1] < 10 && tr[1] > 60 && tr[0] < 10 && low[2] > 60 && low[0] < 10, $"{string.Join('/', tl)}, {string.Join('/', tr)}, {string.Join('/', low)}");
			Assert.Equal(At(none, .1), At(on, .1)); Assert.Equal(At(none, .5, .1), At(on, .5, .1));
			stage.Do("d:Set('opacity', 0)"); Same(none, stage.Picture(), 0, 0, "opacity 0");
			stage.Do("d:Set { opacity = 1, layers = 2 }"); Same(none, stage.Picture(), 0, 0, "another layer");
			stage.Do("d:Set { layers = 1, rotation = { 0, 0, 0 } }"); Same(none, stage.Picture(), 0, 0, "seen from its edge");
			// a rough map on a shiny wall
			stage.Do("d:Set { rotation = { 90, 0, 0 }, texture = -1, normalMap = 3 }; s:SetAmbient(0, 0, 0); s:CreateLight { position = { 3, 0, 1 }, range = 0, intensity = 8 }");
			var bumps = stage.Ready().Picture();
			stage.Do("d:Set('normalMap', -1)");
			Assert.True(Darker(bumps, stage.Ready().Picture(), 2) > 50, "the normal map of a decal does not show");
			stage.Do("d:Dispose(); s:ClearLights()");
			Assert.Empty(stage.Scene._decals);
		}

		/// <summary>Nothing new is made for a scene of few point lamps. 200 lamps are all drawn.</summary>
		public static void LightObjects() {
			using var stage = new Stage(Wall);
			stage.Do("for i = 1, 20 do s:AddLightRanged(i / 4 - 2, 0, 3, 1, 1, 1, .1, 3) end");
			stage.Ready().Picture();
			Assert.Equal((0u, 0u), (Part<uint>(stage, "_blockTex"), Part<uint>(stage, "_blockUniforms")));
			// each lamp lights its own spot of the wall
			stage.Do("s:ClearLights(); for i = 0, 199 do s:AddLightRanged(i % 20 * .5 - 4.75, i // 20 * .7 - 3.15, 3.8, 1, 1, 1, 1, .3) end");
			var many = stage.Ready().Picture();
			Assert.True(stage.Counter("passLights") >= 100, $"{stage.Counter("passLights")} lamps");
			// 16 px a unit
			for (int i = 0; i < 200; i++) {
				double x = (i % 20 * .5 - 4.75) / 4 * H / W / 2 + .5, y = .5 - (i / 20 * .7 - 3.15) / 8;
				Assert.True(At(many, x, y)[0] > 40, $"lamp {i} is missing");
			}
			stage.Do("s:Dispose()");
		}
	}
}
