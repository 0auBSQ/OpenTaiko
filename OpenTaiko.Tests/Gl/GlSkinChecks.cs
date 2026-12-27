using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests.Gl {
	// models posed in the vertex shader
	internal static unsafe partial class GlMeshChecks {
		private static void Near(byte[] want, byte[] got, int by, int edges, string what) {
			Assert.Equal(want.Length, got.Length);
			int off = 0;
			for (int i = 0; i < want.Length; i += 4) if (Enumerable.Range(i, 3).Any(k => Math.Abs(want[k] - got[k]) > by)) off++;
			Assert.True(off <= edges, $"{what}: {off} pixels differ");
		}
		private static bool SkinsOn(Lua3DScene s) => ((GpuRasterizer)Field(s, "_gpuRasterizer")!).SkinsOn;
		private static void Model(string node, Action<string> body) {
			string path = ModelAnimatorTests.WriteModel(node);
			try { body(path); } finally { GltfModel.PurgeFileCache(); File.Delete(path); }
		}
		private static Lua3DScene Lit(bool shadows = true) {
			var s = Scene();
			s.SetLighting(true); s.SetAmbient(.5, .5, .5); s.SetSun(.4, .8, -.3, .7, .7, .7);
			s.SetShadows(shadows); s.SetShadowFocus(0, 0, 0); s.SetShadowArea(12);
			s.SetCameraPosition(0, 3, -7); s.SetCameraAngles(0, -16);
			Quad(s, s.NewObject(), -9, -.6, -9, 18, 0, 18, 1, 9);
			return s;
		}

		private static byte[] Skinned(string path, bool packed, bool smooth, bool look, bool morphs, bool ortho) {
			using var s = Lit();
			if (ortho) s.SetCameraOrtho(6);
			var m = GltfModel.Load(path);
			m.Register(s); m.SetSmoothShading(smooth); m.PackLimit = packed ? 256 : 0;
			var rough = s.CreateMaterial(new Dictionary<string, object?> { ["roughness"] = .6 });
			var a = new ModelAnimator(m);
			a.Play("move"); if (morphs) { a.SetMorph("smile", .7); a.SetMorph(1L, -.4); }
			for (int i = 0; i < 4; i++) {
				int id = s.NewObject();
				if (look) s.ObjSetMaterial(id, rough);
				a.SetTime(i * .3);
				a.Pose(s, id, i * 2.4 - 4, .3, i % 2, i * 40, i == 2 ? -1 : 1);
				if (!look || packed) continue;
				// lit materials drop the model shade, triangles keep theirs
				var o = s._objects[id];
				for (int k = 0; k < o.N; k++) {
					o.D[k * PrimLayout.TexTriStride + PrimLayout.TexTriShade] = 1;
					if (o.VnOn) for (int c = 0; c < 3; c++) o.VN![k * 12 + c * 4] = 1;
				}
			}
			var px = Draw(s, 3);
			Assert.Equal(packed, SkinsOn(s));
			return px;
		}
		public static void SkinnedAsFloats() {
			foreach (string node in new[] { "", ",\"scale\":[1,-1.5,0.7]" }) Model(node, path => {
				foreach (bool smooth in new[] { false, true }) foreach (bool look in new[] { false, true }) foreach (bool ortho in new[] { false, true })
					Near(Skinned(path, false, smooth, look, false, ortho), Skinned(path, true, smooth, look, false, ortho), 2, W * H / 150, $"{node} smooth {smooth} material {look} ortho {ortho}");
			});
		}
		public static void MorphsAsFloats() => Model("", path => {
			foreach (bool smooth in new[] { false, true }) {
				var want = Skinned(path, false, smooth, false, true, false);
				Near(want, Skinned(path, true, smooth, false, true, false), 2, W * H / 150, $"smooth {smooth}");
				Assert.NotEqual(want, Skinned(path, false, smooth, false, false, false));
			}
		});

		public static void SkinnedInAMirror() => Model("", path => {
			byte[] Look(bool packed) {
				using var s = Lit(false);
				var m = GltfModel.Load(path);
				m.Register(s); m.PackLimit = packed ? 256 : 0;
				m.Pose(s, s.NewObject(), 0, .5, .4, -1, -11, 30, 1);   // behind the camera
				int wall = s.NewObject();
				s.ObjAddQuadTex(wall, -4, -1, 0, -4, 5, 0, 4, 5, 0, 4, -1, 0, 21, 1, 1, 1); s.ObjSetLit(wall, false);
				for (int i = 0; i < 4; i++) { s.RenderView(21, 0, 1, -7, 180, 0, 90, 20, 20, 60, 1); Draw(s); }
				return Draw(s);
			}
			Near(Look(false), Look(true), 2, W * H / 150, "mirror");
		});

		// only the joints go to the card for a new pose
		public static void JointsOnly() => Model("", path => {
			using var s = Lit();
			var m = GltfModel.Load(path); m.Register(s);
			var a = new ModelAnimator(m); a.Play("move");
			int id = s.NewObject();
			for (int i = 0; i < 6; i++) { a.Update(.05); a.Pose(s, id, 0, 0, 0, 0, 1); Draw(s); }
			var last = Draw(s);
			for (int i = 0; i < 9; i++) { a.Update(.05); a.Pose(s, id, 0, 0, 0, 0, 1); var now = Draw(s); Assert.NotEqual(last, now); last = now; Assert.Equal(Counter(s, "streamBytes"), Counter(s, "uploadBytes")); }
			Assert.True(s._objects[id].Mesh!.Behind, "the CPU posed the vertices");
		});
		public static void NothingWithoutSkins() {
			using var s = Lit();
			Draw(s, 2);
			var r = (GpuRasterizer)Field(s, "_gpuRasterizer")!;
			Assert.False(SkinsOn(s));
			Assert.All((uint[])Field(r, "_skinProgs")!, p => Assert.Equal(0u, p));
			Assert.All((uint[])Field(r, "_jointTex")!, p => Assert.Equal(0u, p));
			Assert.Equal(0u, (uint)Field(r, "_vaoSkin")!);
		}
		public static void SkinsAreFreed() => Model("", path => {
			using var s = Lit();
			var m = GltfModel.Load(path); m.Register(s);
			int id = s.NewObject(), other = s.NewObject();
			m.Pose(s, id, 0, .3, 0, 0, 0, 0, 1); m.Pose(s, other, 0, .6, 2, 0, 0, 0, 1);
			int Count(string name) => ((System.Collections.ICollection)Field((GpuRasterizer)Field(s, "_gpuRasterizer")!, name)!).Count;
			var before = Draw(s, 2);
			Assert.Equal((1, 2), (Count("_skinMeshes"), Count("_skinSlots")));
			s.ClearRenderCaches();
			Assert.Equal(before, Draw(s, 2));
			s.DeleteObject(id); s.DeleteObject(other);
			for (int i = 0; i < 260; i++) s.Render();
			Assert.Equal((0, 0), (Count("_skinMeshes"), Count("_skinSlots")));
			m.Pose(s, id = s.NewObject(), 0, .3, 0, 0, 0, 0, 1); m.Pose(s, s.NewObject(), 0, .6, 2, 0, 0, 0, 1);
			Assert.Equal(before, Draw(s, 2));
		});
	}
}
