using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	public class MirrorWindowTests {
		[Fact]
		public void OffAxisMirrorIncludesEverySampleWithEitherHandedness() {
			foreach (int sign in new[] { -1, 1 }) {
				var view = ViewFrustum.Window(4, 700, 27, sign, 0, 0, 0, 1, 0, 0, 0, 1, -.12, .4, .27, -.06);
				for (int i = 0; i <= 24; i++) {
					double depth = 6 + i * 1.44;
					for (int j = 0; j <= 16; j++) {
						double x = 4 + sign * depth * (-.4 + .28 * j / 16);
						double y = 700 + depth * (.06 + .21 * (1 - j / 16.0));
						Assert.True(view.SphereInView(x, y, 27 + depth, 0));
						Assert.True(view.BoxInView(x, y, 27 + depth, .1, .1, .1));
						Assert.True(view.SphereInView(x + 2, y, 27 + depth, 2));
					}
					Assert.False(view.SphereInView(4 + sign * depth, 700, 27 + depth, .1));
					Assert.False(view.SphereInView(4, 700 - depth, 27 + depth, .1));
				}
			}
		}
	}
}
