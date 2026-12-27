using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NLua;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// trees of the path tracers: shared, built by a worker, packed for the GPU
	public class RtTreeTests {
		private readonly Random _random = new(5);
		private double R(double a, double b) => a + (b - a) * _random.NextDouble();

		// n loose triangles
		private MeshGeometry Mesh(int n) {
			var mesh = new MeshGeometry { Vertices = n * 3, Parts = new[] { new MeshPart { Count = n * 3, Texture = 0, Material = -1, Solid = true, Flat = true, UvStep = 1 } } };
			Fill(mesh);
			return mesh;
		}
		private void Fill(MeshGeometry mesh) {
			var pos = new float[mesh.Vertices * 3];
			for (int i = 0; i < pos.Length; i += 9) {
				double x = R(-3, 3), y = R(-3, 3), z = R(-3, 3);
				for (int c = 0; c < 9; c += 3) { pos[i + c] = (float)(x + R(-.3, .3)); pos[i + c + 1] = (float)(y + R(-.3, .3)); pos[i + c + 2] = (float)(z + R(-.3, .3)); }
			}
			mesh.Grid = VertexPack.GridOf(pos);
			mesh.Packed = new byte[mesh.Vertices * VertexPack.Bytes];
			for (int i = 0; i < mesh.Vertices; i++) VertexPack.WritePosition(mesh.Packed.AsSpan(i * VertexPack.PosBytes), mesh.Grid, pos[i * 3], pos[i * 3 + 1], pos[i * 3 + 2], 0);
			mesh.Version++;
		}
		private static SceneObject Shown(MeshGeometry mesh, double x = 0, double scale = 1, int texture = -1) {
			var o = new SceneObject(); o.SetMesh(mesh, new[] { texture });
			o.Transform = new[] { scale, 0, 0, x, 0, scale, 0, 0, 0, 0, scale, 0, 0, 0, 0, 1 };
			return o;
		}
		private static RtScene Update(RtScene rt, Dictionary<int, SceneObject> objects, List<ScenePrimitive>? prims = null, List<Material>? mats = null) {
			rt.Update(objects, prims ?? new(), mats ?? new(), new List<SceneLight>(), new Dictionary<int, TexEntry>());
			return rt;
		}
		// bakes number triangles by object
		[Fact]
		public void TwoObjectsOfOneMeshCanBeFlattened() {
			var mesh = Mesh(200);
			var objects = new Dictionary<int, SceneObject> { [1] = Shown(mesh), [2] = Shown(mesh, 5) };
			Assert.Equal(200, Update(new RtScene(), objects).NumTri);
			var rt = Update(new RtScene { Alone = true }, objects);
			Assert.Equal(400, rt.NumTri);
			var rays = Enumerable.Range(0, 400).Select(_ => Ray()).ToArray();
			var before = rays.Select(r => Closest(rt, r)).ToArray();
			rt.Flatten(); rt.MarkSolids();
			for (int i = 0; i < rays.Length; i++) Assert.Equal(before[i], Closest(rt, rays[i]), 1e-4 * Math.Max(1, before[i] < 1e6 ? before[i] : 1));
			Assert.Contains(before, t => t < 1e6);
		}

		private double[] Ray() {
			double x = R(-1, 1), y = R(-1, 1), z = R(-1, 1), l = Math.Sqrt(x * x + y * y + z * z);
			return new[] { R(-9, 9), R(-9, 9), R(-9, 9), x / l, y / l, z / l };
		}
		private static double Closest(RtScene rt, double[] r) {
			double t = RtScene.NoHit;
			rt.ClosestTri(r[0], r[1], r[2], r[3], r[4], r[5], 1e-4, ref t, out _, out _, out _, out _);
			return t;
		}

		[Fact]
		public void ObjectsOfOneMeshShareItsTree() {
			var mesh = Mesh(200); var objects = new Dictionary<int, SceneObject>();
			for (int i = 0; i < 6; i++) objects[i] = Shown(mesh, i * 7);
			var rt = Update(new RtScene(), objects);
			Assert.Equal((6, 200, 1, 1), (rt.NumInst, rt.NumTri, rt.Trees.Count, rt.Builds));
			Assert.False(objects[0].HoldsCopy);   // the unpacked copy is dropped again
			// moved vertices: one refit or build for all of them
			rt.ClearChanges(); int done = rt.Builds + rt.Refits;
			Fill(mesh); foreach (var o in objects.Values) o.MeshChanged();
			Update(rt, objects);
			Assert.Equal((1, done + 1), (rt.Trees.Count, rt.Builds + rt.Refits));
			// one leaves: the others keep theirs
			objects[2].SetMesh(Mesh(50), new[] { -1 }); objects.Remove(5);
			Update(rt, objects);
			Assert.Equal((5, 250, 2), (rt.NumInst, rt.NumTri, rt.Trees.Count));
			var fresh = Update(new RtScene(), objects);
			for (int i = 0; i < 1000; i++) { var r = Ray(); Assert.Equal(Closest(fresh, r), Closest(rt, r), 1e-9); }
			// another scene takes the tree from the mesh
			Assert.Equal(0, Update(new RtScene(), objects).Builds);
		}

		[Fact]
		public void AWorkerBuildsLargeTrees() {
			var mesh = Mesh(RtScene.WorkerTris); var objects = new Dictionary<int, SceneObject> { [1] = Shown(mesh), [2] = Shown(Mesh(30), 9) };
			var rt = Update(new RtScene { Wait = false }, objects);
			Assert.True(rt.Building); Assert.Equal(1, rt.NumInst);   // the small one is there
			Assert.True(SpinWait.SpinUntil(() => rt.TreesReady, 60000));
			rt.ClearChanges(); Update(rt, objects);
			Assert.False(rt.Building); Assert.True(rt.GeoFull); Assert.Equal((2, RtScene.WorkerTris + 30), (rt.NumInst, rt.NumTri));
			var fresh = Update(new RtScene(), objects);
			for (int i = 0; i < 500; i++) { var r = Ray(); Assert.Equal(Closest(fresh, r), Closest(rt, r), 1e-9); }
			// all vertices elsewhere: drawn at once with a worse tree, a better one follows
			Fill(mesh); objects[1].MeshChanged(); Update(rt, objects);
			fresh = Update(new RtScene(), objects);
			for (int i = 0; i < 200; i++) { var r = Ray(); Assert.Equal(Closest(fresh, r), Closest(rt, r), 1e-9); }
			Assert.True(rt.Building); Assert.True(SpinWait.SpinUntil(() => rt.TreesReady, 60000));
			Update(rt, objects);
			for (int i = 0; i < 200; i++) { var r = Ray(); Assert.Equal(Closest(fresh, r), Closest(rt, r), 1e-9); }
			// a new number of triangles while a worker is busy
			objects[1].SetMesh(Mesh(RtScene.WorkerTris + 1), new[] { -1 }); Update(rt, objects);
			objects[1].SetMesh(Mesh(RtScene.WorkerTris + 2), new[] { -1 }); Update(rt, objects);
			Assert.True(SpinWait.SpinUntil(() => !rt.Building || rt.TreesReady, 60000));
			Update(rt, objects);
			Assert.Equal(RtScene.WorkerTris + 2 + 30, rt.NumTri);
		}

		[Fact]
		public void NewSlotNumbersKeepTheTrees() {
			var objects = new Dictionary<int, SceneObject>();
			var rt = new RtScene();
			var quad = new SceneObject { Kind = 0, N = 1, D = new double[] { -1, -1, 0, 1, -1, 0, 1, 1, 0, -1, 1, 0, 0, 1, 1, 1 }, GeomVersion = 1 };
			objects[1] = quad; objects[2] = new SceneObject { Kind = 0, N = 1, D = new double[] { -1, -1, 5, 1, -1, 5, 1, 1, 5, -1, 1, 5, 9999, 1, 1, 1 }, GeomVersion = 1 };
			for (int i = 0; i < 400; i++) { quad.D[12] = i; quad.GeomVersion++; Update(rt, objects); }
			Assert.True(rt.SlotCount < 300, $"{rt.SlotCount} slots");
			Assert.Equal(2, rt.Builds);
			foreach (var t in rt.Trees) for (int j = 0; j < t.TriCount; j++) Assert.Contains((int)t.Tris[j * RtScene.TRI + 10], new[] { rt.SlotIndex(399), rt.SlotIndex(9999) });
		}

		// ── the GPU's trees, walked as the kernel does ──
		private static double Walk(RtScene rt, double[] r, out int steps) {
			double best = RtScene.NoHit; int count = 0;
			void Enter(uint[] nodes, int at, int leafBase, double[] o, double[] d, Action<int> item) {
				var n = nodes.AsSpan(at * WideTree.NODE, WideTree.NODE); count++;
				uint codes = n[10] >> 24 | n[11] >> 24 << 8; int first = (int)(n[11] & 0xFFFFFF) - leafBase, child = (int)(n[10] & 0xFFFFFF);
				var inner = new List<int>();
				for (int i = 0, inners = 0; i < 4; i++) {
					uint code = codes >> i * 3 & 7;
					if (code == 0) continue;
					double t0 = 1e-4, t1 = best;
					for (int a = 0; a < 3; a++) {
						float corner = BitConverter.UInt32BitsToSingle(n[a]); double step = Math.ScaleB(1, (int)(n[3] >> a * 8 & 255) - 127), inv = 1 / (Math.Abs(d[a]) < 1e-20 ? 1e-20 : d[a]);
						double x = (corner + (n[4 + a] >> i * 8 & 255) * step - o[a]) * inv, y = (corner + (n[7 + a] >> i * 8 & 255) * step - o[a]) * inv;
						t0 = Math.Max(t0, Math.Min(x, y)); t1 = Math.Min(t1, Math.Max(x, y));
					}
					bool hit = t0 <= t1 * RtScene.BoxSlack;
					if (code == 1) { Assert.Equal(i, inners++); if (hit) inner.Add(child + i); continue; }
					for (int k = 0; k < code - 1; k++) if (hit) item(first + k);
					first += (int)code - 1;
				}
				foreach (int c in inner) Enter(nodes, c, leafBase, o, d, item);
			}
			void Item(int k) {
				int id = (int)rt.Items[k * RtScene.ITEM + 13];
				if (id < 0) return;
				int ib = rt.InstOff + id * RtScene.INST;
				Assert.Equal(rt.Top.AsSpan(ib, 12).ToArray(), rt.Items.AsSpan(k * RtScene.ITEM, 12).ToArray());
				RtScene.InstRay(rt.Top, ib, r[0], r[1], r[2], r[3], r[4], r[5], out double ox, out double oy, out double oz, out double dx, out double dy, out double dz);
				double dl = Math.Sqrt(dx * dx + dy * dy + dz * dz);
				var t = rt.Trees.Single(t => t.WideBase == (int)rt.Items[k * RtScene.ITEM + 12]);
				Enter(t.Wide, 0, 0, new[] { ox, oy, oz }, new[] { dx, dy, dz }, j => {
					if (rt.TriHit(t.TriBase + t.WideOrder[j], ox, oy, oz, dx, dy, dz, dl, 1e-4, best, out double at, out _, out _)) best = at;
				});
			}
			if (rt.NumItem > rt.NumLoose) Enter(rt.WideTop, 0, 0, r[..3], r[3..], Item);
			steps = count;
			return best;
		}

		[Fact]
		public void PackedTreesFindTheSameTriangles() {
			var objects = new Dictionary<int, SceneObject>(); var one = Mesh(700);
			for (int i = 0; i < 40; i++) objects[i] = Shown(i % 2 == 0 ? one : Mesh(1 + i * 3), i % 9 * 3 - 12, i == 7 ? -.4 : .5);
			var rt = Update(new RtScene(), objects);
			rt.PackTrees(); int at = 100;
			foreach (var t in rt.Trees) {
				Assert.Equal(Enumerable.Range(0, t.TriCount), t.WideOrder.Take(t.TriCount).OrderBy(k => k));
				Assert.InRange(t.WideDepth, 1, 24);
				t.WideBase = at; at += t.WideCount;
			}
			rt.PackTop(t => t.WideBase);
			Assert.Equal((40, 0), (rt.NumItem, rt.NumLoose));
			long steps = 0; int hits = 0;
			for (int i = 0; i < 2000; i++) {
				var r = Ray();
				if (i % 9 == 0) { r[3] = 0; r[4] = i % 2 * 2 - 1; r[5] = 0; }
				else if (i % 2 == 0) {   // at the objects
					double x = R(-12, 12) - r[0], y = R(-1, 1) - r[1], z = R(-1, 1) - r[2], l = Math.Sqrt(x * x + y * y + z * z);
					r[3] = x / l; r[4] = y / l; r[5] = z / l;
				}
				double want = Closest(rt, r), got = Walk(rt, r, out int n);
				Assert.Equal(want, got); steps += n; if (want < RtScene.NoHit) hits++;
			}
			Assert.True(hits > 300, $"{hits} hits");
			Assert.InRange(steps / 2000, 1, 120);
		}

		[Fact]
		public void FarAwayBoxesStillHoldTheirTriangles() {
			// at 1e5 a float is a hundredth wide
			var o = new SceneObject { Kind = 2, N = 400, D = new double[400 * 17], GeomVersion = 1 };
			for (int i = 0; i < 400; i++) for (int c = 0; c < 3; c++) { o.D[i * 17 + c * 5] = 1e5 + R(-3, 3); o.D[i * 17 + c * 5 + 1] = R(-3, 3); o.D[i * 17 + c * 5 + 2] = -1e5 + R(-3, 3); }
			var rt = Update(new RtScene(), new() { [1] = o }); rt.PackTrees(); rt.PackTop(_ => 0);
			for (int i = 0; i < 500; i++) { var r = Ray(); r[0] += 1e5; r[2] -= 1e5; Assert.Equal(Closest(rt, r), Walk(rt, r, out _)); }
		}

		[Fact]
		public void ShapesAreItemsWithABox() {
			var prims = new List<ScenePrimitive> { new() { Kind = 1, B = 1, Material = 0 } };
			for (int i = 0; i < 60; i++) prims.Add((i % 3) switch {
				0 => new() { Kind = 0, X = R(-9, 9), Y = R(-9, 9), Z = R(-9, 9), A = R(.2, 1) },
				1 => new() { Kind = 2, MinX = i, MinY = -1, MinZ = 2, MaxX = i + .5, MaxY = 1, MaxZ = 1 },   // corners the wrong way round in z
				_ => new() { Kind = 4, SdfPreset = i % 7, X = R(-9, 9), Y = R(-9, 9), Z = R(-9, 9), A = .5, B = .3, C = .4 },
			});
			var rt = Update(new RtScene(), new(), prims, new() { new Material(null, 0) { RayKind = 3 } });
			rt.PackTrees(); rt.PackTop(_ => 0);
			Assert.Equal((61, 1), (rt.NumItem, rt.NumLoose));
			Assert.Equal((-1f, 1f), (rt.Items[13], rt.Items[15]));   // the plane, which glows
			Assert.Equal(Enumerable.Range(1, 60), Enumerable.Range(1, 60).Select(i => -1 - (int)rt.Items[i * RtScene.ITEM + 13]).OrderBy(i => i));
			// what the CPU tracer looks up holds every shape the ray comes near
			Span<int> list = stackalloc int[64];
			for (int i = 0; i < 1000; i++) {
				var r = Ray(); int n = rt.PrimsNear(r[0], r[1], r[2], r[3], r[4], r[5], 1e-4, RtScene.NoHit, list); var near = list[..n].ToArray();
				Assert.Contains(0, near); Assert.Equal(near.OrderBy(k => k), near);
				for (int k = 1; k < prims.Count; k++) {
					var p = prims[k]; if (p.Kind == 2 || near.Contains(k)) continue;
					for (double t = 0; t < 30; t += .05) {
						double x = r[0] + r[3] * t - p.X, y = r[1] + r[4] * t - p.Y, z = r[2] + r[5] * t - p.Z;
						Assert.True((p.Kind == 0 ? Math.Sqrt(x * x + y * y + z * z) - p.A : Raytracer.Sdf(p, x + p.X, y + p.Y, z + p.Z)) > 0, $"shape {k} is missing");
					}
				}
			}
			Assert.Equal(-1, rt.PrimsNear(0, 0, 0, 1, 0, 0, 0, 1, new int[0]));   // no room: all of them
		}

		// ── pictures ──
		[Fact]
		public void PagesPlaceEveryRectOnceAndKeepIt() {
			var pages = new RtPages(); pages.Clear(256, 2);
			var placed = new List<(int Page, int X, int Y, int W, int H)>();
			for (int i = 0; i < 400; i++) {
				int w = _random.Next(1, 60), h = _random.Next(1, 60);
				if (!pages.Place(w, h, out int page, out int x, out int y)) continue;
				Assert.True(page < 2 && x >= 0 && y >= 0 && x + w <= 256 && y + h <= 256);
				foreach (var p in placed) Assert.False(p.Page == page && x < p.X + p.W && p.X < x + w && y < p.Y + p.H && p.Y < y + h);
				placed.Add((page, x, y, w, h));
			}
			Assert.True(placed.Sum(p => p.W * p.H) > .75 * 2 * 256 * 256, "a lot of room is lost");
			Assert.Contains(placed, p => p.Page == 1);
			Assert.False(pages.Place(257, 1, out _, out _, out _));
			pages.Clear(256, 1); Assert.True(pages.Place(256, 256, out _, out _, out _)); Assert.False(pages.Place(1, 1, out _, out _, out _));
		}

		[Fact]
		public void SmallerCopiesWeighTheColourByAlpha() {
			int w = 2, h = 2;
			var px = GpuRaytracer.Half(new byte[] { 200, 0, 0, 255, 0, 99, 99, 0, 100, 0, 0, 255, 0, 99, 99, 0 }, ref w, ref h);
			Assert.Equal((1, 1), (w, h)); Assert.Equal(new byte[] { 150, 0, 0, 128 }, px);
			w = 3; h = 1; Assert.Equal(4, GpuRaytracer.Half(new byte[12], ref w, ref h).Length); Assert.Equal((1, 1), (w, h));
		}

		// ── shapes from code ──
		[Fact]
		public void ShapesFromCodeGoIntoTheKernel() {
			using var lua = new Lua(); using var scene = new Lua3DScene(); lua["s"] = scene;
			string Error(string text) { try { lua.DoString(text); return ""; } catch (NLua.Exceptions.LuaException e) { return (e.InnerException ?? e).Message; } }
			Assert.Equal("CreateShape: code is missing", Error("s:CreateShape{}"));
			Assert.Equal("CreateShape: unknown option 'size'", Error("s:CreateShape{ code = 'return 1.0;', size = 2 }"));
			Assert.Contains("step takes a number", Error("s:CreateShape{ code = 'return 1.0;', step = 0 }"));
			Assert.Equal("", Error("a = s:CreateShape{ code = 'return ball(p) - size.x;', globals = 'float ball(vec3 p){ return length(p); }', step = .5 } s:AddSDF(a, 1, 2, 3, .5, .6, .7, 0) b = s:CreateShape{ code = 'return p.y;' } s:AddSDF(b, 0, 0, 0, 1, 1, 1, nil)"));
			var one = (SdfShape)lua["a"]; var two = (SdfShape)lua["b"];
			Assert.Equal(new[] { ScenePrimitive.OwnShape + one.Id, ScenePrimitive.OwnShape + two.Id }, scene._primitives.Select(p => p.SdfPreset));
			string text = SdfShape.Glsl(new[] { one, two }), kernel = GpuRaytracer.WithShapes(GpuRaytracer.PlainSource(1, 1 | 16), text);
			Assert.Contains($"if(k=={ScenePrimitive.OwnShape + one.Id}) return ownShape{one.Id}(p,size)*0.5;", text);
			Assert.True(kernel.IndexOf("float ownSDF(") > 0 && kernel.IndexOf("float ownSDF(") < kernel.IndexOf("float primSDF("), "the mark is not in the kernel");
			Assert.Same(kernel, GpuRaytracer.WithShapes(kernel, ""));
			var rt = new RtScene(); rt.Update(scene); rt.PackTrees(); rt.PackTop(_ => 0);
			Assert.True(rt.HasSdf); Assert.Equal((2, 0), (rt.NumItem, rt.NumLoose));
			_ = Raytracer.Probe(scene, 0, 0, 5, 0, 0, -1, 4, true);   // the CPU leaves them out
			one.Dispose();
			Assert.Single(scene._primitives);
			Assert.Equal("AddSDF: the shape is disposed", Error("s:AddSDF(a, 1, 2, 3, .5, .6, .7, 0)"));
		}
	}
}
