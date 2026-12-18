using System;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	public class ContactTileTests {
		private static void Build(PhysicsWorld world, double y) {
			world.BeginStatic();
			for (int z = 0; z < 12; z++) for (int x = 0; x < 12; x++) {
				world.AddQuad(x, y, z, x, y, z + 1, x + 1, y, z + 1, x + 1, y, z);
			}
			world.BeginGroup(1);
			world.AddQuad(-10, y, -4, -10, y, 8, 2, y, 8, 2, y, -4);
			world.AddQuad(7.99, y, -2, 7.99, y + 3, -2, 7.99, y + 3, 14, 7.99, y, 14);
			world.AddQuad(-5, y, 8.02, -5, y + 3, 8.02, 12, y + 3, 8.02, 12, y, 8.02);
			world.AddQuad(3, y, 4, 3, y + 1, 6, 6, y + 1, 6, 6, y, 4);
			world.EndStatic();
			Assert.True(world.PackTerrain(12, 12, 1));
		}

		[Theory]
		[InlineData(.32)]
		[InlineData(.5)]
		[InlineData(.75)]
		public void MatchesUncachedContactsAndRays(double radius) {
			var a = new PhysicsWorld();
			var b = new PhysicsWorld();
			b.SetContactTiles(true);
			var p = a.NewCharacter(radius);
			var q = b.NewCharacter(radius);
			p.SmoothContacts = q.SmoothContacts = true;
			p.UseGravity = q.UseGravity = true;
			var rng = new Random(101);
			foreach (int y in new[] { 0, 700, -6 }) {
				Build(a, y);
				Build(b, y);
				for (int i = 0; i < 240; i++) {
					double x = i % 3 == 0 ? 8 : rng.NextDouble() * 17 - 5;
					double z = i % 5 == 0 ? 8 : rng.NextDouble() * 14 - 2;
					double vx = rng.NextDouble() * 12 - 6, vz = rng.NextDouble() * 12 - 6;
					double h = y + radius + .2 * (i % 5 - 2);
					foreach (var body in new[] { p, q }) {
						body.SetPos(x, h, z);
						body.SetVelocity(vx, -1, vz);
					}
					for (int k = 0; k < 4; k++) {
						a.SetGroupEnabled(1, k != 2);
						b.SetGroupEnabled(1, k != 2);
						Assert.Equal(a.GroundYAt(x, y + 4, z, 10), b.GroundYAt(x, y + 4, z, 10));
						a.Step(.033);
						b.Step(.033);
						Assert.Equal((p.X, p.Y, p.Z, p.Vx, p.Vy, p.Vz), (q.X, q.Y, q.Z, q.Vx, q.Vy, q.Vz));
						Assert.Equal((p.OnFloor, p.WallHit, p.FloorNy, p.WallNx, p.WallNz),
							(q.OnFloor, q.WallHit, q.FloorNy, q.WallNx, q.WallNz));
					}
				}
				b.ClearStatic();
				Assert.True(double.IsNaN(b.GroundYAt(8, y + 4, 8, 10)));
			}
		}
	}
}
