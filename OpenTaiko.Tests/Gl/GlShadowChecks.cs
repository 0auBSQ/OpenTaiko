using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using FDK;
using OpenTaiko;
using Silk.NET.Maths;
using Silk.NET.OpenGLES;
using Xunit;

namespace OpenTaikoTests.Gl {
	// shadows of cut-out textures and Bend hooks, copies of a model drawn together
	internal static unsafe partial class GlShadowChecks {
		private const int W = 256, H = 128, Stone = 1, Holes = 2, Plain = 3, Moved = 5;
		private const string Push = "if (uTag == 5) wp.x += 3.;";
		private static bool s_ready;
		private static GL Gl => Game.Gl;

		private static int[] Pixels(bool holes) => Enumerable.Range(0, 256).Select(i => holes && (i % 16 / 4 + i / 64) % 2 != 0 ? -1 : (i * 7919 & 0x7F7F7F) + 0x404040).ToArray();
		// lit from behind, seen from above
		private static Lua3DScene Scene() {
			if (!s_ready) {
				s_ready = true;
				Game.Camera = Matrix4X4<float>.Identity;
				Game.ViewPortSize = new(1280, 720);
				Gl.Enable(GLEnum.Blend);
				BlendHelper.SetBlend(BlendType.Normal);
				CTexture.Init();
			}
			var s = new Lua3DScene(W, H);
			s.RegisterTexturePixels(Stone, Pixels(false), 16, 16);
			s.RegisterTexturePixels(Holes, Pixels(true), 16, 16);
			s.RegisterTexturePixels(Plain, Enumerable.Repeat(0xC0C0C0, 4).ToArray(), 2, 2);
			s.SetLighting(true); s.SetAmbient(.4, .4, .5); s.SetSun(-.5, .8, .5, .8, .8, .7);
			s.SetShadows(true); s.SetShadowFocus(0, 0, 0); s.SetShadowArea(12);
			s.SetCameraPosition(0, 9, -9); s.SetCameraAngles(0, -45);
			int ground = s.NewObject();
			s.ObjAddQuadTex(ground, -12, 0, -12, -12, 0, 12, 12, 0, 12, 12, 0, -12, Plain, 3, 3, 1);
			s.ObjSetCastShadow(ground, false);
			return s;
		}
		private static byte[] Draw(Lua3DScene s, int frames = 3, double time = 1, bool broken = false) {
			for (int i = 0; i < frames; i++) {
				s.SetTime(time);
				s.FillRect(0, 0, W, H, 40, 60, 90, 255);
				s.Render(); s.Upload();
			}
			Assert.Equal("raster", s.GetMode());
			Assert.Equal(broken, Raster(s).LastShaderError != "");
			var px = new byte[W * H * 4];
			uint fbo = Gl.GenFramebuffer();
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
			Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, s._canvas.Pointer, 0);
			fixed (byte* p = px) Gl.ReadPixels(0, 0, W, H, PixelFormat.Rgba, PixelType.UnsignedByte, p);
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
			Gl.DeleteFramebuffer(fbo);
			Assert.Equal(GLEnum.NoError, Gl.GetError());
			return px;
		}
		private static object? Field(object o, string name) => o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(o);
		private static GpuRasterizer Raster(Lua3DScene s) => (GpuRasterizer)Field(s, "_gpuRasterizer")!;
		private static int Cuts(Lua3DScene s) => ((ICollection)Field(Raster(s), "_shadowCuts")!).Count;
		private static bool Bent(Lua3DScene s) => (bool)Field(Raster(s), "_bent")!;
		private static int Counter(Lua3DScene s, string name) => Regex.Match(s.GetRenderCounters(), $@"\b{name}=(\d+)") is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0;
		private static int Far(byte[] a, byte[] b, int limit) => Enumerable.Range(0, W * H).Count(i => Enumerable.Range(i * 4, 4).Any(k => Math.Abs(a[k] - b[k]) > limit));
		private static void Same(byte[] a, byte[] b, string what, int limit = 0) { int n = Far(a, b, limit), most = Enumerable.Range(0, a.Length).Max(i => Math.Abs(a[i] - b[i])); Assert.True(n == 0, $"{what}: {n} pixels differ, at most by {most}"); }
		private static void Differ(byte[] a, byte[] b, string what, int least = 200) { int n = Far(a, b, 4); Assert.True(n >= least, $"{what}: only {n} pixels differ"); }

		private static int Wall(Lua3DScene s, double x, double z, int texture, int id = 0) {
			if (id == 0) id = s.NewObject();
			s.ObjAddQuadTex(id, x, 0, z, x, 2.5, z, x + 2, 2.5, z + 1, x + 2, 0, z + 1, texture, 1, 1, .9);
			return id;
		}
		private static void Place(Lua3DScene s, int id, double x) => s.ObjSetTransform16(id, 1, 0, 0, x, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1);

		// ── cut-out textures ──
		public static void Cutouts() {
			Lua3DScene Walls(int texture, bool merged) {
				var s = Scene();
				for (int i = 0; i < 3; i++) { int id = Wall(s, i * 3 - 5, i - 2, texture); if (!merged) Place(s, id, 0); }
				return s;
			}
			using var solid = Walls(Stone, true); using var merged = Walls(Holes, true); using var alone = Walls(Holes, false);
			var a = Draw(solid, 80); var b = Draw(merged, 80); var c = Draw(alone, 80);
			Assert.True(Counter(merged, "mergedDraws") > 0 && Counter(alone, "mergedDraws") == 0);
			Same(b, c, "merged and alone", 1);
			Assert.True(Cuts(solid) == 0 && Cuts(merged) > 0);

			// the texture replaced
			merged.RegisterTexturePixels(Holes, Pixels(false), 16, 16);
			Same(Draw(merged, 3), a, "holes filled");
			Assert.Equal(0, Cuts(merged));
			merged.RegisterTexturePixels(Holes, Pixels(true), 16, 16);
			Same(Draw(merged, 3), b, "holes back");
			Assert.True(Cuts(merged) > 0);
			// the id given to another picture, counted from one again
			merged.UnregisterTexture(Holes);
			merged.RegisterTexturePixels(Holes, Pixels(true).Select(p => p < 0 ? 0x808080 : -1).ToArray(), 16, 16);
			Differ(Draw(merged, 3), b, "holes swapped");
			using (var swapped = Walls(Holes, true)) {
				swapped.RegisterTexturePixels(Holes, Pixels(true).Select(p => p < 0 ? 0x808080 : -1).ToArray(), 16, 16);
				Same(Draw(merged, 3), Draw(swapped, 80), "holes swapped");
			}
			merged.UnregisterTexture(Holes);
			merged.RegisterTexturePixels(Holes, Pixels(true), 16, 16);
			Same(Draw(merged, 3), b, "the first picture again");
			// still: nothing is drawn again
			Assert.Equal((1, 0), (Counter(merged, "shadowHits"), Counter(merged, "shadowRedraws")));
			merged.SetShadows(false); solid.SetShadows(false);
			Differ(Draw(merged), b, "shadows off");
			merged.SetShadows(true);
			Same(Draw(merged), b, "shadows on again");
			merged.ClearRenderCaches();
			Same(Draw(merged, 80), b, "after the caches are cleared");
		}

		// ── Bend hooks ──
		// flat, solid, holes, card and a turned one with mirrored scale
		private static Lua3DScene Casters(string bend, bool shadow = true, double x = 0, int tag = Moved) {
			var s = Scene();
			if (bend != "") s.SetStyleHook("worldVertex", "Bend", bend, shadow);
			void Caster(int id) { s._objects[id].Tag = tag; s._objects[id].GeomVersion++; }
			int flat = s.NewObject();
			s.ObjAddQuadFlat(flat, x - 6, 0, 2, x - 6, 2, 2, x - 5, 2, 3, x - 5, 0, 3); s.ObjSetColor(flat, .8, .4, .1); Caster(flat);
			Caster(Wall(s, x - 4, 1, Stone)); Caster(Wall(s, x - 2, -2, Holes));
			int turned = Wall(s, 0, 0, Holes);
			s.ObjSetTransform16(turned, -.8, 0, .4, x + 2, 0, 1.2, 0, 0, .4, 0, .8, 2, 0, 0, 0, 1); Caster(turned);
			return s;
		}
		public static void Bend() {
			using var moved = Casters(Push); using var there = Casters(Push, true, 3, 6); using var rest = Casters(Push, false);
			var picture = Draw(moved); var still = Draw(rest); Draw(there);
			Assert.Equal((true, true, false), (Bent(moved), Bent(there), Bent(rest)));
			Same(picture, Draw(there), "moved by the hook and moved", 1);
			Differ(picture, still, "shadow left behind");
			Assert.Equal((1, 0), (Counter(moved, "shadowHits"), Counter(moved, "shadowRedraws")));

			// switched with the same text
			moved.SetStyleHook("worldVertex", "Bend", Push, false);
			Same(Draw(moved), still, "switched off");
			moved.SetStyleHook("worldVertex", "Bend", Push);
			Same(Draw(moved), picture, "switched on");

			// every vertex value is there in the shadow pass
			using var read = Casters("if (uTag == 5) wp.x += 3. * step(.5, length(aNormal)) * step(.1, aShade);");
			Same(Draw(read), picture, "moved by the normal and shade", 1);

			// packed meshes, solid and with holes
			Lua3DScene Meshes(double x, int tag) {
				var s = Scene();
				s.SetStyleHook("worldVertex", "Bend", "if (uTag == 5) wp.x += 3. * step(.5, length(aNormal)) * step(.1, aShade) * step(-1., aUV.x);");
				for (int i = 0; i < 2; i++) {
					int id = s.NewObject();
					s.ObjSetMesh(id, GlMeshChecks.RingMesh(s, 0, 2, 0, i == 0 ? Stone : Holes, 3)); Place(s, id, x - 4 + i * 3.5);
					s._objects[id].Tag = tag;
				}
				return s;
			}
			using var meshes = Meshes(0, Moved); using var meshesThere = Meshes(3, 6);
			var rings = Draw(meshes);
			Assert.True(Bent(meshes));
			Same(rings, Draw(meshesThere), "meshes moved by the hook and moved", 1);
			meshes.SetShadows(false);
			Differ(Draw(meshes), rings, "meshes cast");

			// out of sight, shadow too
			const string away = "if (uTag == 5) wp.y -= 100.;";
			using var gone = Casters(away); using var ghost = Casters(away, false); using var none = Scene();
			none.SetStyleHook("worldVertex", "Bend", away);
			var ground = Draw(none);
			Same(Draw(gone), ground, "nothing left");
			Differ(Draw(ghost), ground, "shadow of the unmoved mesh");

			// a hook that moves nothing
			using var idle = Casters("normal.x += 0.;"); using var idleRest = Casters("normal.x += 0.;", false);
			Same(Draw(idle), Draw(idleRest), "nothing moved");

			// removed
			using var plain = Casters("");
			var first = Draw(plain);
			Assert.False(Bent(plain));
			plain.SetStyleHook("worldVertex", "Bend", Push);
			Same(Draw(plain), picture, "hook set later");
			plain.SetStyleHook("worldVertex", "Bend", "");
			Same(Draw(plain), first, "hook removed");
			Assert.False(Bent(plain));

			// shadows off and on
			moved.SetShadows(false); rest.SetShadows(false);
			Same(Draw(moved), Draw(rest), "shadows off");
			moved.SetShadows(true);
			Same(Draw(moved), picture, "shadows on again");
			moved.ClearRenderCaches();
			Same(Draw(moved), picture, "after the caches are cleared");
		}
		public static void BendInputs() {
			// time
			const string sway = "if (uTag == 5) wp.x += 3. * sin(uTime);";
			using var s = Casters(sway); using var later = Casters(sway); using var rest = Casters(sway, false);
			Draw(s);
			Assert.Equal((1, 0), (Counter(s, "shadowHits"), Counter(s, "shadowRedraws")));
			var second = Draw(s, 1, 2);
			Assert.Equal(1, Counter(s, "shadowRedraws"));
			Same(second, Draw(later, 3, 2), "another time");
			Draw(rest); Draw(rest, 1, 2);
			Assert.Equal((1, 0), (Counter(rest, "shadowHits"), Counter(rest, "shadowRedraws")));

			// a number of the stage's own
			using var u = Casters("if (uTag == 5) wp.x += push;"); using var v = Casters("if (uTag == 5) wp.x += push;");
			foreach (var x in new[] { u, v }) x.SetStyleHook("worldVertex", "globals", "uniform float push;");
			u.SetStyleUniform("push", 1); v.SetStyleUniform("push", 3);
			Draw(u); u.SetStyleUniform("push", 3);
			var pushed = Draw(u, 1);
			Assert.Equal(1, Counter(u, "shadowRedraws"));
			Same(pushed, Draw(v), "another number");
			using var there = Casters(Push);
			Same(pushed, Draw(there), "the number and the constant", 1);

			// turned every frame
			using var a = Casters(Push); using var b = Casters(Push);
			int id = a._objects.Keys.Max();
			void Turn(Lua3DScene to, double angle) { var (n, c) = Math.SinCos(angle); to.ObjSetTransform16(id, -c, 0, n, 0, 0, 1, 0, 0, n, 0, c, -1, 0, 0, 0, 1); }
			for (int i = 0; i <= 90; i++) { Turn(a, i * .05); Draw(a, 1); }
			Turn(b, 4.5);
			Same(Draw(a, 1), Draw(b), "turned every frame");

			// another tag
			using var tagged = Casters(Push, true, 0, 6);
			Draw(tagged);
			foreach (var o in tagged._objects.Values) if (o.Tag == 6) tagged.ObjSetStyleTag(tagged._objects.First(k => k.Value == o).Key, Moved);
			Same(Draw(tagged), Draw(there), "another tag");
		}
		public static void BendMerged() {
			// still surfaces drawn together and one by one
			const string lean = "wp.x += wp.y * .8;";
			Lua3DScene Walls(bool merged) {
				var s = Scene();
				s.SetStyleHook("worldVertex", "Bend", lean);
				for (int i = 0; i < 4; i++) { int id = Wall(s, i * 3 - 7, i - 2, 1 + i % 2); if (!merged) Place(s, id, 0); }
				return s;
			}
			using var together = Walls(true); using var alone = Walls(false);
			var a = Draw(together, 80);
			Same(a, Draw(alone, 80), "merged and alone", 1);
			Assert.True(Counter(together, "mergedDraws") > 0 && Bent(together));

			// ground with maps is drawn without the hook
			Lua3DScene Hill(string bend) {
				var s = Scene(); s.SetStyleHook("worldVertex", "Bend", bend);
				int hill = s.NewObject();
				s.ObjAddTriTex(hill, -4, 0, -3, 0, 0, 0, 3, 0, 1, 0, 3, 0, -3, 0, 1, Stone, 1);
				s.ObjAddTriTex(hill, 0, 3, 0, 0, 0, -4, 0, -3, 1, 0, -2, 0, 3, 0, 1, Stone, 1);
				s._sprites[9] = new TexEntry { Pix = Enumerable.Repeat(unchecked((int)0xFF000000), 64).ToArray(), W = 8, H = 8, Rev = 1 };
				s.ObjSetTerrainSplat(hill, 9, 1, 1, 1, 1, 24, 24, .5);
				s.ObjSetTerrainMaps(hill, Stone, -1, 24);
				s._objects[hill].Tag = Moved;
				Wall(s, 3, 1, Holes);
				return s;
			}
			using var hills = Hill(Push); using var same = Hill("normal.x += 0.;");
			var h = Draw(hills);
			Assert.True(Bent(hills));
			Same(h, Draw(same), "ground with maps");
			foreach (var x in new[] { hills, same }) x.SetShadows(false);
			Differ(Draw(hills), h, "the hill casts", 50);
		}
		public static void BendErrors() {
			using var fresh = Casters(Push);
			var picture = Draw(fresh);
			using var s = Casters("wp.x += nothing;");
			for (int i = 0; i < 3; i++) Draw(s, 1, 1, true);
			Assert.False(Bent(s));
			s.SetStyleHook("worldVertex", "Bend", Push);
			for (int i = 0; i < 3; i++) { s.SetTime(1); s.FillRect(0, 0, W, H, 40, 60, 90, 255); s.Render(); s.Upload(); }
			Assert.True(Bent(s));
		}

		// ── copies ──
		private static string ModelFile(bool normals) {
			const int R = 14, S = 8;
			var v = new List<float>(); var ix = new List<ushort>();
			for (int i = 0; i <= R; i++) for (int j = 0; j <= S; j++) {
				var (sa, ca) = MathF.SinCos(i * MathF.Tau / R); var (sb, cb) = MathF.SinCos(j * MathF.Tau / S);
				v.AddRange(new[] { (1 + .4f * cb) * ca, 1.4f + (1.5f + .4f * cb) * sa, .4f * sb + .5f * ca, cb * ca, cb * sa, sb });
				if (i == R || j == S) continue;
				int a = i * (S + 1) + j, b = a + S + 1;
				foreach (int k in new[] { a, b, a + 1, b, b + 1, a + 1 }) ix.Add((ushort)k);
			}
			for (int i = 0; i < v.Count; i += 6) { var n = System.Numerics.Vector3.Normalize(new(v[i + 3], v[i + 4], v[i + 5])); (v[i + 3], v[i + 4], v[i + 5]) = (n.X, n.Y, n.Z); }
			var bin = v.SelectMany(BitConverter.GetBytes).Concat(ix.SelectMany(BitConverter.GetBytes)).ToArray();
			int count = v.Count / 6, bytes = v.Count * 4;
			string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".gltf");
			File.WriteAllText(path, $$$$"""
				{"asset":{"version":"2.0"},
				"buffers":[{"byteLength":{{{{bin.Length}}}},"uri":"data:application/octet-stream;base64,{{{{Convert.ToBase64String(bin)}}}}"}],
				"bufferViews":[{"buffer":0,"byteLength":{{{{bytes}}}},"byteStride":24},{"buffer":0,"byteOffset":{{{{bytes}}}},"byteLength":{{{{ix.Count * 2}}}}}],
				"accessors":[{"bufferView":0,"componentType":5126,"count":{{{{count}}}},"type":"VEC3"},{"bufferView":0,"byteOffset":12,"componentType":5126,"count":{{{{count}}}},"type":"VEC3"},{"bufferView":1,"componentType":5123,"count":{{{{ix.Count}}}},"type":"SCALAR"}],
				"materials":[{"pbrMetallicRoughness":{"baseColorFactor":[0.8,0.5,0.3,1]}}],
				"meshes":[{"primitives":[{"attributes":{"POSITION":0{{{{(normals ? ",\"NORMAL\":1" : "")}}}}},"indices":2,"material":0}]}],
				"nodes":[{"mesh":0}],"scenes":[{"nodes":[0]}]}
				""");
			return path;
		}
		public static void Copies() {
			foreach (bool normals in new[] { true, false }) {
				string path = ModelFile(normals);
				try {
					var model = GltfModel.Load(path);
					foreach (bool smooth in new[] { true, false }) foreach (bool lit in new[] { true, false }) {
						string what = $"normals {normals}, smooth {smooth}, lit {lit}";
						Lua3DScene Field(bool together) {
							var s = Scene();
							s.SetLighting(lit); s.SetShadowFilter(1.5, 0); s.SetInstanceProps(together);
							model.Register(s);
							return s;
						}
						using var one = Field(false); using var all = Field(true);
						model.SetSmoothShading(smooth);
						var ids = new List<(int a, int b)>();
						for (int i = 0; i < 40; i++) ids.Add((one.NewObject(), all.NewObject()));
						byte[]? before = null;
						for (int frame = 0; frame < 4; frame++) {
							for (int i = 0; i < ids.Count; i++) {
								double yaw = i % 5 == 0 ? 0 : i * 37.3 + frame * 11.7, scale = (i % 3 == 0 ? -1 : 1) * (.45 + i % 4 * .1);
								double y = scale < 0 ? 2.7 : .5;   // clear of the ground
								model.Pose(one, ids[i].a, -1, 0, i % 8 * 2.6 - 9, y, i / 8 * 2.6 - 5, yaw, scale);
								model.Pose(all, ids[i].b, -1, 0, i % 8 * 2.6 - 9, y, i / 8 * 2.6 - 5, yaw, scale);
							}
							var a = Draw(one, 1); var b = Draw(all, 1);
							Same(a, b, what, 1);
							if (before != null) Differ(b, before, what + ", turned");
							before = b;
						}
						Assert.Equal(41, Counter(one, "modelDraws"));   // the ground too
						// two kinds, plain and mirrored, in batches of 25
						Assert.Equal((4, 37), (Counter(all, "modelDraws"), Counter(all, "propPeers")));
					}
				} finally { GltfModel.Evict(path); File.Delete(path); }
			}
		}
	}
}
