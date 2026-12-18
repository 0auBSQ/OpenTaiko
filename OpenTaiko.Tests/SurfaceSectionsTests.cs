using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	public class SurfaceSectionsTests {
		[Fact]
		public void DisjointSheetsRespectPartialGroupsAndGeometryChanges() {
			var view = ViewFrustum.Of(0, 8, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 1080, 1920, 1080);
			var boxes = new GpuRasterizer.SurfaceSections();
			var o = new SceneObject { Kind = 0, N = 17, Data = new double[17 * 16] };
			for (int i = 0; i < o.N; i++) {
				for (int k = 0; k < 4; k++) {
					int j = i * 16 + k * 3;
					o.Data[j] = (i < 8 ? -1 : 1) * 880 + k;
					o.Data[j + 1] = 8;
					o.Data[j + 2] = 32 + i;
				}
			}
			Assert.False(boxes.InView(o, view));
			for (int i = 0; i < o.N; i++) {
				int j = i * 16 + 9;
				double prior = o.Data[j];
				o.Data[j] = 0; o.GeomVersion++;
				Assert.True(boxes.InView(o, view));
				o.Data[j] = prior; o.GeomVersion++;
				Assert.False(boxes.InView(o, view));
			}
			o.BoundsSet = true;
			Assert.True(boxes.InView(o, view));
			o.BoundsSet = false;
			o.Transform = new double[16];
			Assert.True(boxes.InView(o, view));
		}
	}
}
