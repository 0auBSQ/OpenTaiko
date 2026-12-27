using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using FDK;
using NLua;
using OpenTaiko;
using Silk.NET.Maths;
using Silk.NET.OpenGLES;
using Xunit;

namespace OpenTaikoTests.Gl {
	// maps of model files on real GL
	internal static class GlModelMaterialChecks {
		private const int W = 160, H = 96;
		private static readonly byte[] Base = MappedModel.Png(8, 8, (x, y) => new((byte)(100 + x * 16), (byte)(200 - y * 12), 90)), Flat = MappedModel.Plain(128, 128, 255), White = MappedModel.Plain(255, 255, 255), Black = MappedModel.Plain(0, 0, 0);
		private static readonly byte[] Bumps = MappedModel.Png(16, 16, (x, y) => new((byte)(x % 4 < 2 ? 70 : 186), (byte)(y % 4 < 2 ? 70 : 186), 200));
		private const string BASE = "\"baseColorTexture\":{\"index\":0}";

		private sealed class Stage : IDisposable {
			private readonly string _dir = Directory.CreateTempSubdirectory("model-maps-").FullName;
			private readonly Lua _lua = new();
			private readonly HashSet<Lua3DScene> _scenes = new();
			internal Stage(string[] materials, byte[][] images, string script) {
				MappedModel.Write(Path.Combine(_dir, "m.gltf"), materials, images);
				var models = new LuaModelFunc(_dir);
				_lua["SCENE3D"] = new Lua3DSceneFunc(_scenes, _dir) { Models = models };
				_lua["MODEL"] = models;
				Do($$"""
					s = SCENE3D:CreateScene({{W}}, {{H}})
					s:SetCameraPosition(0, 0, 0); s:SetCameraAngles(0, 0); s:SetCameraFov(70)
					s:SetLighting(true); s:SetAmbient(.3, .3, .3); s:SetSun(.4, .5, -.7, .6, .6, .6)
					function load(options) m = MODEL:Load("m.gltf", options); m:Register(s); return m end
					function put(x, y, z) local o = s:NewObject(); m:Pose(s, o, -1, 0, x, y, z, 0, 1); return o end
					function draw(n) for _ = 1, n do s:FillRect(0, 0, s.Width, s.Height, 40, 60, 90, 255); s:Render(); s:Upload() end end
					""");
				Do(script);
			}
			internal Lua3DScene Scene => (Lua3DScene)_lua["s"];
			internal void Do(string script) { _lua.DoString(script, "check"); Assert.Equal(GLEnum.NoError, Game.Gl.GetError()); }
			internal byte[] Picture() {
				// until the programs are built others stand in
				for (int i = 0; i < 4000 && Scene.Warm() > 0; i++) Thread.Sleep(5);
				Do("draw(4)"); Assert.Equal("", Scene.GetShaderError());
				return Read(Scene);
			}
			internal int Counter(string name) => Regex.Match(Scene.GetRenderCounters(), $@"\b{name}=(\d+)") is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0;
			public void Dispose() {
				foreach (var s in _scenes.ToList()) s.Dispose();
				_lua.Dispose(); GltfModel.PurgeFileCache(); Directory.Delete(_dir, true);
				Assert.Equal(GLEnum.NoError, Game.Gl.GetError());
			}
		}

		private static unsafe byte[] Read(Lua3DScene scene) {
			var gl = Game.Gl; var px = new byte[W * H * 4];
			uint fbo = gl.GenFramebuffer();
			gl.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
			gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, scene._canvas.Pointer, 0);
			fixed (byte* p = px) gl.ReadPixels(0, 0, W, H, PixelFormat.Rgba, PixelType.UnsignedByte, p);
			gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
			gl.DeleteFramebuffer(fbo);
			return px;
		}
		private static int Apart(byte[] a, byte[] b, int by) { int n = 0; for (int i = 0; i < a.Length; i++) if (Math.Abs(a[i] - b[i]) > by) n++; return n; }

		public static void MapsAreDrawn() {
			string[] material = { $"{{\"pbrMetallicRoughness\":{{{BASE}}},\"normalTexture\":{{\"index\":1}}}}", $"{{\"pbrMetallicRoughness\":{{{BASE}}}}}" };
			byte[] Picture(string options, byte[] normals, int draws) {
				using var stage = new Stage(material, new[] { Base, normals }, $"load({options}); put(-.6, 0, 3)");
				var px = stage.Picture();
				Assert.Equal(draws, stage.Counter("matDraws"));
				return px;
			}
			var flat = Picture("", Flat, 1); var bumps = Picture("", Bumps, 1);
			Assert.True(Apart(flat, bumps, 8) > 400, "the relief does not show");
			Assert.Equal(0, Apart(Picture("{maps = false}", Flat, 0), Picture("{maps = false}", Bumps, 0), 0));

			using var own = new Stage(material, new[] { Base, Bumps }, "load(); o = put(-.6, 0, 3); s:ObjSetMaterial(o, s:CreateMaterial{ color = {1, 0, 0} })");
			own.Picture();
			Assert.Equal(2, own.Counter("matDraws"));
			own.Do("s:ObjSetMaterial(o, -1)");
			Assert.Equal(0, Apart(bumps, own.Picture(), 0));
		}

		// smooth normals, every map in its rest state, a colour factor of alpha 0
		public static void CharacterLaidOutWithMaps() {
			string[] material = { $"{{\"pbrMetallicRoughness\":{{{BASE},\"baseColorFactor\":[1,1,1,0],\"metallicRoughnessTexture\":{{\"index\":2}},\"metallicFactor\":0}},\"normalTexture\":{{\"index\":1}},\"occlusionTexture\":{{\"index\":2}},\"emissiveTexture\":{{\"index\":3}},\"emissiveFactor\":[1,1,1],\"extensions\":{{\"KHR_materials_unlit\":{{}}}}}}" };
			byte[] Picture(string options) {
				using var stage = new Stage(material, new[] { Base, Flat, White, Black }, $"load({options}); s:ObjSetLit(put(0, 0, 3), false)");
				return stage.Picture();
			}
			var plain = Picture("{maps = false}"); var maps = Picture("");
			Assert.True(plain.Where((_, i) => i % 4 == 1).Count(v => v > 100) > 500, "nothing is drawn");
			int apart = Apart(plain, maps, 2);
			Assert.True(apart == 0, $"{apart} values are more than 2 apart");
		}

		public static void CopiesAndSinglesMatch() {
			string[] material = { $"{{\"pbrMetallicRoughness\":{{{BASE},\"metallicRoughnessTexture\":{{\"index\":1}}}},\"normalTexture\":{{\"index\":1}}}}" };
			(byte[], int) Picture(bool join) {
				using var stage = new Stage(material, new[] { Base, Bumps }, $"s:SetInstanceProps({(join ? "true" : "false")}); load(); for i = 0, 29 do put((i % 6 - 2.5) * 2.2, (i // 6 - 2) * 2.2, 9 + i % 3 * .1) end");
				return (stage.Picture(), stage.Counter("matDraws"));
			}
			var (alone, many) = Picture(false); var (joined, few) = Picture(true);
			Assert.Equal(30, many);
			Assert.True(few <= 6, $"{few} draws for 30 copies");
			Assert.Equal(0, Apart(alone, joined, 1));
		}
	}
}
