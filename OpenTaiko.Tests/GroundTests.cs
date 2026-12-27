using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLua;
using OpenTaiko;
using SkiaSharp;
using Xunit;

namespace OpenTaikoTests {
	// CreateTerrain without a graphics card
	public class GroundTests {
		private static LuaHeightfield Hills(int w, int h) {
			var d = new ushort[w * h];
			for (int z = 0; z < h; z++) for (int x = 0; x < w; x++) d[z * w + x] = (ushort)(30000 + 14000 * Math.Sin(x * 0.21) * Math.Cos(z * 0.17) + (x * 7919 + z * 104729) % 900);
			return new LuaHeightfield(d, w, h);
		}
		private static Dictionary<string, object?> Given(params (string, object?)[] values) => values.ToDictionary(v => v.Item1, v => v.Item2);
		private static object?[] Items(params object?[] values) => values;
		private static Ground Make(params (string, object?)[] values) {
			var g = new Ground();
			g.Apply("CreateTerrain", Given(values), out _, out _, out _);
			return g;
		}

		// every edge inside of the map belongs to two triangles, whatever the levels are
		[Theory]
		[InlineData(130, 97, 60, 40, 4.5), InlineData(130, 97, -20, 10, 4.5), InlineData(257, 257, 31.3, 200.7, 5), InlineData(400, 300, 5, 5, 4.5), InlineData(18, 2, 3, 1, 4.5)]
		public void LevelsMeetWithoutCracks(int w, int h, double ex, double ez, double nodes) {
			var g = Make(("heights", Hills(w, h)), ("cell", 0.5), ("minY", -3.0), ("maxY", 9.0));
			var picked = new List<GroundNode>();
			var eye = new GroundEye { X = ex * 0.5, Z = ez * 0.5, Over2 = 4, Flat = -1, Range = nodes * Ground.NODE * 0.5 };
			g.Select(eye, (_, _, _, _, _, _) => true, picked);
			if (w >= 257) Assert.True(picked.Select(n => n.Step).Distinct().Count() > 1, "one level only");
			var edges = new Dictionary<((long, long, long), (long, long, long)), int>();
			double area = 0;
			foreach (var n in picked) for (int z = 0; z < Ground.NODE; z++) for (int x = 0; x < Ground.NODE; x++)
				foreach (var t in new[] { new[] { (x, z), (x, z + 1), (x + 1, z + 1) }, new[] { (x, z), (x + 1, z + 1), (x + 1, z) } }) {
					var p = t.Select(c => g.Corner(eye, n, c.Item1, c.Item2)).ToArray();
					var key = p.Select(v => ((long)Math.Round(v.X * 1e6), (long)Math.Round(v.Y * 1e6), (long)Math.Round(v.Z * 1e6))).ToArray();
					if (key[0] == key[1] || key[1] == key[2] || key[2] == key[0]) continue;
					double size = ((p[1].Z - p[0].Z) * (p[2].X - p[0].X) - (p[1].X - p[0].X) * (p[2].Z - p[0].Z)) / 2;
					Assert.True(size > -1e-9, "a triangle is turned over");
					area += size;
					for (int i = 0; i < 3; i++) {
						var a = key[i]; var b = key[(i + 1) % 3];
						if (a.CompareTo(b) > 0) (a, b) = (b, a);
						edges[(a, b)] = edges.GetValueOrDefault((a, b)) + 1;
					}
				}
			Assert.Equal(g.SizeX * g.SizeZ, area, 6);
			long right = (long)Math.Round(g.SizeX * 1e6), far = (long)Math.Round(g.SizeZ * 1e6);
			foreach (var ((a, b), count) in edges) {
				bool rim = a.Item1 == b.Item1 && (a.Item1 == 0 || a.Item1 == right) || a.Item3 == b.Item3 && (a.Item3 == 0 || a.Item3 == far);
				Assert.True(count == (rim ? 1 : 2), $"edge {a} {b} has {count} triangles");
			}
		}

		[Fact]
		public void BlocksOutOfViewAreLeftOut() {
			var g = Make(("heights", Hills(513, 513)));
			var eye = new GroundEye { X = 10, Z = 10, Flat = -1, Range = 72 };
			var all = new List<GroundNode>(); var some = new List<GroundNode>();
			g.Select(eye, (_, _, _, _, _, _) => true, all);
			g.Select(eye, (x, _, _, hx, _, _) => x - hx < 100, some);
			Assert.True(some.Count > 0 && some.Count < all.Count);
			Assert.All(some, n => Assert.True(n.X < 100));
		}

		[Fact]
		public void HeightIsOnTheTriangles() {
			var field = Hills(20, 12);
			using var s = new Lua3DScene();
			int id = s.CreateTerrain(Given(("heights", field), ("cell", 2.0), ("minY", 1.0), ("maxY", 11.0)));
			double Y(int x, int z) => 1 + field.At(x, z) * 10;
			Assert.Equal(Y(3, 4), s.TerrainHeight(id, 6, 8)!.Value, 9);
			Assert.Equal((Y(3, 4) + Y(4, 5)) / 2, s.TerrainHeight(id, 7, 9)!.Value, 9);     // on the cut
			Assert.Equal((Y(3, 4) + Y(4, 4) + Y(4, 5)) / 3, s.TerrainHeight(id, 6 + 4 / 3.0, 8 + 2 / 3.0)!.Value, 9);
			Assert.Equal(Y(19, 11), s.TerrainHeight(id, 38, 22)!.Value, 9);
			Assert.Null(s.TerrainHeight(id, 38.1, 3)); Assert.Null(s.TerrainHeight(id, -0.1, 3)); Assert.Null(s.TerrainHeight(99, 1, 1));
			s.ObjSetTransform16(id, 1, 0, 0, 100, 0, 3, 0, 5, 0, 0, 1, -50, 0, 0, 0, 1);
			Assert.Equal(5 + 3 * Y(3, 4), s.TerrainHeight(id, 106, -42)!.Value, 6);
			Assert.Null(s.TerrainHeight(id, 6, 8));
		}

		[Fact]
		public void RulesLieOverPaintedLayers() {
			var map = new LuaSplatmap(new byte[] { 1 }, new byte[] { 60, 180, 0, 0 }, 1, 1);
			var g = Make(("heights", Hills(4, 4)), ("weights", map), ("layers", Items(Given(("size", 2.0)), Given(), Given(("slope", Items(30.0, 90.0, 10.0))), Given(("altitude", Items(5.0, 9.0, 2.0)), ("weight", 2.0)))));
			void Is(double[] want, double[] got) { for (int i = 0; i < want.Length; i++) Assert.Equal(want[i], got[i], 6); }
			Is(new[] { .25, .75, 0, 0 }, g.Shares(1, 1, 0, 0));
			Is(new[] { 0, 0, 1.0, 0 }, g.Shares(1, 1, 0, 60));
			Is(new[] { .125, .375, .5, 0 }, g.Shares(1, 1, 0, 30));                       // the middle of the fade
			double over = 180 / 255.0;
			Is(new[] { .25 * (1 - over), .75 * (1 - over), 0, over }, g.Shares(1, 1, 7, 0));   // as much as is painted
			// nothing painted: the first layer
			Is(new[] { 1.0, 0 }, Make(("heights", Hills(4, 4)), ("layers", Items(Given(), Given()))).Shares(1, 1, 0, 0));
		}

		[Fact]
		public void WrongValuesAreErrors() {
			using var s = new Lua3DScene();
			var field = Hills(4, 4);
			string Error(params (string, object?)[] values) => Assert.Throws<ArgumentException>(() => s.CreateTerrain(Given(values))).Message;
			Assert.Equal("CreateTerrain: 'heights' is missing", Error(("cell", 1.0)));
			Assert.Equal("CreateTerrain: unknown key 'layer'. Did you mean 'layers'?", Error(("heights", field), ("layer", Items())));
			Assert.Contains("'heights' needs a height map", Error(("heights", 3.0)));
			Assert.Contains("up to 8 layers, got 9", Error(("heights", field), ("layers", Enumerable.Range(0, 9).Select(_ => (object?)Given()).ToArray())));
			Assert.Equal("CreateTerrain: layer 2: unknown key 'colour'. Did you mean 'color'?", Error(("heights", field), ("layers", Items(Given(), Given(("colour", 1.0))))));
			Assert.Contains("ends before it begins", Error(("heights", field), ("layers", Items(Given(("slope", Items(50.0, 20.0)))))));
			Assert.Contains("the same size", Error(("heights", field), ("weights", Items(new LuaSplatmap(new byte[1], new byte[4], 1, 1), new LuaSplatmap(new byte[4], new byte[16], 2, 2)))));
			Assert.Empty(s._objects);
			int id = s.CreateTerrain(Given(("heights", field)));
			Assert.Throws<ArgumentException>(() => s.SetTerrain(id, Given(("cell", 0.0))));
			Assert.Equal(1, s._objects[id].Ground!.Cell);
			int other = s.NewObject();
			Assert.Throws<ArgumentException>(() => s.SetTerrain(other, Given(("cell", 1.0))));
			s.SetTerrain(9999, Given(("cell", 1.0)));
		}

		[Fact]
		public void TheOtherRenderersGetACoarseCopy() {
			using var s = new Lua3DScene();
			int id = s.CreateTerrain(Given(("heights", Hills(300, 200)), ("layers", Items(Given(("color", 5.0), ("size", 3.0))))));
			var o = s._objects[id];
			Assert.Empty(o.Data);
			Assert.False(o.MergeCandidate);
			var d = o.D;
			Assert.Equal(o.N * PrimLayout.TexQuadStride, d.Length);
			Assert.True(o.N <= 128 * 128);
			Assert.Equal(5, d[PrimLayout.TexQuadTex]);
			Assert.Equal(299, Enumerable.Range(0, o.N).Max(i => d[i * PrimLayout.TexQuadStride + 6]));
			// a new fill ends the terrain
			s.ObjBegin(id);
			Assert.Null(o.Ground); Assert.Empty(s.Grounds());
			id = s.CreateTerrain(Given(("heights", Hills(20, 20))));
			Assert.Single(s.Grounds());
			s.DeleteObject(id);
			Assert.Empty(s.Grounds());
		}

		[Fact]
		public void TablesOfLua() {
			using var lua = new Lua(); using var s = new Lua3DScene();
			lua["s"] = s; lua["hf"] = Hills(8, 8);
			lua.DoString("id = s:CreateTerrain { heights = hf, cell = 2, layers = { { size = 3, tint = { 1, .5, .5 } }, { slope = { 30, 90 }, steep = true } } }; y = s:TerrainHeight(id, 2, 2); out = s:TerrainHeight(id, -5, 0); s:SetTerrain(id, { blend = .2 })");
			var g = s._objects[Convert.ToInt32(lua["id"])].Ground!;
			Assert.Equal(2, g.Layers.Length); Assert.True(g.Layers[1].Steep); Assert.Equal(new[] { 30.0, 90, 8 }, g.Layers[1].Slope);
			Assert.Equal(0.2, g.Blend); Assert.Equal(2, g.Cell);
			Assert.IsType<double>(lua["y"]); Assert.Null(lua["out"]);
		}

		// the fourth layer is the alpha of the file: small values must not darken the other three
		[Fact]
		public void WeightsKeepTheirValueBesideAlpha() {
			string dir = Directory.CreateTempSubdirectory("splat-").FullName;
			try {
				byte[] texels = { 200, 40, 10, 20, 0, 0, 0, 90, 17, 0, 255, 1, 50, 60, 70, 255 };
				using (var image = SKImage.FromPixelCopy(new SKImageInfo(4, 1, SKColorType.Rgba8888, SKAlphaType.Unpremul), texels))
				using (var png = image.Encode(SKEncodedImageFormat.Png, 100)) File.WriteAllBytes(Path.Combine(dir, "w.png"), png.ToArray());
				var map = new LuaHeightmapFunc(dir).LoadSplat("w.png");
				Assert.Equal((4, 1), (map.W(), map.H()));
				Assert.Equal(new byte[] { 200, 40, 10, 20, 0, 0, 0, 90, 17, 0, 255, 1, 50, 60, 70, 0 }, map.Channels);   // 255: no fourth layer
				Assert.Equal(new[] { 1, 4, 3, 3 }, Enumerable.Range(0, 4).Select(x => map.At(x, 0)));
				Assert.Equal(200 / 270.0, map.Weight(1, 0, 0), 9);
			} finally { Directory.Delete(dir, true); }
		}
	}
}
