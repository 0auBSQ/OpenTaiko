using System;
using System.Collections.Generic;
using System.Linq;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// materials and environments in the path tracers, without GL
	public class RtMaterialTests {
		private static Lua3DScene Dark() { var s = new Lua3DScene(); s.SetSky(0, 0, 0, 0, 0, 0, 0); return s; }
		private static Dictionary<string, object?> Table(params (string Key, object? Value)[] values) => values.ToDictionary(v => v.Key, v => v.Value);
		private static Material Make(Lua3DScene s, params (string, object?)[] values) => s.CreateMaterial(Table(values));
		private static object?[] Grey(double c) => Rgb(c, c, c);
		private static object?[] Rgb(double r, double g, double b) => new object?[] { LightConvert.ToDisplay(r), LightConvert.ToDisplay(g), LightConvert.ToDisplay(b) };
		private static void Near(double want, double got, double by, string what = "") => Assert.True(Math.Abs(got - want) <= by * Math.Abs(want), $"{what} {got} instead of {want}");
		private static (double R, double G, double B) Down(Lua3DScene s, double x = 0, double z = 0, int n = 16, double y = .5) => Raytracer.Probe(s, x, y, z, 0, -1, 0, n, true);
		private static void White(Lua3DScene s, double strength = 1) => s.SetEnvironment(Table(("from", "gradient"), ("horizon", Grey(1)), ("strength", strength)));

		/// <summary>Scale and bias of the reflection table, filtered.</summary>
		internal static (double X, double Y) Reflected(double nv, double rough) {
			const int n = ReflectionTable.SIZE; var t = ReflectionTable.Get();
			double x = nv * (n - 1), y = rough * (n - 1); int i = Math.Min((int)x, n - 2), j = Math.Min((int)y, n - 2);
			double At(int c) { double sum = 0; for (int k = 0; k < 4; k++) { int a = k & 1, b = k >> 1; sum += (double)t[((j + b) * n + i + a) * 4 + c] * (a == 1 ? x - i : i + 1 - x) * (b == 1 ? y - j : j + 1 - y); } return sum; }
			return (At(0), At(1));
		}

		// ── the calls ──
		[Fact]
		public void OldCallsGiveTheSameLightAsNewMaterials() {
			using var a = Dark(); using var b = Dark();
			int Old(string type, double c, double rough) { int m = a.NewMaterial(); a.MatSetType(m, type); a.MatSetAlbedo(m, c, c / 2, c / 4); a.MatSetRoughness(m, rough); return m; }
			var color = Rgb(.8, .4, .2);
			int lamp = a.NewMaterial(); a.MatSetType(lamp, "emissive"); a.MatSetEmission(lamp, 1, .5, .25, .8);
			a.AddPlane(0, 0, 0, 0, 1, 0, Old("diffuse", .8, .3)); b.AddPlane(0, 0, 0, 0, 1, 0, Make(b, ("color", color), ("specular", 0.0)));
			a.AddSphere(1, .5, 0, .5, Old("metal", .8, .4)); b.AddSphere(1, .5, 0, .5, Make(b, ("color", color), ("metalness", 1.0), ("roughness", .4)));
			a.AddBox(-1.5, .2, -.5, -.5, .8, .5, Old("glass", .8, 0)); b.AddBox(-1.5, .2, -.5, -.5, .8, .5, Make(b, ("color", color), ("transmission", 1.0), ("roughness", 0.0)));
			a.AddSphere(0, 1.5, 1, .3, lamp); b.AddSphere(0, 1.5, 1, .3, Make(b, ("color", Grey(0)), ("emissive", Rgb(.8, .4, .2))));
			foreach (var s in new[] { a, b }) { s.AddLight(0, 3, -1, 1, 1, 1, 4); s.SetAmbient(.1, .1, .1); }
			foreach (double x in new[] { -1.0, -.2, 1.1 }) {
				var one = Down(a, x, .1, 64, 2.5); var two = Down(b, x, .1, 64, 2.5);
				Assert.True(one.R > .01); Near(one.R, two.R, 1e-4, $"at {x}"); Near(one.G, two.G, 1e-4, $"at {x}"); Near(one.B, two.B, 1e-4, $"at {x}");
			}
		}

		[Fact]
		public void ShapesTakeMaterialsOfTheirScene() {
			using var a = Dark(); using var b = Dark();
			var m = Make(a, ("color", Grey(.5)));
			Assert.Equal(0, a.AddSphere(0, 0, 0, 1, m)); Assert.Equal(1, a.AddPlane(0, 0, 0, 0, 1, 0, m)); Assert.Equal(2, a.AddBox(0, 0, 0, 1, 1, 1, m));
			Assert.Equal(3, a.AddTorus(0, 0, 0, 1, .2, 1, m)); Assert.Equal(4, a.AddSDF("gem", 0, 0, 0, 1, 1, 1, m)); Assert.Equal(5, a.AddSphere(0, 0, 0, 1, null));
			Assert.All(a._primitives.Take(5), p => Assert.Equal(m.Id, p.Material)); Assert.Equal(-1, a._primitives[5].Material);
			Assert.Contains("AddSphere", Assert.Throws<ArgumentException>(() => b.AddSphere(0, 0, 0, 1, m)).Message);
			m.Dispose();
			Assert.Contains("disposed", Assert.Throws<ArgumentException>(() => a.AddBox(0, 0, 0, 1, 1, 1, m)).Message);
		}

		[Fact]
		public void EveryTracedChangeRestartsThePicture() {
			using var s = Dark();
			int id = s.NewObject(); s.SetMesh(s._objects[id], TwoParts(), null);
			var m = Make(s, ("colorMap", Table(("tex", 3.0), ("scale", new object?[] { 2.0, 2.0 }))));
			void Restarts(string what, Action change) { int was = s._rtRevision; change(); Assert.True(s._rtRevision != was, what); }
			Restarts("material", () => s.ObjSetMaterial(id, m));
			Restarts("part", () => s.ObjSetMaterial(id, m, 1));
			Restarts("part off", () => s.ObjSetMaterial(id, -1, 1));
			Restarts("map scale", () => m.Set("colorMap", Table(("tex", 3.0), ("scale", new object?[] { 3.0, 2.0 }))));
			Restarts("roughness", () => m.Set("roughness", .2));
			Restarts("environment", () => White(s));
			Restarts("environment turned", () => s.SetEnvironment(Table(("rotation", 30.0))));
			Restarts("no environment", () => s.SetEnvironment(null));
			Restarts("orthographic", () => s.SetCameraOrtho(4));
			Restarts("perspective", () => s.SetCameraOrtho(0));
			int still = s._rtRevision; m.Set("roughness", .2); s.SetEnvironment(null); s.ObjSetMaterial(id, m);
			Assert.Equal(still, s._rtRevision);
		}

		// ── surfaces ──
		[Theory]
		[InlineData(1, 0, 1, 0)]
		[InlineData(1, 0, .3, 0)]
		[InlineData(1, 1, 1, 0)]
		[InlineData(1, 1, .3, 0)]
		[InlineData(1, 1, 0, 0)]
		[InlineData(1, .5, .5, 1)]
		[InlineData(.5, 0, .5, 1)]
		public void WhiteSurroundingsKeepTheirLight(double color, double metal, double rough, double coat) {
			using var s = Dark(); White(s);
			s.AddPlane(0, 0, 0, 0, 1, 0, Make(s, ("color", Grey(color)), ("metalness", metal), ("roughness", rough), ("clearcoat", coat), ("clearcoatRoughness", .2)));
			foreach (double way in new[] { 0, 1.5 }) {
				var (r, _, _) = Raytracer.Probe(s, 0, .5, 0, way, -1, 0, 4096, true);
				// half metal: the raster formula loses 2 %
				if (color == 1) Near(1, r, metal is 0 or 1 ? .015 : .03, $"at {way}"); else Assert.InRange(r, color, 1);
			}
		}

		[Theory]
		[InlineData(.3, 0)]
		[InlineData(.6, 0)]
		[InlineData(.6, 1)]
		public void SurfacesShowTheLampByTheFormula(double rough, double metal) {
			using var s = Dark();
			s.AddPlane(0, 0, 0, 0, 1, 0, Make(s, ("color", Rgb(.8, .5, .2)), ("roughness", rough), ("metalness", metal)));
			s.AddLightRanged(0, 2, -2, 1, 1, 1, 2, 10);
			foreach (double x in new[] { 0, .4, .9 }) {
				double d = Math.Sqrt(x * x + 8), nv = 2 / d, nl = nv, nh = 2 / Math.Sqrt(x * x + 4), vh = (x * x + 4) / (Math.Sqrt(x * x + 4) * d), a2 = Math.Pow(rough, 4), q = nh * nh * (a2 - 1) + 1;
				double view = .5 / (nl * Math.Sqrt(nv * nv * (1 - a2) + a2) + nv * Math.Sqrt(nl * nl * (1 - a2) + a2)), w = 1 - Math.Pow(d * d / 100, 2), lamp = 2 * w * w / (1 + 32 * d * d / 100) * nl;
				var (ex, ey) = Reflected(nv, rough);
				var (r, _, b) = Raytracer.Probe(s, 0, 2, 2, x, -2, -2, 16, true);
				double Want(double c) {
					double f0 = .04 * (1 - metal) + c * metal, f = f0 + (1 - f0) * Math.Pow(1 - vh, 5);
					return lamp * (c * (1 - metal) * (1 - .04 * ex - ey) + a2 / (q * q) * view * f * (1 + f0 * (1 / (ex + ey) - 1)));
				}
				Near(Want(.8), r, .005, $"red at {x}"); Near(Want(.2), b, .005, $"blue at {x}");
			}
		}

		[Fact]
		public void OpacityLetsLightThroughStraight() {
			using var s = Dark(); s.SetRaytraceSetting("bounces", 2);
			s.AddPlane(0, 0, 0, 0, 1, 0, Make(s, ("color", Grey(.8)), ("specular", 0.0)));
			s.SetSun(0, 1, 0, 1, 1, 1);
			Near(.8, Down(s, y: 3).R, .001, "bare");
			s.AddPlane(0, 1.5, 0, 0, 1, 0, Make(s, ("color", Grey(0)), ("specular", 0.0), ("opacity", .25), ("alphaMode", "blend")));
			Near(.8 * .75, Down(s).R, .001, "shadow");
			Near(.8 * .75 * .75, Down(s, n: 4096, y: 3).R, .01, "seen through");
		}

		[Fact]
		public void OpaqueMaterialsHaveNoHoles() {
			using var s = Dark();
			s.RegisterTexturePixels(3, new[] { -1, 0xFFFFFF }, 2, 1);
			int id = s.NewObject(); s.ObjAddQuadTex(id, -1, 0, -1, 1, 0, -1, 1, 0, 1, -1, 0, 1, 3, 1, 1, 1);
			var rt = new RtScene();
			bool Hit(double x) { double t = RtScene.NoHit; rt.Update(s); return rt.ClosestTri(x, 1, 0, 0, -1, 0, 1e-4, ref t, out _, out _, out _, out _); }
			Assert.False(Hit(-.5)); Assert.True(Hit(.5));
			s.ObjSetMaterial(id, Make(s, ("colorMap", 3.0), ("alphaMode", "opaque")));
			Assert.True(Hit(-.5)); Assert.True(Hit(.5));
			s.ObjSetMaterial(id, Make(s, ("colorMap", 3.0), ("alphaMode", "cut")));
			Assert.False(Hit(-.5)); Assert.True(Hit(.5));
		}

		[Fact]
		public void MapsCountLikeNumbers() {
			using var s = Dark();
			const int half = 0x804000;   // roughness 64 / 255, metalness 0
			s.RegisterTexturePixels(3, new[] { half | 255, half | 255 }, 2, 1);
			s.RegisterTexturePixels(4, new[] { 0xBCBCBC, 0xBCBCBC }, 2, 1);
			int Quad(double x, Material m) { int id = s.NewObject(); s.ObjAddQuadTex(id, x - 1, 0, -1, x + 1, 0, -1, x + 1, 0, 1, x - 1, 0, 1, 4, 1, 1, 1); s.ObjSetMaterial(id, m); return id; }
			double grey = LightConvert.ToLinear(0xBC / 255.0);
			Quad(0, Make(s, ("color", Grey(.5)), ("colorMap", 4.0), ("ormMap", 3.0), ("roughness", 1.0), ("metalness", 1.0), ("emissive", Grey(.2)), ("emissiveMap", 4.0)));
			// no colorMap: the texture of the object
			Quad(5, Make(s, ("color", Grey(.5)), ("roughness", 64 / 255.0), ("metalness", 1.0), ("emissive", Grey(.2 * grey))));
			s.SetSun(0, 1, 0, .1, .1, .1);
			var (map, _, _) = Down(s); var (number, _, _) = Down(s, 5);
			Assert.True(number > .1); Near(number, map, .003);
		}

		private static MeshGeometry TwoParts() {
			var pos = new float[] { -2, 0, -1, 0, 0, -1, 0, 0, 1, -2, 0, 1, 0, 0, -1, 2, 0, -1, 2, 0, 1, 0, 0, 1 };
			var grid = VertexPack.GridOf(pos);
			var mesh = new MeshGeometry { Vertices = 8, Grid = grid, Packed = new byte[8 * 24], Index16 = new ushort[] { 0, 2, 1, 0, 3, 2, 4, 6, 5, 4, 7, 6 }, Parts = new MeshPart[2] };
			for (int i = 0; i < 2; i++) mesh.Parts[i] = new MeshPart { First = i * 6, Count = 6, Solid = true, Rgb = 0xFFFFFF, Texture = -1, Material = -1, MinX = -2, MinZ = -1, MaxX = 2, MaxZ = 1 };
			for (int v = 0; v < 8; v++) {
				VertexPack.WritePosition(mesh.Packed.AsSpan(v * 8), grid, pos[v * 3], pos[v * 3 + 1], pos[v * 3 + 2], 0);
				VertexPack.WriteAttributes(mesh.Packed.AsSpan(VertexPack.AttrAt(8, v)), 0, VertexPack.Normal(0, 1, 0), 0xFFFFFFFF);
			}
			return mesh;
		}

		[Fact]
		public void PartsHaveTheirOwnMaterials() {
			using var s = Dark(); s.SetSun(0, 1, 0, 1, 1, 1);
			int id = s.NewObject(); s.SetMesh(s._objects[id], TwoParts(), null);
			s.ObjSetMaterial(id, Make(s, ("color", Rgb(.5, 0, 0)), ("specular", 0.0)));
			var green = Make(s, ("color", Rgb(0, .5, 0)), ("specular", 0.0));
			s.ObjSetMaterial(id, green, 1);
			void Shows(double x, double r, double g) { var c = Down(s, x); Assert.Equal(r, c.R, 3); Assert.Equal(g, c.G, 3); }
			Shows(-1, .5, 0); Shows(1, 0, .5);
			green.Set("color", Rgb(0, .25, 0)); Shows(1, 0, .25);
			s.ObjSetMaterial(id, -1, 1); Shows(-1, .5, 0); Shows(1, .5, 0);
		}

		[Fact]
		public void GlowingPartsLightTheFloor() {
			using var s = Dark();
			s.AddPlane(0, -1, 0, 0, 1, 0, Make(s, ("color", Grey(1)), ("specular", 0.0)));
			int id = s.NewObject(); s.SetMesh(s._objects[id], TwoParts(), null);
			s.ObjSetMaterial(id, Make(s, ("color", Grey(0)), ("emissive", Grey(1))), 1);
			var rt = new RtScene(); rt.Update(s);
			Assert.Equal(2, rt.NumGlow);
			// a 2 x 2 square one over the point under its middle
			double p = Math.Sqrt(2), form = 4 / (2 * Math.PI) * 2 * (1 / p * Math.Atan(1 / p));
			Near(form, Down(s, 1, 0, 1024, -.5).R, .01);
		}

		// ── surroundings ──
		private static void Spot(Lua3DScene s, double turn) {
			var px = new int[64 * 32];
			for (int i = 0; i < px.Length; i++) px[i] = 0x203040;
			for (int y = 6; y < 9; y++) for (int x = 40; x < 44; x++) px[y * 64 + x] = 0xFFFFFF;
			s.RegisterTexturePixels(9, px, 64, 32);
			s.SetEnvironment(Table(("from", "image"), ("texture", 9.0), ("strength", 5.0), ("rotation", turn)));
		}

		[Theory]
		[InlineData(0)]
		[InlineData(70)]
		public void AnImageLightsTheFloor(double turn) {
			using var s = Dark(); Spot(s, turn);
			s.AddPlane(0, 0, 0, 0, 1, 0, Make(s, ("color", Grey(.8)), ("specular", 0.0)));
			var env = new RtEnvironment(); env.Update(s); Assert.True(env.On);
			double sum = 0, all = 0; const int n = 512;
			for (int i = 0; i < n; i++) for (int k = 0; k < n; k++) {
				double c = (i + .5) / n, f = (k + .5) / n * 2 * Math.PI, q = Math.Sqrt(1 - c * c);
				sum += env.At(q * Math.Cos(f), c, q * Math.Sin(f), out _).R * c * 2 / (n * n);
			}
			Near(.8 * sum, Down(s, n: 4096).R, .01);
			// density of Pick
			double back = 0; const int m = 256;
			for (int i = 0; i < m; i++) for (int k = 0; k < m; k++) {
				var (x, y, z) = env.Pick((i + .5) / m, (k + .5) / m);
				Assert.Equal(1, x * x + y * y + z * z, 1e-9);
				var light = env.At(x, y, z, out double density); Assert.True(density > 0);
				if (y > 0) back += light.R * y / Math.PI / density / (m * m);
			}
			Near(sum, back, .01);
			for (int y = 0; y < RtEnvironment.CellsY; y++) for (int x = 0; x < RtEnvironment.CellsX; x++) all += env.Cells[(y * RtEnvironment.CellsX + x) * 4 + 2] * RtEnvironment.Angle(y);
			Assert.Equal(1, all, 1e-4);
		}

		[Fact]
		public void TheEnvironmentIsTheSky() {
			using var s = Dark(); Spot(s, 0); s.SetSky(9, 9, 9, 9, 9, 9, 1);
			double At(double u, double v) { double a = (u - .5) * 2 * Math.PI, q = Math.Sin(v * Math.PI); return Raytracer.Probe(s, 0, 0, 0, q * Math.Cos(a), Math.Cos(v * Math.PI), q * Math.Sin(a), 1, true).R; }
			double dark = 5 * LightConvert.ToLinear(0x20 / 255.0);
			Near(5, At(42 / 64.0, 7.5 / 32), 1e-4); Near(dark, At(30 / 64.0, 7.5 / 32), 1e-4);
			s.SetEnvironment(Table(("rotation", 90.0), ("strength", 1.0)));
			int seen = Enumerable.Range(0, 4).Count(i => At(((42 / 64.0) + i * .25) % 1, 7.5 / 32) > .99);
			Assert.Equal(1, seen); Near(dark / 5, At(42 / 64.0, 7.5 / 32), 1e-4);
			s.SetEnvironment(null); Near(9, At(.5, .5), 1e-4);
			s.SetEnvironment(Table(("from", "sky"))); Near(9, At(.5, .5), 1e-4);
		}

		[Fact]
		public void DiffuseShareOnlyDimsMatteSurfaces() {
			using var s = Dark(); White(s);
			s.SetEnvironment(Table(("diffuse", .5)));
			s.AddPlane(0, 0, 0, 0, 1, 0, Make(s, ("color", Grey(1)), ("specular", 0.0)));
			Near(.5, Down(s, n: 1024).R, .01, "matte");
			s.ClearPrimitives(); s.AddPlane(0, 0, 0, 0, 1, 0, Make(s, ("color", Grey(1)), ("metalness", 1.0), ("roughness", 0.0)));
			Near(1, Down(s).R, .001, "mirror");
		}
	}
}
