using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using NLua;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// rooms for the tests of bakes
	internal static class BakeRooms {
		internal static Vector3 V(double x, double y, double z) => new((float)x, (float)y, (float)z);
		internal static Lua3DScene Linear() => new() { _linearLight = true };
		/// <summary>One quad a, b, c, d, lit on the side it turns left from.</summary>
		internal static int Quad(Lua3DScene s, Vector3 a, Vector3 b, Vector3 c, Vector3 d, int id = -1, double shade = 1) {
			if (id < 0) id = s.NewObject();
			s.ObjAddQuadTex(id, a.X, a.Y, a.Z, b.X, b.Y, b.Z, c.X, c.Y, c.Z, d.X, d.Y, d.Z, -1, 1, 1, shade);
			return id;
		}
		internal static int Floor(Lua3DScene s, double x0, double z0, double x1, double z1, double y = 0, int id = -1) => Quad(s, V(x0, y, z0), V(x0, y, z1), V(x1, y, z1), V(x1, y, z0), id);
		/// <summary>sides: which of top, bottom, -z, +z, -x, +x. inward: a room.</summary>
		internal static int Box(Lua3DScene s, Vector3 a, Vector3 b, string sides = "tbnfwe", bool inward = false, int id = -1) {
			if (id < 0) id = s.NewObject();
			void Side(Vector3 p, Vector3 q, Vector3 r, Vector3 t) { if (inward) Quad(s, t, r, q, p, id); else Quad(s, p, q, r, t, id); }
			foreach (char c in sides) switch (c) {
				case 't': Side(V(a.X, b.Y, a.Z), V(a.X, b.Y, b.Z), V(b.X, b.Y, b.Z), V(b.X, b.Y, a.Z)); break;
				case 'b': Side(V(a.X, a.Y, a.Z), V(b.X, a.Y, a.Z), V(b.X, a.Y, b.Z), V(a.X, a.Y, b.Z)); break;
				case 'n': Side(V(a.X, a.Y, a.Z), V(a.X, b.Y, a.Z), V(b.X, b.Y, a.Z), V(b.X, a.Y, a.Z)); break;
				case 'f': Side(V(b.X, a.Y, b.Z), V(b.X, b.Y, b.Z), V(a.X, b.Y, b.Z), V(a.X, a.Y, b.Z)); break;
				case 'w': Side(V(a.X, a.Y, b.Z), V(a.X, b.Y, b.Z), V(a.X, b.Y, a.Z), V(a.X, a.Y, a.Z)); break;
				case 'e': Side(V(b.X, a.Y, a.Z), V(b.X, b.Y, a.Z), V(b.X, b.Y, b.Z), V(b.X, a.Y, b.Z)); break;
			}
			return id;
		}
		internal static void Lamp(Lua3DScene s, double x, double y, double z, double power, LightMode mode = LightMode.Baked, double size = 0) =>
			s._lights.Add(new SceneLight { X = x, Y = y, Z = z, R = power, G = power, B = power, Mode = mode, Size = size });

		internal static BakeData Bake(Lua3DScene s, BakeSettings set) {
			using var work = RtBaker.Start(s, set); double last = 0;
			while (!work.Step(1)) { Assert.True(work.Progress >= last); last = work.Progress; Thread.Sleep(2); }
			Assert.Equal("done", work.Stage); Assert.Equal(1, work.Progress);
			return work.Result;
		}
		/// <summary>Place on the page of a point of quad i, u from its first corner to the second, v to the last.</summary>
		internal static Vector2 Page(BakedObject o, int i, double u, double v) {
			Vector2 At(int c) => new Vector2(o.Uv2![(i * 4 + c) * 2], o.Uv2[(i * 4 + c) * 2 + 1]) / 65535f * o.Place.Scale + new Vector2(o.Place.OffsetU, o.Place.OffsetV);
			return At(0) + (At(1) - At(0)) * (float)u + (At(3) - At(0)) * (float)v;
		}
		/// <summary>What a linear texture lookup gives there.</summary>
		internal static Vector3 Light(BakeData d, int id, int i, double u, double v, int layer = 0) {
			var p = Page(d.Objects.Single(o => o.Id == id), i, u, v); var m = d.Images[0];
			float x = p.X * m.W - 0.5f, y = p.Y * m.H - 0.5f; int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
			Vector3 At(int tx, int ty) => LightFilter.Unpack(BitConverter.ToUInt32(m.Bytes!, ((layer * m.H + Math.Clamp(ty, 0, m.H - 1)) * m.W + Math.Clamp(tx, 0, m.W - 1)) * 4));
			return Vector3.Lerp(Vector3.Lerp(At(x0, y0), At(x0 + 1, y0), x - x0), Vector3.Lerp(At(x0, y0 + 1), At(x0 + 1, y0 + 1), x - x0), y - y0);
		}
	}

	// places of surfaces on the page of a bake
	[Collection("bake")]
	public class LightChartTests {
		private static (ChartMap Map, RtScene Rays) Charts(Lua3DScene s, double density = 16) {
			var rays = Raytracer.ForBake(s, null, 0, 1).Rays; rays.MarkSolids();
			return (LightCharts.Build(s._objects.Where(o => LightCharts.Takes(o.Value)).OrderBy(o => o.Key).Select(o => (o.Key, o.Value)).ToList(), rays, new BakeSettings { TexelsPerUnit = density }), rays);
		}
		private static int ChartAt(ChartMap map, int o, int quad, double u = 0.5, double v = 0.5) {
			var p = BakeRooms.Page(map.Objects[o], quad, u, v);
			return map.ChartOf[(int)(p.Y * map.Height) * map.Width + (int)(p.X * map.Width)];
		}

		[Fact]
		public void EveryTexelBelongsToOneSurface() {
			using var s = BakeRooms.Linear(); var r = new Random(3);
			for (int i = 0; i < 12; i++) {
				var a = BakeRooms.V(r.NextDouble() * 9, r.NextDouble() * 3, r.NextDouble() * 9);
				int id = BakeRooms.Box(s, a, a + BakeRooms.V(0.1 + r.NextDouble(), 0.1 + r.NextDouble(), 0.1 + r.NextDouble()));
				if (i % 2 == 1) s._objects[id].Transform = new double[] { 0.8, 0, 0.6, i, 0, 1, 0, 0, -0.6, 0, 0.8, 0, 0, 0, 0, 1 };
			}
			// a tube, bent more than one chart can take
			int tube = s.NewObject();
			for (int i = 0; i < 24; i++) {
				var (s0, c0) = Math.SinCos(i * Math.PI / 12); var (s1, c1) = Math.SinCos((i + 1) * Math.PI / 12);
				BakeRooms.Quad(s, new((float)c0, 0, (float)s0), new((float)c0, 2, (float)s0), new((float)c1, 2, (float)s1), new((float)c1, 0, (float)s1), tube);
			}
			var (map, _) = Charts(s);
			Assert.Equal(0, map.Width % 4); Assert.Equal(0, map.Height % 4);
			int covered = 0;
			for (int t = 0; t < map.Width * map.Height; t++) {
				var p = new Vector2(t % map.Width + 0.5f, t / map.Width + 0.5f); int n = 0;
				foreach (var q in map.Triangles) if (Within(q, p)) n++;
				Assert.True(n <= 1, $"{n} on texel {p}"); covered += n;
				if (n == 1) Assert.True(map.ChartOf[t] >= 0 && map.First[t + 1] > map.First[t]);
			}
			Assert.True(covered > 1000);
			static bool Within(in ChartMap.Triangle q, Vector2 p) {
				static float X(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;
				float a = X(q.Pb - q.Pa, p - q.Pa), b = X(q.Pc - q.Pb, p - q.Pb), c = X(q.Pa - q.Pc, p - q.Pc); const float e = 0.02f;
				return a > e && b > e && c > e || a < -e && b < -e && c < -e;
			}
		}

		[Fact]
		public void TilesOfAFloorAreOneChart() {
			using var s = BakeRooms.Linear();
			for (int i = 0; i < 1000; i++) BakeRooms.Floor(s, i % 40, i / 40, i % 40 + 1, i / 40 + 1);
			var (map, _) = Charts(s);
			Assert.Single(map.Rects); Assert.Equal(1000, map.Objects.Count);
			var again = Charts(s).Map;
			Assert.Equal(map.ChartOf, again.ChartOf);
			for (int i = 0; i < 1000; i++) { Assert.Equal(map.Objects[i].Uv2, again.Objects[i].Uv2); Assert.Equal(map.Objects[i].Place, again.Objects[i].Place); }
		}

		[Fact]
		public void EqualThingsLieTheSameWay() {
			using var s = BakeRooms.Linear(); var ids = new List<int>();
			for (int i = 0; i < 40; i++) {
				int id = BakeRooms.Box(s, new(-0.3f, 0, -0.2f), new(0.3f, 0.5f, 0.2f), "tnfwe");
				var (sin, cos) = Math.SinCos(i * 0.7);
				s.ObjSetTransform16(id, cos, 0, sin, i % 8 * 2, 0, 1, 0, 0, -sin, 0, cos, i / 8 * 2, 0, 0, 0, 1);
				ids.Add(id);
			}
			BakeRooms.Box(s, new(30, 0, 0), new(31, 1, 2));
			var map = Charts(s).Map; var share = new BakeShare();
			var boxes = map.Objects.Where(o => ids.Contains(o.Id)).ToArray();
			Assert.Equal(40, boxes.Length);
			Assert.Single(boxes.Select((o, i) => share.Uv2(i, o.Uv2!)).Distinct());
			Assert.Equal(40, boxes.Select(o => (o.Place.OffsetU, o.Place.OffsetV)).Distinct().Count());
			// no texel for two charts
			var used = new HashSet<(int, int)>();
			foreach (var (x, y, w, h) in map.Rects) for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) Assert.True(used.Add((x + i, y + j)), $"{x + i}, {y + j} twice");
		}

		[Fact]
		public void AWallWithADoorCutsTheFloor() {
			using var s = BakeRooms.Linear(); int tiles = s.NewObject();
			for (int z = 0; z < 6; z++) for (int x = 0; x < 8; x++) BakeRooms.Floor(s, x, z, x + 1, z + 1, 0, tiles);
			BakeRooms.Quad(s, new(4, 0, 0), new(4, 3, 0), new(4, 3, 2), new(4, 0, 2));   // door from 2 to 4
			BakeRooms.Quad(s, new(4, 0, 4), new(4, 3, 4), new(4, 3, 6), new(4, 0, 6));
			var map = Charts(s).Map;
			foreach (int z in new[] { 0, 1, 4, 5 }) Assert.NotEqual(ChartAt(map, 0, z * 8 + 3), ChartAt(map, 0, z * 8 + 4));
			Assert.Equal(ChartAt(map, 0, 2 * 8 + 3), ChartAt(map, 0, 2 * 8 + 4));
		}

		[Fact]
		public void ClosedPiecesAreFound() {
			using var s = BakeRooms.Linear();
			BakeRooms.Box(s, new(0, 0, 0), new(1, 1, 1));
			foreach (char side in "tbnfwe") BakeRooms.Box(s, new(2, 0, 0), new(3, 1, 1), side.ToString());   // an object per side
			BakeRooms.Box(s, new(4, 0, 0), new(5, 1, 1), "tnfwe");      // stands on the floor
			BakeRooms.Box(s, new(6, 0, 0), new(7, 1, 1), "bnfwe");      // open above
			BakeRooms.Box(s, new(-9, -1, -9), new(19, 9, 9), inward: true);
			var rays = Charts(s, 2).Rays;
			foreach (float x in new[] { 0.5f, 2.5f, 4.5f }) Assert.True(rays.Inside(new(x, 0.5f, 0.5f), default), x.ToString());
			foreach (float x in new[] { -0.5f, 1.5f, 6.5f, 8 }) Assert.False(rays.Inside(new(x, 0.5f, 0.5f), default), x.ToString());
			Assert.True(rays.Inside(new(4.5f, 0, 0.5f), Vector3.UnitY));
			Assert.False(rays.Inside(new(3.5f, 0, 0.5f), Vector3.UnitY));
		}

		[Fact]
		public void AMeshKeepsItsOwnSecondUv() {
			using var lua = new Lua(); using var s = BakeRooms.Linear(); lua["scene"] = s;
			var mesh = (SceneMesh)lua.DoString(@"local m = scene:CreateMesh{ attributes = {'position', 'normal', 'uv2'}, count = 4 }
				m:SetVertices(string.pack('<' .. ('f'):rep(32), 0,0,0, 0,1,0, 0,0,  0,0,2, 0,1,0, 0,1,  2,0,2, 0,1,0, 1,1,  2,0,0, 0,1,0, 1,0))
				m:SetIndices(string.pack('<I4I4I4I4I4I4', 0,1,2, 0,2,3))
				return m")[0];
			int id = s.NewObject(); s.ObjSetMesh(id, mesh);
			BakeRooms.Floor(s, 5, 0, 7, 2);
			var map = Charts(s).Map;
			Assert.Equal(2, map.Objects.Count);
			var o = map.Objects.Single(o => o.Id == id);
			Assert.Null(o.Uv2); Assert.Equal(map.Width, map.Height);
			Assert.Equal(32.0, o.Place.Scale * map.Width, 1.0);
			var corner = new Vector2(o.Place.OffsetU, o.Place.OffsetV) * map.Width;
			Assert.Contains(map.Triangles, t => t.A == Vector3.Zero && Vector2.Distance(t.Pa, corner) < 0.02f);
		}
	}
}
