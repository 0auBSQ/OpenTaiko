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
	// Warm(list) and particle gain on real GL, through Lua
	internal static partial class GlWarmChecks {
		private const int Size = 64;

		// one of each kind of object; ids go into `ids`
		private const string Tools = """
			local function pixels(n, f) local p = {} for i = 0, n * n - 1 do p[i + 1] = f(i % n, i // n) end return p end
			function new()
				local s = SCENE3D:CreateScene(64, 64)
				s:SetCameraPosition(0, 0, 0); s:SetCameraAngles(0, 0); s:SetCameraFov(90)
				return s
			end
			function fill(s)
				s:RegisterTexture(1, pixels(16, function(x, y) return x * 16 * 65536 + y * 16 * 256 + 90 end), 16, 16)
				s:RegisterTexture(2, pixels(16, function(x, y) return 0x8080FF - (x % 2) * 0x100000 end), 16, 16)
				s:RegisterTexture(3, pixels(16, function(x, y) return (x + y) % 2 == 0 and 0xC04020 or 0x20C040 end), 16, 16)
				s:SetTextureNormalMap(1, 2)
				local p = {} for i = 1, 64 do p[i] = 0xFF000000 + i * 3 * 65536 + 0x80 end s:SetSpriteRGBA(1, p, 8, 8)
				ids = {}
				local function add(o) ids[#ids + 1] = o; return o end
				local wall = add(s:NewObject())   -- merged
				s:ObjAddQuadTex(wall, -4, -4, 6, -4, 4, 6, 0, 4, 6, 0, -4, 6, 1, 2, 2, 1)
				local tinted = add(s:NewObject())
				s:ObjAddQuadTex(tinted, 0, -4, 6, 0, 4, 6, 4, 4, 6, 4, -4, 6, 3, 1, 1, 1); s:ObjSetTint(tinted, .5, 1, 1)
				local person = add(s:NewObject()); s:ObjAddSprite(person, 1, -2, 4, 1, 2, 1, 1, 1)
				local ring = add(s:NewObject())
				mesh = s:CreateMesh{ attributes = { "position", "uv" }, count = 3, texture = 3 }
				mesh:SetVertices(string.pack("<fffffffffffffff", -2,-2,3,0,0, -1,1,3,0,1, 0,-2,3,1,0))
				s:ObjSetMesh(ring, mesh)
			end
			function list() local l = { {texture = 1}, {mesh = mesh} } for _, o in ipairs(ids) do l[#l + 1] = {object = o} end return l end
			function draw(s) s:FillRect(0, 0, 64, 64, 40, 60, 90, 255); s:Render(); s:Upload() end
			""";

		private sealed class Stage : IDisposable {
			internal readonly string Dir = Directory.CreateTempSubdirectory("warm-").FullName;
			private readonly Lua _lua = new();
			private readonly HashSet<Lua3DScene> _scenes = new();
			internal Stage(string script) {
				if (Game.ViewPortSize.X == 0) { Game.Camera = Matrix4X4<float>.Identity; Game.ViewPortSize = new(1280, 720); }
				Game.Gl.Enable(EnableCap.Blend);
				BlendHelper.SetBlend(BlendType.Normal);
				CTexture.Init();
				_lua.State.Encoding = System.Text.Encoding.Latin1;   // vertices are byte strings
				var models = new LuaModelFunc(Dir);
				_lua["SCENE3D"] = new Lua3DSceneFunc(_scenes, Dir) { Models = models };
				_lua["MODEL"] = models;
				_lua.DoString(Tools, "tools");
				Do("s = new(); " + script);
			}
			internal void Do(string script) { _lua.DoString(script, "check"); Assert.Equal(GLEnum.NoError, Game.Gl.GetError()); }
			internal object Get(string value) => _lua.DoString("return " + value)[0];
			internal string Error(string script) { try { _lua.DoString(script, "check"); return ""; } catch (NLua.Exceptions.LuaException e) { return (e.InnerException ?? e).Message; } }
			internal Lua3DScene Scene => (Lua3DScene)_lua["s"];
			internal int Counter(string name) => Regex.Match(Scene.GetRenderCounters(), $@"\b{name}=(\d+)") is { Success: true } m ? int.Parse(m.Groups[1].Value) : -1;
			internal List<double> Finish() {
				var seen = new List<double>();
				for (int i = 0; i < 3000; i++) {
					seen.Add(Scene.WarmProgress());
					if (seen[^1] >= 1) return seen;
					Thread.Sleep(5);
				}
				throw new Xunit.Sdk.XunitException($"still at {seen[^1]}: {string.Join(", ", Scene._warmItems.Where(i => !i.Done).Select(i => $"{i.Kind} {i.Id} {i.File}"))}");
			}
			internal unsafe byte[] Picture() {
				Do("draw(s)");
				var gl = Game.Gl; var px = new byte[Size * Size * 4];
				uint fbo = gl.GenFramebuffer();
				gl.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
				gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, Scene._canvas.Pointer, 0);
				fixed (byte* p = px) gl.ReadPixels(0, 0, Size, Size, PixelFormat.Rgba, PixelType.UnsignedByte, p);
				gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
				gl.DeleteFramebuffer(fbo);
				return px;
			}
			internal string Model(string name) {
				var bin = new MemoryStream();
				var w = new BinaryWriter(bin);
				foreach (float v in new float[] { -1, -1, 0, 0, 1, 0, 1, -1, 0, 0, 1, .5f, 0, 1, 1 }) w.Write(v);
				foreach (ushort v in new ushort[] { 0, 1, 2, 0 }) w.Write(v);
				using var bmp = new SkiaSharp.SKBitmap(16, 16);
				for (int y = 0; y < 16; y++) for (int x = 0; x < 16; x++) bmp.SetPixel(x, y, new((byte)(x * 16), (byte)(y * 16), 128));
				using var png = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
				string Uri(string type, byte[] data) => $"data:{type};base64,{Convert.ToBase64String(data)}";
				File.WriteAllText(Path.Combine(Dir, name), $$"""
					{"asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[0]}],"nodes":[{"mesh":0}],
					"buffers":[{"byteLength":68,"uri":"{{Uri("application/octet-stream", bin.ToArray())}}"}],
					"bufferViews":[{"buffer":0,"byteOffset":0,"byteLength":36},{"buffer":0,"byteOffset":36,"byteLength":24},{"buffer":0,"byteOffset":60,"byteLength":6}],
					"accessors":[{"bufferView":0,"componentType":5126,"count":3,"type":"VEC3"},{"bufferView":1,"componentType":5126,"count":3,"type":"VEC2"},{"bufferView":2,"componentType":5123,"count":3,"type":"SCALAR"}],
					"images":[{"uri":"{{Uri("image/png", png.ToArray())}}"}],"textures":[{"source":0}],
					"materials":[{"pbrMetallicRoughness":{"baseColorTexture":{"index":0} } }],
					"meshes":[{"primitives":[{"attributes":{"POSITION":0,"TEXCOORD_0":1},"indices":2,"material":0}]}]}
					""");
				return name;
			}
			public void Dispose() { foreach (var s in _scenes.ToList()) s.Dispose(); _lua.Dispose(); GltfModel.PurgeFileCache(); Directory.Delete(Dir, true); Assert.Equal(GLEnum.NoError, Game.Gl.GetError()); }
		}

		// maps, layers and programs of a model with materials, before its first Pose
		public static void MappedModels() {
			using var t = new Stage("fill(s); s:SetLighting(true); s:SetSun(0, .6, -.8, .5, .5, .5); s:SetShadows(true); s:SetToneMap{curve = 'neutral', hdr = true}");
			MappedModel.Write(Path.Combine(t.Dir, "maps.gltf"), new[] {
				"{\"pbrMetallicRoughness\":{\"baseColorTexture\":{\"index\":0},\"metallicRoughnessTexture\":{\"index\":2}},\"normalTexture\":{\"index\":1},\"emissiveTexture\":{\"index\":0},\"emissiveFactor\":[1,1,1]}",
				"{\"pbrMetallicRoughness\":{\"baseColorTexture\":{\"index\":0}},\"extensions\":{\"KHR_materials_clearcoat\":{\"clearcoatFactor\":1,\"clearcoatTexture\":{\"index\":2}}}}",
			}, new[] { MappedModel.Plain(200, 100, 50), MappedModel.Plain(128, 128, 255), MappedModel.Plain(255, 200, 100) });
			t.Do("s:SetEnvironment{from = 'gradient', horizon = {.5, .5, .5}}; draw(s); s:Warm{ {model = 'maps.gltf'} }");
			t.Finish();
			t.Do("m = MODEL:Load('maps.gltf'); m:Register(s); o = s:NewObject(); m:Pose(s, o, -1, 0, 0, 0, 4, 0, 1); s:Warm(list())");
			t.Finish();
			t.Do("draw(s)");
			NothingNew(t, "model with maps", 4400);   // blocks of the pass and of two materials
			Assert.Equal(2, t.Counter("matDraws"));
			t.Do("s:DeleteObject(o); m:Unregister(s); draw(s)");
			Assert.Equal((0, 0), (t.Scene._liveLooks, t.Scene._modelLooks.Count));
		}

		private static void NothingNew(Stage t, string when, int numbers = 0) {
			Assert.True(t.Counter("programCompiles") == 0, $"{when}: {t.Counter("programCompiles")} programs built");
			Assert.True(t.Counter("lateUploads") == 0, $"{when}: {t.Counter("lateUploads")} items sent");
			Assert.True(t.Counter("textureBytes") == 0, $"{when}: {t.Counter("textureBytes")} bytes of textures sent");
			Assert.True(t.Counter("retainedBytes") <= numbers, $"{when}: {t.Counter("retainedBytes")} bytes of geometry sent");
		}

		public static void List() {
			using (var t = new Stage("fill(s); s:Warm(list())")) {
				t.Finish();
				t.Do("draw(s)");
				NothingNew(t, "objects");
			}
			using (var t = new Stage("")) {
				t.Model("tri.gltf");
				t.Do("s:Warm{ {model = 'tri.gltf'}, {model = 'tri.gltf', options = {smooth = true}}, {model = 'nothere.glb'}, {model = 'text.txt'} }");
				t.Finish();
				Assert.True((bool)t.Get("MODEL:IsReady('tri.gltf')"));
				// the script's own Register sends nothing again
				t.Do("m = MODEL:Load('tri.gltf'); m:Register(s); o = s:NewObject(); m:Pose(s, o, -1, 0, 0, 0, 4, 0, 1); s:Warm{ {object = o} }");
				t.Finish();
				t.Do("draw(s)");
				NothingNew(t, "model");
				// a second one finds the same pixels
				int Revisions() => t.Scene._tex.Values.Sum(e => e.Rev);
				int before = Revisions();
				t.Do("m:Register(s)");
				Assert.Equal(before, Revisions());
				// a file read again since has new ones
				t.Do("MODEL:Evict('tri.gltf', {smooth = true}); m = MODEL:Load('tri.gltf', {smooth = true})");
				before = Revisions();
				t.Do("m:Register(s)");
				Assert.True(Revisions() > before);
			}
		}

		public static void Progress() {
			using var t = new Stage("fill(s); for i = 10, 29 do s:RegisterTexture(i, { i, i * 9, i * 99, i * 999 }, 2, 2) end");
			Assert.Equal(1.0, t.Scene.WarmProgress());   // nothing asked for
			t.Do("s:Warm()"); t.Finish();   // items wait for the shaders without parallel compile
			t.Do("local l = {} for i = 10, 29 do l[#l + 1] = { texture = i } end left = s:Warm(l); again = s:Warm(l)");
			Assert.Equal(16L, Convert.ToInt64(t.Get("left")));   // 4 per call
			Assert.Equal(12L, Convert.ToInt64(t.Get("again")));
			var seen = t.Finish();
			Assert.Equal(seen.Order(), seen);
			Assert.InRange(seen.Count, 3, 3000);
			// a large one goes alone
			t.Do("p = {} for i = 1, 1448 * 1200 do p[i] = i end s:RegisterTexture(40, p, 1448, 1200); s:RegisterTexture(41, p, 1448, 1200)");
			t.Do("left = s:Warm{ {texture = 40}, {texture = 41}, {texture = 1} }");
			Assert.Equal(2L, Convert.ToInt64(t.Get("left")));
			t.Finish();
			// filled and listed again while the list is open
			t.Do("s:RegisterTexture(42, p, 1448, 1200); s:RegisterTexture(43, p, 1448, 1200); o = s:NewObject(); draw(s); s:Warm{ {object = o}, {texture = 42}, {texture = 43} }");
			t.Do("s:RegisterTexture(44, { 1, 2, 3, 4 }, 2, 2); s:ObjAddQuadTex(o, -1, -1, 2, -1, 1, 2, 1, 1, 2, 1, -1, 2, 44, 1, 1, 1); s:Warm{ {object = o} }");
			t.Finish();
			t.Do("draw(s)");
			NothingNew(t, "listed again");
			// ids nobody knows, a mesh without vertices
			t.Do("left = s:Warm{ {texture = 777}, {object = 777}, {mesh = s:CreateMesh{ attributes = { 'position' }, count = 3 }} }");
			Assert.Equal(0L, Convert.ToInt64(t.Get("left")));
			// other renderers have nothing to send
			t.Do("s:SetMode('raster_cpu'); left = s:Warm{ {texture = 1} }");
			Assert.Equal(0L, Convert.ToInt64(t.Get("left")));
			Assert.Equal(1.0, t.Scene.WarmProgress());
		}

		public static void Late() {
			// maps of a material, and the faces of its environment
			using (var m = new Stage("fill(s); s:SetLighting(true); s:SetSun(.4, .8, -.4, .9, .8, .7); s:SetShadows(true)")) {
				m.Do("for i = 20, 25 do s:RegisterTexture(i, { i, i * 9, i * 99, i * 999 }, 2, 2) end shiny = s:NewObject(); s:ObjAddQuadTex(shiny, -1, -1, 2, -1, 1, 2, 1, 1, 2, 1, -1, 2, 25, 1, 1, 1)");
				m.Do("s:ObjSetMaterial(shiny, s:CreateMaterial{ colorMap = 20, normalMap = 21, ormMap = 22, emissive = { 1, 1, 1 }, emissiveMap = 23, detailMap = 24 }); s:SetEnvironment{ from = 'scene', refresh = .001 }");
				m.Do("s:Warm(); local l = list(); l[#l + 1] = {object = shiny}; s:Warm(l)"); m.Finish();
				for (int i = 0; i < 80; i++) {
					m.Do("draw(s)");
					Assert.Equal((i, 0, 0), (i, m.Counter("programCompiles"), m.Counter("lateUploads")));
				}
			}
			using var t = new Stage("fill(s); draw(s)");
			Assert.Equal(-1, t.Counter("lateUploads"));
			t.Do("s:Warm(list())"); t.Finish();
			t.Do("draw(s)");
			Assert.Equal(0, t.Counter("lateUploads"));
			t.Do("s:RegisterTexture(9, { 1, 2, 3, 4 }, 2, 2); late = s:NewObject(); s:ObjAddQuadTex(late, -1, -1, 2, -1, 1, 2, 1, 1, 2, 1, -1, 2, 9, 1, 1, 1); s:ObjSetTint(late, 1, .5, 1); draw(s)");
			Assert.Equal(2, t.Counter("lateUploads"));   // texture and geometry
			t.Do("draw(s)");
			Assert.Equal(0, t.Counter("lateUploads"));
			// a mesh loaded ahead waits for its object
			t.Do("s:DeleteObject(ids[4]); for i = 1, 260 do s:Render() end; o = s:NewObject(); s:ObjSetMesh(o, mesh); draw(s)");
			Assert.Equal(0, t.Counter("retainedBytes"));
			// an object built over several steps between two frames still merges
			t.Do("for i = 1, 4 do s:ObjAddQuadTex(ids[1], -4, -4, 6 + i, -4, 4, 6 + i, 0, 4, 6 + i, 0, -4, 6 + i, 1, 1, 1, 1); s:Warm{ {object = ids[1]} } end");
			Assert.False(t.Scene._objects[Convert.ToInt32(t.Get("ids[1]"))].GeomBusy);
		}

		public static void Picture() {
			byte[] Draw(bool warm) {
				using var t = new Stage("fill(s); s:SetLighting(true); s:SetAmbient(.4, .4, .5); s:SetSun(.4, .8, -.4, .9, .8, .7)");
				if (warm) { t.Do("s:Warm(list())"); t.Finish(); }
				return t.Picture();
			}
			Assert.Equal(Draw(false), Draw(true));
			// between a frame and the 2D drawn over it
			byte[] Over(string warm) {
				using var t = new Stage("fill(s)");
				t.Do($"s:Render(); s:FillRect(0, 0, 20, 20, 255, 0, 0, 255); {warm}; s:FillRect(30, 30, 20, 20, 0, 255, 0, 255); s:Upload()");
				return t.Picture();
			}
			Assert.Equal(Over(""), Over("s:Warm(list())"));
		}

		public static void Arguments() {
			using var t = new Stage("fill(s); other = new()");
			foreach (var (call, text) in new[] {
				("s:Warm(5)", "a list of items"), ("s:Warm{ texture = 1 }", "a list of items"), ("s:Warm{ 5 }", "item 1 is not a table"),
				("s:Warm{ {texture = 1}, {} }", "item 2 needs one of"), ("s:Warm{ {texture = 1, object = 1} }", "needs one of"),
				("s:Warm{ {tex = 1} }", "unknown key 'tex'"), ("s:Warm{ {texture = 'a'} }", "'texture' must be a number"),
				("s:Warm{ {model = 'a.glb', options = {nope = 1}} }", "unknown option 'nope'"), ("s:Warm{ {texture = 1, options = {}} }", "options belong to a model"),
				("s:Warm{ {mesh = 1} }", "must be a mesh"), ("other:Warm{ {mesh = mesh} }", "another scene"), ("s:Warm{ {bake = 1} }", "must be a bake of this scene"),
				("s:PsSetGain(0, 0/0)", "not a number"),
			}) Assert.Contains(text, t.Error(call));
			Assert.Empty(t.Scene._warmItems);   // a wrong list adds nothing
			t.Do("s:Warm(nil); s:Warm{}; s:PsSetGain(99, 2); s:Dispose()");
			Assert.Equal(0, t.Scene.Warm());
			Assert.Equal(1.0, t.Scene.WarmProgress());
		}

		public static void ParticleGain() {
			const string dot = "ps = s:NewParticleSystem(); s:PsEmit(ps, 0, 0, 4, 0, 0, 0, 100, 100, 100, 1, 20, 20, 9, 0, 0, {0}); ";
			int Middle(string script) { using var t = new Stage(script); return t.Picture()[(Size / 2 * Size + Size / 2) * 4]; }
			static double Linear(double c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
			static double Display(double c) => 255 * (c <= 0.0031308 ? c * 12.92 : 1.055 * Math.Pow(c, 1 / 2.4) - 0.055);
			string alpha = dot.Replace("{0}", "0"), add = dot.Replace("{0}", "1");
			// without a tone curve nothing changes
			Assert.Equal(Middle(alpha), Middle(alpha + "s:PsSetGain(ps, 3)"));
			if (!GraphicsInfo.HalfFloatTargets) return;
			const string hdr = "s:SetToneMap{ hdr = true }; ";
			Assert.InRange(Middle(hdr + alpha + "s:PsSetGain(ps, 3)"), Display(3 * Linear(100 / 255.0)) - 3, Display(3 * Linear(100 / 255.0)) + 3);
			Assert.InRange(Middle(hdr + alpha + "s:PsSetGain(ps, 0)"), 0, 1);
			Assert.Equal(Middle(hdr + alpha), Middle(hdr + alpha + "s:PsSetGain(ps, 1)"));
			double sum = Display(Linear(40 / 255.0) + 3 * Linear(100 / 255.0));
			Assert.InRange(Middle(hdr + add + "s:PsSetGain(ps, 3)"), sum - 3, sum + 3);
			// each system its own
			using var two = new Stage(hdr + "a, b = s:NewParticleSystem(), s:NewParticleSystem(); s:PsEmit(a, -2, 0, 4, 0, 0, 0, 100, 100, 100, 1, 3, 3, 9, 0, 0, 0); s:PsEmit(b, 2, 0, 4, 0, 0, 0, 100, 100, 100, 1, 3, 3, 9, 0, 0, 0); s:PsSetGain(b, 3)");
			var px = two.Picture();
			int left = px[(Size / 2 * Size + Size / 4) * 4], right = px[(Size / 2 * Size + Size * 3 / 4) * 4];
			Assert.InRange(left, 97, 103);
			Assert.InRange(right, Display(3 * Linear(100 / 255.0)) - 3, Display(3 * Linear(100 / 255.0)) + 3);
		}
	}
}
