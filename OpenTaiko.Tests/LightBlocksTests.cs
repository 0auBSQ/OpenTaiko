using System;
using System.Linq;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// lamps and decals per block of the view, and the table of rectangle lights, without GL
	public class LightBlocksTests {
		private static double[] Unit(double x, double y, double z) { double l = Math.Sqrt(x * x + y * y + z * z); return new[] { x / l, y / l, z / l }; }
		private static double[] Cross(double[] a, double[] b) => new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public void EveryReachedPointFindsItsLamps(bool ortho, bool mirror) {
			var random = new Random(5);
			double R(double a, double b) => a + (b - a) * random.NextDouble();
			var blocks = new LightBlocks(16, 9, 24);
			for (int round = 0; round < 12; round++) {
				var f = Unit(R(-1, 1), R(-1, 1), R(-1, 1)); var r = Unit(f[2], 0, -f[0]); var u = Cross(f, r);
				double k = ortho ? 0.08 : 1.2, ex = R(-9, 9), ey = R(-9, 9), ez = R(-9, 9);
				var view = new LightBlocks.View { Ex = ex, Ey = ey, Ez = ez, Rx = r[0], Ry = r[1], Rz = r[2], Ux = u[0], Uy = u[1], Uz = u[2], Fx = f[0], Fy = f[1], Fz = f[2], Sx = mirror ? -k : k, Sy = -k * 1.7, Near = 0.05, Far = 400, Ortho = ortho };
				const int lamps = 60, decals = 40;
				var at = new double[lamps + decals][]; var way = new double[lamps + decals][]; var axes = new double[decals][]; var half = new double[decals][];
				var reach = new double[lamps]; var cos = new double[lamps];
				blocks.Begin(view);
				for (int i = 0; i < lamps + decals; i++) {
					double depth = R(-4, 60);
					at[i] = new double[3];
					double a = R(-25, 25), b = R(-15, 15);
					for (int c = 0; c < 3; c++) at[i][c] = new[] { ex, ey, ez }[c] + f[c] * depth + r[c] * a + u[c] * b;
					way[i] = Unit(R(-1, 1), R(-1, 1), R(-1, 1));
					if (i < lamps) {
						reach[i] = R(0.3, 14); cos[i] = Math.Cos(R(5, 85) * Math.PI / 180);
						if (i % 3 == 0) blocks.Ball(i, at[i][0], at[i][1], at[i][2], reach[i]);
						else if (i % 3 == 1) blocks.Cone(i, at[i][0], at[i][1], at[i][2], reach[i], way[i][0], way[i][1], way[i][2], cos[i]);
						else blocks.Front(i, at[i][0], at[i][1], at[i][2], reach[i], way[i][0], way[i][1], way[i][2]);
					} else {
						int n = i - lamps; var side = Unit(way[i][1], -way[i][0], 0);
						axes[n] = side.Concat(way[i]).Concat(Cross(side, way[i])).ToArray(); half[n] = new[] { R(0.1, 6), R(0.1, 6), R(0.1, 2) };
						blocks.Box(n, at[i][0], at[i][1], at[i][2], axes[n], half[n][0], half[n][1], half[n][2]);
					}
				}
				blocks.Build();
				Assert.Equal(0, blocks.Lost);
				int hits = 0;
				for (int p = 0; p < 20000; p++) {
					int i = random.Next(lamps + decals); double size = i < lamps ? reach[i] : 5;
					double x = at[i][0] + R(-size, size), y = at[i][1] + R(-size, size), z = at[i][2] + R(-size, size);
					int block = blocks.At(x, y, z);
					if (block < 0) continue;
					double dx = x - at[i][0], dy = y - at[i][1], dz = z - at[i][2], d = Math.Sqrt(dx * dx + dy * dy + dz * dz), along = dx * way[i][0] + dy * way[i][1] + dz * way[i][2];
					bool reached = i < lamps ? d < reach[i] && (i % 3 == 0 || (i % 3 == 1 ? along > cos[i] * d : along > 0))
						: Enumerable.Range(0, 3).All(c => Math.Abs(dx * axes[i - lamps][c * 3] + dy * axes[i - lamps][c * 3 + 1] + dz * axes[i - lamps][c * 3 + 2]) < half[i - lamps][c]);
					if (!reached) continue;
					hits++;
					int from = (int)blocks.Heads[block * 4], first = (int)blocks.Heads[block * 4 + 1], second = (int)blocks.Heads[block * 4 + 2];
					var list = blocks.List.AsSpan(i < lamps ? from : from + first, i < lamps ? first : second).ToArray();
					Assert.Contains((float)(i < lamps ? i : i - lamps), list);
					for (int c = 1; c < list.Length; c++) Assert.True(list[c] > list[c - 1], "the order is not the one of the scene");
				}
				Assert.True(hits > 200, $"only {hits} points tested");
			}
		}

		[Fact]
		public void AnEmptyViewHasEmptyLists() {
			var blocks = new LightBlocks(4, 4, 4);
			blocks.Begin(new() { Rx = 1, Uy = 1, Fz = 1, Sx = 1, Sy = -1, Near = 0.1, Far = 100 });
			blocks.Build();
			Assert.Equal((0, 0), (blocks.Count, blocks.Used));
			Assert.All(blocks.Heads, h => Assert.Equal(0, h));
			Assert.Equal(-1, blocks.At(0, 0, -1));
			Assert.InRange(blocks.At(0, 0, 50), 0, 63);
		}

		// share of the light of a rectangle around +z that a rough mirror sends to the eye, by the table and by a sum over the rectangle
		[Theory]
		[InlineData(0.95, 0.3)]
		[InlineData(0.7, 0.3)]
		[InlineData(0.7, 0.6)]
		[InlineData(0.4, 0.5)]
		[InlineData(0.9, 0.9)]
		public void TheTableFollowsTheHighlight(double nv, double rough) {
			var table = AreaLightTable.Get();
			double x = Math.Sqrt(1 - nv) * 63, y = rough * 63; int x0 = (int)x, y0 = (int)y;
			double M(int k) {
				double At(int a, int b) => (double)table[((y0 + b) * 64 + x0 + a) * 4 + k];
				return (At(0, 0) * (1 - x + x0) + At(1, 0) * (x - x0)) * (1 - y + y0) + (At(0, 1) * (1 - x + x0) + At(1, 1) * (x - x0)) * (y - y0);
			}
			double vx = Math.Sqrt(1 - nv * nv), a2 = Math.Pow(rough, 4);
			// around the mirrored direction, 2 away
			double cx = -vx * 2, cz = nv * 2 + 0.3; const double w = 0.8, h = 0.5;
			double sum = 0, all = 0; const int n = 200;
			double Light(double lx, double ly, double lz) {
				if (lz <= 0) return 0;
				double hx = vx + lx, hy = ly, hz = nv + lz, l = Math.Sqrt(hx * hx + hy * hy + hz * hz);
				return ReflectionTable.Ggx(hz / l, a2) * ReflectionTable.Smith(lz, nv, a2) * lz / Math.PI;
			}
			for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) {
				double px = cx + ((i + 0.5) / n * 2 - 1) * w, py = ((j + 0.5) / n * 2 - 1) * h, d2 = px * px + py * py + cz * cz, d = Math.Sqrt(d2);
				sum += Light(px / d, py / d, cz / d) * (cz / d) / d2 * 4 * w * h / (n * n);
				double z = (i + 0.5) / n, ph = 2 * Math.PI * (j + 0.5) / n, s = Math.Sqrt(1 - z * z);
				all += Light(s * Math.Cos(ph), s * Math.Sin(ph), z) * 2 * Math.PI / (n * n);
			}
			// the same corners through the matrix
			double[] Corner(double sx, double sy) { double qx = cx + sx * w, qz = cz; return Unit(M(0) * qx + M(1) * qz, sy * h, M(2) * qx + M(3) * qz); }
			var c = new[] { Corner(-1, -1), Corner(1, -1), Corner(1, 1), Corner(-1, 1) };
			double form = 0;
			for (int i = 0; i < 4; i++) {
				var (a, b) = (c[i], c[(i + 1) % 4]); var o = Cross(a, b);
				double sin = Math.Sqrt(o[0] * o[0] + o[1] * o[1] + o[2] * o[2]);
				form += o[2] / sin * Math.Acos(a[0] * b[0] + a[1] * b[1] + a[2] * b[2]) / (2 * Math.PI);
			}
			Assert.InRange(Math.Abs(form), sum / all * 0.9 - 0.01, sum / all * 1.1 + 0.01);
		}

		// ── path tracer ──
		private static Lua3DScene Floor() {
			var s = new Lua3DScene(); s.SetSky(0, 0, 0, 0, 0, 0, 0); s.SetAmbient(0, 0, 0); s.SetSun(0, 1, 0, 0, 0, 0);
			int m = s.NewMaterial(); s.MatSetType(m, "diffuse"); s.MatSetAlbedo(m, 0.8, 0.8, 0.8);
			s.AddPlane(0, 0, 0, 0, 1, 0, m);
			return s;
		}
		private static void Lamp(Lua3DScene s, params (string Key, object Value)[] values) => s._lights.Add(new Light(null!).Apply("test", values.Select(v => new System.Collections.Generic.KeyValuePair<string, object?>(v.Key, v.Value))).Now);

		[Fact]
		public void TracedRectangle() {
			using var s = Floor();
			Lamp(s, ("type", "rect"), ("position", new object[] { 0.0, 2.0, 0.0 }), ("size", new object[] { 2.0, 1.0 }), ("intensity", 3.0), ("range", 0.0));
			foreach (double x in new[] { 0.0, 1.5, 3.0 }) {
				double want = 0; const int n = 200;
				for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) {
					double dx = ((i + 0.5) / n * 2 - 1) - x, dz = ((j + 0.5) / n * 2 - 1) * 0.5, d2 = dx * dx + dz * dz + 4;
					want += 0.8 * 3 * 4 / d2 / (Math.PI * d2) * 2 / (n * n);
				}
				double got = Raytracer.Probe(s, x, 0.5, 0, 0, -1, 0, 4096, true).R;
				Assert.InRange(got, want * 0.98, want * 1.02);
			}
			s._lights.Clear();
			Lamp(s, ("type", "rect"), ("position", new object[] { 0.0, 2.0, 0.0 }), ("direction", new object[] { 0.0, 1.0, 0.0 }));
			Assert.Equal(0, Raytracer.Probe(s, 0, 0.5, 0, 0, -1, 0, 16, true).R);
		}

		[Fact]
		public void TracedSpot() {
			using var s = Floor(); using var plain = Floor();
			Lamp(s, ("type", "spot"), ("position", new object[] { 0.0, 2.0, 0.0 }), ("inner", 10.0), ("outer", 40.0));
			Lamp(plain, ("position", new object[] { 0.0, 2.0, 0.0 }));
			foreach (double x in new[] { 0.0, 0.8, 1.2, 1.8 }) {
				double cos = 2 / Math.Sqrt(4 + x * x), inner = Math.Cos(Math.PI / 18), outer = Math.Cos(Math.PI * 40 / 180), e = Math.Clamp((cos - outer) / (inner - outer), 0, 1);
				Assert.Equal(Raytracer.Probe(plain, x, 0.5, 0, 0, -1, 0, 16, true).R * e * e, Raytracer.Probe(s, x, 0.5, 0, 0, -1, 0, 16, true).R, 6);
			}
		}
	}
}
