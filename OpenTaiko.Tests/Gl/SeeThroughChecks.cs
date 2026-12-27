using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using FDK;
using OpenTaiko;
using Xunit;
using static OpenTaikoTests.Gl.HdrChecks;

namespace OpenTaikoTests.Gl {
	// glass, depth behind a surface, flow maps, water
	internal static class SeeThroughChecks {
		// a card with a material, far cards in colour, no light at all
		private const string Setup = """
			function dark() s:SetLighting(true); s:SetAmbient(0, 0, 0); s:SetSun(0, 1, 0, 0, 0, 0) end
			function tinted(z, x0, x1, r, g, b) local id = card(s, x0, -8, x1, 8, z); s:ObjSetTint(id, r, g, b); return id end
			function pane(z, keys, half) local id = card(s, -(half or 8), -(half or 8), half or 8, half or 8, z); s:ObjSetLit(id, true); m = s:CreateMaterial(keys); s:ObjSetMaterial(id, m); return id end
			clear = { transmission = 1, specular = 0, roughness = 0 }
			""";
		// programs may arrive over a few frames
		private static byte[] Settled(Stage stage, string name = "s") {
			var px = stage.Picture(name, 3);
			for (int i = 0; i < 200; i++) {
				if (!Regex.IsMatch(stage.Scene(name).GetRenderCounters(), @"\bmatWaits=[1-9]")) break;
				Thread.Sleep(5);
				px = stage.Picture(name, 2);
			}
			Assert.Equal("", stage.Scene(name).GetShaderError());
			return px;
		}
		private static double Display(double linear) => 255 * LightConvert.ToDisplay(linear);

		public static void SolidScene() {
			foreach (string state in new[] { "", "s:SetAntialias('msaa2')", "s:SetLinearLight(true)", "s:SetToneMap{ hdr = true, curve = 'aces' }", "s:SetCameraOrtho(8)",
				"s:SetPostPass('p', 'void main(){ frag = texelFetch(uTex, ivec2(gl_FragCoord.xy), 0); }', 1, 'replace', 'opaque')" }) {
				if (state.Contains("ToneMap") && !GraphicsInfo.HalfFloatTargets) continue;
				using var stage = new Stage(Setup + $"s = new(); dark(); {state}; tinted(6, -8, 0, .8, .3, .1); tinted(7, 0, 8, .1, .4, .9)");
				var plain = Settled(stage);
				stage.Do("a = pane(4, clear)"); Same(plain, Settled(stage), 2, state + ": clear glass");
				stage.Do("b = pane(3, clear); c = pane(2, clear, 1)"); Same(plain, Settled(stage), 2, state + ": three behind each other");
				stage.Do("s:ObjSetMaterial(b, nil); s:DeleteObject(b); s:DeleteObject(c); s:DeleteObject(a)"); Same(plain, stage.Picture(), 0, state + ": gone");
			}
		}
		public static void Look() {
			using var stage = new Stage(Setup + "s = new(); dark(); tinted(6, -8, 0, .8, .8, .8); right = tinted(6, 0, 8, .1, .1, .1); pane(4, clear)");
			var plain = Settled(stage); double light = MaterialKeys.Linear(.8);
			stage.Do("m:Set('color', { 1, 0, 0 })"); var c = At(Settled(stage), 0, 3); Near(.8 * 255, c[0], 3, "red glass, red"); Near(0, c[1], 3, "red glass, green");
			stage.Do("m:Set{ color = { 1, 1, 1 }, thickness = 2, ior = 1, attenuationDistance = 1, attenuationColor = { 1, .5, .5 } }");
			c = At(Settled(stage), 0, 3); Near(.8 * 255, c[0], 3, "thick glass, red"); Near(Display(light * Math.Pow(MaterialKeys.Linear(.5), 2)), c[1], 4, "thick glass, green");
			stage.Do("m:Set{ attenuationDistance = 0, transmission = .5, color = { 0, 0, 0 } }"); Near(0, At(Settled(stage), 0, 3)[0], 2, "black glass");
			// rough: the edge between the two cards spreads
			stage.Do("m:Set{ transmission = 1, color = { 1, 1, 1 }, thickness = 0, ior = 1.5 }"); Same(plain, Settled(stage), 2, "clear again");
			int Beside(byte[] px) => px[(Size / 2 * Size + Size / 2 - 5) * 4];
			stage.Do("m:Set('roughness', .8)"); Assert.True(Beside(Settled(stage)) < Beside(plain) - 15, "rough glass does not blur");
			// bent: a leaning surface moves what is behind
			stage.Do("m:Set{ roughness = 0, thickness = 3 }; id = s:NewObject(); s:ObjAddQuadTex(id, -3, -8, 1, -3, 8, 1, 3, 8, 5, 3, -8, 5, 1, 1, 1, 1); s:ObjSetMaterial(id, m)");
			int Edge(byte[] px) { int x = 0; while (x < Size && px[(Size / 2 * Size + x) * 4] > 100) x++; return x; }
			int moved = Edge(Settled(stage)) - Edge(plain); Assert.True(moved is >= 5 and <= 7, $"thick glass bends by {moved} pixels, 6 expected");
			// without a copy it blends as before
			stage.Do("s:SetMode('raster_cpu')"); stage.Picture();
		}
		public static void Depth() {
			foreach (string state in new[] { "", "s:SetAntialias('msaa2')", "s:SetCameraOrtho(8)" }) {
				using var stage = new Stage(Setup + $"s = new(); {state}; tinted(6, -8, 8, .5, .5, .5); pane(4, {{ model = 'unlit', alphaMode = 'blend', code = {{ surface = 's.color = vec3(0.); seeThrough(vec3(1.), vec3(waterDepth() / 4.));' }} }})");
				Near(Display(.5), At(Settled(stage), 1, 3)[0], 4, state + ": water depth");
				stage.Do("m:SetCode('surface', 's.color = vec3(sceneDepth(screenUv()) / 12.);')"); Near(Display(.5), At(Settled(stage), 1, 3)[0], 4, state + ": scene depth");
				stage.Do("m:SetCode('surface', 's.color = vec3(distance(projectUv(vWorld), screenUv()) * 100.);')"); Near(0, At(Settled(stage), 1, 3)[0], 6, state + ": place on the screen");
				stage.Do("m:SetCode('surface', 's.color = sceneColor(screenUv());')"); Near(127, At(Settled(stage), 1, 3)[0], 3, state + ": scene colour");
			}
		}
		public static void Copy() {
			using var stage = new Stage(Setup + "s = new(); full(s); pane(4, { alphaMode = 'blend', opacity = .5 })");
			var plain = Settled(stage); int made = Targets(stage.Scene());
			stage.Do("m:Set('roughness', .3)"); Settled(stage);
			Assert.Equal(made, Targets(stage.Scene()));
			stage.Do("m:Set{ roughness = 1, transmission = .9 }"); Other(plain, Settled(stage), "glass");
			Assert.Equal(made + 2, Targets(stage.Scene()));   // colour and depth
			Assert.Matches(@"\bsceneCopies=1\b", stage.Scene().GetRenderCounters());
			var glass = stage.Picture();
			stage.Do("e = s:CreateEmitter{ rate = 100, soft = 1, position = { 0, 50, 0 } }; s:UpdateEmitters(.5)"); stage.Picture();
			Assert.Equal(made + 2, Targets(stage.Scene()));   // particles share the depth
			stage.Do("e:Dispose()");
			// another scene, a mirror and a view between two frames
			stage.Do("t = s; local own = m; s = new(64); full(s); pane(3, clear); u = s; s = t; m = own; draw(u); draw(s); draw(u)"); Same(glass, stage.Picture(), 0, "after another scene");
			stage.Do("s:SetReflectionGpu(true); s:RenderViewReflect(40, 0, 0, 0, 0, 1, 0, 0, 0, 0); s:RenderView(41, 0, 1, -5, 0, 0, 60, 0, 0, 0, 0)"); Same(glass, stage.Picture(), 0, "after a mirror");
			stage.Do("m:Set{ transmission = 0 }"); Same(plain, Settled(stage), 1, "without it again");
			Assert.DoesNotContain("sceneCopies", stage.Scene().GetRenderCounters());
		}
		public static void Flow() {
			using var stage = new Stage(Setup + "s = new(); local p = {} for i = 1, 16 do p[i] = 0xFF8080 end s:RegisterTexture(8, p, 4, 4); w = card(s, -4, -4, 4, 4, 4, 2); m = s:CreateMaterial{ model = 'unlit' }; s:ObjSetMaterial(w, m); s:SetTime(.7)");
			var still = Settled(stage);
			stage.Do("m:Set{ flowMap = 8, flowSpeed = 0 }"); Same(still, Settled(stage), 2, "no speed");
			stage.Do("m:Set('flowSpeed', .3)"); var moved = Settled(stage); Other(still, moved, "flow");
			stage.Do("s:SetTime(1.1)"); Other(moved, stage.Picture(), "flow later");
		}

		private static string Library() {
			string lib = Path.Combine(Environment.GetEnvironmentVariable("OPENTAIKO_GLOBAL") ?? Path.Combine(AppContext.BaseDirectory, "Global"), "Modules", "Lib").Replace('\\', '/');
			if (!File.Exists(lib + "/World/OWM3d/watersurface.lua")) throw new GlSkip("no World library in " + lib);
			return $"package.path = '{lib}/?.lua'; Water = require('World.OWM3d.watersurface'); ";
		}
		public static void Water() {
			foreach (string kind in new[] { "sky", "environment", "mirror" }) {
				using var stage = new Stage(Library() + Setup + "s = new(); full(s); s:SetTime(1)" + (kind == "environment" ? "; s:SetEnvironment{ from = 'sky' }" : ""));
				var plain = stage.Picture(frames: 60);
				stage.Do($"w = Water.new(s, {{ rect = {{ -6, -4, 6, 8 }}, y = .4, reflection = '{kind}', waves = {{ {{ length = 3, height = .08, turn = 20 }}, {{ length = 1.4, height = .03, turn = 70 }} }} }}); w:update()");
				var one = Settled(stage); Other(plain, one, kind);
				stage.Do("s:SetTime(1.6); w:update()"); Other(one, stage.Picture(), kind + ": it moves");
				stage.Do("w:set{ deep = { .5, 0, 0 }, clear = .1 }; w:update()"); Other(one, Settled(stage), kind + ": another look");
				double y = Convert.ToDouble(stage.Get("w:heightAt(1, 2, 1.6)")); Assert.InRange(y, .4 - .12, .4 + .12);
				stage.Do("s:SetCameraPosition(0, -1, 0); w:update()"); stage.Picture();
				stage.Do("s:SetCameraPosition(0, 3, -7); s:SetTime(1); w:setVisible(false); w:update()"); Same(plain, stage.Picture(), 0, kind + ": hidden");
				stage.Do("w:dispose(); w:dispose()"); Same(plain, stage.Picture(), 0, kind + ": gone");
				Assert.Equal("", stage.Scene().GetShaderError());
			}
		}
	}
}
