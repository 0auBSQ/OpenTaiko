using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	public class GrassMarginTests {
		[Fact]
		public void MarginsUseCellCoordinatesAndIncludeOneClearTexel() {
			int[] pixels = new int[32 * 16];
			pixels[3 * 32 + 2] = 0x01000001;
			pixels[10 * 32 + 12] = -1;
			pixels[14 * 32 + 31] = -1;
			pixels[0] = 0xffffff;
			var a = GpuRasterizer.CardMargins(pixels, 32, 16, 2, 1);
			Assert.NotNull(a);
			Assert.Equal(1 / 16f, a[0]);
			Assert.Equal(4 / 16f, a[1]);
			Assert.Equal(2 / 16f, a[2]);
			Assert.Equal(2 / 16f, a[3]);
			Assert.Equal(14 / 16f, a[4]);
			Assert.Equal(0f, a[5]);
			Assert.Equal(0f, a[6]);
			Assert.Equal(13 / 16f, a[7]);
			Assert.Null(GpuRasterizer.CardMargins(pixels, 32, 16, 5, 2));
			Assert.Null(GpuRasterizer.CardMargins(pixels, 32, 16, 4, 8));
			Assert.Null(GpuRasterizer.CardMargins(pixels, 32, 32, 2, 2));
		}
	}
}
