using System;
using System.Linq;
using NLua;
using NLua.Exceptions;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// places of the plants, values of CreateScatter and CreateImpostor
	public class ScatterTests : IDisposable {
		private readonly Lua _lua = new();
		private readonly Lua3DScene _scene = new();
		public ScatterTests() {
			_lua["scene"] = _scene;
			_lua.DoString("m = scene:CreateMesh{ attributes = { 'position' }, count = 3 } m:SetVertices(string.pack('<fffffffff', 0, 0, 0, 0, 1, 0, 1, 0, 0))");
		}
		public void Dispose() { _scene.Dispose(); _lua.Dispose(); }

		private string Error(string code) {
			var e = Assert.Throws<LuaScriptException>(() => _lua.DoString(code));
			return (e.InnerException ?? e).Message;
		}
		private Scatter Make(string keys) => (Scatter)_lua.DoString("return scene:CreateScatter{ mesh = m, " + keys + " }")[0];
		private static PlantRules Rules() => new() { X0 = -10, Z0 = -10, X1 = 30, Z1 = 20, Density = 2 };

		[Fact]
		public void SameSeedSamePlants() {
			var a = Rules().Area(); var b = Rules().Area();
			Assert.Equal(a.Plants, b.Plants);
			var other = Rules(); other.Seed = 2;
			Assert.NotEqual(a.Plants, other.Area().Plants);
			Assert.InRange(a.Plants.Length, 2300, 2500);
			Assert.All(a.Plants, p => { Assert.InRange(p.X, -10f, 30f); Assert.InRange(p.Z, -10f, 20f); });
		}
		[Fact]
		public void BlocksHoldTheirPlants() {
			var f = Rules().Area();
			Assert.True(f.Blocks.Length > 5);
			int next = 0;
			foreach (var b in f.Blocks) {
				Assert.Equal(next, b.First); next += b.Count;
				foreach (var p in f.Plants.AsSpan(b.First, b.Count)) {
					Assert.True(Math.Abs(p.X - b.X) <= b.Hx + 1e-4 && Math.Abs(p.Z - b.Z) <= b.Hz + 1e-4 && p.Size <= b.Size);
					double d = Math.Sqrt(Math.Pow(p.X - 3, 2) + Math.Pow(p.Y - 2, 2) + Math.Pow(p.Z, 2));
					var (near, far) = b.Distance(3, 2, 0);
					Assert.InRange(d, near - 1e-3, far + 1e-3);
				}
				var ranks = f.Plants.Skip(b.First).Take(b.Count).Select(p => p.Rank).ToArray();
				Assert.Equal(ranks.Order(), ranks);
			}
			Assert.Equal(f.Plants.Length, next);
		}
		// no plant that still shows is left out
		[Theory, InlineData(0.0), InlineData(0.5), InlineData(0.9)]
		public void ThinnedCount(double thin) {
			var b = Rules().Area();
			foreach (var block in b.Blocks) for (double d = 0; d < 110; d += 3) {
				int shown = block.Shown(d, 100, thin);
				for (int i = 0; i < block.Count; i++) if (100 * (1 - thin * b.Plants[block.First + i].Rank / 255.0) > d) Assert.True(i < shown);
				if (d >= 100) Assert.Equal(0, shown);
			}
		}
		[Fact]
		public void MaskSlopeAndHeight() {
			var s = Make("area = {0, 0, 10, 10}, density = 4");
			Assert.InRange(s.count, 380, 400);
			_lua["s"] = s;
			_lua["h"] = new LuaHeightfield(Enumerable.Range(0, 121).Select(i => (ushort)(Math.Max(i % 11 - 5, 0) * 13107)).ToArray(), 11, 11);
			_lua.DoString("s:Set('mask', h)");
			Assert.InRange(s.count, 40, 160);
			Assert.All(s.Field.Plants, p => Assert.True(p.X >= 4.9));
			_lua.DoString("s:Set{ ground = { heights = h, scale = 20 }, slope = 20 }");
			_lua.DoString("s:Set('mask', nil)");
			Assert.All(s.Field.Plants, p => Assert.True(p.X < 5.6 && p.Y < 3));
			_lua.DoString("s:Set{ slope = 90, altitude = { 10, 30 } }");
			Assert.All(s.Field.Plants, p => Assert.True(p.X > 7 && p.Y >= 10));
		}
		[Fact]
		public void Points() {
			Assert.Equal(2, Make("points = { 1, 2, 3, 4, 5, 6 }").count);
			var s = Make("points = { { 1, 2, 3, 90, 2 }, { 4, 5, 6 } }, scale = 3");
			Assert.Equal(new[] { 2f, 3f }, s.Field.Plants.Select(p => p.Size).Order());
			Assert.InRange(Make("area = { 0, 0, 8, 8 }, count = 100").count, 90, 110);
			Assert.Throws<ArgumentException>(() => s.SetPoints(new byte[19]));
			s.SetPoints(new byte[40]);
			Assert.Equal(2, s.count);
		}
		[Fact]
		public void WrongValues() {
			Assert.Contains("one of mesh, model and lods", Error("scene:CreateScatter{ area = {0, 0, 1, 1} }"));
			Assert.Contains("a table expected", Error("scene:CreateScatter(3)"));
			Assert.Contains("unknown key 'densty'", Error("scene:CreateScatter{ mesh = m, densty = 1 }"));
			Assert.Contains("not larger", Error("scene:CreateScatter{ lods = { m, 10, m, 5 } }"));
			Assert.Contains("smaller corner", Error("scene:CreateScatter{ mesh = m, area = { 1, 1, 0, 0 } }"));
			Assert.Contains("at most", Error("scene:CreateScatter{ mesh = m, area = { 0, 0, 5000, 5000 }, density = 10 }"));
			Assert.Contains("cannot blend", Error("scene:CreateScatter{ mesh = m, material = scene:CreateMaterial{ alphaMode = 'blend' } }"));
			Assert.Contains("a mesh or a model", Error("scene:CreateImpostor(5)"));
			Assert.Contains("unknown key 'view'", Error("scene:CreateImpostor(m, { view = 4 })"));
			var s = Make("area = {0, 0, 4, 4}");
			_lua["s"] = s;
			Assert.Contains("at most 16", Error("local t = {} for i = 1, 17 do t[i] = { 0, 0, 0, 1 } end s:Bend(t)"));
			Assert.Contains("wind.by", Error("s:Set('wind', { by = 'mass' })"));
			Assert.Equal(16, s.count);
		}
		[Theory, InlineData(true), InlineData(false)]
		public void ViewsRoundTrip(bool half) {
			for (double x = 0.02; x < 1; x += .08) for (double y = 0.02; y < 1; y += .08) {
				var d = Impostor.Way(x, y, half);
				Assert.Equal(1, d.X * d.X + d.Y * d.Y + d.Z * d.Z, 6);
				if (half) Assert.True(d.Y >= -1e-9);
				var g = Impostor.Grid(d.X, d.Y, d.Z, half);
				Assert.Equal(x, g.X, 2); Assert.Equal(y, g.Y, 2);
			}
		}
		[Fact]
		public void ImpostorLevels() {
			_lua.DoString("c = scene:CreateImpostor(m, { views = 6, size = 512 }) id = scene:NewObject() scene:ObjSetLods(id, { m, 0.1, c, 0 }) s = scene:CreateScatter{ lods = { m, 10, c, 50 }, area = {0, 0, 4, 4} }");
			var card = (Impostor)_lua["c"]; var s = (Scatter)_lua["s"];
			Assert.Equal((6, 510, false), (card.views, card.size, card.ready));
			Assert.Equal(50, s.Distance);
			Assert.Equal(0, s.Last);   // no pictures yet
			_lua.DoString("c:Dispose() c:Dispose() s:Dispose()");
			Assert.Equal(0, s.count);
			Assert.Contains("disposed", Error("scene:ObjSetLods(id, { m, 0.1, c, 0 })"));
		}
		[Fact]
		public void ClearedWithTheObjects() {
			var s = Make("area = {0, 0, 4, 4}");
			_scene.ClearObjects();
			Assert.Equal(0, s.count);
			s.Set("density", 3.0);
			Assert.Empty(_scene._scatters);
		}
	}
}
