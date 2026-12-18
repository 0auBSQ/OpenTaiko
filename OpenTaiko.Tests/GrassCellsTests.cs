using System;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	public class GrassCellsTests {
		private static float[] Layers() {
			var p = new float[48];
			p[36] = .45f;
			p[40] = 1;
			return p;
		}

		[Fact]
		public void KeepsFringeAndOtherLayouts() {
			var pixels = new byte[64 * 64 * 4];
			for (int i = 2; i < pixels.Length; i += 4) pixels[i] = 180;
			pixels[(8 * 64 + 12) * 4] = 255;
			var map = new LuaSplatmap(new byte[64 * 64], pixels, 64, 64);
			var cells = new GpuRasterizer.GrassCells(map);
			var p = Layers();
			Assert.False(cells.Empty(6, 6, 64, 64, p));
			Assert.False(cells.Empty(18, 6, 64, 64, p));
			Assert.True(cells.Empty(30, 6, 64, 64, p));
			Assert.False(cells.Empty(30, 6, 128, 64, p));
			Assert.True(cells.Empty(30, 6, 64, 64, p));
			for (int i = 40; i < 44; i++) {
				p[i]++;
				Assert.False(cells.Empty(30, 6, 64, 64, p));
				p[i]--;
			}
			p[36] = .14f;
			Assert.False(cells.Empty(30, 6, 64, 64, p));
			map.Release();
			Assert.False(cells.Empty(30, 6, 64, 64, Layers()));
		}

		[Fact]
		public void CulledTilesCannotReachGrassWeight() {
			var rnd = new Random(337);
			const int w = 114, h = 117;
			var pixels = new byte[w * h * 4];
			for (int i = 0; i < pixels.Length; i += 4) {
				pixels[i] = rnd.Next(150) == 0 ? (byte)255 : (byte)rnd.Next(20);
				pixels[i + 1] = (byte)rnd.Next(110, 256);
				pixels[i + 2] = (byte)rnd.Next(256);
				pixels[i + 3] = (byte)rnd.Next(256);
			}
			var map = new LuaSplatmap(new byte[w * h], pixels, w, h);
			var cells = new GpuRasterizer.GrassCells(map);
			var p = Layers();
			int skipped = 0;
			for (int trial = 0; trial < 2048; trial++) {
				float sx = 168 + trial % 3, sz = 172 - trial % 2;
				double x = rnd.Next(-1, 16) * 12, z = rnd.Next(-1, 16) * 12;
				if (!cells.Empty(x + 6, z + 6, sx, sz, p)) continue;
				skipped++;
				for (int j = 0; j <= 12; j++)
					for (int i = 0; i <= 12; i++)
						Assert.True(map.Weight(1, (x + i) * w / sx - .5, (z + j) * h / sz - .5) < p[36]);
			}
			Assert.InRange(skipped, 1, 2047);
		}
	}
}
