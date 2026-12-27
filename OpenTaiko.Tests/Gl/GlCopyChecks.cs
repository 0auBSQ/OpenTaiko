using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests.Gl {
	// objects drawn together
	internal static unsafe partial class GlMeshChecks {
		private static (int Copies, int Draws) Together(Lua3DScene s) =>
			Regex.Match(s.GetRenderCounters(), @"\bcopies=(\d+) copyDraws=(\d+)") is { Success: true } m ? (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value)) : (0, 0);
		// their programs may still be building
		private static byte[] Ready(Lua3DScene s) {
			var px = Draw(s, 2);
			for (int i = 0; i < 500 && Together(s).Copies == 0; i++) { Thread.Sleep(10); px = Draw(s); }
			return px;
		}
		private static GpuRasterizer Renderer(Lua3DScene s) => (GpuRasterizer)Field(s, "_gpuRasterizer")!;
		private static T Alone<T>(Func<T> draw) {
			GpuRasterizer.NoCopies = true;
			try { return draw(); } finally { GpuRasterizer.NoCopies = false; }
		}
		private static Lua3DScene Lit() {
			var s = Scene();
			s.SetLighting(true); s.SetAmbient(.4, .4, .5); s.SetSun(.6, .8, -.1, .8, .8, .7);
			s.SetShadows(true); s.SetShadowFocus(0, 0, 0); s.SetShadowArea(14);
			s.SetCameraPosition(0, 6, -12); s.SetCameraAngles(0, -26);
			int ground = s.NewObject();
			Quad(s, ground, -12, 0, -12, 24, 0, 24, 1, 12);
			return s;
		}
		private static void Put(Lua3DScene s, int id, int i, double size = 1) {
			double a = i * .4, c = Math.Cos(a) * size, d = Math.Sin(a) * size;
			s.ObjSetTransform16(id, c, 0, d, i % 8 * 1.6 - 5.6, 0, size, 0, i % 3 * .3, -d, 0, c, i / 8 * 1.6 - 4, 0, 0, 0, 1);
			s.ObjSetTint(id, .3 + i % 7 * .1, .3 + i % 5 * .15, .4 + i % 3 * .3);
			if (i % 6 == 0) s.ObjSetEmissive(id, .2, .1, 0);
		}
		private static int Card(Lua3DScene s, int texture) {
			int id = s.NewObject();
			Quad(s, id, -.5, 0, 0, 1, 1.2, .1, texture, 1, .8);
			return id;
		}
		private static Material Made(Lua3DScene s, string keys) {
			using var lua = new NLua.Lua();
			return s.CreateMaterial(lua.DoString("return {" + keys + "}")[0]);
		}

		private static readonly Dictionary<string, Action<Lua3DScene>> Crowds = new() {
			["floats"] = s => { for (int i = 0; i < 80; i++) { int id = Card(s, 1 + i % 2); Put(s, id, i); if (i % 9 == 0) s.ObjSetColor(id, .2, .8, .4); } },
			["meshes"] = s => { var m = RingMesh(s, 0, 1, 0, 1, 3); for (int i = 0; i < 40; i++) { int id = s.NewObject(); s.ObjSetMesh(id, m); Put(s, id, i, .4); } },
			["materials"] = s => {
				var m = RingMesh(s, 0, 1, 0, 1, 3); var plain = Made(s, "roughness = 0.4"); var holes = Made(s, "colorMap = 2, roughness = 0.8");
				for (int i = 0; i < 80; i++) { int id = s.NewObject(); s.ObjSetMesh(id, m); s.ObjSetMaterial(id, i % 2 == 0 ? plain : holes); Put(s, id, i, .4); }
			},
		};
		public static void CopiesSamePicture() {
			foreach (var (name, crowd) in Crowds) {
				(byte[] First, byte[] Settled, (int, int) Count) Pictures() {
					using var s = Lit(); crowd(s);
					var first = Draw(s); var settled = Draw(s, 70);
					return (first, settled, Together(s));
				}
				var one = Alone(Pictures); var many = Pictures();
				Assert.Equal((0, 0), one.Count);
				Assert.True(many.Count.Item1 >= 40 && many.Count.Item2 <= 6, $"{name}: {many.Count}");
				Assert.True(one.First.AsSpan().SequenceEqual(many.First), name + ": first frame");
				Assert.True(one.Settled.AsSpan().SequenceEqual(many.Settled), name + ": settled");
			}
		}
		public static void CopiesInViews() {
			byte[] Picture() {
				using var s = Lit(); Crowds["floats"](s);
				int screen = s.NewObject();
				Quad(s, screen, -3, 1, -5, 6, 3, 0, 20, 1);
				s.ObjSetScreenTex(screen, true);
				s.SetReflectionGpu(true);
				for (int i = 0; i < 4; i++) { s.RenderView(20, 0, 8, 10, 180, -30, 60, 200, 210, 230, 1); Draw(s); }
				return Draw(s);
			}
			Assert.True(Alone(Picture).AsSpan().SequenceEqual(Picture()));
		}
		public static void TintCostsNoDraw() {
			using var s = Lit();
			for (int i = 0; i < 64; i++) { int id = Card(s, 1); Put(s, id, i); s.ObjSetTint(id, .5, .5, .5); s.ObjSetEmissive(id, 0, 0, .1); }
			Draw(s, 70);
			int calls = Counter(s, "modelDraws");
			for (int i = 0; i < 64; i++) s.ObjSetTint(i + 2, i / 64.0, .5, 1 - i / 64.0);
			Draw(s, 2);
			Assert.Equal((64, 1), Together(s));
			Assert.Equal(calls, Counter(s, "modelDraws"));
			// another texture is another draw
			for (int i = 0; i < 40; i++) Put(s, Card(s, 3), i + 20);
			Draw(s, 70);
			Assert.Equal((104, 2), Together(s));
		}
		public static void FewCopiesMakeNothing() {
			using var s = Lit();
			for (int i = 0; i < GpuRasterizer.COPIES - 1; i++) Put(s, Card(s, 1), i);
			Draw(s, 3);
			var g = Renderer(s);
			Assert.Equal((0, 0), Together(s));
			Assert.Equal(0u, Field(g, "_vaoCopies"));
			Assert.All((uint[])Field(g, "_copyVbos")!, b => Assert.Equal(0u, b));
			Put(s, Card(s, 1), 31);
			Ready(s);
			Assert.Equal((32, 1), Together(s));
			Assert.NotEqual(0u, Field(g, "_vaoCopies"));
			s.ClearRenderCaches();
			Assert.All((uint[])Field(g, "_copyVbos")!, b => Assert.Equal(0u, b));
			Ready(s);
			Assert.Equal((32, 1), Together(s));
		}
		public static void LoneShapesMakeNoGroups() {
			using var s = Lit();
			var ids = new List<int>();
			for (int i = 0; i < 100; i++) { int id = s.NewObject(); Quad(s, id, -.5, 0, 0, 1, 1 + i * .01, .1, 1, 1, .8); Put(s, id, i); ids.Add(id); }
			Draw(s, 3);
			Assert.Empty((System.Collections.IEnumerable)Field(Renderer(s), "_groups")!);
			foreach (int id in ids) { s.ObjBegin(id); Quad(s, id, -.5, 0, 0, 1, 1.2, .1, 1, 1, .8); }
			Draw(s, 70);
			var together = Ready(s);
			Assert.Equal((100, 1), Together(s));
			Assert.Equal(together, Alone(() => Draw(s, 2)));
			// counted again after the others are gone
			for (int i = 20; i < 100; i++) s.DeleteObject(ids[i]);
			Draw(s, 130);
			for (int i = 20; i < 52; i++) Put(s, Card(s, 1), i);
			Ready(s);
			Assert.Equal((52, 1), Together(s));
		}
		private static List<int> LoneQuads(Lua3DScene s, int count) {
			var ids = new List<int>();
			for (int i = 0; i < count; i++) { int id = s.NewObject(); Quad(s, id, -.5, 0, 0, 1, 1 + i * .002, .1, 1, 1, .8); Put(s, id, i); ids.Add(id); }
			return ids;
		}
		// 300: with the grid
		public static void LevelsSetLater() {
			foreach (int lone in new[] { 40, 300 }) {
				byte[] Picture(int from) {   // frame the levels are set at, -1 never
					using var s = Lit(); LoneQuads(s, lone);
					var mesh = RingMesh(s, 0, 1, 0, 1, 3);
					int id = s.NewObject();
					s.ObjSetMesh(id, mesh); s.ObjSetTransform16(id, 1, 0, 0, 0, 0, 1, 0, 1, 0, 0, 1, -6, 0, 0, 0, 1);
					if (from > 0) Draw(s, from);
					if (from >= 0) s.SetLods(id, new LodSet(new[] { mesh }, new[] { 1e9 }));   // hidden
					return Draw(s, 70);
				}
				var hidden = Picture(0);
				Assert.NotEqual(hidden, Picture(-1));
				Assert.True(hidden.AsSpan().SequenceEqual(Picture(3)), $"{lone} others: the hidden mesh still casts");
			}
		}
		public static void RebuiltShapesAreFreed() {
			using var s = Lit();
			var ids = LoneQuads(s, 40);
			for (int i = 0; i < 40; i++) { int id = Card(s, 1); Put(s, id, i + 40); ids.Add(id); }
			Ready(s);
			var shapes = (System.Collections.ICollection)Field(Renderer(s), "_shapes")!;
			Assert.Equal((40, 1), Together(s));
			Assert.Equal(41, shapes.Count);
			void Rebuild(double height) { foreach (int id in ids) { s.ObjBegin(id); Quad(s, id, -.5, 0, 0, 1, height, .1, 1, 1, .8); } }
			for (int frame = 0; frame < 800; frame++) { Rebuild(1 + frame % 7 * .1); Draw(s); }
			Assert.Empty(shapes);
			Assert.All(ids, id => Assert.Null(s._objects[id].Copy?.Shape));
			// at rest again
			Draw(s, 70); Ready(s);
			Assert.Equal((80, 1), Together(s));
			Assert.Single(shapes);
		}
		// the two levels of a fade fill the shape without gaps
		public static void LevelsFade() {
			using var s = Scene();
			s.SetCameraPosition(0, 1, -8); s.SetCameraAngles(0, 0);
			var fine = RingMesh(s, 0, 1, 0, 1, 3); var coarse = RingMesh(s, 0, 1, 0, 3, 3);
			int id = s.NewObject();
			s.ObjSetMesh(id, fine);
			var shape = Draw(s, 2);
			var o = s._objects[id];
			var probe = new LodSet(new[] { fine, coarse }, new double[] { 1, 0 });
			double share = probe.Share(s, o);
			void Levels(params double[] sizes) => s.SetLods(id, new LodSet(sizes.Length == 1 ? new[] { fine } : new[] { fine, coarse }, sizes));
			Levels(share / 2, 0);
			Assert.Equal(shape, Ready(s));
			Assert.Equal((1, 1), Together(s));
			Levels(share, 0);
			var both = Ready(s);
			Assert.Equal((2, 2), Together(s));
			int changed = 0;
			for (int i = 0; i < both.Length; i += 4) {
				bool Empty(byte[] px) => px[i] == 40 && px[i + 1] == 60 && px[i + 2] == 90;
				Assert.Equal(Empty(shape), Empty(both));
				if (both[i] != shape[i] || both[i + 1] != shape[i + 1]) changed++;
			}
			Assert.True(changed > 200, $"{changed} pixels of the second level");
			Levels(share * 2, 0);
			var second = Ready(s);
			Assert.Equal((1, 1), Together(s));
			Assert.NotEqual(shape, second);
			Assert.Equal(second, Alone(() => Draw(s, 2)));
			// smaller than the last size: hidden
			Levels(share * 2);
			Assert.All(Draw(s, 2).Chunk(4), p => Assert.Equal(40, p[0]));
			s.ObjSetLods(id, null);
			fine.Dispose();
			Assert.Equal(0, o.N);
		}
		// the grid leaves nothing out, whatever moves
		public static void GridMissesNothing() {
			var random = new Random(4);
			SceneIndex.Check = true;
			try {
				using var s = Lit();
				var ids = new List<int>();
				for (int i = 0; i < 600; i++) { int id = Card(s, 1 + i % 3); Put(s, id, i); ids.Add(id); }
				int movers = 0;
				for (int frame = 0; frame < 70; frame++) {
					if (frame < 25) for (int i = 0; i < 150; i++) s.ObjSetTransform16(ids[i], 1, 0, 0, i - 75 + frame * 4, 0, 1, 0, 0, 0, 0, 1, i * 7 % 100 - 50, 0, 0, 0, 1);   // every frame, then no more
					for (int k = 0; k < 60; k++) {
						int i = random.Next(ids.Count);
						switch (random.Next(5)) {
							case 0: s.DeleteObject(ids[i]); ids[i] = Card(s, 1); break;
							case 1: s.ObjClearTransform(ids[i]); break;
							case 2: s.ObjBegin(ids[i]); Quad(s, ids[i], random.Next(-90, 90), 0, random.Next(-90, 90), 1 + random.Next(40), 3, 1, 1, 1); break;
							case 3: s.ObjSetParent(ids[i], ids[(i + 1) % ids.Count] is var up && s._objects[up].Parent < 0 && s._objects[ids[i]].Parent < 0 && !s._objects.Values.Any(c => c.Parent == ids[i]) ? up : null); break;
							default: s.ObjSetTransform16(ids[i], 1, 0, 0, random.Next(-200, 200), 0, 1, 0, 0, 0, 0, 1, random.Next(-200, 200), 0, 0, 0, 1); break;
						}
					}
					s.SetCameraAngles(frame * 17, -10);
					if (frame % 10 == 9) s.SetCameraOrtho(frame % 20 == 9 ? 12 : 0);
					Draw(s);
					movers = Math.Max(movers, s._index.Movers);
				}
				Assert.Equal(true, Field(Renderer(s), "_indexed"));
				Assert.True(movers > 50);
				Assert.True(s._index.Movers < 20);
				GridKnowsMovers();
			} finally { SceneIndex.Check = false; }
		}
		// every call that only moves an object
		private static void GridKnowsMovers() {
			string path = ModelPackTests.WriteModel();
			try {
				using var s = Lit();
				var model = GltfModel.Load(path); model.Register(s);
				var still = LoneQuads(s, 200);
				var ways = new List<(string Name, List<int> Ids)>();
				foreach (string name in new[] { "SetTransforms", "SetTransforms, every second frame", "packed Pose", "Pose", "Pose, every second frame" })
					ways.Add((name, name[0] == 'S' ? LoneQuads(s, 60) : Enumerable.Range(0, 60).Select(_ => s.NewObject()).ToList()));
				void Move(int frame) {
					for (int w = 0; w < ways.Count; w++) {
						var (name, ids) = ways[w];
						if (name.EndsWith("second frame") && frame % 2 != 0) continue;
						if (name[0] == 'S') {
							var rows = ids.SelectMany((_, i) => new float[] { 1, 0, 0, i % 10 * 2 + frame * .3f, 0, 1, 0, w, 0, 0, 1, i / 10 * 2 }).ToArray();
							s.SetTransforms((double)ids[0], System.Runtime.InteropServices.MemoryMarshal.AsBytes(rows.AsSpan()).ToArray());
							continue;
						}
						bool packed = name.StartsWith("packed");
						model.PackLimit = packed ? 256 : 0;
						for (int i = 0; i < ids.Count; i++) model.Pose(s, ids[i], -1, 0, i % 10 * 2 - frame * .3, w, i / 10 * 2, packed ? frame * 20 : 0, 1);
						Assert.Equal(packed, s._objects[ids[0]].UsesMesh);
					}
				}
				for (int frame = 0; frame < 16; frame++) { Move(frame); Draw(s); }
				foreach (var (name, ids) in ways) Assert.True(ids.TrueForAll(id => s._objects[id].Cell?.Key == long.MinValue), name + ": looked for a new square every frame");
				Assert.Equal(300, s._index.Movers);
				Draw(s, 70);
				Assert.Equal(0, s._index.Movers);
				// the same place again is no move
				for (int frame = 0; frame < 8; frame++) { Move(14); Draw(s); }
				Assert.Equal(0, s._index.Movers);
			} finally { GltfModel.PurgeFileCache(); System.IO.File.Delete(path); }
		}
		public static void LayersHide() {
			using var s = Lit();
			var before = Draw(s, 2);
			for (int i = 0; i < 40; i++) { int id = Card(s, 1); Put(s, id, i); s.ObjSetLayers(id, 4); s.ObjSetCastShadow(id, false); }
			var shown = Draw(s, 2);
			Assert.NotEqual(before, shown);
			s.SetCameraLayers(3);
			Assert.Equal(before, Draw(s, 2));
			s.SetCameraLayers(4);
			Assert.NotEqual(shown, Draw(s, 2));   // without the ground
		}
	}
}
