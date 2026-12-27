using System;
using System.IO;
using System.Linq;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests.Gl {
	// models as packed meshes on real GL
	internal static unsafe partial class GlMeshChecks {
		private static byte[] Models(string path, bool packed, bool hooks, bool smooth) {
			using var s = Scene();
			s.SetLighting(true); s.SetAmbient(.5, .5, .5); s.SetSun(.4, .8, -.3, .7, .7, .7);
			s.SetShadows(true); s.SetShadowFocus(0, 0, 0); s.SetShadowArea(12);
			s.SetCameraPosition(0, 4, -9); s.SetCameraAngles(0, -18);
			int ground = s.NewObject();
			Quad(s, ground, -9, -.6, -9, 18, 0, 18, 1, 9);
			var m = GltfModel.Load(path);
			m.Register(s); m.SetSmoothShading(smooth); m.PackLimit = packed ? 256 : 0;
			// solid parts have the texture and uv of a palette cell in hooks
			if (hooks) {
				s.SetStyleHook("world", "Material", "base = texture(uTex, uv).rgb;");
				s.SetStyleHook("world", "Finish", "if (uTag == 77) col = col.bgr;");
			}
			for (int i = 0; i < 4; i++) {
				int id = s.NewObject(), part = s.NewObject();
				if (i == 2) m.SetPartObject(1, part);
				m.Pose(s, id, i % 2 - 1, .3, i * 3.2 - 5.5, i == 1 ? 3 : 0, i, i * 50, i == 1 ? -1 : 1);
				m.ClearPartObjects();
				if (hooks && i == 3) s._objects[id].Tag = 77;
				Assert.Equal(packed, s._objects[id].UsesMesh);
			}
			return Draw(s, 3);
		}
		public static void ModelsAsFloats() {
			string path = ModelPackTests.WriteModel();
			try {
				foreach (bool hooks in new[] { false, true }) foreach (bool smooth in new[] { false, true }) {
					var a = Models(path, false, hooks, smooth); var b = Models(path, true, hooks, smooth);
					int off = 0;
					for (int i = 0; i < a.Length; i += 4) if (Enumerable.Range(i, 3).Any(k => Math.Abs(a[k] - b[k]) > 2)) off++;
					Assert.True(off <= W * H / 200, $"hooks {hooks} smooth {smooth}: {off} pixels differ");
				}
			} finally { GltfModel.PurgeFileCache(); File.Delete(path); }
		}

		public static void BackFaces() { BackFaces(""); BackFaces(",\"scale\":[1,-1,1]"); }
		private static void BackFaces(string node) {
			string path = ModelPackTests.WriteModel(node);
			using var lua = new NLua.Lua();
			var cull = ModelOptions.Read((NLua.LuaTable)lua.DoString("return {cull = true}")[0], "Load", 4096);
			try {
				byte[] Look(bool culled, bool inside, double scale, bool flip) {
					using var s = Scene();
					var m = culled ? GltfModel.Load(path, null, cull) : GltfModel.Load(path);
					m.Register(s);
					int id = s.NewObject();
					m.Pose(s, id, -1, 0, 0, 0, 0, 30, scale);
					if (flip) s.ObjSetTransform16(id, -1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1);
					Assert.Equal(culled, s._objects[id].Mesh!.Parts[0].Cull);
					s.SetCameraPosition(0, 0, inside ? 0 : -5); s.SetCameraAngles(0, 0);
					return Draw(s);
				}
				foreach (bool flip in new[] { false, true }) foreach (double scale in new[] { 1.0, -1 }) {
					Assert.Equal(Look(false, false, scale, flip), Look(true, false, scale, flip));
					// nothing but the sky in the middle from inside the cube
					int mid = (H / 2 * W + W / 2) * 4;
					Assert.NotEqual(new byte[] { 40, 60, 90 }, Look(false, true, scale, flip)[mid..(mid + 3)]);
					Assert.Equal(new byte[] { 40, 60, 90 }, Look(true, true, scale, flip)[mid..(mid + 3)]);
				}
			} finally { GltfModel.PurgeFileCache(); File.Delete(path); }
		}
	}
}
