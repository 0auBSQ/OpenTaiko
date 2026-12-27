using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using FDK;
using NLua;
using OpenTaiko;
using Silk.NET.OpenGLES;
using Xunit;

namespace OpenTaikoTests.Gl {
	// materials on real GL, scenes built through Lua
	internal static partial class GlMaterialChecks {
		private const int W = 192, H = 128;
		private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

		private const string Tools = """
			local function tex(s, id, f) local p = {} for y = 0, 15 do for x = 0, 15 do p[#p + 1] = f(x, y) end end s:RegisterTexture(id, p, 16, 16) end
			function new()
				local s = SCENE3D:CreateScene(192, 128)
				tex(s, 1, function() return 0xFFFFFF end)
				tex(s, 2, function(x, y) return (x // 4 + y // 4) % 2 == 0 and 0xE0B040 or -1 end)
				tex(s, 3, function(x, y) return 0x8080FF + ((x * 7 + y * 3) % 40 - 20) * 65536 end)
				tex(s, 4, function(x, y) return 0xC0C0C0 + (x + y) % 8 * 0x040404 end)
				s:SetLighting(true); s:SetAmbient(.38, .4, .45); s:SetSun(0, 1, 0, .5, .5, .5)
				s:SetCameraPosition(0, 0, 0); s:SetCameraAngles(0, 0); s:SetCameraFov(90)
				return s
			end
			function card(s, x0, y0, x1, y1, z, t)
				local id = s:NewObject()
				s:ObjAddQuadTex(id, x0, y0, z, x0, y1, z, x1, y1, z, x1, y0, z, t or 1, 1, 1, 1)
				return id
			end
			function floor(s, y, t)
				local id = s:NewObject()
				s:ObjAddQuadTex(id, -9, y, -9, -9, y, 9, 9, y, 9, 9, y, -9, t or 1, 1, 1, 1)
				return id
			end
			-- unit sphere with every attribute; r, g, b, a: vertex colour
			function ball(s, t, r, g, b, a)
				local n, m, v, ix = 24, 12, {}, {}
				for i = 0, n do for j = 0, m do
					local p, q = i / n * 2 * math.pi, j / m * math.pi
					local x, y, z = math.sin(q) * math.cos(p), math.cos(q), math.sin(q) * math.sin(p)
					v[#v + 1] = string.pack("<ffffffffffffffBBBB", x, y, z, x, y, z, -math.sin(p), 0, math.cos(p), 1, i / n * 2, j / m, i / n, j / m, r or 255, g or 255, b or 255, a or 255)
					if i < n and j < m then
						local k = i * (m + 1) + j
						ix[#ix + 1] = string.pack("<I4I4I4I4I4I4", k, k + m + 1, k + 1, k + m + 1, k + m + 2, k + 1)
					end
				end end
				local mesh = s:CreateMesh { attributes = { "position", "normal", "tangent", "uv", "uv2", "color" }, count = (n + 1) * (m + 1), texture = t or 1 }
				mesh:SetVertices(table.concat(v)); mesh:SetIndices(table.concat(ix))
				return mesh
			end
			function put(s, mesh, x, y, z, k)
				local id = s:NewObject()
				k = k or 1
				s:ObjSetMesh(id, mesh); s:ObjSetTransform16(id, k, 0, 0, x, 0, k, 0, y, 0, 0, k, z, 0, 0, 0, 1)
				return id
			end
			function draw(s, n) for _ = 1, n or 1 do s:SetTime(1); s:FillRect(0, 0, s.Width, s.Height, 40, 60, 90, 255); s:Render(); s:Upload() end end
			""";

		private sealed class Stage : IDisposable {
			private readonly Lua _lua = new();
			private readonly HashSet<Lua3DScene> _scenes = new();
			internal Stage(string script) {
				_lua.State.Encoding = System.Text.Encoding.UTF8;
				_lua["SCENE3D"] = new Lua3DSceneFunc(_scenes);
				_lua.DoString(Tools, "tools");
				Do(script);
			}
			internal Lua3DScene Scene => (Lua3DScene)_lua["s"];
			internal void Do(string script) { _lua.DoString(script, "check"); NoError(); }
			internal byte[] Picture(int frames = 4) {
				Do($"draw(s, {frames})");
				if (HdrChecks.Stage.Builds(Scene)) {
					for (int i = 0; i < 6000 && HdrChecks.Stage.Builds(Scene); i++) { Thread.Sleep(5); Do("draw(s, 1)"); }
					Do($"draw(s, {frames})");
				}
				Assert.Equal("raster", Scene.GetMode());
				Assert.Equal("", ((GpuRasterizer)Renderer(Scene)).LastShaderError);
				var px = Read(Scene); NoError();
				return px;
			}
			// until the programs are built others stand in
			internal Stage Ready() {
				for (int i = 0; i < 4000 && Scene.Warm() > 0; i++) Thread.Sleep(5);
				Assert.Equal(0, Scene.Warm()); NoError();
				return this;
			}
			internal int Counter(string name) => Regex.Match(Scene.GetRenderCounters(), $@"\b{name}=(\d+)") is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0;
			public void Dispose() { foreach (var s in _scenes.ToList()) s.Dispose(); _lua.Dispose(); NoError(); }
		}
		private static void NoError() => Assert.Equal(GLEnum.NoError, Game.Gl.GetError());
		private static object Renderer(Lua3DScene s) => typeof(Lua3DScene).GetField("_gpuRasterizer", Any)!.GetValue(s)!;
		private static object Part(Lua3DScene s, string name) => typeof(GpuRasterizer).GetField(name, Any)!.GetValue(Renderer(s))!;
		private static int Held(Lua3DScene s, string name) => ((ICollection)Part(s, name)).Count;

		private static unsafe byte[] Read(Lua3DScene scene) {
			var gl = Game.Gl; int w = scene._canvas._w, h = scene._canvas._h;
			var px = new byte[w * h * 4];
			uint fbo = gl.GenFramebuffer();
			gl.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
			gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, scene._canvas.Pointer, 0);
			fixed (byte* p = px) gl.ReadPixels(0, 0, (uint)w, (uint)h, PixelFormat.Rgba, PixelType.UnsignedByte, p);
			gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
			gl.DeleteFramebuffer(fbo);
			return px;
		}
		// x and y as shares of the picture
		private static int[] At(byte[] px, double x, double y = .5) { int k = ((int)(y * H) * W + (int)(x * W)) * 4; return new int[] { px[k], px[k + 1], px[k + 2] }; }
		private static int Count(byte[] px, Func<int, int, int, bool> which) { int n = 0; for (int i = 0; i < px.Length; i += 4) if (which(px[i], px[i + 1], px[i + 2])) n++; return n; }
		private static int Darker(byte[] a, byte[] b, int by) { int n = 0; for (int i = 0; i < a.Length; i += 4) if (b[i] - a[i] > by) n++; return n; }
		private static void Same(byte[] a, byte[] b, int by, int pixels, string what) {
			int n = 0, most = 0;
			for (int i = 0; i < a.Length; i++) { int d = Math.Abs(a[i] - b[i]); most = Math.Max(most, d); if (d > by) n++; }
			Assert.True(n <= pixels, $"{what}: {n} values are more than {by} apart, the largest step is {most}");
		}

		// ── light ──
		public static void BesideOldObjects() {
			using var stage = new Stage("s = new(); card(s, -4, -2, 0, 2, 4); s:ObjSetMaterial(card(s, 0, -2, 4, 2, 4), s:CreateMaterial { specular = 0 })");
			void Compare(double nl, int by, string what) {
				stage.Do(FormattableString.Invariant($"s:SetSun(0, {Math.Sqrt(1 - nl * nl)}, {-nl}, .5, .5, .5)"));
				var px = stage.Picture();
				var old = At(px, .3); var now = At(px, .7);
				for (int k = 0; k < 3; k++) Assert.True(Math.Abs(old[k] - now[k]) <= by, $"{what}, N.L {nl}: {string.Join('/', old)} without, {string.Join('/', now)} with a material");
				Assert.True(now[0] > 60, "the material is not drawn");
			}
			Compare(0, 1, "display light"); Compare(.75, 2, "display light");
			if (typeof(Lua3DScene).GetMethod("SetLinearLight") == null) return;
			stage.Do("s:SetLinearLight(true)");
			foreach (double nl in new[] { 0, .25, .5, .75, 1 }) Compare(nl, 1, "linear light");
		}

		private const string All = """
			local keys = {
				{}, { specular = 0 }, { model = "unlit" }, { roughness = 0 }, { roughness = 0, metalness = 1 }, { roughness = 1, metalness = 1 }, { normalMap = 3, normalScale = -4 }, { ormMap = 4 },
				{ clearcoat = 1, clearcoatNormalMap = 3 }, { model = "cloth" }, { anisotropy = 1, roughness = 0 }, { iridescence = 1, roughness = 0 }, { model = "foliage" }, { model = "skin" }, { heightMap = 4, heightScale = .2, normalMap = 3 }, { detailMap = 4, detailNormalMap = 3 },
				{ colorMap = 2 }, { alphaMode = "blend", opacity = .5 }, { alphaMode = "dither", opacity = .5 }, { transmission = 1 }, { emissive = { 1, 1, 1 }, emissiveStrength = 10000 }, { vertexColor = "color" }, { ior = 1 }, { ior = 3, specularColor = { 1, .5, 0 } },
			}
			local mesh = ball(s)
			for i, k in ipairs(keys) do s:ObjSetMaterial(put(s, mesh, ((i - 1) % 8 - 3.5) * 1.4, 2 - (i - 1) // 8 * 2, 6, .66), s:CreateMaterial(k)) end
			""";
		public static void NoBrokenPixels() {
			// a curve that shows a value that is no number as magenta
			const string finder = "s:SetToneMap{curve = 'custom', source = 'vec3 toneCurve(vec3 c){ return any(isnan(c)) || any(isinf(c)) ? vec3(1.,0.,1.) : c / (1. + c); }'}";
			foreach (string sun in new[] { "0, .6, -.8", "0, 0, 1", "0, 1, 0" }) foreach (string curve in new[] { "", finder }) {
				using var stage = new Stage($"s = new(); s:SetSun({sun}, .5, .5, .5); s:AddLightRanged(0, 0, 4, .5, .4, .3, 1, 6)\n{All}\n{curve}");
				var px = stage.Picture();
				string what = $"sun {sun}{(curve == "" ? "" : ", custom curve")}";
				Assert.True(Count(px, (r, g, b) => r == 255 && g == 0 && b == 255) == 0, $"{what}: a value is no number");
				Assert.True(Count(px, (r, g, b) => r + g + b == 0) == 0, $"{what}: a pixel is black");
				Assert.True(stage.Counter("matDraws") >= 24, $"{what}: {stage.Counter("matDraws")} material draws");
			}
		}

		// ── cost ──
		public static void NothingWithoutMaterials() {
			using var stage = new Stage("s = new(); card(s, -4, -2, 0, 2, 4, 2); put(s, ball(s), 2, 0, 4); floor(s, -2); s:SetShadows(true)");
			stage.Picture();
			void Nothing(bool unused = false) {
				foreach (string name in new[] { "_viewBlock", "_lightBlock", "_reflectionLut", "_whiteTex", "_flatTex" }) Assert.True((uint)Part(stage.Scene, name) == 0, name + " was made");
				if (!unused) Assert.True(Held(stage.Scene, "_lookPrograms") == 0, "_lookPrograms is in use");
				foreach (string name in new[] { "_lookData", "_layerArrays" }) Assert.True(Held(stage.Scene, name) == 0, name + " is in use");
				Assert.Null(typeof(GpuRasterizer).GetField("_lookDepth", Any)!.GetValue(Renderer(stage.Scene)));
				Assert.DoesNotContain("matDraws", stage.Scene.GetRenderCounters());
			}
			Nothing();
			// a material nobody shows: its program is built ahead
			stage.Do("m = s:CreateMaterial { normalMap = 3 }");
			stage.Picture();
			Nothing(true);
		}

		public static void EqualMaterialsShareAProgram() {
			using var stage = new Stage("""
				s = new(); mats = {}
				local mesh = ball(s)
				for i = 0, 99 do
					mats[i] = s:CreateMaterial { color = { i / 100, .5, 1 - i / 100 }, roughness = .2 + i / 200 }
					s:ObjSetMaterial(put(s, mesh, (i % 10 - 4.5) * 1.1, (i // 10 - 4.5) * .8, 6, .4), mats[i])
				end
				""");
			var before = stage.Picture();
			Assert.Equal(100, stage.Counter("matDraws"));
			Assert.Equal(1, stage.Counter("matProgs"));
			for (int round = 0; round < 10; round++) {
				stage.Do($"for i = 0, 99 do mats[i]:Set('color', {{ {round} / 10, i / 100, .5 }}) end draw(s)");
				Assert.Equal(0, stage.Counter("programCompiles"));
			}
			Assert.Equal(1, stage.Counter("matProgs"));
			Assert.True(Darker(before, stage.Picture(), 30) + Darker(stage.Picture(), before, 30) > 200, "the new colours do not show");
		}

		public static void DisposeFreesAll() {
			var gl = Game.Gl;
			using var stage = new Stage("""
				s = new(); mats = {}
				local mesh = ball(s)
				for i = 1, 3 do mats[i] = s:CreateMaterial { colorMap = 4, detailMap = 4, detailNormalMap = 3, normalMap = 3 }; s:ObjSetMaterial(put(s, mesh, i * 2 - 4, 0, 5), mats[i]) end
				""");
			stage.Picture();
			var s = stage.Scene;
			Assert.Equal(3, Held(s, "_lookData"));
			Assert.Equal(1, Held(s, "_layerArrays"));
			stage.Do("mats[1]:Dispose()"); stage.Picture();
			Assert.Equal((2, 1), (Held(s, "_lookData"), Held(s, "_layerArrays")));
			stage.Do("mats[2]:Dispose(); mats[2]:Dispose(); mats[3]:Dispose()"); stage.Picture();
			Assert.Equal((0, 0), (Held(s, "_lookData"), Held(s, "_layerArrays")));
			Assert.Equal(0, stage.Counter("matDraws"));   // the objects are drawn without one
			stage.Do("m = s:CreateMaterial { detailMap = 4 }; s:ObjSetMaterial(put(s, ball(s), 0, 0, 4), m)"); stage.Picture();
			var buffers = new[] { "_viewBlock", "_lightBlock" }.Select(n => (uint)Part(s, n)).ToArray();
			uint table = (uint)Part(s, "_reflectionLut");
			Assert.True(buffers.All(gl.IsBuffer) && gl.IsTexture(table));
			s.Dispose();
			Assert.True(!buffers.Any(gl.IsBuffer) && !gl.IsTexture(table), "something is left after the scene");
			NoError();
		}
		public static void PartsAfterDispose() {
			using var stage = new Stage("s = new(); o = put(s, ball(s), 0, 0, 4); m = s:CreateMaterial {}; s:ObjSetMaterial(o, m, 0)");
			stage.Picture();
			var o = stage.Scene._objects.Values.Single();
			Assert.True(o.HasLook);
			stage.Do("m:Dispose()"); stage.Picture();
			Assert.True(o.PartLooks == null && !o.HasLook, "the object still counts as one with a material");
		}

		// a scene with hooks keeps solid parts in the palette
		public static void SolidPartsWithHooks() {
			byte[] Picture(string more) {
				using var stage = new Stage("s = new(); o = put(s, ball(s, 1, 32, 96, 224), 0, 0, 3); s:ObjSetMaterial(o, s:CreateMaterial { specular = 0, colorMap = 2 })");
				ref var part = ref stage.Scene._objects.Values.Single().Mesh!.Parts[0];
				part.Solid = true; part.Rgb = 0x2060E0;
				stage.Do(more);
				return stage.Picture();
			}
			var plain = Picture(""); var hooked = Picture("s:SetStyleHook('world', 'Finish', 'col *= 1.;')");
			var middle = At(plain, .5);
			Assert.True(middle[2] > middle[0] + 60, $"the colour is {string.Join('/', middle)}");
			Same(plain, hooked, 1, 0, "with a hook");
		}

		// nothing else in the scene. ambient alone: every loss of light shows against the background
		public static void NothingButMaterials() {
			using var stage = new Stage("""
				s = new(); s:SetAmbient(.5, .5, .5); s:SetSun(0, 1, 0, 0, 0, 0)
				local mesh = ball(s)
				for i = 0, 7 do s:ObjSetMaterial(put(s, mesh, (i % 4 - 1.5) * 1.6, 1 - i // 4 * 2, 4, .7), s:CreateMaterial { roughness = i % 4 / 3, metalness = i // 4 }) end
				function draw(s, n) for _ = 1, n do s:FillRect(0, 0, s.Width, s.Height, 128, 128, 128, 255); s:Render(); s:Upload() end end
				""");
			var px = stage.Picture();
			Assert.Equal(8, stage.Counter("matDraws"));
			int off = Count(px, (r, g, b) => Math.Max(Math.Abs(r - 128), Math.Max(Math.Abs(g - 128), Math.Abs(b - 128))) > 5);
			Assert.True(off == 0, $"{off} pixels are not grey, the middle of a ball is {string.Join('/', At(px, .4, .25))}");
			Assert.True(Count(px, (r, g, b) => r != 128) > 0, "no ball shows");
		}

		// maps whose pixels are on the card only
		public static void MapsWithoutPixels() {
			using var stage = new Stage($$"""
				s = new(); {{Above}}; s:SetShadows(true); s:SetGpuOnlyPixels(64)
				floor(s, 0); s:ObjSetMaterial(put(s, ball(s), 0, 2, 0), s:CreateMaterial { colorMap = 2 })
				card(s, -4, 0, -3, 1, 2, 4)
				""");
			foreach (int id in new[] { 2, 4 }) { var e = stage.Scene._tex[id]; var px = (int[])e.Pix!.Clone(); e.Reload = () => (int[])px.Clone(); }
			var first = stage.Picture(1);
			var later = stage.Picture(12);
			Assert.True(stage.Scene._tex[2].Pix == null && stage.Scene._tex[4].Pix == null, "the pixels are still in memory");
			Same(first, later, 1, 0, "holes and their shadow");
			// the layer array needs the pixels again
			stage.Do("s:ObjSetMaterial(put(s, ball(s), 2, 1, -2), s:CreateMaterial { detailMap = 4, detailScale = 1 })");
			var layer = stage.Picture();
			Assert.True(!((IDictionary)Part(stage.Scene, "_glTex")).Contains(2), "the colour map is on the card twice");
			Assert.True(stage.Scene._tex[4].Pix == null, "the pixels stayed");
			using var kept = new Stage($$"""
				s = new(); {{Above}}; s:SetShadows(true)
				floor(s, 0); s:ObjSetMaterial(put(s, ball(s), 0, 2, 0), s:CreateMaterial { colorMap = 2 })
				card(s, -4, 0, -3, 1, 2, 4)
				s:ObjSetMaterial(put(s, ball(s), 2, 1, -2), s:CreateMaterial { detailMap = 4, detailScale = 1 })
				""");
			Same(kept.Picture(), layer, 1, 0, "layer map");
		}

		// units and blocks have to be set again for programs that were not linked here
		public static void ProgramsFromTheCache() {
			string script = $"s = new(); floor(s, -2.5); s:SetShadows(true)\n{All}";
			byte[] Picture() { using var stage = new Stage(script); return Steady(stage, 6); }
			var first = Picture();
			Same(first, Picture(), 0, 0, "second scene");
			if (!GraphicsInfo.ProgramBinary) return;
			var built = (Dictionary<string, uint>)typeof(GpuRasterizer).GetField("s_progCache", Any)!.GetValue(null)!;
			void Forget() { foreach (string key in built.Keys.Where(k => k.Contains("uniform Mat {")).ToList()) { Game.Gl.DeleteProgram(built[key]); built.Remove(key); } }
			string folder = Path.Combine(Path.GetTempPath(), "OpenTaiko.Tests", "cache-" + Guid.NewGuid().ToString("N"));
			try {
				ShaderCache.Open(folder);
				Forget();
				Same(first, Picture(), 0, 0, "linked again");
				// files are written beside the frames
				int files = -1;
				for (var end = DateTime.UtcNow.AddSeconds(30); DateTime.UtcNow < end; Thread.Sleep(250)) { int n = Directory.GetFiles(folder, "*.bin").Length; if (n > 0 && n == files) break; files = n; }
				Forget();
				int hits = ShaderCache.Hits;
				Same(first, Picture(), 0, 0, "from the disk");
				Assert.True(ShaderCache.Hits > hits, "no program came from the disk");
			} finally {
				ShaderCache.Close();
				try { Directory.Delete(folder, true); } catch (IOException) { }
			}
		}

		// ── shadows ──
		private const string Above = "s:SetCameraPosition(0, 6, -7); s:SetCameraAngles(0, -45); s:SetCameraFov(60); s:SetShadowFocus(0, 0, 0); s:SetShadowArea(8); s:SetSun(.3, .9, -.2, .5, .5, .5)";
		// pixels that get darker with shadows on
		private static int Shadowed(string objects) {
			using var stage = new Stage($"s = new(); {Above}\n{objects}\ns:SetShadows(false)");
			var bright = stage.Picture();
			stage.Do("s:SetShadows(true)");
			return Darker(stage.Picture(), bright, 15);
		}
		public static void ShadowsWithoutLightGrid() {
			int old = Shadowed("floor(s, 0); put(s, ball(s), 0, 2, 0)");
			int floor = Shadowed("s:ObjSetMaterial(floor(s, 0), s:CreateMaterial { specular = 0 }); put(s, ball(s), 0, 2, 0)");
			int both = Shadowed("s:ObjSetMaterial(floor(s, 0), s:CreateMaterial { specular = 0 }); s:ObjSetMaterial(put(s, ball(s), 0, 2, 0), s:CreateMaterial {})");
			string all = $"{old} pixels without, {floor} on a material, {both} also from one";
			Assert.True(old > 150, all);
			Assert.True(Math.Abs(floor - old) < old * .1 && Math.Abs(both - old) < old * .1, all);
		}
		public static void CutOutShadow() {
			string Card(string keys) => $"floor(s, 0); s:ObjSetMaterial(floor(s, 3, 2), s:CreateMaterial {{ {keys} }}); s:SetCameraPosition(0, 2, -7); s:SetCameraAngles(0, -20)";
			int solid = Shadowed(Card("alphaMode = 'opaque'")), cut = Shadowed(Card("")), blend = Shadowed(Card("alphaMode = 'blend'"));
			string all = $"{solid} pixels in the shadow of a solid card, {cut} of one with holes, {blend} of a see-through one";
			Assert.True(solid > 1000 && cut > solid * .3 && cut < solid * .8, all);
			Assert.True(blend < 20, all);
		}

		// ── attributes and passes ──
		public static void VertexColours() {
			int[] Middle(string mode) {
				using var stage = new Stage($"s = new(); s:SetSun(0, 1, 0, 0, 0, 0); s:SetAmbient(.8, .8, .8); s:ObjSetMaterial(put(s, ball(s, 1, 128, 255, 64), 0, 0, 3), s:CreateMaterial {{ specular = 0, vertexColor = {mode} }})");
				return At(stage.Picture(), .5);
			}
			var none = Middle("false"); var color = Middle("'color'"); var dark = Middle("'occlusion'"); var data = Middle("'data'");
			string all = $"none {string.Join('/', none)}, color {string.Join('/', color)}, occlusion {string.Join('/', dark)}, data {string.Join('/', data)}";
			Assert.True(none.Max() - none.Min() <= 1, all);
			Assert.True(Math.Abs(color[1] - none[1]) <= 2 && color[0] < none[1] - 30 && color[2] < color[0] - 20, all);
			Assert.True(dark.Max() - dark.Min() <= 1 && dark[0] < none[0] - 20, all);
			Assert.Equal(none, data);
		}

		public static void InAMirror() {
			// the red ball is behind the camera
			byte[] Picture(string keys, int flip) {
				using var stage = new Stage($$"""
					s = new(); s:SetReflectionScale(0)
					s:ObjSetMaterial(put(s, ball(s), 0, 0, -4), s:CreateMaterial { color = { 1, .1, .1 }, {{keys}} })
					local wall = card(s, -4, -3, 4, 3, 4, 21); s:ObjSetLit(wall, false)
					function look() for _ = 1, 4 do s:RenderView(21, 0, 0, 0, 180, 0, 90, 20, 20, 60, {{flip}}); draw(s) end end
					look()
					""");
				return stage.Picture(1);
			}
			foreach (int flip in new[] { 0, 1 }) {
				var both = Picture("", flip); var one = Picture("doubleSided = false", flip);
				int red = Count(both, (r, g, b) => r > 80 && g < r / 2);
				Assert.True(red > 200, $"flip {flip}: {red} pixels show the ball");
				Same(both, one, 1, 0, $"flip {flip}, single-sided");
			}
		}

		public static void OpaqueLayerMap() {
			// a layer map without alpha counts as alpha 1
			byte[] Picture(string map) {
				using var stage = new Stage($"s = new(); s:SetSun(0, .3, -.95, .5, .5, .5); s:ObjSetMaterial(put(s, ball(s, 1), -1.2, 0, 3), s:CreateMaterial {{ roughness = .3, ior = 2, specularMap = {map} }}); s:ObjSetMaterial(put(s, ball(s, 1), 1.2, 0, 3), s:CreateMaterial {{ model = 'cloth', sheenMap = {map}, roughness = .6 }})");
				return stage.Ready().Picture();
			}
			Same(Picture("nil"), Picture("1"), 1, 0, "white layer maps");
		}

		// ── environment ──
		public static void InAnEnvironment() {
			const string balls = """
				s = new(); s:SetSun(0, 1, 0, 0, 0, 0); s:SetAmbient(.2, .2, .2)
				local mesh = ball(s)
				for i, k in ipairs { { metalness = 1, roughness = .1 }, { metalness = 1, roughness = 1 }, { roughness = .5 }, { roughness = .4, clearcoat = 1 }, { roughness = .8, sheenColor = { 1, 1, 1 }, sheenRoughness = .5 } } do
					s:ObjSetMaterial(put(s, mesh, (i - 3) * 2, 0, 6, .9), s:CreateMaterial(k))
				end
				""";
			byte[] before;
			using (var stage = new Stage(balls)) {
				before = stage.Ready().Picture();
				stage.Do("s:SetEnvironment{from = 'gradient', horizon = {.5, .5, .5}, strength = 0}");
				Same(before, stage.Ready().Picture(), 0, 0, "strength 0");
				stage.Do("s:SetEnvironment{strength = 1}");
				var px = stage.Ready().Picture();
				for (int i = 0; i < 5; i++) {
					// centre and rim
					foreach (double off in new[] { 0, .04 }) {
						int v = At(px, .5 + (i - 2) * 2 / 6.0 * H / (2.0 * W) + off)[1];
						double share = Math.Pow((v / 255.0 + .055) / 1.055, 2.4) / Math.Pow((.5 + .055) / 1.055, 2.4);
						double low = i < 3 ? .97 : .95;
						Assert.True(share > low && share < 1.02, $"ball {i}, {off}: {share:0.000} of the light comes back");
					}
				}
				stage.Do("s:SetEnvironment(nil)");
				Same(before, stage.Ready().Picture(), 0, 0, "off again");
			}
			using var other = new Stage(balls + "\ns:SetEnvironment{from = 'gradient', horizon = {.5, .5, .5}, diffuse = 0}");
			Assert.True(Darker(before, other.Ready().Picture(), 5) > 100, "reflections alone do not show");
		}

		public static void EnvironmentProgramsAhead() {
			foreach (string from in new[] { "'gradient', horizon = {.5, .6, .7}", "'scene'", "'sky'", "'image', texture = 4", "'image', texture = 99", "'gradient', horizon = {1, 1, 1}, strength = 0" }) {
				using var stage = new Stage($"s = new(); floor(s, -2.5); s:SetShadows(true)\n{All}\ns:SetEnvironment{{from = {from}}}");
				stage.Ready();
				for (int i = 0; i < 4; i++) {
					stage.Picture(1);
					Assert.True(stage.Counter("programCompiles") == 0, $"{from}: {stage.Counter("programCompiles")} programs in frame {i}");
				}
			}
		}

		// no stand-in program in the last frame
		private static byte[] Steady(Stage stage, int frames = 4) {
			var px = stage.Ready().Picture(frames);
			Assert.Equal(0, stage.Counter("matWaits"));
			return px;
		}
		public static void CopiesLookTheSame() {
			(byte[], int) Picture(bool join) {
				using var stage = new Stage($$"""
					s = new(); s:SetSun(.2, .6, -.7, .5, .5, .5); s:SetInstanceProps({{(join ? "true" : "false")}})
					local mesh, m = ball(s), s:CreateMaterial { normalMap = 3, roughness = .4 }
					for i = 0, 39 do s:ObjSetMaterial(put(s, mesh, (i % 8 - 3.5) * 1.3, (i // 8 - 2) * 1.2, 5 + i % 3 * .5, i % 5 == 0 and -.5 or .5), m) end
					""");
				return (Steady(stage), stage.Counter("matDraws"));
			}
			(byte[], int) single;
			GpuRasterizer.NoCopies = true;
			try { single = Picture(false); } finally { GpuRasterizer.NoCopies = false; }
			var (alone, many) = single; var (joined, few) = Picture(true); var (grouped, draws) = Picture(false);
			Assert.Equal(40 - GpuRasterizer.COPIES + 1, draws);   // 32 in one draw, 8 mirrored ones alone
			Assert.Equal(40, many);
			Assert.True(few <= 6, $"{few} draws for 40 copies");
			Same(alone, joined, 1, 0, "joined copies");
			Same(alone, grouped, 1, 0, "copies in a group");
		}
	}
}
