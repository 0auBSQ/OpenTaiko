using System;
using System.Linq;
using System.Numerics;
using OpenTaiko;
using Xunit;
using static OpenTaikoTests.BakeRooms;

namespace OpenTaikoTests {
	// light of a bake against closed formulas
	[Collection("bake")]
	public class BakeLightTests {
		private static BakeSettings Set(int samples = 64, int bounces = 0, double density = 8) => new() { Samples = samples, Bounces = bounces, TexelsPerUnit = density };
		private static void Near(double want, double got, double share, string where = "") => Assert.True(Math.Abs(got - want) <= share * Math.Max(Math.Abs(want), 1e-3), $"{where} expected {want}, got {got}");

		private static Lua3DScene Room(double power = 4, LightMode mode = LightMode.Baked) {
			var s = Linear();
			Box(s, new(0, 0, 0), new(4, 3, 4), inward: true);
			Box(s, new(0.5f, 0, 0.5f), new(1.5f, 1, 1.5f));
			Lamp(s, 2.6, 2.4, 2.2, power, mode);
			return s;
		}
		private const int ROOM = 1;   // first object of a scene
		private static readonly (int I, double U, double V)[] Places = (from i in new[] { 0, 2, 3, 4, 5 } from u in new[] { 0.15, 0.5, 0.85 } from v in new[] { 0.15, 0.5, 0.85 } select (i, u, v)).ToArray();

		[Fact]
		public void ALampOverAFloor() {
			using var s = Linear(); int id = Floor(s, -4, -4, 4, 4);
			Lamp(s, 0.5, 2, 0, 3);
			var d = Bake(s, Set(16));
			for (double u = 0.1; u < 0.95; u += 0.2) for (double v = 0.1; v < 0.95; v += 0.2) {
				double x = v * 8 - 4 - 0.5, z = u * 8 - 4, d2 = x * x + z * z + 4;
				Near(3 / (d2 + 1) * 2 / Math.Sqrt(d2), Light(d, id, 0, u, v).X, 0.01, $"{u} {v}");
			}
			Assert.Equal(new[] { V(0.5, 2, 0) }, d.Lamps); Assert.False(d.SunBaked); Assert.Equal(1, d.Images[0].Layers);
		}

		[Fact]
		public void ARectangleOverAFloor() {
			using var s = Linear(); int id = Floor(s, -3, -3, 3, 3);
			s._lights.Add(new SceneLight { Kind = 2, X = 0, Y = 1, Z = 0, R = 1, G = 1, B = 1, Dy = -1, Uz = 1, HalfW = 1, HalfH = 0.5 });
			var d = Bake(s, Set(64));
			foreach (double u in new[] { 0.5, 0.6, 0.7 }) foreach (double v in new[] { 0.5, 0.6, 0.7 }) {
				double x = v * 6 - 3, z = u * 6 - 3, sum = 0; const int n = 100;
				for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) {
					double a = (2 * i + 1.0) / n - 1 - x, b = (2 * j + 1.0) / n / 2 - 0.5 - z, d2 = a * a + b * b + 1;
					sum += 1 / (d2 * d2);
				}
				Near(sum * 2 / (n * n) / Math.PI, Light(d, id, 0, u, v).X, 0.04, $"{u} {v}");
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void WhiteSurroundingsGiveWhite(bool environment) {
			using var s = Linear(); int id = Floor(s, 0, 0, 2, 2);
			s._ambR = s._ambG = s._ambB = 1;
			if (environment) s._environment = new EnvSettings(new EnvSource(EnvFrom.Gradient, -1, 0, false, 0, 0, 0, Vector3.One, Vector3.One, Vector3.One));
			var set = Set(1024, 1); set.Probes = true; set.Boxes = new[] { new ProbeAsk(V(0, 1, 0), V(2, 3, 2), 1) };
			var d = Bake(s, set);
			Near(1, Light(d, id, 0, 0.5, 0.5).Y, 0.01, "floor");
			var b = d.Probes[0]; int top = b.Valid.Length - 1;
			Assert.Equal((3, 3, 3), (b.Nx, b.Ny, b.Nz)); Assert.All(b.Valid, v => Assert.Equal(1, v));
			Assert.InRange((double)b.Sh[top * 12 + 3], 0.9, 1.01);   // the floor below is not white
		}

		[Fact]
		public void ProbesOfEvenLightAndOfAFarLamp() {
			var set = Set(1024); set.Lightmap = false; set.Probes = true; set.Boxes = new[] { new ProbeAsk(default, Vector3.One, 1) };
			using (var s = Linear()) {
				s._ambR = s._ambG = s._ambB = 1;
				var b = Bake(s, set).Probes[0];
				for (int c = 0; c < 3; c++) { Near(1, (double)b.Sh[c * 4 + 3], 0.01); for (int a = 0; a < 3; a++) Assert.InRange((double)b.Sh[c * 4 + a], -0.01, 0.01); }
			}
			using (var s = Linear()) {
				Lamp(s, 1000, 0, 0, 1000001);
				var b = Bake(s, set).Probes[0];
				Near(0.25, (double)b.Sh[3], 0.01); Near(0.5, (double)b.Sh[0], 0.01); Assert.InRange((double)b.Sh[1], -0.01, 0.01);
			}
		}

		[Fact]
		public void MixedLampsKeepOnlyTheirBounce() {
			using var a = Room(); using var b = Room(4, LightMode.Mixed); using var c = Room(4, LightMode.Live);
			var set = Set(64, 2); BakeData all = Bake(a, set), bounce = Bake(b, set), none = Bake(c, set), direct = Bake(a, Set(64));
			foreach (var (i, u, v) in Places) {
				float rest = Light(all, ROOM, i, u, v).X - Light(bounce, ROOM, i, u, v).X, want = Light(direct, ROOM, i, u, v).X;
				Assert.True(Math.Abs(rest - want) < 0.03f * Light(all, ROOM, i, u, v).X + 1e-3f, $"{i} {u} {v}: {rest}, {want}");
				Assert.Equal(0, Light(none, ROOM, i, u, v).X);
			}
			Assert.Single(all.Lamps); Assert.Empty(bounce.Lamps); Assert.Empty(none.Lamps);
		}

		[Fact]
		public void MixedLampsKeepTheirShadow() {
			using var s = Linear(); int floor = Floor(s, -4, -4, 4, 4);
			Box(s, new(-0.5f, 1, -0.5f), new(0.5f, 1.2f, 0.5f));
			Lamp(s, 0, 3, 0, 5, LightMode.Mixed); Lamp(s, -3, 1, -3, 5);
			var d = Bake(s, Set(16)); int last = d.Images[0].Layers - 1;
			Assert.Equal(new[] { V(0, 3, 0) }, d.Shaded); Assert.Equal(1, last);
			// the box shades 0.83 around the middle
			foreach (var (at, want) in new[] { (0.5, 0f), (0.57, 0f), (0.65, 1f), (0.9, 1f) }) Assert.Equal(want, Light(d, floor, 0, 0.5, at, last).X, 0.02f);
		}

		[Fact]
		public void ThreadsDoNotChangeTheLight() {
			using var s = Room(); var set = Set(32, 2); set.Probes = true; set.Boxes = new[] { new ProbeAsk(V(0, 0, 0), V(4, 3, 4), 1) };
			try {
				RtBaker.Threads = 1; var one = Bake(s, set); RtBaker.Threads = 8; var many = Bake(s, set);
				Assert.Equal(one.Images[0].Bytes, many.Images[0].Bytes);
				Assert.Equal(one.Probes[0].Sh, many.Probes[0].Sh); Assert.Equal(one.Probes[0].Valid, many.Probes[0].Valid);
				Assert.Equal(one.Objects.Select(o => o.Place), many.Objects.Select(o => o.Place));
			} finally { RtBaker.Threads = 0; }
		}

		[Fact]
		public void ALampShinesOutOfItsBulb() {
			using var a = Room(); using var b = Room();
			int bulb = Box(b, new(2.5f, 2.3f, 2.1f), new(2.7f, 2.5f, 2.3f));
			b.ObjSetEmissive(bulb, 5, 5, 5);
			BakeData alone = Bake(a, Set()), with = Bake(b, Set());
			foreach (var (i, u, v) in Places) Near(Light(alone, ROOM, i, u, v).X, Light(with, ROOM, i, u, v).X, 0.01, $"{i} {u} {v}");
		}

		[Fact]
		public void DisplayNumbersBecomeLinearOnce() {
			using var a = Room(0.5); a._linearLight = false; a._ambR = a._ambG = a._ambB = 0.3;
			using var b = Room(LightConvert.Lamp(0.3, 0.5)); b._ambR = b._ambG = b._ambB = LightConvert.ToLinear(0.3);
			Assert.Equal(Bake(a, Set(16, 1)).Images[0].Bytes, Bake(b, Set(16, 1)).Images[0].Bytes);
		}

		[Fact]
		public void ShadeGivenByHandIsLeftOut() {
			byte[] With(double shade) {
				using var s = Linear(); Floor(s, 0, 0, 4, 4); Quad(s, V(0, 0, 0), V(0, 3, 0), V(4, 3, 0), V(4, 0, 0), -1, shade);
				s._ambR = s._ambG = s._ambB = 1;
				return Bake(s, Set(16, 2)).Images[0].Bytes!;
			}
			Assert.Equal(With(1), With(0.5));
		}

		[Fact]
		public void LightIsThatOfThePathTracer() {
			using var s = Linear(); int room = Box(s, new(0, 0, 0), new(4, 3, 4), inward: true), box = Box(s, new(0.5f, 0, 0.5f), new(1.5f, 1, 1.5f));
			int panel = Quad(s, V(3.95, 1, 1), V(3.95, 1, 2), V(3.95, 2, 2), V(3.95, 2, 1));
			s.ObjSetEmissive(panel, 3, 3, 3); s.ObjSetColor(room, 0.7, 0.7, 0.7); s.ObjSetColor(box, 0.5, 0.5, 0.5);
			Lamp(s, 2.6, 2.4, 2.2, 2);
			var d = Bake(s, Set(4096, 7, 4)); double grey = LightConvert.ToLinear(0.7), got = 0, want = 0;
			foreach (var (x, z) in new[] { (2.0, 3.0), (3.1, 0.9), (2.4, 2.2), (0.8, 2.6) }) {
				got += Light(d, room, 1, x / 4, 1 - z / 4).X;
				want += Raytracer.Probe(s, x, 0.5, z, 0, -1, 0, 40000, true).R / grey;
			}
			Near(want, got, 0.015);
		}

		[Fact]
		public void FilteredLightIsCloseToManySamples() {
			using var s = Room(0.2); int panel = Quad(s, V(1, 2.99, 1), V(3, 2.99, 1), V(3, 2.99, 3), V(1, 2.99, 3));
			s.ObjSetEmissive(panel, 3, 3, 3);
			BakeData few = Bake(s, Set(512, 3, 4)), many = Bake(s, Set(4096, 3, 4)); double off = 0, all = 0; int n = 0;
			foreach (int i in new[] { 0, 1, 2, 3, 4, 5 }) for (double u = 0.03; u < 1; u += 0.02) for (double v = 0.03; v < 1; v += 0.02) {
				double x = Light(few, ROOM, i, u, v).X, y = Light(many, ROOM, i, u, v).X; off += (x - y) * (x - y); all += y; n++;
			}
			double rms = Math.Sqrt(off / n) / (all / n);
			Assert.True(rms < 0.03, $"rms {rms:0.0000} of the mean");
		}

		// two closed rooms on one floor, a lamp in the first
		private static (float Dark, float Next) TwoRooms() {
			using var s = Linear();
			int floor = Floor(s, 0, 0, 8.2, 4);
			Box(s, new(0, 0, 0), new(4, 3, 4), "tnfw", true); int right = Box(s, new(4.2f, 0, 0), new(8.2f, 3, 4), "tnfe", true);
			int wall = Box(s, new(4, 0, 0), new(4.2f, 3, 4));
			Lamp(s, 2, 2.4, 2, 40);
			var set = Set(64, 3, 16); set.Probes = true; set.Boxes = new[] { new ProbeAsk(V(4.2, 0, 0), V(8.2, 3, 4), 1) };
			var d = Bake(s, set); float dark = 0;
			for (double u = 0.01; u < 1; u += 0.02) {
				for (double x = 4.2; x < 8.2; x += 0.02) dark = Math.Max(dark, Light(d, floor, 0, u, x / 8.2).X);
				for (double v = 0.01; v < 1; v += 0.02) { for (int i = 0; i < 4; i++) dark = Math.Max(dark, Light(d, right, i, u, v).X); dark = Math.Max(dark, Light(d, wall, 5, u, v).X); }
			}
			foreach (var h in d.Probes[0].Sh) dark = Math.Max(dark, Math.Abs((float)h));
			return (dark, Light(d, floor, 0, 0.5, 3.995 / 8.2).X / Light(d, floor, 0, 0.5, 3.7 / 8.2).X);
		}

		[Fact]
		public void NoLightCrossesAWall() {
			var (dark, next) = TwoRooms();
			Assert.True(dark < 1 / 3295f, $"{dark}");   // half a step of 255 in the picture
			Assert.InRange(next, 0.8f, 1.1f);           // no dark line along the wall
			try {
				RtBaker.Guards = false;
				var (d, n) = TwoRooms();
				Assert.True(d >= 1 / 3295f || n < 0.8f, $"the guards do nothing: {d}, {n}");
			} finally { RtBaker.Guards = true; }
		}

		[Fact]
		public void AFloorUnderABoxIsLitUpToItsEdge() {
			using var s = Linear(); int floor = Floor(s, 0, 0, 4, 4);
			Box(s, new(1.53f, 0, 1.53f), new(2.47f, 1, 2.47f), "tnfwe");
			s._ambR = s._ambG = s._ambB = 1;
			var d = Bake(s, Set(256, 1, 8));
			float edge = Light(d, floor, 0, 0.5, 1.525 / 4).X, near = Light(d, floor, 0, 0.5, 1.35 / 4).X;
			Assert.InRange(edge / near, 0.75f, 1.05f);
		}

		[Fact]
		public void AnErrorEndsTheWork() {
			using var s = Linear(); Floor(s, 0, 0, 1, 1);
			using var work = RtBaker.Start(s, new BakeSettings { Lightmap = false, Probes = true, Boxes = new[] { new ProbeAsk(default, V(1000, 1000, 1000), 1) } });
			var e = Assert.Throws<InvalidOperationException>(() => { while (!work.Step(1)) System.Threading.Thread.Sleep(1); });
			Assert.Contains("probes", e.Message); Assert.Equal(e.Message, work.Stage);
		}
	}
}
