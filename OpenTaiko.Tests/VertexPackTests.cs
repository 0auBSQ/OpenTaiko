using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// the 24-byte vertex: error of every number and the place of every byte
	public class VertexPackTests {
		private static double Degrees((double X, double Y, double Z) a, (double X, double Y, double Z) b) {
			double x = a.Y * b.Z - a.Z * b.Y, y = a.Z * b.X - a.X * b.Z, z = a.X * b.Y - a.Y * b.X;
			return Math.Atan2(Math.Sqrt(x * x + y * y + z * z), a.X * b.X + a.Y * b.Y + a.Z * b.Z) * 180 / Math.PI;
		}

		private static IEnumerable<(float X, float Y, float Z)> Normals() {
			for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++) {
				float l = MathF.Sqrt(x * x + y * y + z * z);
				if (l > 0) yield return (x / l, y / l, z / l);
			}
			var random = new Random(1);
			for (int i = 0; i < 10000; i++) {
				double z = i % 10 == 0 ? 0 : i % 10 == 1 ? (random.NextDouble() - 0.5) * 1e-4 : random.NextDouble() * 2 - 1;
				double a = random.NextDouble() * Math.Tau, r = Math.Sqrt(1 - z * z);
				yield return ((float)(r * Math.Cos(a)), (float)(r * Math.Sin(a)), (float)z);
			}
		}

		[Fact]
		public void NormalsAndTangentsKeepTheirDirection() {
			var random = new Random(2);
			double worstNormal = 0, worstTangent = 0;
			foreach (var n in Normals()) {
				uint packed = VertexPack.Normal(n.X, n.Y, n.Z);
				var got = VertexPack.Normal(packed);
				worstNormal = Math.Max(worstNormal, Degrees(n, got));
				Assert.Equal(1, Math.Sqrt((double)got.X * got.X + (double)got.Y * got.Y + (double)got.Z * got.Z), 6);

				// any direction across the source normal
				double ax = random.NextDouble() - 0.5, ay = random.NextDouble() - 0.5, az = random.NextDouble() - 0.5;
				double tx = n.Y * az - n.Z * ay, ty = n.Z * ax - n.X * az, tz = n.X * ay - n.Y * ax, l = Math.Sqrt(tx * tx + ty * ty + tz * tz);
				float hand = random.Next(2) * 2 - 1;
				ushort tangent = VertexPack.Tangent(packed, (float)(tx / l), (float)(ty / l), (float)(tz / l), hand);
				var t = VertexPack.Tangent(packed, tangent);
				worstTangent = Math.Max(worstTangent, Degrees((tx / l, ty / l, tz / l), (t.X, t.Y, t.Z)));
				Assert.Equal(hand, t.Hand);
				Assert.Equal(hand < 0, tangent >= 32768);
				Assert.Equal(0, t.X * got.X + t.Y * got.Y + t.Z * got.Z, 6);
			}
			Assert.True(worstNormal < 0.01, $"normal off by {worstNormal} degrees");
			Assert.True(worstTangent < 0.02, $"tangent off by {worstTangent} degrees");
		}

		[Fact]
		public void EveryPackedNormalReadsBackAsItself() {
			for (int x = -32767; x <= 32767; x += 151)
				for (int y = -32767; y <= 32767; y += 149) {
					var n = VertexPack.Normal((ushort)(short)x | (uint)(ushort)(short)y << 16);
					uint again = VertexPack.Normal(n.X, n.Y, n.Z);
					Assert.True(Degrees(n, VertexPack.Normal(again)) < 1e-4, $"{x} {y}");
				}
		}

		[Fact]
		public void BadDirectionsBecomeFixedOnes() {
			var up = VertexPack.Normal(0, 1, 0);
			Assert.Equal((0f, 1f, 0f), VertexPack.Normal(up));
			Assert.Equal(up, VertexPack.Normal(0, 0, 0));
			Assert.Equal(up, VertexPack.Normal(float.NaN, 0, 1));
			Assert.Equal(up, VertexPack.Normal(0, float.PositiveInfinity, 1));
			Assert.Equal(0, VertexPack.Tangent(up, 0, 0, 0, 1));
			Assert.Equal(32768, VertexPack.Tangent(up, float.NaN, 0, 0, -1));
		}

		[Fact]
		public void PositionsStayWithinHalfAStep() {
			var random = new Random(3);
			foreach (double size in new[] { 1e-6, 0.3, 1.9, 2, 65534 / 32768.0, 65535 / 32768.0, 200, 1e6 })
				foreach (double at in new[] { 0, -size / 3, 1000 }) {
					var pos = new float[3000];
					for (int i = 0; i < pos.Length; i++) pos[i] = (float)(at + random.NextDouble() * size * (i % 3 == 1 ? 0.2 : 1));
					var grid = VertexPack.GridOf(pos);
					Assert.Equal(grid.Step, Math.ScaleB(1, Math.ILogB(grid.Step)));
					Assert.Equal(0, grid.X % (double)grid.Step);
					Span<byte> b = stackalloc byte[8];
					for (int i = 0; i < pos.Length; i += 3) {
						VertexPack.WritePosition(b, grid, pos[i], pos[i + 1], pos[i + 2], 0);
						var got = VertexPack.ReadPosition(b, grid);
						// a float can be coarser than the grid
						double limit = Math.Max(grid.Step / 2.0, (Math.Abs(at) + size) * 1.2e-7);
						Assert.True(Math.Abs((double)got.X - pos[i]) <= limit && Math.Abs((double)got.Y - pos[i + 1]) <= limit
							&& Math.Abs((double)got.Z - pos[i + 2]) <= limit, $"size {size} at {at}: {pos[i]} read as {got.X}, step {grid.Step}");
					}
				}
			Assert.Equal(Math.ScaleB(1, -15), VertexPack.GridOf([0, 0, 0, 1.9f, 0, 0]).Step);
			Assert.Equal(Math.ScaleB(1, -14), VertexPack.GridOf([0, 0, 0, 2, 0, 0]).Step);
			Assert.Equal(Math.ScaleB(1, -8), VertexPack.GridOf([0, 0, 0, 200, 0, 0]).Step);
			Assert.Equal(new VertexPack.Grid(5, 6, 7, 1 / 65536f), VertexPack.GridOf([5, 6, 7]));
			Assert.Equal(new VertexPack.Grid(0, 0, 0, 1 / 65536f), VertexPack.GridOf([]));
			Assert.Equal(new VertexPack.Grid(1, 0, 0, 1 / 32768f), VertexPack.GridOf([1, float.NaN, 0, 2, 0, float.PositiveInfinity]));
		}

		[Fact]
		public void TouchingBoxesShareTheirCorners() {
			var random = new Random(4);
			Span<byte> p = stackalloc byte[8], q = stackalloc byte[8];
			for (int i = 0; i < 500; i++) {
				float x = (float)(random.NextDouble() * 40 - 20), y = (float)random.NextDouble(), z = (float)(random.NextDouble() * 9 - 9);
				float w = (float)(3 + random.NextDouble()), v = (float)(3 + random.NextDouble());
				var a = VertexPack.GridOf([x - w, y, z, x, y + 2, z + 1]);
				var b = VertexPack.GridOf([x, y, z, x + v, y + 2, z + 1]);
				Assert.Equal(a.Step, b.Step);
				foreach (var (cy, cz) in new[] { (y, z), (y + 2, z), (y, z + 1), (y + 2, z + 1) }) {
					VertexPack.WritePosition(p, a, x, cy, cz, 0);
					VertexPack.WritePosition(q, b, x, cy, cz, 0);
					Assert.Equal(VertexPack.ReadPosition(p, a), VertexPack.ReadPosition(q, b));
				}
			}
		}

		// the uv lines of the vertex shader, in float
		private static (float U, float V) Shader((float U, float V, float Step, bool Wide) g, ulong n) {
			float ax = (ushort)n, ay = (ushort)(n >> 16), bx = (ushort)(n >> 32), by = (ushort)(n >> 48);
			if (!g.Wide) return (g.U + ax * g.Step, g.V + ay * g.Step);
			float coarse = g.Step * 65536;
			return (g.U + ax * coarse + bx * g.Step, g.V + ay * coarse + by * g.Step);
		}

		[Fact]
		public void UvsAreExactOnTexelsAndCloseWhenWide() {
			var grid = VertexPack.UvGrid([0, 0, 1, 1]);
			Assert.Equal((0f, 0f, 1 / 32768f, false), grid);
			for (int bits = 0; bits <= 15; bits++)
				for (int k = 0; k <= 1 << bits; k += Math.Max(1, (1 << bits) / 97)) {
					float u = k / (float)(1 << bits), v = 1 - u;
					ulong n = VertexPack.Uv(grid, u, v);
					Assert.Equal((u, v), VertexPack.Uv(grid, n));
					Assert.Equal((u, v), Shader(grid, n));
					Assert.Equal(0ul, n >> 32);
				}

			var random = new Random(5);
			foreach (var (at, range) in new[] { (0.0, 100.0), (-50, 100), (3, 8.01), (-7000, 10000) }) {
				var uv = Enumerable.Range(0, 2000).Select(i => (float)(at + random.NextDouble() * range)).Concat([(float)at, (float)at, (float)(at + range), (float)(at + range)]).ToArray();
				grid = VertexPack.UvGrid(uv);
				Assert.True(grid.Wide);
				double limit = Math.Max(1e-5, (Math.Abs(at) + range) * 1.2e-7);
				for (int i = 0; i < uv.Length; i += 2) {
					ulong n = VertexPack.Uv(grid, uv[i], uv[i + 1]);
					var a = VertexPack.Uv(grid, n); var b = Shader(grid, n);
					Assert.True(Math.Abs(a.U - uv[i]) <= limit && Math.Abs(a.V - uv[i + 1]) <= limit, $"{uv[i]} {uv[i + 1]} read as {a}");
					Assert.True(Math.Abs(b.U - uv[i]) <= limit && Math.Abs(b.V - uv[i + 1]) <= limit, $"{uv[i]} {uv[i + 1]} drawn as {b}");
				}
			}
			// 8 repeats still fit, at most a quarter texel off at 2048 px
			grid = VertexPack.UvGrid([0, 0, 8, 3]);
			Assert.False(grid.Wide);
			Assert.True(grid.Step / 2 * 2048 <= 0.25);
			grid = VertexPack.UvGrid([0, 0, 100, 3], false);
			Assert.False(grid.Wide);
			Assert.Equal(1 / 512f, grid.Step);
			Assert.Equal((100f, 3f), VertexPack.Uv(grid, VertexPack.Uv(grid, 100, 3)));
		}

		[Fact]
		public void BytesSitAtFixedOffsets() {
			const int COUNT = 3;
			var mesh = new byte[COUNT * VertexPack.Bytes];
			var grid = new VertexPack.Grid(-1, 0, 2, 0.5f);
			var uv = (U: 0f, V: -1f, Step: 1 / 32768f, Wide: false); var uv2 = (U: 0f, V: 0f, Step: 1 / 256f, Wide: false);
			uint normal = VertexPack.Normal(0, 0, 1);
			ushort tangent = VertexPack.Tangent(normal, 0, 1, 0, -1);
			VertexPack.WritePosition(mesh.AsSpan(VertexPack.PosBytes), grid, 1, 0x1234 * 0.5f, 2, tangent);
			VertexPack.WriteAttributes(mesh.AsSpan(VertexPack.AttrAt(COUNT, 1)), VertexPack.Uv(uv, 0.5f, 0) | VertexPack.Uv(uv2, 1, 2) << 32,
				VertexPack.Normal(1, 0, 0), 0x40302010);

			var want = new byte[72];
			byte[] position = [0x04, 0x00, 0x34, 0x12, 0x00, 0x00, 0x00, 0xA0];   // tangent: quarter turn 8192, bit 15
			byte[] attributes = [0x00, 0x40, 0x00, 0x80, 0x00, 0x01, 0x00, 0x02, 0xFF, 0x7F, 0x00, 0x00, 0x10, 0x20, 0x30, 0x40];
			position.CopyTo(want, 8);
			attributes.CopyTo(want, 24 + 16);
			Assert.Equal(want, mesh);
			Assert.Equal(24, VertexPack.PosBytes + VertexPack.AttrBytes);

			// wide: coarse half in the uv slot, fine half in the uv2 slot
			var wide = (U: 0f, V: 0f, Step: 1 / 65536f, Wide: true);
			VertexPack.WriteAttributes(mesh, VertexPack.Uv(wide, 9 + 3 / 65536f, 2 + 5 / 65536f), normal, 0);
			Assert.Equal(new ushort[] { 9, 2, 3, 5 }, Enumerable.Range(0, 4).Select(i => BinaryPrimitives.ReadUInt16LittleEndian(mesh.AsSpan(i * 2))));
		}
	}
}
