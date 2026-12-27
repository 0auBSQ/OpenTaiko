using System;
using System.Collections;
using System.Linq;
using System.Threading;
using FDK;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests.Gl {
	// snippets, params, own textures, lamps with a handle
	internal static partial class GlMaterialChecks {
		private static string ShaderError(Stage stage) => ((GpuRasterizer)Renderer(stage.Scene)).LastShaderError;
		// programs may arrive over a few frames
		private static byte[] Until(Stage stage, Func<byte[], bool> done, string what) {
			for (int i = 0; i < 400; i++) {
				stage.Do("draw(s)");
				var px = Read(stage.Scene);
				if (done(px)) return px;
				Thread.Sleep(5);
			}
			throw new Xunit.Sdk.XunitException($"{what} never came. Last error: '{ShaderError(stage)}'");
		}
		private static bool Equal(byte[] a, byte[] b) => a.AsSpan().SequenceEqual(b);

		public static void CodeErrors() {
			using var stage = new Stage($$"""
				s = new(); {{Above}}; s:SetShadows(true); floor(s, 0)
				m = s:CreateMaterial { name = "wave", params = { uUp = .5 }, code = { position = "v.world.y += uUp;", surface = "s.color = vec3(.7, .05, .05);" } }
				s:ObjSetMaterial(put(s, ball(s), 0, 1.5, 0), m)
				""");
			var good = stage.Picture();
			Assert.True(Count(good, (r, g, b) => r > 80 && g < r / 2) > 200, "the surface code does not show");
			var bad = new (string Slot, string Code)[] {
				("position", "v.world.y += uUp;\nv.world.x += nope;"), ("surface", "s.color = vec3(0.0, 1.0, 0.0);\ns.emissve = vec3(1.0);"), ("light", "float k = 1.0;\nreturn vec3(missing);"),
				("output", "color.r = 0.0;\ncolor.rgb = 1.0;"), ("globals", "float two(){ return 2.0; }\nfloat one(){ return uOne; }"), ("surface", "s.color = vec3(0.0, 1.0, 0.0);\nif (s.metal > 2.0) {"),
			};
			foreach (var (slot, code) in bad) {
				string before = slot switch { "position" => "v.world.y += uUp;", "surface" => "s.color = vec3(.7, .05, .05);", _ => "" };
				stage.Do($"m:SetCode('{slot}', [[{code}]])");
				Until(stage, px => { Same(good, px, 0, 0, $"error in {slot}"); return ShaderError(stage) != ""; }, $"the error in {slot}");
				Assert.StartsWith($"material wave, {slot}, line 2: ", ShaderError(stage));
				for (int i = 0; i < 3; i++) Until(stage, px => { Same(good, px, 0, 0, $"error in {slot}, later"); return true; }, "");
				Assert.StartsWith($"material wave, {slot}, line 2: ", (string)stage.Scene.GetShaderError());
				stage.Do($"m:SetCode('{slot}', [[{before}]])");
				Same(good, stage.Picture(), 0, 0, $"{slot} repaired");
			}
			// the same error a second time
			stage.Do("m:SetCode('surface', [[" + bad[1].Code + "]])");
			Until(stage, px => { Same(good, px, 0, 0, "second time"); return ShaderError(stage).StartsWith("material wave, surface, line 2: "); }, "the error again");
			// a param still moves the last good look
			stage.Do("m:SetCode('surface', 's.nope = 1.0;'); m:Set('uUp', 1.2)");
			Until(stage, _ => ShaderError(stage) != "", "the error");
			stage.Do("draw(s, 2)"); var moved = Read(stage.Scene);
			stage.Do("m:SetCode('surface', 's.color = vec3(.7, .05, .05);')");
			Same(moved, stage.Picture(), 0, 0, "param beside an error");
			Assert.False(Equal(good, moved), "the param does nothing");
			// new code that works takes over
			stage.Do("m:SetCode('surface', 's.color = vec3(.05, .6, .05);')");
			Until(stage, px => Count(px, (r, g, b) => g > 80 && r < g / 2) > 200, "the green look");
			Assert.Equal("", ShaderError(stage));
			// never worked: without its code
			stage.Do("s:ObjSetMaterial(put(s, ball(s), 2.5, 1, 0), s:CreateMaterial { name = 'first', color = { .1, .1, 1 }, code = { surface = 's.nope = 1.0;' } })");
			Until(stage, px => ShaderError(stage).StartsWith("material first, surface, line 1: ") && Count(px, (r, g, b) => b > 80 && r < b / 2) > 100, "the ball without its code");
		}

		public static void MovedShadow() {
			byte[] Picture(string make, string change = "") {
				using var stage = new Stage($$"""
					s = new(); {{Above}}; s:SetShadows(true); floor(s, 0)
					local moving = { position = "v.world.x += uMove;" }
					local function mat(x, code) return s:CreateMaterial { specular = 0, params = { uMove = x }, code = code or moving } end
					function at(x, m) local id = put(s, ball(s), x, 2, 0); s:ObjSetMaterial(id, m); return id end
					none = function() return s:CreateMaterial { specular = 0 } end
					moved = mat
					{{make}}
					""");
				if (change == "") return stage.Picture();
				stage.Picture(); stage.Do(change);
				return stage.Picture();
			}
			var there = Picture("at(1.5, none())");
			Assert.True(Darker(there, Picture("at(0, none())"), 15) > 100, "the two places look alike");
			Same(there, Picture("at(0, moved(1.5))"), 12, 60, "moved by its code");
			Same(there, Picture("m = moved(0); at(0, m)", "m:Set('uMove', 1.5)"), 12, 60, "param set later");
			Same(there, Picture("m = moved(0); id = at(0, m)", "s:ObjSetParam(id, 'uMove', 1.5)"), 12, 60, "param of the object");
			Same(there, Picture("m = moved(9, { position = 'v.world.x += sin(uTime) / sin(1.0) * 1.5;' }); at(0, m)"), 12, 60, "moved by the time");
			// holes keep their own shadow program
			string Card(string x, string code) => $"id = floor(s, 1, 2); s:ObjSetTransform16(id, .15, 0, 0, {x}, 0, 1, 0, 1, 0, 0, .15, 0, 0, 0, 0, 1); s:ObjSetMaterial(id, s:CreateMaterial {{ specular = 0, code = {{ {code} }} }})";
			Same(Picture(Card("1", "")), Picture(Card("0", "position = 'v.world.x += 1.0;'")), 12, 60, "card with holes");
		}

		public static void Params() {
			using var stage = new Stage("""
				s = new()
				m = s:CreateMaterial { model = "unlit", params = { uOne = .2, uTwo = { .4, .6 }, uC = { .1, .5, .9 }, uD = { .8, .4, .2, .5 }, uPick = 0 }, code = { surface = [[
					vec3 c = uPick < 0.5 ? vec3(uOne, uTwo) : uPick < 1.5 ? uC : uD.rgb * uD.a;
					s.color = toLinear(c);
				]] } }
				a = card(s, -4, -2, 0, 2, 4); b = card(s, 0, -2, 4, 2, 4)
				s:ObjSetMaterial(a, m); s:ObjSetMaterial(b, m)
				""");
			void Shows(string what, double[] left, double[] right) {
				var px = stage.Picture();
				foreach (var (x, want) in new[] { (.3, left), (.7, right) }) {
					var got = At(px, x);
					for (int k = 0; k < 3; k++) Assert.True(Math.Abs(got[k] - want[k] * 255) <= 1.5, $"{what}: {string.Join('/', got)}, not {string.Join('/', want.Select(v => (int)(v * 255)))}");
				}
			}
			double[] ab = { .2, .4, .6 }, c = { .1, .5, .9 }, d = { .4, .2, .1 };
			Shows("one and two numbers", ab, ab);
			stage.Do("s:ObjSetParam(b, 'uPick', 1)"); Shows("three numbers", ab, c);
			stage.Do("s:ObjSetParam(b, 'uPick', 2)"); Shows("four numbers", ab, d);
			stage.Do("s:ObjSetParam(b, 'uD', { 1, 1, 0, .5 })"); Shows("table", ab, new[] { .5, .5, 0 });
			stage.Do("m:Set('uPick', 1)"); Shows("the object's stays", c, new[] { .5, .5, 0 });
			stage.Do("s:ObjSetParam(b, 'uPick')"); Shows("back to the material's", c, c);
			stage.Do("s:ObjSetParam(b, 'uD'); m:Set { uC = { .3, .3, .7 } }"); Shows("material changed", new[] { .3, .3, .7 }, new[] { .3, .3, .7 });
		}

		public static void OwnTextures() {
			using var stage = new Stage("""
				s = new()
				s:ObjSetMaterial(card(s, -4, -2, 0, 2, 4, 4), s:CreateMaterial { model = "unlit" })
				m = s:CreateMaterial { model = "unlit", textures = { uFirst = 4, uSecond = 1 }, code = { surface = "s.color = toLinear(texture(uFirst, s.uv).rgb * texture(uSecond, s.uv).rgb);" } }
				s:ObjSetMaterial(card(s, 0, -2, 4, 2, 4), m)
				""");
			void Beside(int by, string what, bool same) {
				var px = stage.Picture(); int far = 0;
				for (int x = W / 6 + 4; x < W / 2 - 4; x += 3) for (int k = 0; k < 3; k++) far = Math.Max(far, Math.Abs(At(px, (x + .5) / W, .4)[k] - At(px, (x + W / 3 + .5) / W, .4)[k]));
				Assert.True(same ? far <= by : far > by, $"{what}: {far} apart");
			}
			Beside(3, "own texture", true);
			stage.Do("m:Set('uFirst', 3)"); Beside(20, "another one", false);
			stage.Do("m:Set('uFirst', 4)"); Beside(3, "back", true);
		}

		public static void CodeIsFreed() {
			using var stage = new Stage($"s = new(); {Above}; s:SetShadows(true); floor(s, 0); m = s:CreateMaterial {{ params = {{ uK = 0 }} }}; id = put(s, ball(s), 0, 1, 0); s:ObjSetMaterial(id, m); s:ObjSetParam(id, 'uK', 1)");
			for (int i = 1; i <= 5; i++) {
				stage.Do($"m:SetCode('position', 'v.world.y += uK * {i}.0 * 0.1;')");
				Until(stage, _ => Held(stage.Scene, "_lookDepths") >= 1 && Programs() >= 1, "a program");
			}
			int Programs() => ((IDictionary)Part(stage.Scene, "_lookPrograms")).Keys.Cast<MatKey>().Count(k => k.Code != 0);
			stage.Do("m:SetCode('surface', 's.color = vec3(.05, .6, .05);')");
			Until(stage, px => Count(px, (r, g, b) => g > 80 && r < g / 2) > 200, "the last one");
			stage.Picture(150);
			Assert.True(Programs() == 1 && Held(stage.Scene, "_lookDepths") <= 1, $"{Programs()} programs and {Held(stage.Scene, "_lookDepths")} for shadows are kept");
			uint shadow = (uint)((IDictionary)Part(stage.Scene, "_lookDepths")).Values.Cast<object>().Select(d => d.GetType().GetField("Id", Any)!.GetValue(d)!).First();
			Assert.True(Game.Gl.IsProgram(shadow));
			stage.Scene.Dispose();
			Assert.False(Game.Gl.IsProgram(shadow), "a program is left after the scene");
			NoError();
		}

		public static void HandleLamps() {
			using var stage = new Stage("""
				s = new(); s:SetSun(0, 1, 0, 0, 0, 0); s:SetAmbient(.2, .2, .2)
				card(s, -4, -2, 0, 2, 4); s:ObjSetMaterial(card(s, 0, -2, 4, 2, 4), s:CreateMaterial { specular = 0 })
				""");
			foreach (string light in new[] { "false", "true" }) {
				stage.Do($"s:SetLinearLight({light})");
				var dark = stage.Picture();
				stage.Do("lamp = s:CreateLight { position = { 0, 0, 2 }, color = { 1, .8, .6 }, intensity = .6, range = 12 }");
				var lit = stage.Picture();
				int[] old = At(lit, .35), now = At(lit, .65);
				Assert.True(old[0] > At(dark, .35)[0] + 30 && now[0] > At(dark, .65)[0] + 30, "the lamp does not show");
				if (light == "true") for (int k = 0; k < 3; k++) Assert.True(Math.Abs(old[k] - now[k]) <= 2, $"{string.Join('/', old)} without, {string.Join('/', now)} with a material");
				stage.Do("s:ClearLights()"); Same(lit, stage.Picture(), 0, 0, "ClearLights");
				stage.Do("lamp:Set('intensity', 0)"); Same(dark, stage.Picture(), 0, 0, "no intensity");
				stage.Do("lamp:Set { intensity = .6 }"); Same(lit, stage.Picture(), 0, 0, "on again");
				stage.Do("lamp:Dispose(); lamp:Dispose(); lamp:Set('intensity', 3)"); Same(dark, stage.Picture(), 0, 0, "disposed");
			}
		}
	}
}
