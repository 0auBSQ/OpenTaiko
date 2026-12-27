using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// cascades and lamp atlas, without a GPU
	public class ShadowMapTests {
		[Fact]
		public void SlicesGrowAndEndAtTheDistance() {
			foreach (double split in new[] { 0, .5, .75, 1 }) foreach (var (near, far) in new[] { (.06, 120.0), (86.0, 206.0), (1.0, 2.0) }) for (int n = 1; n <= 4; n++) {
				var ends = GpuRasterizer.SplitDepths(near, far, n, split);
				Assert.Equal(far, ends[^1]);
				double from = near, last = 0;
				foreach (double end in ends) { Assert.True(end > from); if (split == 1 || split == 0) Assert.True(end - from >= last * .999); last = end - from; from = end; }
			}
		}

		[Fact]
		public void SphereHoldsTheSlice() {
			foreach (bool ortho in new[] { false, true }) foreach (var (ex, ey) in new[] { (1.0, .58), (.2, .1), (6.0, 3.0) }) foreach (var (near, far) in new[] { (.1, 10.0), (10.0, 40.0) }) {
				var (at, r) = GpuRasterizer.SliceSphere(ortho, ex, ey, near, far);
				foreach (double z in new[] { near, (near + far) / 2, far }) {
					double k = ortho ? 1 : z, d = Math.Sqrt((z - at) * (z - at) + (ex * ex + ey * ey) * k * k);
					Assert.True(d <= r + 1e-9, $"{ortho} {ex} {near}-{far}: corner at {z} is {d} away, radius {r}");
				}
			}
		}

		[Fact]
		public void TilesNeverOverlapAndComeBack() {
			var atlas = new TileAtlas(1024);
			var held = new List<(int side, int x, int y)>();
			var random = new Random(5);
			for (int step = 0; step < 3000; step++) {
				if (held.Count > 0 && random.Next(5) < 2) { int i = random.Next(held.Count); atlas.Give(held[i].side, held[i].x, held[i].y); held.RemoveAt(i); continue; }
				int side = 64 << random.Next(4);
				if (!atlas.Take(side, out int x, out int y)) continue;
				Assert.True(x % side == 0 && y % side == 0 && x + side <= 1024 && y + side <= 1024);
				foreach (var h in held) Assert.True(x >= h.x + h.side || h.x >= x + side || y >= h.y + h.side || h.y >= y + side);
				held.Add((side, x, y));
			}
			foreach (var h in held) atlas.Give(h.side, h.x, h.y);
			Assert.True(atlas.Take(1024, out _, out _));
			Assert.False(atlas.Take(64, out _, out _));
			Assert.False(atlas.Take(2048, out _, out _));
			Assert.False(atlas.Take(32, out _, out _));
		}

		[Fact]
		public void TileSizeDoesNotFlicker() {
			Assert.Equal((64, 256, 512), (GpuRasterizer.TileSide(5, 0, 512), GpuRasterizer.TileSide(256, 0, 512), GpuRasterizer.TileSide(9000, 0, 512)));
			int held = GpuRasterizer.TileSide(360, 0, 1024), changes = 0;
			for (int i = 0; i < 100; i++) { int now = GpuRasterizer.TileSide(360 + 12 * Math.Sin(i), held, 1024); if (now != held) changes++; held = now; }
			Assert.True(changes <= 1);
		}

		[Fact]
		public void CallTakesACountAndAuto() {
			using var s = new Lua3DScene();
			s.SetShadowCascades(3.0); Assert.Equal(3, s._cascades!.Count);
			s.SetShadowCascades("auto"); Assert.Equal(0, s._cascades!.Count);
			foreach (object? off in new object?[] { 2L, null, 2L, false, 2L, 0L }) { s.SetShadowCascades(off); Assert.Equal(off is 2L, s._cascades != null); }
			foreach (object wrong in new object[] { 5, -1, "four", true, double.NaN }) Assert.Throws<ArgumentException>(() => s.SetShadowCascades(wrong));
			Assert.Null(s._cascades);
			s.SetLampShadows(null);
			foreach (string quality in new[] { "low", "medium", "high", "ultra" }) {
				var l = Lua3DScene.LimitsOf(quality);
				Assert.True(l.Cascades is >= 1 and <= Lua3DScene.MAX_CASCADES && l.Tiles is 0 or >= 6 and <= Lua3DScene.MAX_TILES && l.PerFrame >= 1 && l.Taps <= 16);
			}
		}

		[Fact]
		public void TablesOfTheCallsAreChecked() {
			using var lua = new NLua.Lua();
			NLua.LuaTable T(string text) => (NLua.LuaTable)lua.DoString("return " + text)[0];
			using var s = new Lua3DScene();
			s.SetShadowCascades(T("{ count = 'auto', distance = 60, blend = 0.2, contact = true }"));
			Assert.Equal((0, 60, .2, 1, -1), (s._cascades!.Count, s._cascades.Distance, s._cascades.Blend, s._cascades.Contact, s._cascades.Near));
			s.SetLampShadows(T("{ tiles = 12, perFrame = 3 }"));
			Assert.Equal((12, 3, 0, -1), (s._lampShadows.Tiles, s._lampShadows.PerFrame, s._lampShadows.Size, s._lampShadows.Contact));
			foreach (string bad in new[] { "{ counts = 2 }", "{ count = 9 }", "{ distance = 'far' }", "{ contact = 1 }" }) Assert.Throws<ArgumentException>(() => s.SetShadowCascades(T(bad)));
			Assert.Throws<ArgumentException>(() => s.SetLampShadows(T("{ tiles = 65 }")));
			Assert.Equal(60, s._cascades.Distance);
		}

		// offsets in GpuRasterizer.Shade.cs
		[Fact]
		public void BlockHasTheSizeTheEngineSends() {
			int floats = 0;
			string text = Regex.Match(ShaderSources.Get("shade.glsl"), @"uniform Shade \{([\s\S]*?)\};").Groups[1].Value;
			var at = new Dictionary<string, int>();
			foreach (Match m in Regex.Matches(text, @"(mat4|vec4|ivec4) (\w+)(?:\[(\d+)\])?;")) {
				at[m.Groups[2].Value] = floats;
				floats += (m.Groups[1].Value == "mat4" ? 16 : 4) * (m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 1);
			}
			int Constant(string name) => (int)typeof(GpuRasterizer).GetField(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetRawConstantValue()!;
			Assert.Equal(Constant("SHADE_FLOATS"), floats);
			foreach (var (name, constant) in new[] { ("uCascadeP", "AT_CASCADE"), ("uCascadeSet", "AT_SHADE"), ("uLampOf", "AT_LAMPS"), ("uTileVP", "AT_TILE_VP"), ("uTileRect", "AT_RECT"), ("uTileP", "AT_TILE"), ("uTileQ", "AT_TILE_Q") })
				Assert.Equal(Constant(constant), at[name]);
		}

		[Fact]
		public void MaterialUnitsStayApart() {
			const MatBits all = MatBits.Lit | MatBits.Shadows | MatBits.Cascades | MatBits.LampShadows | MatBits.SoftShadows | MatBits.Env | MatBits.Spec | MatBits.Grid | MatBits.NormalMap | MatBits.OrmMap | MatBits.EmisMap | MatBits.Layers;
			var units = MaterialKeys.UnitsOf(new MatKey((ulong)all, 0));
			Assert.Equal(units.Count, units.Select(u => u.Unit).Distinct().Count());
			Assert.Contains((10, "uCascadeCmp"), units); Assert.DoesNotContain(units, u => u.Name == "uShadowCmp");
			Assert.Equal(MatBits.Lit, MaterialKeys.Clean(MatBits.Lit | MatBits.Cascades | MatBits.SoftShadows));
			Assert.Equal(MatBits.None, MaterialKeys.Clean(all & (MatBits.Cascades | MatBits.LampShadows | MatBits.SoftShadows | MatBits.Shadows)));
		}
	}
}
