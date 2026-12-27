using System;
using System.Linq;
using System.Numerics;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// tangents per corner, against stored results of mikktspace.c
	public class TangentsTests {
		// 5 x 4 tiles of whole numbers: mirrored u on one half, some triangles doubled, turned, flat or without uv area
		internal static (int[] Index, float[] Pos, float[] Normal, float[] Uv) Tiles() {
			uint seed = 1;
			int Next(int n) { seed = seed * 1103515245 + 12345; return (int)((seed >> 16) % (uint)n); }
			const int W = 5, H = 4;
			var pos = new float[(W + 1) * (H + 1) * 3]; var normal = new float[pos.Length]; var uv = new float[(W + 1) * (H + 1) * 2];
			for (int v = 0; v < uv.Length / 2; v++) {
				int x = v % (W + 1), y = v / (W + 1);
				pos[v * 3] = x; pos[v * 3 + 1] = Next(8) / 4f; pos[v * 3 + 2] = y;
				int nx = Next(5) - 2, nz = Next(5) - 2;
				float l = (float)Math.Sqrt(nx * nx + 16 + nz * nz);
				normal[v * 3] = nx / l; normal[v * 3 + 1] = 4 / l; normal[v * 3 + 2] = nz / l;
				uv[v * 2] = (x > 2 ? 5 - x : x) / 4f + Next(3) / 16f; uv[v * 2 + 1] = y / 4f + Next(3) / 16f;
			}
			uv[14] = uv[2]; uv[15] = uv[3];
			var index = new int[W * H * 6];
			for (int i = 0; i < W * H; i++) {
				int a = i / W * (W + 1) + i % W, b = a + 1, c = a + W + 1, d = c + 1;
				int[] q = Next(2) == 0 ? [a, c, d, a, d, b] : [a, c, b, b, c, d];
				if (i == 6) q[5] = q[4];
				if (i == 8) (q[0], q[1]) = (q[1], q[0]);
				if (i == 13) q = [q[0], q[1], q[2], q[0], q[1], q[2]];
				q.CopyTo(index, i * 6);
			}
			return (index, pos, normal, uv);
		}

		private const string Stored = 
			"THmpFagiAYDyekPh9BEBgC189eAAAAGALXz14AAAAYDyekPh9BEBgPRrY8J04QGALXz14AAAAYD0a2PCdOEBgHU+9zESnAGAdT73MRKcAYD0a2PCdOEBgGR85OH7AQGAdT73MRKcAYBk" +
			"fOTh+wEBgOlufw/7PQGA6W5/D/s9AYBkfOTh+wEBgHt1j+64LwGAbJ7p66Sv/3/HhpAVBt3/f2GDK+OkBP9/YYMr46QE/3/HhpAVBt3/fzWP9v14PP9/YYMr46QE/381j/b9eDz/f6eD" +
			"jeN09f9/p4ON43T1/381j/b9eDz/f0SslbbmwP9/8npD4fQRAYDteSrdle4BgC18Cx8eAAGA8npD4fQRAYAtfAsfHgABgPRrY8J04QGA9GtjwnThAYAtfAsfHgABgGR85OH7AQGAZHzk" +
			"4fsBAYAtfAsfHgABgC18Cx8eAAGAZHzk4fsBAYAZcyA1T+4BgHt1j+64LwGAe3WP7rgvAYAZcyA1T+4BgJ1zecmQBgGAQ552RjArAYABkSEohjEBgLeFISTi9AGANY/2/Xg8/39R4QvV" +
			"Zov/fwCNicsiFP9/NY/2/Xg8/38AjYnLIhT/f0SslbbmwP9/RKyVtubA/38AjYnLIhT/f3SLtDIjD/9/7Xkq3ZXuAYAtfPXgAAABgC18Cx8eAAGALXwLHx4AAYAtfPXgAAABgEN/AABQ" +
			"8gGALXwLHx4AAYBDfwAAUPIBgBlzIDVP7gGAGXMgNU/uAYBDfwAAUPIBgK58bRx9BQGAGXMgNU/uAYCufG0cfQUBgJ1zecmQBgGAnpP3FY2//3+1g3Th8v7/f4KGwNx/7P9/npP3FY2/" +
			"/3+ChsDcf+z/f9aDqOTMDv9/lYtxM3by/3+/hNHehfb/f7+E0d6F9v9/AI2JyyIU/3/Wg6jkzA7/fz6KpSpqGv9/AI2JyyIU/38+iqUqahr/f3SLtDIjD/9/LXz14AAAAYC0bGg9OBwB" +
			"gEN/AABQ8gGAQ38AAFDyAYC0bGg9OBwBgOlwi8cjFQGAQ38AAFDyAYDpcIvHIxUBgFlUIPronwGAQ38AAFDyAYBZVCD66J8BgK58bRx9BQGAtYN04fL+/3//kLvBdvL/f3GDnRTy6v9/" +
			"tYN04fL+/39xg50U8ur/f4KGwNx/7P9/gobA3H/s/39xg50U8ur/f4mG4xXrIf9/gobA3H/s/3+JhuMV6yH/f9aDqOTMDv9/1oOo5MwO/3+JhuMV6yH/fxeDYec2Df9/1oOo5MwO/38X" +
			"g2HnNg3/fz6KpSpqGv9/";

		[Fact]
		public void EqualsTheStoredResults() {
			var m = Tiles();
			var got = Tangents.Make(m.Index, m.Pos, m.Normal, m.Uv);
			var bytes = Convert.FromBase64String(Stored);
			Assert.Equal(got.Length * 2, bytes.Length);
			for (int i = 0; i < got.Length; i++) {
				float want = BitConverter.ToInt16(bytes, i * 2) / 32767f;
				// w is turned: files count v downwards
				if (i % 4 == 3) Assert.Equal(-want, got[i]);
				else Assert.True(MathF.Abs(want - got[i]) < 1e-4f, $"corner {i / 4}: {got[i]} instead of {want}");
			}
		}

		[Fact]
		public void IndexOnlySavesVertices() {
			var m = Tiles();
			float[] Spread(float[] v, int n) => m.Index.SelectMany(i => v.Skip(i * n).Take(n)).ToArray();
			Assert.Equal(Tangents.Make(m.Index, m.Pos, m.Normal, m.Uv), Tangents.Make([], Spread(m.Pos, 3), Spread(m.Normal, 3), Spread(m.Uv, 2)));
		}

		private static readonly float[] QuadPos = [0, 1, 0, 0, 0, 0, 1, 0, 0, 1, 1, 0], QuadNormal = [0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1];
		private static readonly int[] Quad = [0, 1, 2, 0, 2, 3];

		[Fact]
		public void FlatQuadPointsAlongUAndUpTheImage() {
			// top left is uv 0, 0
			var t = Tangents.Make(Quad, QuadPos, QuadNormal, [0, 0, 0, 1, 1, 1, 1, 0]);
			for (int c = 0; c < 6; c++) {
				Assert.Equal(new[] { 1f, 0f, 0f, 1f }, t.Skip(c * 4).Take(4));
				Assert.Equal(Vector3.UnitY, Vector3.Cross(Vector3.UnitZ, Vector3.UnitX) * t[c * 4 + 3]);
			}
			var mirrored = Tangents.Make(Quad, QuadPos, QuadNormal, [1, 0, 1, 1, 0, 1, 0, 0]);
			for (int c = 0; c < 6; c++) Assert.Equal(new[] { -1f, 0f, 0f, -1f }, mirrored.Skip(c * 4).Take(4));
			var turned = Tangents.Make(Quad, QuadPos, QuadNormal, [0, 1, 1, 1, 1, 0, 0, 0]);
			for (int c = 0; c < 6; c++) Assert.Equal(new[] { 0f, -1f, 0f, 1f }, turned.Skip(c * 4).Take(4));
		}

		[Fact]
		public void MirroredSeamSplitsItsVertices() {
			// two quads side by side share vertices 2 and 3, u runs back on the second
			float[] pos = [0, 1, 0, 0, 0, 0, 1, 0, 0, 1, 1, 0, 2, 0, 0, 2, 1, 0], uv = [0, 0, 0, 1, 1, 1, 1, 0, 0, 1, 0, 0];
			var normal = Enumerable.Range(0, 18).Select(i => i % 3 == 2 ? 1f : 0f).ToArray();
			int[] index = [0, 1, 2, 0, 2, 3, 3, 2, 4, 3, 4, 5];
			var normals = Enumerable.Repeat(VertexPack.Normal(0, 0, 1), 6).ToArray();
			var split = Tangents.Split(index, normals, Tangents.Make(index, pos, normal, uv));
			Assert.Equal(8, split.Remap.Length);
			Assert.Equal(new[] { 0, 1, 2, 3, 4, 5 }, split.Remap.Take(6));
			Assert.Equal(new[] { 2, 3 }, split.Remap.Skip(6).Order());
			for (int c = 0; c < index.Length; c++) {
				Assert.Equal(index[c], split.Remap[split.Index[c]]);
				var t = VertexPack.Tangent(normals[0], split.Packed[split.Index[c]]);
				Assert.Equal(c < 6 ? 1 : -1, t.X, 5);
				Assert.Equal(c < 6 ? 1 : -1, t.Hand);
			}
			// without the seam nothing splits
			uv = [0, 0, 0, 1, 1, 1, 1, 0, 2, 1, 2, 0];
			split = Tangents.Split(index, normals, Tangents.Make(index, pos, normal, uv));
			Assert.Equal(6, split.Remap.Length);
			Assert.Equal(index, split.Index);
		}

		[Fact]
		public void OddTrianglesGiveUsableNumbers() {
			Assert.Empty(Tangents.Make([], [], [], []));
			float nan = float.NaN;
			foreach (var pos in new[] { new float[36], Enumerable.Repeat(nan, 36).ToArray(), [0, 0, 0, 1, 0, 0, 0, 1, 0, nan, 0, 0, 1, 0, float.PositiveInfinity, 0, 1, 0] })
				foreach (float u in new[] { 0f, 1e30f, nan }) {
					var t = Tangents.Make([], pos, new float[pos.Length], Enumerable.Range(0, pos.Length / 3 * 2).Select(i => i * u).ToArray());
					Assert.Equal(pos.Length / 3 * 4, t.Length);
					Assert.All(t, v => Assert.True(float.IsFinite(v)));
					for (int c = 3; c < t.Length; c += 4) Assert.Equal(1, Math.Abs(t[c]));
				}
		}

		[Fact]
		public void ManyTrianglesAtOnePlaceDoNotTakeMinutes() {
			// 20,000 triangles without a size, then as many around one corner, then one triangle again and again
			const int N = 20000;
			float[] Up(int vertices) => Enumerable.Range(0, vertices * 3).Select(i => i % 3 == 1 ? 1f : 0f).ToArray();
			var flat = Tangents.Make([], new float[N * 9], Up(N * 3), Enumerable.Range(0, N * 6).Select(i => (float)i).ToArray());
			Assert.All(flat.Chunk(4), t => Assert.Equal(new[] { 1f, 0, 0, 1 }, t));

			var pos = new float[(N + 1) * 3]; var uv = new float[(N + 1) * 2]; var index = new int[N * 3];
			for (int i = 0; i < N; i++) {
				pos[i * 3 + 3] = uv[i * 2 + 2] = MathF.Cos(i * MathF.Tau / N); pos[i * 3 + 5] = uv[i * 2 + 3] = MathF.Sin(i * MathF.Tau / N);
				(index[i * 3 + 1], index[i * 3 + 2]) = (i + 1, (i + 1) % N + 1);
			}
			Assert.All(Tangents.Make(index, pos, Up(N + 1), uv).Chunk(4), t => Assert.True(t[0] > 0.999f));

			var same = Tangents.Make(Enumerable.Range(0, N * 3).Select(i => i % 3).ToArray(), [0, 0, 0, 1, 0, 0, 0, 0, 1], Up(3), [0, 0, 1, 0, 0, 1]);
			Assert.All(same.Chunk(4), t => Assert.Equal(1f, t[0]));
		}

		[Fact]
		public void TangentsOfAFile() {
			float[] t = [1, 0, 0, 0.5f, 0, 1, 0, -3, 0, 0, 1, 0];
			Assert.True(Tangents.Usable(t));
			Assert.Equal(new float[] { 1, 0, 0, 1, 0, 1, 0, -1, 0, 0, 1, 1 }, t);
			Assert.False(Tangents.Usable([1, 0, 0, 1, 0, 0, 0, 1]));
			Assert.False(Tangents.Usable([1, 0, float.NaN, 1]));
		}
	}
}
