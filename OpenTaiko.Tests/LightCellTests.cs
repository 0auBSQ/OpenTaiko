using System;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	public class LightCellTests {
		[Theory]
		[InlineData(0, .5f)]
		[InlineData(30, 1f)]
		[InlineData(62, 2f)]
		[InlineData(126, 4f)]
		[InlineData(254, 8f)]
		[InlineData(300, 8f)]
		public void FitsBothEdgesOrKeepsCameraGrid(float span, float expected) {
			float x = -256, z = -256;
			float[] lights = { -1, 2, -5, 1, span - 1, 2, span - 5, 1 };
			Assert.Equal(expected, GpuRasterizer.FitLightCells(lights, ref x, ref z));
			Assert.Equal(expected == 8 ? -256f : MathF.Floor(-2f / expected) * expected, x);
			Assert.Equal(expected == 8 ? -256f : MathF.Floor(-6f / expected) * expected, z);
		}

		[Fact]
		public void SubdivisionsCoverEveryRangeInsideOldBounds() {
			var rng = new Random(281);
			for (int it = 0; it < 500; it++) {
				float x = -88, z = 512;
				float[] lights = new float[4 * rng.Next(6, 64)];
				for (int i = 0; i < lights.Length; i += 4) {
					lights[i] = 117 + rng.NextSingle() * (it % 183);
					lights[i + 2] = 580 + rng.NextSingle() * (it % 35);
					lights[i + 3] = .1f + rng.NextSingle() * 11;
				}
				float cell = GpuRasterizer.FitLightCells(lights, ref x, ref z);
				Assert.True(cell < 8);
				Assert.Equal(0f, x % cell);
				Assert.Equal(0f, z % cell);
				for (int i = 0; i < lights.Length; i += 4) {
					Assert.InRange(lights[i] - lights[i + 3], x, x + 64 * cell);
					Assert.InRange(lights[i + 2] - lights[i + 3], z, z + 64 * cell);
					Assert.True(lights[i] + lights[i + 3] < x + 64 * cell);
					Assert.True(lights[i + 2] + lights[i + 3] < z + 64 * cell);
				}
			}
		}
	}
}
