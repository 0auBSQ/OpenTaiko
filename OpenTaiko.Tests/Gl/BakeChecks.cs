using System;
using System.Collections;
using System.Linq;
using System.Numerics;
using System.Threading;
using FDK;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests.Gl {
	// a shown bake: page, probes, light modes; the room around an environment
	internal static partial class GlMaterialChecks {
		private static float Lin(double c) => (float)(c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4));
		private static Vector3 Ambient => new(Lin(.38), Lin(.4), Lin(.45));   // that of new()
		private static int[] Ids(Stage stage) => stage.Scene._objects.Keys.OrderBy(k => k).ToArray();
		private static uint PageTexture(Lua3DScene s) => (uint)typeof(GpuRasterizer).GetMethod("BakeTexture", Any)!.Invoke(Renderer(s), new object[] { s })!;

		// until it is shown. The frame that shows it builds nothing
		private static byte[] Show(Stage stage, LoadedBake bake) {
			if (!stage.Scene._bakes.Contains(bake)) stage.Scene._bakes.Add(bake);
			var time = System.Diagnostics.Stopwatch.StartNew();
			do { stage.Do("draw(s, 1)"); Thread.Sleep(1); } while (bake.Stage is not (BakeStage.Ready or BakeStage.Failed) && time.Elapsed.TotalSeconds < 60);   // Picture may build between frames
			Assert.Equal(BakeStage.Ready, bake.Stage);
			Assert.Same(bake, stage.Scene._bakeShown);
			Assert.Equal((0, 0), (stage.Counter("programCompiles"), stage.Counter("matWaits")));
			var joined = (stage.Counter("copies"), stage.Counter("copyDraws"));
			var px = Steady(stage);
			Assert.Equal((stage.Counter("copies"), stage.Counter("copyDraws")), joined);
			return px;
		}

		private const string Things = """
			s = new(); s:SetSun(0, 1, 0, 0, 0, 0)
			card(s, -4, 0, 0, 3, 4, 4); s:ObjSetMaterial(card(s, 0, 0, 4, 3, 4, 4), s:CreateMaterial { roughness = .6 })
			s:ObjSetMaterial(put(s, ball(s, 4), -1.5, -1.5, 4), s:CreateMaterial { metalness = .5, roughness = .4 }); put(s, ball(s, 4), 1.5, -1.5, 4)
			""";
		public static void PageAsAmbient() {
			using var stage = new Stage(Things);
			var live = Steady(stage);
			foreach (var format in new[] { BakeFormat.Rgb9E5, BakeFormat.Rgba16F }) foreach (Vector3? direction in new Vector3?[] { null, new(0, 0, -.7f) }) {
				var bake = HandBake.Page(stage.Scene, Ambient, Ids(stage), direction, format);
				var px = Show(stage, bake);
				Assert.All(stage.Scene._objects.Values, o => Assert.True(o.OnPage));
				Same(live, px, 2, 0, $"{format}, {(direction == null ? 1 : 2)} layers");
				stage.Scene.End(bake);
				Same(live, Steady(stage), 0, 0, "after the bake");
				Assert.Equal(0u, PageTexture(stage.Scene));
			}
			Assert.True(Darker(live, Show(stage, HandBake.Page(stage.Scene, Ambient * 3, Ids(stage))), 20) > 2000, "a brighter page does not show");
		}

		// a normal map that leans left in one half and right in the other
		public static void PageWithDirection() {
			using var stage = new Stage("""
				s = new(); s:SetSun(0, 1, 0, 0, 0, 0); s:SetAmbient(0, 0, 0)
				local p = {} for i = 0, 255 do p[#p + 1] = i % 16 < 8 and 0xCC80E6 or 0x3480E6 end s:RegisterTexture(5, p, 16, 16)
				-- u along x
				local id = s:NewObject(); s:ObjAddQuadTex(id, 4, -3, 4, -4, -3, 4, -4, 3, 4, 4, 3, 4, 1, 1, 1, 1)
				s:ObjSetMaterial(id, s:CreateMaterial { specular = 0, normalMap = 5 })
				""");
			int Lean(byte[] px) => At(px, .35)[1] - At(px, .65)[1];
			int Baked(Vector3? direction) {
				var bake = HandBake.Page(stage.Scene, new Vector3(.3f), Ids(stage), direction);
				int lean = Lean(Show(stage, bake));
				stage.Scene.End(bake);
				return lean;
			}
			Assert.InRange(Baked(null), -2, 2);
			int right = Baked(new(.55f, 0, -.55f)), left = Baked(new(-.55f, 0, -.55f));
			stage.Do("s:SetSun(.7, 0, -.7, .5, .5, .5)");
			int sun = Lean(Steady(stage));
			Assert.True(Math.Abs(right) > 15 && Math.Abs(left) > 15 && Math.Abs(sun) > 15, $"{right} from the right, {left} from the left, {sun} with a sun");
			Assert.Equal((Math.Sign(sun), -Math.Sign(sun)), (Math.Sign(right), Math.Sign(left)));
		}

		public static void PlacesOnThePage() {
			using var stage = new Stage("s = new(); s:SetSun(0, 1, 0, 0, 0, 0); s:SetAmbient(0, 0, 0); card(s, -4, -4, 4, 4, 4)");
			var bake = HandBake.Page(stage.Scene, (x, y) => new Vector3(x < 4 ? 0 : 1, y < 4 ? 0 : 1, .2f), Ids(stage));
			var px = Show(stage, bake);
			foreach (var (x, y) in new[] { (.4, .2), (.6, .2), (.4, .8), (.6, .8) }) {
				var c = At(px, x, y);
				Assert.True(c[0] > 150 == x > .5 && c[1] > 150 == y < .5 && c[2] > 40, $"{x}, {y}: {string.Join('/', c)}");
			}
			stage.Scene.End(bake);
			// two objects share a page, one of them of triangles
			stage.Do("""
				s:ClearObjects(); card(s, -4, -4, 0, 4, 4)
				local id = s:NewObject()
				s:ObjAddTriTex(id, 0, -4, 4, 0, 0, 0, 4, 4, 0, 1, 4, 4, 4, 1, 1, 1, 1); s:ObjAddTriTex(id, 0, -4, 4, 0, 0, 4, 4, 4, 1, 1, 4, -4, 4, 1, 0, 1, 1)
				""");
			bake = HandBake.Page(stage.Scene, (x, _) => x < 4 ? Vector3.UnitX : Vector3.UnitZ, Ids(stage));
			bake.Data.Objects[0].Place = new(.25f, .05f, 0); bake.Data.Objects[1].Place = new(.25f, .7f, 0);
			px = Show(stage, bake);
			var (a, b) = (At(px, .4), At(px, .6));
			Assert.True(a[0] > 150 && a[2] < 60 && b[2] > 150 && b[0] < 60, $"{string.Join('/', a)} and {string.Join('/', b)}");
		}

		public static void NothingWithoutABake() {
			using var stage = new Stage(Things);
			var live = Steady(stage);
			var s = stage.Scene;
			void Nothing() {
				foreach (string name in new[] { "_bakeBlock", "_vaoBaked" }) Assert.True((uint)Part(s, name) == 0, name + " was made");
				Assert.Equal(0, Held(s, "_bakePages"));
				Assert.All(s._objects.Values, o => Assert.True(o.Baked == null && o.BakeLooks == null && o.Probe == null));
			}
			Nothing();
			// modes alone change nothing
			stage.Do("s:SetSunMode('baked', 2); l = s:CreateLight { position = { 0, 0, 2 } }");
			var lit = Steady(stage);
			Assert.True(Darker(live, lit, 5) > 500, "the lamp does not show");
			foreach (string mode in new[] { "mixed", "live", "baked" }) { stage.Do($"l:Set('mode', '{mode}'); s:SetSunMode('{mode}')"); Same(lit, Steady(stage), 0, 0, mode); }
			Nothing();
		}

		public static void ModesOfABake() {
			using var stage = new Stage("""
				s = new(); s:SetAmbient(0, 0, 0); s:SetSun(0, 0, -1, .4, .4, .4); s:SetSunMode('baked')
				card(s, -4, -3, 0, 3, 4); card(s, 0, -3, 4, 3, 4)
				l = s:CreateLight { position = { 0, 0, 2 } }
				""");
			var bake = HandBake.Page(stage.Scene, Vector3.Zero, Ids(stage)[..1]);
			bake.Data.Lamps.Add(new(0, 0, 2)); bake.Data.SunBaked = true;
			var before = Steady(stage);
			var px = Show(stage, bake);
			foreach (double x in new[] { .4, .6 }) { Assert.True(At(before, x)[1] > 60); Assert.InRange(At(px, x)[1], 0, 1); }
			void Lit(string code, string back) {
				stage.Do(code); var now = Steady(stage);
				foreach (double x in new[] { .4, .6 }) Assert.True(At(now, x)[1] > 30, $"{code}: {At(now, x)[1]} at {x}");
				stage.Do(back); Same(px, Steady(stage), 0, 0, back);
			}
			Lit("s:SetSunMode('mixed')", "s:SetSunMode('baked')");
			Lit("l:Set('mode', 'mixed')", "l:Set('mode', 'baked')");
			Lit("n = s:CreateLight { position = { 0, 1, 2 } }", "n:Dispose()");
			stage.Scene.End(bake);
			Same(before, Steady(stage), 0, 0, "after the bake");
		}

		// sun and shadow stay, with a black page in place of no ambient
		public static void SunShadowOnAPage() {
			using var stage = new Stage("s = new(); s:SetAmbient(0, 0, 0); s:SetSun(.2, .9, -.3, .5, .5, .5); s:SetLinearLight(true); s:SetShadows(true); floor(s, -2, 4); card(s, -9, -2, 9, 6, 8, 4); s:ObjAddQuadTex(s:NewObject(), -2, -.5, 4, -2, -.5, 7, 2, -.5, 7, 2, -.5, 4, 4, 1, 1, 1)");
			var live = Steady(stage, 8);
			var px = Show(stage, HandBake.Page(stage.Scene, Vector3.Zero, Ids(stage)));
			Same(live, px, 12, 300, "shadow of the sun");
			stage.Do("s:SetShadows(false)");
			Assert.True(Darker(px, Steady(stage), 40) > 150, "nothing is in the shadow");
		}

		public static void ProbesOnThings() {
			const string things = """
				s = new(); s:SetSun(0, 1, 0, 0, 0, 0)
				a = put(s, ball(s, 4), -2, 0, 5); b = put(s, ball(s, 4), 0, 0, 5); s:ObjSetMaterial(b, s:CreateMaterial { roughness = .6 }); c = put(s, ball(s, 4), 3, 0, 5)
				""";
			using var stage = new Stage(things);
			using var other = new Stage(things + "\ns:SetAmbient(.7, .3, .2)");
			var live = Steady(stage); var want = Steady(other);
			var light = new Vector3(Lin(.7), Lin(.3), Lin(.2));
			var bake = HandBake.Probes(HandBake.Box(new(-4, -2, 3), new(2, 2, 2), 3, 3, 3, _ => light));
			var px = Show(stage, bake);
			// a and b are inside, c is not
			byte[] Side(byte[] from, bool left) { var to = (byte[])from.Clone(); for (int i = 0; i < to.Length; i++) if (i / 4 % W < W * .6 != left) to[i] = 0; return to; }
			Same(Side(want, true), Side(px, true), 2, 0, "inside");
			Same(Side(live, false), Side(px, false), 0, 0, "outside");
			// a step in or out builds nothing
			stage.Do("s:ObjSetTransform16(b, 1, 0, 0, 20, 0, 1, 0, 0, 0, 0, 1, 5, 0, 0, 0, 1); draw(s)");
			Assert.Equal((0, 0), (stage.Counter("programCompiles"), stage.Counter("matWaits")));
			stage.Do("s:ObjSetTransform16(b, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 5, 0, 0, 0, 1)");
			Same(px, Steady(stage), 0, 0, "back inside");
			stage.Scene.End(bake);
			Same(live, Steady(stage), 0, 0, "after the bake");
		}

		// cards and balls on the page, the others in the probes
		public static void CopiesInABake() {
			const string things = """
				s = new(); s:SetSun(.4, .5, -.7, .5, .5, .5)
				local mesh, m = ball(s, 4), s:CreateMaterial { roughness = .6 }
				for i = 0, 159 do
					local id, x, y = nil, -4 + i % 20 * .4, -2 + i // 20 * .5
					if i % 80 < 40 then
						id = card(s, -.18, -.18, .18, .18, 0, 4)
						s:ObjSetTransform16(id, 1, 0, 0, x, 0, 1, 0, y, 0, 0, 1, 4, 0, 0, 0, 1)
					else id = put(s, mesh, x, y, 4, .18) end
					if i >= 120 then s:ObjSetMaterial(id, m) end
				end
				""";
			byte[] Picture(bool join, out int copies, out int draws) {
				GpuRasterizer.NoCopies = !join;
				try {
					using var stage = new Stage(things);
					var ids = Ids(stage);
					var bake = HandBake.Page(stage.Scene, (x, y) => new Vector3(x / 8f, y / 8f, .4f), ids[..80]);
					for (int i = 0; i < 80; i++) bake.Data.Objects[i].Place = new(.4f, i % 10 * .06f, i / 10 * .07f);
					var box = HandBake.Box(new(-5, -3, 3), new(1, 1, 1), 11, 7, 3, i => new Vector3(i % 5 + 1, i % 7 + 1, i % 3 + 1) * .1f);
					for (int i = 0; i < box.Valid.Length; i++) for (int c = 0; c < 3; c++) for (int k = 0; k < 3; k++) box.Sh[i * 12 + c * 4 + k] = (Half)(((i * 7 + c * 5 + k * 3) % 11 - 5) * .02);
					bake.Data.Probes.Add(box);
					Show(stage, bake);
					stage.Picture(20);
					var px = Steady(stage);
					(copies, draws) = (stage.Counter("copies"), stage.Counter("copyDraws"));
					return px;
				} finally { GpuRasterizer.NoCopies = false; }
			}
			var one = Picture(false, out int none, out _);
			var many = Picture(true, out int copies, out int draws);
			Assert.Equal((0, 160, 4), (none, copies, draws));
			Same(one, many, 1, 0, "copies against single ones");
		}

		// programs of baked copies, and of the ground without its sun shadow, are the last to come
		public static void CopiesAheadOfABake() {
			void Forget() {
				foreach (string field in new[] { "s_progCache", "s_builds" }) {
					var held = (IDictionary)typeof(GpuRasterizer).GetField(field, Any)!.GetValue(null)!;
					foreach (string key in held.Keys.Cast<string>().Where(k => k.Contains("#define COPY_LIGHT") || k.Contains("vec4 uTerr[6]") && !k.Contains("#define SHADOWS")).ToList()) {
						if (held[key] is uint program) Game.Gl.DeleteProgram(program);
						held.Remove(key);
					}
				}
			}
			foreach (bool looks in new[] { true, false }) foreach (bool page in new[] { true, false }) foreach (bool ground in new[] { true, false }) {
				using var stage = new Stage($$"""
					s = new(); s:SetSun(.4, .5, -.7, .5, .5, .5); s:SetShadows(true); s:SetSunMode('baked')
					local mesh, m = ball(s, 4), {{(looks ? "s:CreateMaterial { roughness = .6 }" : "nil")}}
					for i = 0, 119 do
						local id = put(s, mesh, -4 + i % 20 * .4, -2 + i // 20 * .5, 4, .18)
						if m and i >= 80 then s:ObjSetMaterial(id, m) end
					end
					if {{(ground ? "true" : "false")}} then
						local p = {} for i = 1, 16 do p[i] = 0xFFFF0000 end s:SetSpriteRGBA(5, p, 4, 4)
						local id = floor(s, -2.5); s:ObjSetTerrainSplat(id, 5, 1, 1, 1, 1, 18, 18, 1); s:ObjSetTerrainMaps(id, -1, 1, 18)
					end
					""");
				Steady(stage);
				Forget();
				var bake = page ? HandBake.Page(stage.Scene, Ambient, Ids(stage)[..40]) : HandBake.Probes();
				bake.Data.Probes.Add(HandBake.Box(new(-5, -3, 3), new(1, 1, 1), 11, 7, 3, _ => Ambient));
				bake.Data.SunBaked = true;
				Show(stage, bake);
				Assert.Equal(120, stage.Counter("copies"));
				if (page) continue;
				// a new context: asked for while the file is read
				bake.Reread = () => bake.Stage = BakeStage.Reading;
				((GpuRasterizer)Renderer(stage.Scene)).Invalidate();
				Forget();
				stage.Do("draw(s, 2)");
				Assert.Equal(BakeStage.Reading, bake.Stage);
				bake.Stage = BakeStage.Read;
				Show(stage, bake);
			}
		}

		// the last layer holds the shadow of a mixed lamp: dark on the left half
		public static void ShadowOfAMixedLamp() {
			foreach (bool blocks in new[] { false, true }) {
				using var stage = new Stage($$"""
					s = new(); s:SetAmbient(0, 0, 0); s:SetSun(0, 1, 0, 0, 0, 0)
					s:ObjSetMaterial(card(s, -4, -3, 4, 3, 4), s:CreateMaterial { roughness = 1 })
					l = s:CreateLight { position = { 0, 0, 0 }, range = 20, intensity = 5, mode = 'mixed'{{(blocks ? ", type = 'spot', direction = { 0, 0, 1 }, inner = 60, outer = 80" : "")}} }
					""");
				var bake = HandBake.Page(stage.Scene, Vector3.Zero, Ids(stage));
				var image = bake.Data.Images[0];
				image.Bytes = image.Bytes!.Concat(Enumerable.Range(0, 64).SelectMany(i => BitConverter.GetBytes(HandBake.Shared(new(i % 8 < 4 ? 0 : 1, 1, 1))))).ToArray();
				image.Layers = 2; bake.Data.Shaded.Add(default);
				var live = Steady(stage); var px = Show(stage, bake);
				Assert.True(At(live, .3)[1] > 40, "the lamp does not show");
				Assert.InRange(At(px, .3)[1], 0, 1);
				Assert.InRange(At(px, .7)[1] - At(live, .7)[1], -1, 1);
				// at another place it has no shadow in the page
				stage.Do("l:Set('position', { 0, .1, 0 })");
				Assert.True(At(Steady(stage), .3)[1] > 40, "a moved lamp keeps the shadow");
			}
		}

		public static void BakeReadAgain() {
			using var stage = new Stage(Things);
			var bake = HandBake.Page(stage.Scene, Ambient * 3, Ids(stage));
			var px = Show(stage, bake);
			uint page = PageTexture(stage.Scene);
			Assert.True(Game.Gl.IsTexture(page));
			typeof(GpuRasterizer).GetMethod("ForgetBakes", Any)!.Invoke(Renderer(stage.Scene), new object[] { true });
			Assert.Null(stage.Scene._bakeShown);
			Assert.False(Game.Gl.IsTexture(page));
			Same(px, Show(stage, bake), 0, 0, "read again");
			// a page that is too large
			var wrong = HandBake.Page(stage.Scene, Vector3.One, Ids(stage));
			wrong.Data.Images[0].Layers = 3;
			stage.Scene._bakes.Add(wrong); stage.Picture();
			Assert.Equal(BakeStage.Failed, wrong.Stage);
			Assert.Same(bake, stage.Scene._bakeShown);
			page = PageTexture(stage.Scene); uint block = (uint)Part(stage.Scene, "_bakeBlock");
			stage.Scene.Dispose();
			Assert.False(Game.Gl.IsTexture(page) || Game.Gl.IsBuffer(block), "something is left after the scene");
		}

		// a mirror 3 units ahead shows the wall behind the camera, two colours that meet at x = 2
		public static void RoomOfAnEnvironment() {
			using var stage = new Stage("""
				s = new(); s:SetSun(0, 1, 0, 0, 0, 0)
				local a, b = card(s, -4, -4, 2, 4, -4), card(s, 2, -4, 4, 4, -4)
				s:ObjSetTint(a, 0, 1, 0); s:ObjSetTint(b, 1, 0, 0); s:ObjSetLit(a, false); s:ObjSetLit(b, false)
				s:ObjSetMaterial(card(s, -2.9, -2.9, 2.9, 2.9, 3), s:CreateMaterial { metalness = 1, roughness = 0 })
				s:SetEnvironment { from = "scene", position = { 0, 0, 0 } }
				""");
			double At3(double x) => .5 + x / 3 * H / (2.0 * W);
			stage.Do("draw(s, 60)");
			var px = Steady(stage);
			var open = new[] { At(px, At3(.3)), At(px, At3(1)) };
			stage.Do("s:SetEnvironment { from = 'scene', position = { 0, 0, 0 }, box = { -4, -4, -4, 4, 4, 4 } }; draw(s, 60)");
			px = Steady(stage);
			var room = new[] { At(px, At3(.3)), At(px, At3(1)) };
			static bool Green(int[] c) => c[1] > 2 * c[0] && c[1] > 60;
			static bool Red(int[] c) => c[0] > 2 * c[1] && c[0] > 60;
			string all = string.Join(", ", open.Concat(room).Select(c => string.Join('/', c)));
			Assert.True(Green(open[0]) && Green(open[1]), "without a room: " + all);
			Assert.True(Green(room[0]) && Red(room[1]), "with a room: " + all);
			stage.Do("s:SetEnvironment { from = 'scene', position = { 0, 0, 0 } }; draw(s, 60)");
			Assert.True(Green(At(Steady(stage), At3(1))), "the room stays");
		}
	}
}
