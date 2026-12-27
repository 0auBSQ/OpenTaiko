using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// culling and sorting of the orthographic view
	public class OrthoViewTests {
		// 100 x 50 pixels, 10 pixels per unit: 10 x 5 units
		private static ViewFrustum View(double far = 0) => ViewFrustum.Of(0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 10, 100, 50, true, far);

		[Theory]
		[InlineData(0, 0, 5, true)]
		[InlineData(5.5, 0, 5, true)]
		[InlineData(5.5, 0, 500, true)]
		[InlineData(7, 0, 500, false)]
		[InlineData(-7, 0, 5, false)]
		[InlineData(0, 4.5, 500, false)]
		[InlineData(0, -4.5, 5, false)]
		[InlineData(0, 0, -2, false)]
		public void WidthStaysTheSameAtEveryDepth(double x, double y, double z, bool seen) {
			Assert.Equal(seen, View().SphereInView(x, y, z, 1));
			Assert.Equal(seen, View().BoxInView(x, y, z, 1, 1, 1));
		}

		[Fact]
		public void FarPlaneCuts() {
			Assert.False(View(20).SphereInView(0, 0, 22, 1));
			Assert.True(View(20).SphereInView(0, 0, 20.5, 1));
			Assert.False(View(20).BoxInView(0, 0, 22, 1, 1, 1));
			var perspective = ViewFrustum.Of(0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 50, 100, 100, far: 20);
			Assert.False(perspective.SphereInView(0, 0, 22, 1));
			Assert.True(perspective.SphereInView(0, 0, 19, 1));
		}

		[Fact]
		public void SortsByDepth() {
			Assert.Equal(25, View().DistSq(4, 2, 5));
			Assert.True(View().DistSq(0, 0, -5) < View().DistSq(0, 0, 1));
		}

		[Fact]
		public void RectangleKeepsItsSize() {
			var box = new double[24];
			for (int k = 0; k < 8; k++) {
				box[k * 3] = (k & 1) == 0 ? 1 : 2;
				box[k * 3 + 1] = (k & 2) == 0 ? -1 : 1;
				box[k * 3 + 2] = (k & 4) == 0 ? -3 : 4;
			}
			Assert.True(GpuRasterizer.CameraRect(box, 0.1, out double x0, out double y0, out double x1, out double y1, true));
			Assert.Equal((1, -1, 2, 1), (x0, y0, x1, y1));
		}
	}
}
