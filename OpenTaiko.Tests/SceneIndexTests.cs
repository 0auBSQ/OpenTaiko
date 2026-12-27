using System;
using System.Collections.Generic;
using System.Linq;
using NLua;
using NLua.Exceptions;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// grid, parents, layers and levels of the 3D scene
	public class SceneIndexTests : IDisposable {
		private readonly Lua _lua = new();
		private readonly Lua3DScene _scene = new();
		public SceneIndexTests() { _lua["scene"] = _scene; }
		public void Dispose() { _scene.Dispose(); _lua.Dispose(); }

		private string Error(string code) {
			var e = Assert.Throws<LuaScriptException>(() => _lua.DoString(code));
			return (e.InnerException ?? e).Message;
		}
		private int Card(double x = 0, double y = 0, double z = 0) {
			int id = _scene.NewObject();
			_scene.ObjAddQuadTex(id, x, y, z, x, y + 1, z, x + 1, y + 1, z, x + 1, y, z, 1, 1, 1, 1);
			return id;
		}
		private void Move(int id, double x, double y, double z) => _scene.ObjSetTransform16(id, 1, 0, 0, x, 0, 1, 0, y, 0, 0, 1, z, 0, 0, 0, 1);
		private (double, double, double) Place(int id) { var t = _scene._objects[id].Transform!; return (t[3], t[7], t[11]); }

		// ── grid ──
		[Fact]
		public void SearchKeepsTheOrderAndMissesNothing() {
			var random = new Random(7);
			var ids = new List<int>();
			for (int i = 0; i < 700; i++) { int id = Card(); Move(id, random.Next(-100, 100), 0, random.Next(-100, 100)); ids.Add(id); }
			var found = new List<SceneObject>();
			for (int round = 0; round < 60; round++) {
				for (int k = 0; k < 40; k++) {
					int i = random.Next(ids.Count);
					if (k % 3 == 0) { _scene.DeleteObject(ids[i]); ids[i] = Card(); }
					Move(ids[i], random.Next(-100, 100) * (k % 7 == 0 ? 100 : 1), random.Next(-5, 5), random.Next(-100, 100));
				}
				Assert.True(_scene._index.Update());
				double yaw = round * .7;
				var view = ViewFrustum.Of(random.Next(-50, 50), 2, 0, Math.Cos(yaw), 0, -Math.Sin(yaw), 0, 1, 0, Math.Sin(yaw), 0, Math.Cos(yaw), 100, 200, 100, round % 5 == 0);
				_scene._index.InView(view, found);
				var all = _scene._objects.Values.ToList();
				var at = found.Select(o => all.IndexOf(o)).ToList();
				Assert.Equal(at.Order(), at);
				var set = found.ToHashSet();
				Assert.All(all, o => { if (o.WorldSphere(out double x, out double y, out double z, out double r) && view.SphereInView(x, y, z, r)) Assert.Contains(o, set); });
				Assert.True(found.Count < all.Count);
			}
		}
		[Fact]
		public void SmallScenesHaveNoGrid() {
			for (int i = 0; i < SceneIndex.FROM - 1; i++) Card();
			Assert.False(_scene._index.Update());
			Card();
			Assert.True(_scene._index.Update());
			_scene.ClearObjects();
			Assert.False(_scene._index.Update());
			Assert.Equal((0, 0), (_scene._index.Count, _scene._index.Cells));
		}

		// ── parents ──
		[Fact]
		public void ChildrenFollow() {
			int a = Card(), b = Card(), c = Card();
			Move(c, 0, 0, 1); Move(b, 0, 1, 0); Move(a, 5, 0, 0);
			_scene.ObjSetParent(c, b); _scene.ObjSetParent(b, a);
			_scene.ResolveParents();
			Assert.Equal((5, 1, 1), Place(c));
			// a quarter turn of the first
			_scene.ObjSetTransform16(a, 0, 0, 1, 0, 0, 1, 0, 0, -1, 0, 0, 0, 0, 0, 0, 1);
			Move(c, 0, 0, 2);
			_scene.ResolveParents();
			Assert.Equal((2, 1, 0), Place(c));
			_scene.ObjSetVisible(a, false); _scene.ResolveParents();
			Assert.False(_scene._objects[c].Visible);
			_scene.ObjSetVisible(a, true); _scene.ObjSetVisible(c, false); _scene.ResolveParents();
			Assert.True(_scene._objects[b].Visible); Assert.False(_scene._objects[c].Visible);
			// loose again, and after its parent is gone
			_scene.ObjSetVisible(c, true);
			_scene.ObjSetParent(c); Assert.Equal((2, 1, 0), Place(c));
			Assert.True(_scene._objects[c].Visible);
			_scene.DeleteObject(a); Assert.Equal((0, 1, 0), Place(b));
			Assert.Equal(-1, _scene._objects[b].Parent);
			Move(b, 9, 9, 9); _scene.ResolveParents(); Assert.Equal((9, 9, 9), Place(b));
		}
		[Fact]
		public void ParentArguments() {
			Card(); Card(); Card();
			_lua.DoString("scene:ObjSetParent(2, 1) scene:ObjSetParent(3, 2)");
			Assert.Contains("below it", Error("scene:ObjSetParent(1, 3)"));
			Assert.Contains("below it", Error("scene:ObjSetParent(1, 1)"));
			Assert.Contains("no object 77", Error("scene:ObjSetParent(1, 77)"));
			Assert.Contains("object id expected", Error("scene:ObjSetParent(1, 'a')"));
			_lua.DoString("scene:ObjSetParent(2, nil) scene:ObjSetParent(3) scene:ObjSetParent(99, 1)");
			Assert.All(_scene._objects.Values, o => Assert.Equal(-1, o.Parent));
		}

		// ── layers ──
		[Fact]
		public void LayersTakeWholeNumbers() {
			int a = Card();
			_scene.ObjSetLayers(a, uint.MaxValue); _scene.SetCameraLayers(0);
			Assert.Equal((uint.MaxValue, 0u), (_scene._objects[a].Layers, _scene._cameraLayers));
			foreach (double bad in new[] { -1, .5, 4294967296, double.NaN }) Assert.Throws<ArgumentException>(() => _scene.ObjSetLayers(a, bad));
		}

		// ── many transforms ──
		[Fact]
		public void TransformsArriveInOneCall() {
			Card(); Card(); Card();
			_lua.DoString("""
				local function row(x) return string.pack('<ffffffffffff', 1, 0, 0, x, 0, 1, 0, 2, 0, 0, 1, 3) end
				scene:SetTransforms(1, row(4) .. row(5) .. row(6))
				""");
			Assert.Equal(new[] { (4.0, 2.0, 3.0), (5, 2, 3), (6, 2, 3) }, new[] { Place(1), Place(2), Place(3) });
			_lua.DoString("scene:SetTransforms({ 3, 1 }, string.pack('<ffffffffffff', 1, 0, 0, 7, 0, 1, 0, 0, 0, 0, 1, 0) .. string.pack('<ffffffffffff', 1, 0, 0, 8, 0, 1, 0, 0, 0, 0, 1, 0))");
			Assert.Equal((8, 0, 0), Place(1)); Assert.Equal((5, 2, 3), Place(2)); Assert.Equal((7, 0, 0), Place(3));
			Assert.Contains("expected 96 bytes", Error("scene:SetTransforms({ 1, 2 }, string.rep('a', 48))"));
			Assert.Contains("multiple of 48", Error("scene:SetTransforms(1, 'abc')"));
			Assert.Contains("bytes expected", Error("scene:SetTransforms(1, nil)"));
		}

		// ── levels ──
		[Theory]
		[InlineData(1, 0, -1, false)]
		[InlineData(.5, 0, 1, true)]
		[InlineData(.4, 1, -1, false)]
		[InlineData(.1, 1, -1, true)]
		[InlineData(.05, -1, -1, false)]
		public void LevelBySize(double share, int first, int second, bool fades) {
			LodSet.Choose(new[] { .5, .1 }, share, out int a, out float fade, out int b);
			Assert.Equal((first, second, fades), (a, b, fade > 0));
		}
		[Fact]
		public void LastLevelStays() {
			LodSet.Choose(new[] { .5, 0 }, 1e-9, out int a, out float fade, out int b);
			Assert.Equal((1, 0f, -1), (a, fade, b));
		}
		[Fact]
		public void LevelArguments() {
			Card();
			_lua.DoString("m = scene:CreateMesh{ attributes = { 'position' }, count = 3 } m:SetVertices(string.pack('<fffffffff', 0, 0, 0, 0, 1, 0, 1, 0, 0)) scene:ObjSetLods(1, { m, 0.5, m, 0 })");
			Assert.Equal(new[] { .5, 0 }, _scene._objects[1].Lods!.Sizes);
			Assert.Contains("not smaller", Error("scene:ObjSetLods(1, { m, 0.5, m, 0.5 })"));
			Assert.Contains("entry 1 is not a mesh", Error("scene:ObjSetLods(1, { 0.5, m })"));
			Assert.Contains("entry 2 is not a size", Error("scene:ObjSetLods(1, { m })"));
			Assert.Contains("no mesh", Error("scene:ObjSetLods(1, {})"));
			_lua.DoString("scene:ObjSetLods(1, nil)");
			Assert.Null(_scene._objects[1].Lods);
			_lua.DoString("scene:ObjSetLods(1, { m, 0 }) m:Dispose()");
			Assert.Equal((0, null), (_scene._objects[1].N, _scene._objects[1].Lods));
		}
	}
}
