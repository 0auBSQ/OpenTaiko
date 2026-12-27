using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using NLua;
using OpenTaiko;
using SkiaSharp;
using Xunit;

namespace OpenTaikoTests {
	// finding objects again, and what counts as a change
	public sealed class BakeHashTests : IDisposable {
		private readonly string _dir = Directory.CreateTempSubdirectory("bake-hash-").FullName;
		private readonly List<Lua3DScene> _scenes = new();
		private readonly Lua _lua = new();
		public BakeHashTests() => Picture(200);
		public void Dispose() { foreach (var s in _scenes) s.Dispose(); _lua.Dispose(); GltfModel.PurgeFileCache(); Directory.Delete(_dir, true); }

		private void Picture(byte red) {
			using var bmp = new SKBitmap(4, 4); bmp.Erase(new SKColor(red, 100, 50));
			using var png = bmp.Encode(SKEncodedImageFormat.Png, 100);
			File.WriteAllBytes(Path.Combine(_dir, "wall.png"), png.ToArray());
		}
		private Lua3DScene Scene() { var s = new Lua3DScene { _dir = _dir }; _scenes.Add(s); return s; }

		// ── shapes ──
		private static int Wall(Lua3DScene s, double x, double z = 5, double size = 2, bool back = false, int tex = 1) {
			int id = s.NewObject();
			if (back) s.ObjAddQuadTex(id, x + size, 0, z, x + size, size, z, x, size, z, x, 0, z, tex, 1, 1, 1);
			else s.ObjAddQuadTex(id, x, 0, z, x, size, z, x + size, size, z, x + size, 0, z, tex, 1, 1, 1);
			return id;
		}
		// tiles of a floor, two of them in the other order
		private static int Floor(Lua3DScene s, int n, int swap = -1) {
			int id = s.NewObject();
			for (int i = 0; i < n; i++) {
				int k = i == swap ? i + 1 : swap >= 0 && i == swap + 1 ? i - 1 : i, x = k % 32, z = k / 32;
				s.ObjAddQuadTex(id, x, 0, z, x, 0, z + 1, x + 1, 0, z + 1, x + 1, 0, z, 1, 1, 1, 1);
			}
			return id;
		}
		private static Dictionary<int, int> Found(Lua3DScene from, Lua3DScene to) => BakeHash.Match(to._objects, FakeBake.Of(from).Objects);

		[Fact]
		public void AnotherOrderFindsTheSameRows() {
			var (a, b) = (Scene(), Scene());
			double[] at = { 0, 2, 4, 9, 9.5 };
			foreach (double x in at) Wall(a, x);
			b.NewObject(); b.ObjAddSprite(b.NewObject(), 0, 0, 0, 1, 1, 1, 0, 0);
			var ids = at.Reverse().Select(x => Wall(b, x)).ToArray();
			var found = Found(a, b);
			Assert.Equal(new[] { 4, 3, 2, 1, 0 }, ids.Select(i => found[i]));
			Assert.Equal(5, found.Count);
		}

		[Fact]
		public void SidesAndOrderInsideAnObjectCount() {
			var (a, b) = (Scene(), Scene());
			Wall(a, 0); Wall(a, 0, back: true);
			int back = Wall(b, 0, back: true), front = Wall(b, 0);
			var found = Found(a, b);
			Assert.Equal((0, 1), (found[front], found[back]));

			var (c, d) = (Scene(), Scene());
			Floor(c, 1000);
			Assert.Empty(Found(c, With(d, s => Floor(s, 1000, 500))));
			Assert.Single(Found(c, With(Scene(), s => Floor(s, 1000))));

			// two sides of one wall in one object, the other way around
			int Both(Lua3DScene s, bool turned) {
				int id = Wall(s, 0, back: turned);
				if (turned) s.ObjAddQuadTex(id, 0, 0, 5, 0, 2, 5, 2, 2, 5, 2, 0, 5, 1, 1, 1, 1); else s.ObjAddQuadTex(id, 2, 0, 5, 2, 2, 5, 0, 2, 5, 0, 0, 5, 1, 1, 1, 1);
				return id;
			}
			var both = With(Scene(), s => Both(s, false));
			Assert.Empty(Found(both, With(Scene(), s => Both(s, true))));
			Assert.Single(Found(both, With(Scene(), s => Both(s, false))));
			// the same quad begun at another corner has its light turned
			var one = With(Scene(), s => Wall(s, 0));
			Assert.Empty(Found(one, With(Scene(), s => s.ObjAddQuadTex(s.NewObject(), 0, 2, 5, 2, 2, 5, 2, 0, 5, 0, 0, 5, 1, 1, 1, 1))));
		}
		private static Lua3DScene With(Lua3DScene s, Action<Lua3DScene> fill) { fill(s); return s; }

		[Theory]
		[InlineData(1e-7, true)]
		[InlineData(-1e-7, true)]
		[InlineData(0.01, false)]
		public void SmallErrorsAreAllowed(double off, bool found) {
			var (a, b) = (Scene(), Scene());
			foreach (double x in new[] { 0, 1 / 3.0, 100.1 }) { Wall(a, x); Wall(b, x + off); }
			Assert.Equal(found ? 3 : 0, Found(a, b).Count);
			// the same through a transform
			var (c, d) = (Scene(), Scene());
			foreach (var (s, e) in new[] { (c, 0.0), (d, off) }) { int id = Floor(s, 40); s.ObjSetTransform16(id, .6, 0, .8, 7 + e, 0, 1, 0, 1, -.8, 0, .6, 3, 0, 0, 0, 1); }
			Assert.Equal(found ? 1 : 0, Found(c, d).Count);
		}

		[Fact]
		public void AlikeObjectsTakeARowEach() {
			var (a, b) = (Scene(), Scene());
			Wall(a, 0); Wall(a, 0);
			Wall(b, 0); Wall(b, 0); Wall(b, 0);
			var rows = Found(a, b).Values.Order().ToArray();
			Assert.Equal(new[] { 0, 0, 1 }, rows);
		}

		[Fact]
		public void ModelsNeedTheirOwnUv() {
			string file = MappedModel.Write(Path.Combine(_dir, "m.gltf"), ["{}"], [], uv2: true);
			SceneObject Posed(Lua3DScene s, string? options) {
				var m = GltfModel.Load(file, null, options == null ? null : MappedModel.Options(options)); m.Register(s);
				int id = s.NewObject(); m.Pose(s, id, -1, 0, 1, 0, 3, 0, 1);
				return s._objects[id];
			}
			var (a, b, c) = (Scene(), Scene(), Scene());
			Assert.NotEqual((MatBits)0, Posed(a, "{lightmap = true}").Mesh!.Has & MatBits.Uv2);
			Posed(b, "{lightmap = true}"); Posed(c, null);
			Assert.Equal(1, BakeHash.Tag(a._objects.Values.First()).Triangles / 2);
			Assert.Single(Found(a, b));
			Assert.Empty(Found(a, c));
		}

		// ── inputs ──
		private Lua3DScene Room(bool turned = false) {
			var s = Scene();
			Assert.True(s.LoadTexture(1, "wall.png"));
			s._linearLight = true;
			var walls = new Action[] { () => Wall(s, 0), () => Wall(s, 2), () => { int id = Wall(s, 4); s.ObjSetTint(id, .5, 1, 1); } };
			foreach (var wall in turned ? walls.Reverse() : walls) wall();
			var lamps = new Action[] { () => s.AddLightRanged(1, 1, 3, 1, 1, 1, 2, 8), () => s.AddLightRanged(3, 1, 3, 1, .5, .5, 1, 8) };
			foreach (var lamp in turned ? lamps.Reverse() : lamps) lamp();
			s.SetSun(.3, .8, -.4, 1, 1, .9); s.SetAmbient(.1, .1, .1);
			return s;
		}
		private static BakeKey[] Sums(Lua3DScene s, BakeSettings? set = null) => BakeHash.Inputs(s, set ?? new());
		private static void Lamp(Lua3DScene s, int i, Func<SceneLight, SceneLight> change) => s._lights[i] = change(s._lights[i]);

		public static IEnumerable<object[]> Changes => new (string Name, string Groups)[] {
			("nothing", ""), ("camera", ""), ("fog", ""), ("exposure", ""), ("sprite", ""), ("live lamp", ""), ("hidden", ""), ("sky environment", ""),
			("wall moved", "objects"), ("wall gone", "objects"), ("uv", "objects"),
			("tint", "materials"), ("tints swapped", "materials"), ("material", "materials"), ("glow", "materials"),
			("picture", "textures"), ("normal map", "textures"), ("lamp", "lights"), ("lamp mode", "lights"), ("lamp size", "lights"), ("sun", "lights"), ("ambient", "lights"), ("environment", "lights"),
			("lamp and wall", "objects, lights"),
		}.Select(c => new object[] { c.Name, c.Groups });

		[Theory, MemberData(nameof(Changes))]
		public void OneChangeNamesItsGroup(string change, string groups) {
			var s = Room(); var before = Sums(s);
			Assert.Equal(new[] { "settings", "objects", "materials", "textures", "lights", "engine" }, before.Select(k => k.Group).Take(6));
			Assert.All(before, k => Assert.Equal(BakeFile.SUM, k.Sum.Length));
			var ids = s._objects.Keys.Order().ToArray();
			switch (change) {
				case "camera": s.SetCameraPosition(1, 2, 3); s.SetCameraAngles(20, 3); break;
				case "fog": s.SetFog(true, 1, 0, 0, 1, 9); break;
				case "exposure": s.SetExposure(2); break;
				case "sprite": s.ObjAddSprite(s.NewObject(), 0, 0, 0, 1, 1, 1, 0, 0); break;
				case "live lamp": s.AddLight(1, 1, 1, 1, 1, 1, 1); Lamp(s, 2, l => { l.Mode = LightMode.Live; return l; }); break;
				case "hidden": s.ObjSetVisible(Wall(s, 9), false); break;
				case "sky environment": s.SetEnvironment(new Dictionary<string, object?> { ["from"] = "sky" }); break;
				case "wall moved": s.ObjSetTransform16(ids[0], 1, 0, 0, .01, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1); break;
				case "wall gone": s.DeleteObject(ids[0]); break;
				case "uv": s.ObjBegin(ids[0]); s.ObjAddQuadTex(ids[0], 0, 0, 5, 0, 2, 5, 2, 2, 5, 2, 0, 5, 1, 1, 2, 1); break;
				case "tint": s.ObjSetTint(ids[0], 1, .5, 1); break;
				case "tints swapped": s.ObjSetTint(ids[2], 1, 1, 1); s.ObjSetTint(ids[0], .5, 1, 1); break;
				case "material": s.ObjSetMaterial(ids[0], s.CreateMaterial(_lua.DoString("return {color = {1, .5, .5}}")[0])); break;
				case "glow": s.ObjSetEmissive(ids[1], 1, 1, 1); break;
				case "picture": Picture(90); break;
				case "normal map": s.SetTextureNormalMap(1, 2); break;
				case "lamp": Lamp(s, 0, l => { l.R *= 2; return l; }); break;
				case "lamp mode": Lamp(s, 0, l => { l.Mode = LightMode.Mixed; return l; }); break;
				case "lamp size": Lamp(s, 0, l => { l.Size = .1; return l; }); break;
				case "sun": s._sunMode = LightMode.Baked; break;
				case "ambient": s.SetAmbient(.2, .1, .1); break;
				case "environment": s.SetEnvironment(_lua.DoString("return {from = 'gradient', horizon = {.5, .5, .5}}")[0]); break;
				case "lamp and wall": Wall(s, 20); Lamp(s, 0, l => { l.X += .5; return l; }); break;
			}
			Assert.Equal(groups, BakeHash.Changed(before, Sums(s)));
		}

		[Fact]
		public void TheSameSceneBuiltAgain() {
			var before = Sums(Room());
			Assert.Equal("", BakeHash.Changed(before, Sums(Room(turned: true))));
			var ids = Room()._objects.Keys.Order().ToArray();
			// settings of the next bake
			Assert.Equal("settings", BakeHash.Changed(before, Sums(Room(), new() { Samples = 1024 })));
			Assert.Equal("", BakeHash.Changed(before, Sums(Room(), new() { Samples = 1024 }), false));
			var some = Sums(Room(), new() { Objects = ids[..2] });
			Assert.Equal("settings", BakeHash.Changed(before, some));
			Assert.Equal("settings", BakeHash.Changed(some, Sums(Room(), new() { Objects = ids[1..] })));
			Assert.Equal("", BakeHash.Changed(some, Sums(Room(), new() { Objects = [ids[1], ids[0]] })));
			// a file without sums
			Assert.Equal("settings, objects, materials, textures, lights, engine", BakeHash.Changed([], before));
			Assert.Equal("engine", BakeHash.Changed(before.Select(k => k.Group == "engine" ? k with { Sum = new byte[16] } : k).ToArray(), before));
		}
	}
}
