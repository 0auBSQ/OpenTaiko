using System;
using System.Collections.Generic;
using System.Linq;
using NLua;
using NLua.Exceptions;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// CreateMesh and the CPU side of packed meshes
	public class MeshTests : IDisposable {
		private readonly Lua _lua = new();
		private readonly Lua3DScene _scene = new();
		public MeshTests() { _lua["scene"] = _scene; }
		public void Dispose() { _scene.Dispose(); _lua.Dispose(); }

		private SceneMesh Mesh(string options) => (SceneMesh)_lua.DoString($"mesh = scene:CreateMesh{{ {options} }} return mesh")[0];
		private string Error(string code) {
			var e = Assert.Throws<LuaScriptException>(() => _lua.DoString(code));
			return (e.InnerException ?? e).Message;
		}
		private static byte[] Bytes(params float[] v) => v.SelectMany(BitConverter.GetBytes).ToArray();
		private static byte[] Index(params int[] v) => v.SelectMany(BitConverter.GetBytes).ToArray();
		private SceneObject Shown(SceneMesh mesh) { int id = _scene.NewObject(); _scene.ObjSetMesh(id, mesh); return _scene._objects[id]; }

		[Theory]
		[InlineData("count = 3", "attributes is missing")]
		[InlineData("attributes = {'position'}", "count is missing")]
		[InlineData("attributes = {'position'}, count = 0", "count is not a number of vertices: 0")]
		[InlineData("attributes = {'position'}, count = 2.5", "count is not a number of vertices: 2.5")]
		[InlineData("attributes = {'position'}, count = '3'", "count is not a number")]
		[InlineData("attributes = {'normal'}, count = 3", "'position' is missing")]
		[InlineData("attributes = {'position', 'colour'}, count = 3", "unknown attribute 'colour'")]
		[InlineData("attributes = {'position', 'uv', 'position'}, count = 3", "'position' is there twice")]
		[InlineData("attributes = {'position', 'tangent'}, count = 3", "'tangent' needs 'normal'")]
		[InlineData("attributes = {'position', 'joints'}, count = 3", "'joints' and 'weights' belong together")]
		[InlineData("attributes = {'position'}, count = 3, dynamic = true", "unknown option 'dynamic'")]
		[InlineData("attributes = {'position'}, count = 3, texture = 1.5", "texture is not an id: 1.5")]
		[InlineData("attributes = {'position'}, count = 3, bounds = {0, 0, 0, 1, 1}", "bounds needs 6 numbers")]
		[InlineData("attributes = {'position'}, count = 3, bounds = {0, 0, 2, 1, 1, 1}", "bounds needs finite minimums")]
		public void WrongOptionsAreNamed(string options, string message) => Assert.Contains(message, Error($"scene:CreateMesh{{ {options} }}"));

		[Fact]
		public void WrongBytesNameBothNumbers() {
			var mesh = Mesh("attributes = {'position', 'uv'}, count = 4");
			string Vertices(string arguments) => Error($"mesh:SetVertices({arguments})");
			Assert.Equal("SetVertices: expected 80 bytes (4 vertices of 20), got 79", Vertices("string.rep('a', 79)"));
			Assert.Equal("SetVertices: expected 80 bytes (4 vertices of 20), got 60", Vertices("string.rep('\\0', 60)"));
			Assert.Equal("SetVertices: expected a multiple of 20 bytes, got 21", Vertices("string.rep('\\0', 21), 0"));
			Assert.Equal("SetVertices: expected vertices inside 0 to 3, got 2 from 3 on", Vertices("string.rep('\\0', 40), 3"));
			Assert.Equal("SetVertices: expected vertices inside 0 to 3, got 1 from -1 on", Vertices("string.rep('\\0', 20), -1"));
			Assert.Contains("expected finite positions, got NaN at vertex 2", Vertices("string.pack('<fffff', 0, 0/0, 0, 0, 0), 2"));
			Assert.Equal("SetIndices: expected a multiple of 12 bytes, got 13", Error("mesh:SetIndices(string.rep('\\0', 13))"));
			Assert.Equal("SetIndices: expected an index below 4, got 4 at 2", Error("mesh:SetIndices(string.pack('<I4I4I4', 0, 1, 4))"));
			// no whole number, or one that an int cannot hold
			foreach (string first in new[] { "0.5", "0/0", "1 << 32", "2 ^ 40" })
				Assert.StartsWith("SetVertices: expected vertices inside 0 to 3, got 1 from ", Vertices($"string.rep('\\0', 20), {first}"));
			Assert.Equal("SetVertices: bytes expected, got nil", Vertices("nil, 0"));
			Assert.Equal("SetIndices: bytes expected, got nil", Error("mesh:SetIndices(nil)"));
			foreach (string options in new[] { "3", "'position'", "nil" })
				Assert.Equal("CreateMesh: a table of options expected", Error($"scene:CreateMesh({options})"));
			Assert.Equal((4, 1), (mesh.count, mesh.triangles));
			_lua.DoString("mesh:Dispose() mesh:Dispose()");
			Assert.Contains("disposed", Vertices("''"));
			Assert.Contains("disposed", Error("scene:ObjSetMesh(scene:NewObject(), mesh)"));
			using var other = new Lua3DScene();
			_lua["other"] = other;
			Assert.Contains("another scene", Error("other:ObjSetMesh(other:NewObject(), scene:CreateMesh{ attributes = {'position'}, count = 3 })"));
		}

		[Fact]
		public void EveryByteValueArrives() {
			// all 256 values, one per colour channel, uv pair by pair
			var mesh = Mesh("attributes = {'color', 'position', 'joints', 'weights'}, count = 66");
			_lua.DoString("""
				local v = {}
				for i = 0, 65 do
					local a = i * 4 % 256
					v[#v + 1] = string.char(a, a + 1, a + 2, a + 3) .. string.pack('<fff', i, -i, i * 0.5) .. string.char(255 - a, a, 128, i) .. string.char(a, 0, 255, 200)
				end
				mesh:SetVertices(table.concat(v))
				""");
			var packed = mesh.Geometry.Packed!;
			for (int i = 0; i < 66; i++) {
				int a = i * 4 % 256, at = VertexPack.AttrAt(66, i) + 12;
				Assert.Equal(new[] { (byte)a, (byte)(a + 1), (byte)(a + 2), (byte)(a + 3) }, packed[at..(at + 4)]);
				Assert.Equal(new byte[] { (byte)(255 - a), (byte)a, 128, (byte)i, (byte)a, 0, 255, 200 }, mesh.Skin![(i * 8)..(i * 8 + 8)]);
				Assert.Equal((i, -i, i * .5f), VertexPack.ReadPosition(packed.AsSpan(i * 8), mesh.Geometry.Grid));
			}
		}

		[Fact]
		public void ObjectFillsWhenTheLastVertexIsSet() {
			var mesh = Mesh("attributes = {'position', 'uv'}, count = 4, texture = 7");
			var o = Shown(mesh);
			mesh.SetIndices(Index(0, 1, 2, 0, 2, 3));
			mesh.SetVertices(Bytes(0, 0, 0, 0, 0, 1, 0, 0, 1, 0), 0);
			mesh.SetVertices(Bytes(1, 0, 0, 1, 0), 1);   // twice counts once
			mesh.SetVertices(Bytes(0, 0, 1, 0, 1), 3);
			Assert.Equal((0, false), (o.N, o.HasBounds));
			Assert.Equal((0.0, 0.0, 0.0, 0.0, 0.0, 0.0), mesh.GetBounds());
			mesh.SetVertices(Bytes(1, 0, 1, 1, 1), 2);
			Assert.Equal((2, 2, true), (o.N, o.Kind, o.HasBounds));
			Assert.Equal((0.0, 0.0, 0.0, 1.0, 0.0, 1.0), mesh.GetBounds());
			Assert.Equal((1, 0, 1), (o.MaxX, o.MaxY, o.MaxZ));
			Assert.Equal(new double[] { 0, 0, 0, 0, 0, 1, 0, 0, 1, 0, 1, 0, 1, 1, 1, 7, 1 }, o.D[..17]);
			Assert.Equal(new double[] { 1, 0, -1, 0 }, o.VN![..4]);   // smooth normal of the indexed plane
			int version = o.GeomVersion;
			_scene.ObjSetMesh(1, mesh);
			Assert.Equal(version, o.GeomVersion);
			_lua.DoString("scene:ObjSetMesh(1, nil)");
			Assert.Equal((0, -1, false), (o.N, o.Kind, o.HasBounds));
		}

		[Fact]
		public void MissingNormalsAreMade() {
			// a roof: two faces of different size share an edge
			var pos = Bytes(0, 1, 0, 0, 1, 1, 1, 0, 0, 1, 0, 1, -3, 0, 0, -3, 0, 1);
			var index = Index(0, 1, 2, 2, 1, 3, 0, 4, 1, 1, 4, 5);
			var smooth = Mesh("attributes = {'position'}, count = 6");
			smooth.SetIndices(index); smooth.SetVertices(pos);
			(float X, float Y, float Z) Normal(SceneMesh m, int v) => VertexPack.Normal(BitConverter.ToUInt32(m.Geometry.Packed!, VertexPack.AttrAt(m.count, v) + 8));
			// faces (1, 1, 0) and (-1, 3, 0), as long as their area
			var edge = Normal(smooth, 0);
			Assert.Equal(0, edge.X, 1e-3); Assert.Equal(1, edge.Y, 1e-3);
			Assert.Equal(Math.Sqrt(.5), Normal(smooth, 3).X, 1e-3);
			Assert.Equal(-1 / Math.Sqrt(10), Normal(smooth, 4).X, 1e-3);

			var flat = Mesh("attributes = {'position'}, count = 6");
			flat.SetVertices(Bytes(0, 1, 0, 0, 1, 1, 1, 0, 0, 0, 1, 0, -3, 0, 0, 0, 1, 1));
			for (int v = 0; v < 6; v++) Assert.Equal(v < 3 ? Math.Sqrt(.5) : -1 / Math.Sqrt(10), Normal(flat, v).X, 1e-3);
			// a part moves, all normals follow
			flat.SetVertices(Bytes(1, 1, 0), 2);
			Assert.Equal(0, Normal(flat, 0).X, 1e-3);
			Assert.Equal(1, Normal(flat, 0).Y, 1e-3);
			flat.SetIndices(Index(0, 1, 2));
			Assert.Equal(1, flat.triangles);
		}

		[Fact]
		public void PartialUpdatesKeepTheRest() {
			const int n = 500;
			var random = new Random(4);
			float Next(double size) => (float)((random.NextDouble() - .5) * size);
			var want = new float[n * 13];
			void Fill(int first, int count, double size) {
				for (int i = first; i < first + count; i++) {
					for (int k = 0; k < 3; k++) want[i * 13 + k] = Next(size);
					want[i * 13 + 3] = i % 2; want[i * 13 + 4] = 1 - i % 2;
					want[i * 13 + 8] = 1; want[i * 13 + 9] = 1;
					for (int k = 10; k < 13; k++) want[i * 13 + k] = Next(size / 4);
				}
			}
			byte[] Part(int first, int count) => Bytes(want[(first * 13)..((first + count) * 13)]);
			var mesh = Mesh("attributes = {'position', 'normal', 'tangent', 'uv', 'color'}, count = 500, texture = 1");
			Fill(0, n, 4);
			mesh.SetVertices(Part(0, n));
			var o = Shown(mesh);
			void Check() {
				var g = mesh.Geometry; float step = g.Grid.Step;
				for (int v = 0; v < n; v++) {
					var p = VertexPack.ReadPosition(g.Packed.AsSpan(v * 8), g.Grid);
					var t = VertexPack.Uv(g.Parts[0].Uv, BitConverter.ToUInt64(g.Packed!, VertexPack.AttrAt(n, v)));
					uint normal = BitConverter.ToUInt32(g.Packed!, VertexPack.AttrAt(n, v) + 8);
					foreach (var (a, b) in new[] { (p.X, want[v * 13]), (p.Y, want[v * 13 + 1]), (p.Z, want[v * 13 + 2]) }) Assert.True(Math.Abs(a - b) < step);
					foreach (var (a, b) in new[] { (t.U, want[v * 13 + 10]), (t.V, want[v * 13 + 11]) }) Assert.True(Math.Abs(a - b) <= Math.Max(1f / 4096, g.Parts[0].UvStep * 1.01f));
					Assert.Equal((v % 2, 1 - v % 2, 0), VertexPack.Normal(normal));
					Assert.Equal(1, VertexPack.Tangent(normal, BitConverter.ToUInt16(g.Packed!, v * 8 + 6)).Z, 1e-3);
					Assert.Equal(BitConverter.SingleToUInt32Bits(want[v * 13 + 12]), BitConverter.ToUInt32(g.Packed!, VertexPack.AttrAt(n, v) + 12));
				}
				Assert.Equal(want.Where((_, i) => i % 13 == 0).Max(), o.MaxX, step);
			}
			Check();
			var old = mesh.Geometry.Grid; int version = o.GeomVersion;
			// inside the grid: only the range changes
			var before = mesh.Geometry.Packed!.ToArray();
			Fill(100, 50, 3); mesh.SetVertices(Part(100, 50), 100); Check();
			Assert.Equal(old, mesh.Geometry.Grid);
			Assert.True(o.GeomVersion > version);
			Assert.Equal(before[..800], mesh.Geometry.Packed![..800]);
			Assert.Equal(before[1200..4000], mesh.Geometry.Packed![1200..4000]);
			// outside: the step grows and never shrinks again
			foreach (double size in new[] { 10.0, 33, 400 }) {
				float step = mesh.Geometry.Grid.Step;
				Fill(20, 60, size); mesh.SetVertices(Part(20, 60), 20); Check();
				Assert.True(mesh.Geometry.Grid.Step > step);
			}
			float coarse = mesh.Geometry.Grid.Step;
			Fill(20, 60, 2); mesh.SetVertices(Part(20, 60), 20);
			Assert.Equal(coarse, mesh.Geometry.Grid.Step);
			// the whole mesh again: a grid of its own
			Fill(0, n, 4); mesh.SetVertices(Part(0, n)); Check();
			Assert.Equal(old.Step, mesh.Geometry.Grid.Step);
		}

		[Fact]
		public void BoundsKeepTheGrid() {
			var mesh = Mesh("attributes = {'position'}, count = 3, bounds = {-50, 0, -50, 50, 20, 50}");
			mesh.SetVertices(Bytes(0, 0, 0, 1, 0, 0, 0, 0, 1));
			var grid = mesh.Geometry.Grid;
			mesh.SetVertices(Bytes(49.5f, 19, -50), 1);
			Assert.Equal(grid, mesh.Geometry.Grid);
			Assert.Equal((-50.0, 0.0, -50.0, 50.0, 20.0, 50.0), mesh.GetBounds());
		}

		[Fact]
		public void ManyVerticesTakeLongIndices() {
			var mesh = Mesh("attributes = {'position'}, count = 65536");
			mesh.SetIndices(Index(0, 65535, 1));
			Assert.Null(mesh.Geometry.Index16); Assert.Equal(65535u, mesh.Geometry.Index32![1]);
			mesh = Mesh("attributes = {'position'}, count = 65535");
			mesh.SetIndices(Index(0, 65534, 1));
			Assert.Null(mesh.Geometry.Index32); Assert.Equal(65534, mesh.Geometry.Index16![1]);
		}

		[Fact]
		public void ObjectsLeaveTheirMesh() {
			var mesh = Mesh("attributes = {'position'}, count = 3");
			mesh.SetVertices(Bytes(0, 0, 0, 1, 0, 0, 0, 0, 1));
			var a = Shown(mesh); var b = Shown(mesh); var c = Shown(mesh);
			Assert.True(a.UsesMesh);
			Assert.False(a.MergeCandidate);
			Assert.Equal(1.0, a.VN == null ? 1 : 0);   // no copy before a read
			_scene.ObjAddTriTex(1, 0, 0, 0, 0, 0, 0, 5, 0, 1, 0, 0, 0, 5, 1, 1, 4, .5);
			Assert.Equal((2, false, 5.0), (a.N, a.UsesMesh, a.MaxY));
			Assert.Equal((0.0, 4.0), (a.D[0], a.D[17 + PrimLayout.TexTriTex]));
			_scene.ObjBegin(2);
			Assert.Equal((0, false), (b.N, b.UsesMesh));
			mesh.SetVertices(Bytes(0, 0, 0, 2, 0, 0, 0, 0, 2));
			Assert.Equal((2, 0, 1), (a.N, b.N, c.N));
			Assert.Equal(2, c.MaxX);
			mesh.Dispose();
			Assert.Equal((2, 0, -1), (a.N, c.N, c.Kind));
		}

		[Fact]
		public void CopiesOfTheTrianglesFollowTheSettings() {
			var mesh = Mesh("attributes = {'position', 'normal'}, count = 3");
			mesh.SetVertices(Bytes(1, 2, 3, 0, 1, 0, 4, 2, 3, 0, 1, 0, 1, 2, 5, 0, 1, 0));
			var o = Shown(mesh);
			Assert.Equal(new double[] { 1, 2, 3 }, o.D[..3]);
			Assert.Same(o.D, o.D);
			o.MeshMirror = true; o.MeshShade = true; o.ShadeYaw = 40;
			Assert.Equal(new double[] { -1, -2, -3 }, o.D[..3]);
			Assert.Equal(.5 + .5 * .82, o.VN![0], 1e-6);
			Assert.Equal(Lua3DScene.WHITE_TEX, o.D[PrimLayout.TexTriTex]);
			Assert.True(_scene.TryTex(Lua3DScene.WHITE_TEX, out _));
			_scene.PurgeModelTextures();
			Assert.True(_scene.TryTex(Lua3DScene.WHITE_TEX, out _));
			Assert.Equal(17 * 8 + 12 * 8 + 3 * 24, _scene.GetObjectBytes(1));
			_scene.TrimMemory(double.MaxValue);
			Assert.Equal(3 * 24, _scene.GetObjectBytes(1));
		}

		[Fact]
		public void PiecesFollowTheIndices() {
			// two panes and a part of another texture between them
			var pos = new float[36];
			for (int i = 0; i < 12; i++) { pos[i * 3] = i % 4 is 1 or 2 ? 1 : 0; pos[i * 3 + 1] = i % 4 >= 2 ? 1 : 0; pos[i * 3 + 2] = i / 4; }
			var source = Mesh("attributes = {'position'}, count = 12");
			source.SetVertices(Bytes(pos));
			source.SetIndices(Index(Enumerable.Range(0, 3).SelectMany(i => new[] { 0, 1, 2, 0, 2, 3 }.Select(k => i * 4 + k)).ToArray()));
			var g = source.Geometry; var whole = g.Parts[0];
			g.Parts = Enumerable.Range(0, 3).Select(i => { var p = whole; p.First = i * 6; p.Count = 6; p.Solid = false; p.Texture = i % 2; return p; }).ToArray();
			var o = new SceneObject();
			var pieces = new List<GpuRasterizer.Piece>();
			o.SetMesh(g, new[] { 5, 6 });
			GpuRasterizer.BuildPieces(o, pieces);
			Assert.Equal(new[] { (0, 6, 0.0), (6, 6, 1.0), (12, 6, 2.0) }, pieces.Select(p => (p.Start, p.Count, p.MinZ)));
			Assert.All(pieces, p => Assert.True(p.Planar));
			o.SetMesh(g, new[] { 5, 6 }, new[] { 2 });
			GpuRasterizer.BuildPieces(o, pieces);
			Assert.Equal(2, o.N);
			Assert.Equal((12, 6), (Assert.Single(pieces).Start, pieces[0].Count));
			Assert.Equal(new[] { 5.0, 5.0 }, new[] { o.D[PrimLayout.TexTriTex], o.D[17 + PrimLayout.TexTriTex] });
		}

		[Fact]
		public void CopiesOfOneMeshDrawTogether() {
			var mesh = Mesh("attributes = {'position'}, count = 3");
			mesh.SetVertices(Bytes(0, 0, 0, 1, 0, 0, 0, 0, 1));
			var other = Mesh("attributes = {'position'}, count = 3");
			other.SetVertices(Bytes(0, 0, 0, 1, 0, 0, 0, 0, 1));
			var list = new[] { Shown(mesh), Shown(other), Shown(mesh), Shown(mesh) }.ToList();
			foreach (var o in list) o.Transform = new double[16];
			var groups = new GpuRasterizer.PropGroups();
			groups.Gather(list);
			Assert.Equal(new[] { false, false, true, true }, groups.Links.Take(4).Select(l => l.joined));
		}

		[Fact]
		public void ColliderIsPlacedLikeAModel() {
			var mesh = Mesh("attributes = {'position'}, count = 3");
			var collider = new MeshCollider();
			mesh.BuildCollider(collider, 0, 0, 0, 0, 1);
			Assert.Equal(0, collider.TriCount());
			mesh.SetVertices(Bytes(0, 0, 0, 1, 0, 0, 0, 0, 1));
			_lua["collider"] = collider;
			_lua.DoString("mesh:BuildCollider(collider, 10, 20, 30, 90, -2)");
			var t = (List<double>)typeof(MeshCollider).GetField("_t", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(collider)!;
			// +x turns to -z
			foreach (var (want, got) in new double[] { 10, 20, 30, 10, 20, 28, 12, 20, 30 }.Zip(t)) Assert.Equal(want, got, 1e-9);
		}
	}
}
