using System;
using System.IO;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests.Gl {
	// thickness, bent normal, mask, displacement, and textures under materials
	internal static partial class GlMaterialChecks {
		private static byte[] Shown(string script, int frames = 4) { using var stage = new Stage("s = new()\n" + script); return stage.Ready().Picture(frames); }

		// sun straight behind the card, the camera sees the dark side
		private const string Behind = "s:SetSun(0, 0, 1, .8, .8, .8); s:SetAmbient(.2, .2, .2); ";
		public static void LightThrough() {
			int[] Card(string keys, string more = "") => At(Shown($"{Behind}s:ObjSetMaterial(card(s, -4, -3, 4, 3, 4), s:CreateMaterial {{ {keys} }}); {more}"), .5);
			foreach (string model in new[] { "standard", "skin", "foliage" }) {
				string m = $"model = '{model}'";
				var none = Card(m); var thin = Card(m + ", thickness = .1"); var thick = Card(m + ", thickness = 2");
				string all = $"{model}: {string.Join('/', none)} without, {string.Join('/', thin)} thin, {string.Join('/', thick)} thick";
				Assert.True(thin[0] > none[0] + 15 && thin[0] > thick[0] + 15, all);
				if (model == "skin") Assert.True(thick[0] >= thick[2] && Card(m + ", thickness = .5") is var c && c[0] > c[2] + 10, all + ", no red light");
				// green of the map times the number, 1 without a number
				Assert.Equal(Card(m + ", thickness = 1"), Card(m + ", thicknessMap = 1"));
				Assert.Equal(Card(m + ", thickness = .3"), Card(m + ", thicknessMap = 1, thickness = .3"));
				var black = Card(m + ", thicknessMap = 9, thickness = 3", "s:RegisterTexture(9, { 0, 0, 0, 0 }, 2, 2)");
				Assert.True(black[0] >= thin[0], $"{all}, {string.Join('/', black)} with a black map");
				// a snippet
				Assert.Equal(Card(m + ", thickness = .3"), Card(m + ", thickness = 3, code = { surface = 's.thickness = .3;' }"));
			}
			// the look from before
			const string lamps = "s:AddLightRanged(1, 1, 2, .6, .4, .3, 1, 6); s:SetShadows(true); s:CreateLight { type = 'rect', position = { 3, 2, 6 }, direction = { -1, -1, -1 }, size = { 2, 1 }, intensity = 2, range = 12 }";
			foreach (string model in new[] { "standard", "skin", "foliage" }) {
				string Ball(string keys) => $"{Behind}{lamps}; s:ObjSetMaterial(put(s, ball(s), 0, 0, 3), s:CreateMaterial {{ model = '{model}', {keys} }}); ";
				var plain = Shown(Ball(""));
				Same(plain, Shown(Ball("use = 'thickness'")), 1, 0, model + ", program with thickness");
				if (model == "foliage") Same(Shown(Ball("") + "s:SetShadows(false)"), Shown(Ball("thickness = math.log(2)") + "s:SetShadows(false)"), 1, 0, "foliage as before");
			}
			// the card's own shadow leaves the light that comes through
			const string shadow = "s:SetShadowFocus(0, 0, 4); s:SetShadowArea(12); s:SetShadows(true)";
			var free = Card("thickness = .1"); var held = Card("thickness = .1", shadow);
			Assert.True(Math.Abs(free[0] - held[0]) <= 12, $"{free[0]} without, {held[0]} with shadows");
		}

		// normals along the card: the sign of dot(normal, face) is rounding there
		public static void LeafNormals() {
			const string light = "s:SetSun(0, 1, 0, .6, .6, .6); s:SetAmbient(.1, .1, .1); ";
			byte[] Card(double lean, double turn, string model) => Shown(light + FormattableString.Invariant($$"""
				local v, n, c, k = {}, { {{lean}}, 1, 0 }, math.cos({{turn}}), math.sin({{turn}})
				for _, p in ipairs { { -1, -1 }, { -1, 1 }, { 1, 1 }, { -1, -1 }, { 1, 1 }, { 1, -1 } } do
					v[#v + 1] = string.pack("<ffffffff", p[1] * 6 * c, p[2] * 6, 4 + p[1] * 6 * k, -n[1] * k, n[2], n[1] * c, 0, 0)
				end
				local mesh = s:CreateMesh { attributes = { "position", "normal", "uv" }, count = 6, texture = 1 }; mesh:SetVertices(table.concat(v))
				s:ObjSetMaterial(put(s, mesh, 0, 0, 0), s:CreateMaterial { model = "{{model}}", roughness = 1 })
				"""));
			foreach (double turn in new[] { 0, 0.3, -0.37 }) {
				var along = Card(0, turn, "foliage");
				int lit = At(along, .5)[0];
				Assert.True(lit > 100, $"turn {turn}: the card is dark, {lit}");
				foreach (double lean in new[] { -1e-3, -1e-7, 1e-7, 1e-3 }) {
					var px = Card(lean, turn, "foliage");
					foreach (double x in new[] { .35, .5, .65 }) foreach (double y in new[] { .35, .5, .65 }) Assert.True(Math.Abs(At(px, x, y)[0] - lit) <= 3, $"turn {turn}, lean {lean}: {At(px, x, y)[0]} at {x} {y}, {lit} in the middle");
				}
			}
			// a back side still turns its normal
			var back = At(Card(-5, 0, "foliage"), .5)[0]; var front = At(Card(5, 0, "foliage"), .5)[0];
			Assert.True(Math.Abs(back - front) <= 3, $"{front} from the front, {back} from the back");
		}

		public static void BentNormals() {
			const string sky = "s:SetSun(0, 1, 0, 0, 0, 0); s:SetAmbient(0, 0, 0); s:SetEnvironment { from = 'gradient', horizon = { .2, .2, .2 }, top = { 0, 0, 1 }, bottom = { 1, 0, 0 } }; "
				+ "for id, c in pairs { [10] = 0x8080FF, [11] = 0x80E0C0, [12] = 0x8020C0, [13] = 0xC0FFFF } do s:RegisterTexture(id, { c, c, c, c }, 2, 2) end ";
			byte[] Ball(string keys) => Shown($"{sky}s:ObjSetMaterial(put(s, ball(s), 0, 0, 3), s:CreateMaterial {{ {keys} }})");
			var plain = Ball("specular = 0");
			Same(plain, Ball("specular = 0, bentNormalMap = 10"), 2, 0, "a straight map");
			var up = At(Ball("specular = 0, bentNormalMap = 11"), .5); var down = At(Ball("specular = 0, bentNormalMap = 12"), .5);
			string all = $"{string.Join('/', At(plain, .5))} plain, {string.Join('/', up)} and {string.Join('/', down)} bent";
			Assert.True(Math.Abs(up[2] - down[2]) > 20 && Math.Abs(up[0] - down[0]) > 20 && (up[2] > down[2]) != (up[0] > down[0]), all);
			// the other green direction
			var turned = At(Ball("specular = 0, bentNormalMap = 12, normalGreenDown = true"), .5);
			for (int k = 0; k < 3; k++) Assert.True(Math.Abs(turned[k] - up[k]) <= 2, $"{all}, {string.Join('/', turned)} green down");
			// reflections of the closed side get darker, none brighter
			string even = sky.Replace("horizon = { .2, .2, .2 }, top = { 0, 0, 1 }, bottom = { 1, 0, 0 }", "horizon = { .8, .8, .8 }"); byte[] Metal(string keys) => Shown($"{even}s:ObjSetMaterial(put(s, ball(s), 0, 0, 3), s:CreateMaterial {{ metalness = 1, roughness = .3, ormMap = 13, {keys} }})");
			var bright = Metal(""); var closed = Metal("bentNormalMap = 11");
			Same(bright, Metal("bentNormalMap = 10"), 2, 0, "a straight map, reflections");
			Assert.True(Darker(closed, bright, 8) > 50, "no reflection is lost");
			for (int i = 0; i < bright.Length; i++) Assert.True(closed[i] <= bright[i] + 1, "a reflection gets brighter");
		}

		public static void MaskInCode() {
			byte[] Card(string keys) => Shown($"s:SetTextureFilter(4, 'linear'); s:ObjSetMaterial(card(s, -4, -3, 4, 3, 4), s:CreateMaterial {{ model = 'unlit', {keys} }})");
			Same(Card("colorMap = 4"), Card("maskMap = 4, code = { surface = 's.color = toLinear(s.mask.rgb);' }"), 3, 0, "the mask as colour");
			Same(Card("colorMap = { tex = 4, scale = 3 }"), Card("maskMap = { tex = 4, scale = 3 }, code = { surface = 's.color = toLinear(s.mask.rgb);' }"), 3, 0, "with its own uv");
			Assert.Equal(new[] { 0, 255, 0 }, At(Card("maskMap = 4, code = { surface = 's.color = vec3(0., s.mask.a, 0.);' }"), .5));
			// none: 0
			Assert.Equal(new[] { 0, 0, 255 }, At(Card("code = { surface = 's.color = s.mask == vec4(0.) ? vec3(0., 0., 1.) : vec3(1., 0., 0.);' }"), .5));
			Same(Card("color = { 1, 1, 1 }"), Card("maskMap = 4"), 0, 0, "a mask nobody reads");
		}

		// a white map moves a ball to a larger ball
		public static void Displaced() {
			string Ball(string keys, string k = "1", string x = "0", string y = "2", string z = "0") => $"id = put(s, mesh or ball(s), {x}, {y}, {z}, {k}); m = s:CreateMaterial {{ {keys} }}; s:ObjSetMaterial(id, m); ";
			const string White = "displacementMap = 1, displacementScale = .5";
			void Like(string what, string large, string moved, int by = 2, int pixels = 90) => Same(Shown(large), Shown(moved), by, pixels, what);
			foreach (string keys in new[] { "model = 'unlit', color = { 1, .2, .1 }", "specular = 0" }) Like("outwards: " + keys, $"{Above}; " + Ball(keys, "1.5"), $"{Above}; " + Ball($"{keys}, {White}"));
			Like("inwards", $"{Above}; " + Ball("specular = 0", ".5"), $"{Above}; " + Ball("specular = 0, displacementMap = 1, displacementScale = -.5"));
			Like("a black map", $"{Above}; " + Ball("specular = 0"), $"{Above}; s:RegisterTexture(9, {{ 0, 0, 0, 0 }}, 2, 2); " + Ball("specular = 0, displacementMap = 9, displacementScale = 3"), 1, 0);
			// shadow, also under own code and from a cut-out
			string floor = $"{Above}; s:SetShadows(true); s:ObjSetMaterial(floor(s, 0), s:CreateMaterial {{ specular = 0 }}); ";
			Assert.True(Darker(Shown(floor + Ball("specular = 0", "1.5", "0", "2.5")), Shown(floor + Ball("specular = 0", "1", "0", "2.5")), 15) > 100, "the shadows look alike");
			Like("shadow", floor + Ball("specular = 0", "1.5", "0", "2.5"), floor + Ball("specular = 0, " + White, "1", "0", "2.5"), 12, 150);
			Like("shadow under code", floor + Ball("specular = 0", "1.5", "1", "2.5"), floor + Ball($"specular = 0, {White}, code = {{ position = 'v.world.x += 1.0;' }}", "1", "0", "2.5"), 12, 150);
			// prepass
			string screen = floor + "s:SetAmbientOcclusion { radius = 1, strength = 1 }; ";
			Like("occlusion", screen + Ball("specular = 0", "1.5", "0", "1.4"), screen + Ball("specular = 0, " + White, "1", "0", "1.4"), 12, 150);
			// at the edge of the picture: the unmoved ball is outside
			Like("at the edge", Ball("specular = 0", "3", "-8.2", "0", "5"), Ball("specular = 0, displacementMap = 1, displacementScale = 2", "1", "-8.2", "0", "5"), 2, 120);
			Assert.True(Count(Shown(Ball("model = 'unlit', color = { 1, 0, 0 }", "3", "-8.2", "0", "5")), (r, g, b) => r > 200 && g < 60) > 30, "nothing at the edge");
			// a mirrored mesh, and many copies
			Like("mirrored", $"{Above}; " + Ball("specular = 0", "1.5"), $"{Above}; " + Ball("specular = 0, " + White) + "s:ObjSetTransform16(id, -1, 0, 0, 0, 0, 1, 0, 2, 0, 0, 1, 0, 0, 0, 0, 1)");
			string Many(string join, string keys, string k) => $"{floor}s:SetInstanceProps({join}); local mesh, m = ball(s), s:CreateMaterial {{ specular = 0, {keys} }}; for i = 0, 39 do s:ObjSetMaterial(put(s, mesh, (i % 8 - 3.5), .6, (i // 8 - 2), {k}), m) end";
			var alone = Shown(Many("false", White, ".25"));
			Same(alone, Shown(Many("true", White, ".25")), 12, 60, "copies");
			Same(alone, Shown(Many("true", "", ".375")), 12, 200, "copies as larger balls");
			// a map set later and changed
			using var stage = new Stage($"s = new(); {floor}{Ball("specular = 0", "1", "0", "2.5")}");
			var first = stage.Ready().Picture();
			stage.Do($"m:Set {{ {White} }}"); var later = stage.Ready().Picture();
			Same(Shown(floor + Ball("specular = 0", "1.5", "0", "2.5")), later, 12, 150, "set later");
			stage.Do("s:RegisterTexture(1, { 0, 0, 0, 0 }, 2, 2)");
			Assert.True(Darker(later, stage.Picture(), 15) + Darker(stage.Picture(), later, 15) > 100, "new pixels do not move it");
			stage.Do("m:Set('displacementMap', nil); s:RegisterTexture(1, { 0xFFFFFF, 0xFFFFFF, 0xFFFFFF, 0xFFFFFF }, 2, 2)");
			Same(first, stage.Ready().Picture(), 1, 0, "without again");
			stage.Do("m:Dispose()"); stage.Picture();
			Assert.Equal(0, Held(stage.Scene, "_layerArrays"));
		}

		// ── textures under materials and beside them ──
		// passes of a smaller size, their middles lie on the corners of depth texels
		public static void NormalsOfSmallPasses() {
			const string show = "s:SetPostPass('show', 'void main(){ frag = vec4(viewNormal(gl_FragCoord.xy / uRes) * .5 + .5, 1.); }'";
			foreach (var (w, h) in new[] { (W, H), (384, 216), (480, 270), (640, 360), (720, 406) }) {
				using var stage = new Stage($"s = SCENE3D:CreateScene({w}, {h}); s:RegisterTexture(1, {{ 0xFFFFFF, 0xFFFFFF, 0xFFFFFF, 0xFFFFFF }}, 2, 2); s:SetCameraPosition(0, 0, 0); s:SetCameraFov(90); floor(s, -1); s:SetCameraAngles(0, -20); {show})");
				var full = stage.Picture();
				foreach (string scale in new[] { ".5", ".25" }) {
					stage.Do($"{show}, {scale})");
					var px = stage.Picture(); int off = 0;
					for (int y = h * 3 / 5; y < h - 8; y++) for (int x = 8; x < w - 8; x++) { int i = (y * w + x) * 4; if (Math.Abs(px[i] - full[i]) > 3 || Math.Abs(px[i + 1] - full[i + 1]) > 3 || Math.Abs(px[i + 2] - full[i + 2]) > 3) off++; }
					Assert.True(off == 0, $"{w} x {h}, scale {scale}: {off} pixels have another normal on a flat floor");
				}
			}
		}

		// a texture of one colour that moves
		public static void OneColourMoves() {
			byte[] Picture(string moving, string more = "") => Shown("for id, c in pairs { [5] = 0xE02020, [6] = 0x20E020, [7] = 0x2020E0 } do local p = {} for i = 1, 256 do p[i] = c end s:RegisterTexture(id, p, 16, 16) end\n"
				+ $"{more}\nfor i = 0, 2 do id = card(s, i * 2 - 3, -2, i * 2 - 1, 2, 4, 5 + i); s:ObjSetLit(id, false); {moving} end; card(s, -4, 2.2, 4, 3, 4, 2)");
			foreach (string more in new[] { "", "s:SetStyleHook('world', 'Finish', 'col *= 1.;')" }) {
				var still = Picture("", more);
				Assert.True(At(still, .5)[1] > 200 && At(still, .5)[0] < 60, "the cards do not show");
				foreach (string moving in new[] { "s:ObjSetUVScroll(id, .37, .21)", "s:ObjSetUVWarp(id, .4, 3)" }) Same(still, Picture(moving, more), 1, 0, moving + more);
			}
			// a cell and a picture in one object
			foreach (string more in new[] { "", "s:SetStyleHook('world', 'Finish', 'col *= 1.;')" }) {
				string Both(string other) => $"{more}\nlocal p = {{}} for i = 1, 256 do p[i] = 0xE02020 end s:RegisterTexture(5, p, 16, 16); s:SetTextureFilter(2, 'linear'); id = card(s, -4, -2, 0, 2, 4, 5); s:ObjSetLit(id, false); {other}; "
					+ "s:ObjAddQuadTex(id, 0, -2, 4, 0, 2, 4, 4, 2, 4, 4, -2, 4, 2, 1, 1, 1); s:ObjSetLit(id, false); s:ObjSetUVScroll(id, .37, .21)";
				Same(Shown(Both("id = s:NewObject()")), Shown(Both("")), 1, 0, "a cell beside a picture" + more);
			}
		}

		// another filter after the pixels left the memory
		public static void FilterWithoutPixels() {
			var noise = new int[512 * 512];
			for (int i = 0; i < noise.Length; i++) noise[i] = (i % 512 / 2 * 7 + i / 512 / 2 * 5) % 11 * 0x171717;
			byte[] Picture(string from, string to, bool material) {
				string look = material ? "s:ObjSetMaterial(id, s:CreateMaterial { model = 'unlit' })" : "";
				using var stage = new Stage("s = new(); s:SetGpuOnlyPixels(64)");
				stage.Scene.RegisterTexturePixels(9, (int[])noise.Clone(), 512, 512);
				// 16 texels above, all of them below. the last one keeps a plain copy
				stage.Do($"s:SetTextureFilter(9, '{from}'); for i, k in ipairs {{ 1 / 32, 1, 1 }} do id = s:NewObject(); s:ObjAddQuadTex(id, -1, 1 - i * .6, 1, -1, 1.5 - i * .6, 1, 1, 1.5 - i * .6, 1, 1, 1 - i * .6, 1, 9, k, k, 1); s:ObjSetLit(id, false); if i < 3 then {look} end end");
				stage.Ready().Picture(12);
				Assert.True(stage.Scene._tex[9].Pix == null, "the pixels are still in memory");
				if (to != from) stage.Do($"s:SetTextureFilter(9, '{to}')");
				return stage.Picture();
			}
			foreach (bool material in new[] { false, true }) {
				var sharp = Picture("nearest", "nearest", material); var soft = Picture("linear", "linear", material); string what = material ? " under a material" : "";
				Assert.True(Darker(sharp, soft, 10) + Darker(soft, sharp, 10) > 100, "the filters look alike");
				Same(soft, Picture("nearest", "linear", material), 0, 0, "linear" + what);
				Same(sharp, Picture("linear", "nearest", material), 0, 0, "nearest" + what);
				Same(Picture("mipmap", "mipmap", material), Picture("nearest", "mipmap", material), 2, 0, "mipmap" + what);
			}
		}

		// pictures of material files
		public static void FilePicturesAreFreed() {
			string dir = Path.Combine(Path.GetTempPath(), "OpenTaiko.Tests", "looks-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(dir);
			try {
				foreach (string name in new[] { "a", "b", "c" }) {
					using var bmp = new SkiaSharp.SKBitmap(16, 16);
					bmp.Erase(name == "a" ? SkiaSharp.SKColors.Red : name == "b" ? SkiaSharp.SKColors.Lime : SkiaSharp.SKColors.Blue);
					using var png = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
					File.WriteAllBytes(Path.Combine(dir, name + ".png"), png.ToArray());
				}
				void Json(string name, string text) => File.WriteAllText(Path.Combine(dir, name), text);
				Json("one.json", "{\"model\": \"unlit\", \"colorMap\": \"a.png\", \"normalMap\": \"b.png\"}");
				Json("two.json", "{\"model\": \"unlit\", \"colorMap\": \"b.png\"}");
				Json("bad.json", "{\"colorMap\": \"c.png\", \"nothing\": 1}");
				using var stage = new Stage("s = new(); id = card(s, -4, -3, 4, 3, 4)");
				var s = stage.Scene; s._dir = dir;
				int own = s._tex.Count;
				int Pictures() => s._tex.Count - own;
				stage.Do("a = s:LoadMaterial('one.json'); b = s:LoadMaterial('two.json'); s:ObjSetMaterial(id, a)");
				Assert.Equal(3, Pictures());   // b.png once as numbers, once as a colour
				Assert.Equal(new[] { 255, 0, 0 }, At(stage.Ready().Picture(), .5));
				stage.Do("c = s:LoadMaterial('two.json'); b:Dispose()");
				Assert.Equal(3, Pictures());   // c shows it too
				stage.Do("s:ObjSetMaterial(id, c); a:Dispose()");
				Assert.Equal(1, Pictures());
				Assert.Equal(new[] { 0, 255, 0 }, At(stage.Ready().Picture(), .5));
				// another picture in the file
				Json("two.json", "{\"model\": \"unlit\", \"colorMap\": \"c.png\"}");
				stage.Do("s:ReloadMaterial(c)");
				Assert.Equal(1, Pictures());
				Assert.Equal(new[] { 0, 0, 255 }, At(stage.Ready().Picture(), .5));
				// a mistake in the file leaves nothing
				stage.Do("ok = pcall(function() return s:LoadMaterial('bad.json') end)");
				Assert.Equal(1, Pictures());
				Assert.Equal(new[] { 0, 0, 255 }, At(stage.Picture(), .5));
				stage.Do("a = s:LoadMaterial('one.json'); s:ObjSetMaterial(id, a); c:Dispose()");
				Assert.Equal(2, Pictures());
				Assert.Equal(new[] { 255, 0, 0 }, At(stage.Ready().Picture(), .5));
				stage.Do("a:Dispose()"); stage.Picture();
				Assert.Equal(0, Pictures());
			} finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
		}
	}
}
