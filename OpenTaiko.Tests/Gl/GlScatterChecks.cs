using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests.Gl {
	// scatters and impostors
	internal static unsafe partial class GlMeshChecks {
		private static Scatter Plants(Lua3DScene s, SceneMesh mesh, string keys, params (string, object)[] more) {
			using var lua = new NLua.Lua();
			lua["mesh"] = mesh;
			foreach (var (name, value) in more) lua[name] = value;
			return s.CreateScatter(lua.DoString("return {" + keys + "}")[0]);
		}
		private static Impostor Pictures(Lua3DScene s, object source, string keys) {
			using var lua = new NLua.Lua();
			return s.CreateImpostor(source, lua.DoString("return {" + keys + "}")[0]);
		}
		private static int Plant(Lua3DScene s, string name) => Regex.Match(s.GetRenderCounters(), $@"\b{name}=(\d+)") is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0;
		// their programs may still be building
		private static byte[] Shown(Lua3DScene s, Func<bool> done) {
			var px = Draw(s, 2);
			for (int i = 0; i < 1000 && !(done() && Plant(s, "matWaits") == 0); i++) { Thread.Sleep(10); px = Draw(s); }
			Assert.True(done(), s.GetRenderCounters());
			return Draw(s, 2);
		}
		private static double Far(byte[] a, byte[] b) => a.Zip(b, (x, y) => Math.Abs(x - y)).Average();

		public static void PlantsLikeObjects() {
			byte[] Picture(bool scatter) {
				using var s = Lit();
				var m = RingMesh(s, 0, 1, 0, 1, 3); var look = Made(s, "roughness = 0.6");
				if (scatter) {
					Plants(s, m, "mesh = mesh, material = look, points = points, distance = 500", ("look", look), ("points", null!));
					var rows = Enumerable.Range(0, 24).SelectMany(i => new float[] { i % 8 * 1.6f - 5.6f, .4f, i / 8 * 2 - 2, 0, .5f }).SelectMany(BitConverter.GetBytes).ToArray();
					s._scatters[0].SetPoints(rows);
					Assert.Equal(24, s._scatters[0].count);
					return Shown(s, () => Plant(s, "plants") == 24);
				}
				for (int i = 0; i < 24; i++) {
					int id = s.NewObject();
					s.ObjSetMesh(id, m); s.ObjSetMaterial(id, look);
					s.ObjSetTransform16(id, .5, 0, 0, i % 8 * 1.6f - 5.6f, 0, .5, 0, .4f, 0, 0, .5, i / 8 * 2 - 2, 0, 0, 0, 1);
				}
				return Draw(s, 70);
			}
			Assert.InRange(Far(Picture(false), Picture(true)), 0, .5);
		}
		public static void PlantsStayOnTheCard() {
			using var s = Lit();
			Draw(s, 2);
			var g = Renderer(s);
			Assert.Equal(0u, Field(g, "_vaoPlants"));
			var m = RingMesh(s, 0, 1, 0, 1, 3);
			var p = Plants(s, m, "mesh = mesh, area = {-6, -4, 6, 6}, density = 4, scale = 0.1, distance = 60, seed = 3");
			Assert.Equal(480, p.count);
			Shown(s, () => Plant(s, "plants") > 0);
			Assert.InRange(Plant(s, "plantDraws"), 1, 8);
			Assert.InRange(Counter(s, "uploadBytes"), 0, 480 * 28 - 1);   // the plants are not sent again
			s.SetCameraAngles(180, 0);
			Draw(s);
			Assert.Equal(0, Plant(s, "plants"));
			s.SetCameraAngles(0, -26);
			p.Dispose();
			Draw(s);
			Assert.Equal(0, Plant(s, "plants"));
			Assert.Equal(0u, Field(g, "_vaoPlants"));
		}
		public static void PlantsMove() {
			using var s = Lit();
			s.SetShadows(false);
			var m = RingMesh(s, 0, 1, 0, 1, 3);
			var p = Plants(s, m, "mesh = mesh, area = {-6, -4, 6, 6}, density = 1, scale = 0.3, distance = 60");
			var still = Shown(s, () => Plant(s, "plants") > 0);
			p.Set("wind", 2.0);
			var windy = Draw(s, 2);
			Assert.True(Far(still, windy) > .05);
			p.Set("wind", null);
			Assert.Equal(still, Draw(s, 2));
			using var lua = new NLua.Lua();
			p.Bend(lua.DoString("return {{0, 0, 0, 5}}")[0]);
			Assert.True(Far(still, Draw(s, 2)) > .05);
			p.Bend(null);
			Assert.Equal(still, Draw(s, 3));
		}
		public static void PlantsCastShadows() {
			using var s = Lit();
			var m = RingMesh(s, 0, 1, 0, 1, 3);
			var p = Plants(s, m, "mesh = mesh, area = {-4, -4, 4, 4}, density = 0.5, scale = 0.5, distance = 60, shadows = false");
			var bare = Shown(s, () => Plant(s, "plants") > 0);
			p.Set("shadows", true);
			var dark = Draw(s, 3);
			for (int i = 0; i < 500 && Far(bare, dark) < .05; i++) { Thread.Sleep(10); dark = Draw(s); }
			Assert.True(dark.Sum(b => (long)b) < bare.Sum(b => (long)b) && Far(bare, dark) > .05);
		}
		// from the sides between the drawn views too
		public static void ImpostorLikeItsMesh() {
			using var s = Lit();
			s.SetShadows(false);
			var m = RingMesh(s, 0, 1, 0, 1, 3); var look = Made(s, "roughness = 0.9");
			var card = Pictures(s, m, "size = 1024");
			int plain = s.NewObject(), flat = s.NewObject();
			s.ObjSetMesh(plain, m); s.ObjSetMaterial(plain, look);
			s.ObjSetTransform16(plain, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1);
			using var lua = new NLua.Lua();
			lua["scene"] = s; lua["card"] = card; lua["mesh"] = m; lua["id"] = flat;
			lua.DoString("scene:ObjSetLods(id, { mesh, 100, card, 0 })");
			s.ObjSetTransform16(flat, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1);
			Shown(s, () => card.ready);
			foreach (var (x, y, z, yaw, pitch) in new[] { (0.0, 2.0, -9.0, 0.0, -6.0), (5.0, 5.0, -7.0, -35.5, -25.0) }) {
				s.SetCameraPosition(x, y, z); s.SetCameraAngles(yaw, pitch);
				byte[] Only(int id) { s.ObjSetVisible(plain, id == plain); s.ObjSetVisible(flat, id == flat); return Draw(s, 40); }
				byte[] none = Only(-1), solid = Only(plain), pictures = Only(flat);
				double all = Far(none, solid);
				Assert.True(all > .3);
				Assert.True(Far(solid, pictures) < all * .45, $"{Far(solid, pictures)} of {all}");
			}
		}
		public static void ImpostorAsLastLevel() {
			using var s = Lit();
			var m = RingMesh(s, 0, 1, 0, 1, 3);
			var card = Pictures(s, m, "size = 512");
			var p = Plants(s, m, "lods = { mesh, 6, card, 60 }, area = {-6, -4, 6, 6}, density = 1, scale = 0.3", ("card", card));
			Shown(s, () => card.ready && Plant(s, "plants") > 0);
			Assert.InRange(Renderer(s).ExtraStorage().targets, 512L * 512 * 8, long.MaxValue);
			s.ClearRenderCaches();
			Shown(s, () => card.ready);
			card.Dispose();
			Draw(s, 2);
			Assert.False(card.ready);
			p.Dispose();
			Draw(s, 2);
		}
	}
}
