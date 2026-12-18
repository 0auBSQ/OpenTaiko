using System;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	public class ScatterStampTests {
		[Fact]
		public void MeshCornersFollowSlopeAndYaw() {
			var random = new Random(9620);
			for (int i = 0; i < 1024; i++) {
				double angle = random.NextDouble() * Math.Tau, size = 0.4 + random.NextDouble();
				double c = Math.Cos(angle) * size, s = Math.Sin(angle) * size;
				double dx = random.NextDouble() - 0.5, dz = random.NextDouble() - 0.5;
				double u = random.NextDouble() - 0.5, v = random.NextDouble(), w = random.NextDouble() - 0.5;
				var p = Lua3DScene.StampPoint(u, v, w, 277.25, 16, 920.75, c, s, size, dx, dz);
				double x = p.x - 277.25, z = p.z - 920.75;
				Assert.Equal(u * size * size, x * c - z * s, 10);
				Assert.Equal(w * size * size, x * s + z * c, 10);
				Assert.Equal(16 + dx * x + dz * z + size * v, p.y, 10);
			}
		}
	}
}
