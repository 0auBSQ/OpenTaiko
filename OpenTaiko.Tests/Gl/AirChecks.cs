using System;
using System.IO;
using System.Linq;
using OpenTaiko;
using Xunit;
using static OpenTaikoTests.Gl.HdrChecks;

namespace OpenTaikoTests.Gl {
	// height fog, emitters, light shafts, depth of field, sky from the height of the sun
	internal static class AirChecks {
		// density where half is left at distance 4, even at every height
		private const string Half = "s:SetHeightFog{ density = 0.1733, height = 1e6, y = 1e5, color = { .8, .8, .8 }, sun = 0 }; ";
		private const string Kinds = """
			function grey(id) s:ObjSetTint(id, .2, .2, .2) end
			function puff(t) t.position = t.position or { 0, 0, 4 }; t.speed = 0; t.life = 100; t.alphaOver = t.alphaOver or 1; t.size = t.size or 4; local e = s:CreateEmitter(t); e:Emit(1); return e end
			kinds = {
				world = function() grey(card(s, -4, -4, 4, 4, 4)) end,
				material = function() local id = card(s, -4, -4, 4, 4, 4); s:ObjSetMaterial(id, s:CreateMaterial{ color = { .2, .2, .2 } }) end,
				sprite = function() local id = s:NewObject(); s:ObjAddSprite(id, 0, -2, 4, 4, 4, 1, 1, 1); s:ObjSetLit(id, false); grey(id) end,
				particle = function() local p = s:NewParticleSystem(); s:PsEmit(p, 0, 0, 4, 0, 0, 0, 51, 51, 51, 1, 4, 4, 100, 0, 0, 0); end,
				emitter = function() puff{ color = { .2, .2, .2 } } end,
				surface = function() local id = card(s, -4, -4, 4, 4, 4); s:ObjSetScreenTex(id, true); s:ObjSetSurfaceShader(id, "void main(){ vec3 c = vec3(.2);\n#ifdef AIR_FOG\nc = addAir(c, vWorld);\n#endif\nfrag = vec4(c, 1.); }") end,
				sky = function() s:SetSkyShader("void main(){ frag = vec4(.2, .2, .2, 1.); }") end,
			}
			""";
		private static int Middle(byte[] px) => At(px, 1, 3)[0];

		public static void FogOnEveryKind() {
			foreach (string kind in new[] { "world", "material", "sprite", "particle", "emitter", "surface", "sky" }) {
				using var stage = new Stage(Kinds + $"s = new(); kinds.{kind}()");
				var plain = stage.Picture(frames: 3);
				stage.Do(Half);
				double want = kind == "sky" ? .8 * 255 : (Middle(plain) + .8 * 255) / 2;
				Near(want, Middle(stage.Picture(frames: 3)), 3, kind);
				Assert.Equal("", stage.Scene().GetShaderError());
				stage.Do("s:SetHeightFog{ start = 100, sky = 0 }"); Same(plain, stage.Picture(frames: 3), 1, kind + ", starts behind it");
				stage.Do("s:SetHeightFog(nil)"); Same(plain, stage.Picture(frames: 3), 0, kind + ", off");
			}
		}
		public static void FogWithToneAndLinearLight() => BothWays(way => {
			foreach (string state in new[] { "s:SetToneMap{ hdr = true }", "s:SetLinearLight(true)" }) foreach (string kind in new[] { "world", "material", "emitter", "sky" }) {
				using var stage = new Stage(Kinds + $"s = new(); {state}; kinds.{kind}(); " + Half);
				int got = Middle(stage.Picture(frames: 3));
				Assert.True(got is > 110 and < 215, $"{way}, {state}, {kind}: {got}");
				Assert.Equal("", stage.Scene().GetShaderError());
			}
		});
		public static void FogThinsWithHeight() {
			using var stage = new Stage(Kinds + "s = new(); s:SetCameraPosition(0, 3, 0); card(s, -4, -1, 4, 7, 4, 1); s:ObjSetTint(1, 0, 0, 0); s:SetHeightFog{ density = 1, height = 1, color = { 1, 1, 1 }, sun = 0 }");
			var px = stage.Picture(frames: 2);
			int Up(int y) { int k = (y * Size + Size / 2) * 4; return px[k]; }
			// the first row is the top or the bottom, one side has more
			int a = Up(4), b = Up(Size - 5);
			Assert.True(Math.Abs(a - b) > 60, $"{a} and {b}");
			// the same through a camera without perspective
			stage.Do("s:SetCameraOrtho(8)"); px = stage.Picture(frames: 2);
			Assert.True(Math.Abs(Up(4) - Up(Size - 5)) > 60, "orthographic");
		}
		public static void NothingNewWhenNotUsed() {
			using var stage = new Stage("s = new(); full(s)");
			var plain = stage.Picture(frames: 3); int made = Targets(stage.Scene());
			stage.Do("e = s:CreateEmitter{ rate = 100, soft = 1, trail = .3 }; s:UpdateEmitters(.5)"); Other(plain, stage.Picture(), "emitter");
			Assert.Equal(made + 1, Targets(stage.Scene()));   // the copy of the depth
			stage.Do("e:Dispose()"); Same(plain, stage.Picture(), 0, "without it again");
			Assert.Equal(made + 1, Targets(stage.Scene()));
			object r = Renderer(stage.Scene());
			Assert.Equal(0u, Part(r, "_airBlock"));
		}

		// ── emitters ──
		public static void EmitterEdges() {
			foreach (string state in new[] { "", "s:SetAntialias('msaa2')", "s:SetToneMap{ curve = 'aces' }", "s:SetPostPass('p', 'void main(){ frag = texelFetch(uTex, ivec2(gl_FragCoord.xy), 0); }', 1, 'replace', 'opaque')" }) {
				using var stage = new Stage(Kinds + $"s = new(); {state}; w = card(s, -4, -4, 4, 4, 4.5); s:ObjSetTint(w, 0, 0, 0); e = puff{{ }}");
				int hard = Middle(stage.Picture(frames: 3));
				Assert.True(hard > 200, $"{state}: {hard}");
				stage.Do("e:Set('soft', 1)");
				int soft = Middle(stage.Picture(frames: 2));
				Assert.True(soft > 60 && soft < hard - 20, $"{state}: {soft} of {hard} half a unit in front of the wall");
				stage.Do("s:SetCameraOrtho(8)"); int flat = Middle(stage.Picture(frames: 2));
				Assert.True(flat > 60 && flat < hard - 20, $"{state}, orthographic: {flat}");
			}
		}
		public static void EmitterOrder() {
			// red in front, green behind, glass between them, in both orders of creation
			foreach (bool turned in new[] { false, true }) {
				string red = "puff{ position = { 0, 0, 3 }, color = { 1, 0, 0 }, alpha = .5 }; ", green = "puff{ position = { 0, 0, 5 }, size = 8, color = { 0, 1, 0 } }; ";
				using var stage = new Stage(Kinds + "s = new(); " + (turned ? green + red : red + green) + "local g = card(s, -4, -4, 4, 4, 4); s:ObjSetTint(g, 0, 0, 0); s:ObjSetPass(g, 1, 0, 0, 0, 128)");
				var c = At(stage.Picture(frames: 2), 1, 3);
				Near(128, c[0], 4, "red"); Near(64, c[1], 4, "green");
			}
			// one emitter: the near particle last
			using var one = new Stage(Kinds + "s = new(); e = puff{ position = { 0, 0, 3 }, color = { 1, 0, 0 } }; e:MoveTo(0, 0, 5); e:Set('color', { 0, 1, 0 }); e:Emit(1)");
			var px = At(one.Picture(frames: 2), 1, 3);
			Near(255, px[0], 2, "near one"); Near(0, px[1], 2, "far one");
		}
		public static void EmitterLooks() {
			using var stage = new Stage(Kinds + """
				s = new(); s:SetLighting(true); s:SetAmbient(.5, .5, .5); s:SetSun(0, 1, 0, 0, 0, 0)
				local p = {} for i = 1, 16 do local x, y = (i - 1) % 4, (i - 1) // 4; p[i] = (x < 2) == (y < 2) and 0xFFFF0000 or 0xFF0000FF end
				s:SetSpriteRGBA(7, p, 4, 4)
				""");
			stage.Do("e = puff{ sprite = 7, frames = { 2, 2 }, frameRate = 1 }");
			var c = At(stage.Picture(frames: 2), 1, 3); Assert.True(c[0] > 250 && c[2] < 5, "first frame");
			stage.Do("s:UpdateEmitters(1)"); c = At(stage.Picture(), 1, 3); Assert.True(c[2] > 250 && c[0] < 5, "second frame");
			stage.Do("e:Set{ frames = { 1, 1 }, sprite = -1, lit = true }"); Near(128, Middle(stage.Picture()), 3, "lit");
			stage.Do("e:Set{ lit = false, colorOver = { { 0, 0, 0, 0 }, { 1, 1, 1, 1 } }, life = 100 }"); Near(255 * .01, Middle(stage.Picture()), 3, "colour over the life");
			// along its motion: wide across the picture, small in height
			stage.Do("e:Dispose(); e = s:CreateEmitter{ position = { 1, 0, 4 }, direction = { 1, 0, 0 }, spread = 0, speed = 1, life = 100, size = .4, stretch = 3, alphaOver = 1 }; e:Emit(1)");
			var px = stage.Picture(); int Lit(int x, int y) => px[(y * Size + x) * 4 + 0];
			Assert.True(Lit(Size / 2, Size / 2) > 250 && Lit(Size / 2 - 12, Size / 2) > 250, "no tail"); Assert.True(Lit(Size / 2, Size / 2 + 8) < 100, "too high");
			// a ribbon behind it
			stage.Do("e:Set{ stretch = 0, trail = { time = 1, width = 1 }, speed = 2 }; e:Clear(); e:MoveTo(-1, 0, 4); e:Emit(1); for _ = 1, 30 do s:UpdateEmitters(1 / 30) end");
			px = stage.Picture(); Assert.True(Lit(Size / 2, Size / 2) > 100, "no trail");
			Assert.Equal("", stage.Scene().GetShaderError());
			// a second scene between
			stage.Do("b = new(); b:CreateEmitter{ rate = 50 }; b:UpdateEmitters(1); draw(b); draw(s); draw(b)"); Same(px, stage.Picture(), 0, "after another scene");
		}

		// ── library ──
		private static string Library() {
			string lib = Path.Combine(Environment.GetEnvironmentVariable("OPENTAIKO_GLOBAL") ?? Path.Combine(AppContext.BaseDirectory, "Global"), "Modules", "Lib").Replace('\\', '/');
			if (!File.Exists(lib + "/World/OWM3d/rays.lua")) throw new GlSkip("no World library in " + lib);
			return $"package.path = '{lib}/?.lua'; Rays = require('World.OWM3d.rays'); Focus = require('World.OWM3d.focus'); Air = require('World.OWM3d.air'); ";
		}
		public static void Shafts() => BothWays(way => {
			foreach (string from in new[] { "shadow", "sky" }) foreach (string linear in new[] { "false", "true" }) {
				if (way != "float" && linear == "true") continue;
				using var stage = new Stage(Library() + "s = new(); full(s)" + (linear == "true" ? "; s:SetToneMap{ hdr = true }" : ""));
				var plain = stage.Picture(frames: 3);
				stage.Do($"r = Rays.new(s, {{ from = '{from}', linear = {linear}, density = .2, side = 1, size = 5, reach = 1 }}); r:setSun(.4, {(from == "sky" ? "0, .8" : ".8, -.4")}, 1, 1, 1)");
				Other(plain, stage.Picture(frames: 2), $"{way}, {from}, {linear}"); Assert.Equal("", stage.Scene().GetShaderError());
				stage.Do("r:setAmount(0)"); Same(plain, stage.Picture(), 1, $"{way}, {from}: amount 0");
				stage.Do("r:dispose(); r:dispose()"); Same(plain, stage.Picture(), 0, $"{way}, {from}: gone"); Assert.Empty(stage.Scene()._targets);
			}
		});
		public static void Blur() => BothWays(way => {
			foreach (string linear in new[] { "false", "true" }) {
				if (way != "float" && linear == "true") continue;
				using var stage = new Stage(Library() + "s = new(); bars(s, 0, 1, 0, 1)" + (linear == "true" ? "; s:SetToneMap{ hdr = true }" : ""));
				var plain = stage.Picture(frames: 3);
				stage.Do($"f = Focus.new(s, {{ distance = 4, zone = 1, size = .05, linear = {linear} }})");
				Same(plain, stage.Picture(frames: 2), 1, way + ": in the sharp zone"); Assert.Equal("", stage.Scene().GetShaderError());
				stage.Do("f:set(1)"); Other(plain, stage.Picture(), way + ": behind it");
				stage.Do("f:lookAt(0, 0, 4)"); Same(plain, stage.Picture(), 1, way + ": looked at");
				stage.Do("f:dispose()"); Same(plain, stage.Picture(), 0, way + ": gone");
			}
		});
		// the shader and the Lua numbers give the same sky
		public static void SkyMatchesItsNumbers() {
			using var stage = new Stage(Library() + "s = new(); air = Air.new(s, { steps = 16, disc = 0 })");
			foreach (int height in new[] { 60, 10, 2, -3 }) {
				stage.Do($"air:setSun({height}, 180); s:SetCameraAngles(0, 89.9); s:SetCameraFov(5); air:update(1)");
				var c = At(stage.Picture(frames: 2), 1, 3);
				for (int i = 0; i < 3; i++) Near(Convert.ToDouble(stage.Get($"air.light.zenith[{i + 1}]")) * 255, c[i], 6, $"zenith, sun at {height}, channel {i}");
				Assert.Equal("", stage.Scene().GetShaderError());
			}
			stage.Do("air:setSun(30, 0); air:apply(); s:SetEnvironment{ from = 'sky' }; air:update(1)"); stage.Picture(frames: 60);
			Assert.Equal("", stage.Scene().GetShaderError());
		}

		public static void Arguments() {
			using var stage = new Stage("s = new()");
			void Fails(string script, string part) => Assert.Contains(part, stage.Error(script));
			Fails("s:SetHeightFog{ densty = 1 }", "density"); Fails("s:SetHeightFog(5)", "a table expected"); Fails("s:SetHeightFog{ color = 1 }", "3 numbers");
			Fails("s:CreateEmitter{ rat = 1 }", "rate"); Fails("s:CreateEmitter(5)", "a table expected"); Fails("s:CreateEmitter{ shape = 'cube' }", "needs one of");
			Fails("s:CreateEmitter{ colorOver = { 1, 2 } }", "'colorOver' needs"); Fails("s:CreateEmitter{ sizeOver = { { .5, 1 }, { .2, 1 } } }", "times have to rise"); Fails("s:CreateEmitter{ collide = { yy = 1 } }", "unknown key 'yy'");
			stage.Do("e = s:CreateEmitter{ rate = 10 }"); Fails("e:Set{ rate = 99, blend = 'x' }", "needs one of"); Assert.Equal(10, ((Emitter)stage.Get("e")).Spec.Rate);
			stage.Do("s:SetMode('raster_cpu'); s:SetHeightFog{ density = 1 }; e:Update(1)"); stage.Picture(); stage.Do("s:ClearObjects(); e:Update(1); e:Emit(5); e:Dispose()"); Assert.Equal(0, ((Emitter)stage.Get("e")).Count);
		}
	}
}
