using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using FDK;
using NLua;
using OpenTaiko;
using Silk.NET.OpenGLES;
using Xunit;

namespace OpenTaikoTests.Gl {
	// linear target, resolve and tone curves; scenes are built through Lua
	internal static partial class HdrChecks {
		internal const int Size = 96;
		private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

		private const string Tools = """
			function display(c) return c <= 0.0031308 and c * 12.92 or 1.055 * c ^ (1 / 2.4) - 0.055 end
			local function plain(s, id, f, w, h) local p = {} for y = 0, h - 1 do for x = 0, w - 1 do p[#p + 1] = f(x, y) end end s:RegisterTexture(id, p, w, h) end
			-- camera at 0 looking along z, 1 unit = 1/8 of the picture at z = 4
			function new(size)
				local s = SCENE3D:CreateScene(size or 96, size or 96)
				plain(s, 1, function() return 0xFFFFFF end, 4, 4)
				plain(s, 2, function(x, y) return x * 8 * 65536 + y * 8 * 256 + (x * 5 + y * 3) % 256 end, 32, 32)
				local p = {} for i = 1, 16 do p[i] = 0xFFFFFFFF end s:SetSpriteRGBA(1, p, 4, 4)
				for i = 1, 16 do p[i] = 0x80FFFFFF end s:SetSpriteRGBA(2, p, 4, 4)
				s:SetCameraPosition(0, 0, 0); s:SetCameraAngles(0, 0); s:SetCameraFov(90)
				return s
			end
			function card(s, x0, y0, x1, y1, z, tex)
				local id = s:NewObject()
				s:ObjAddQuadTex(id, x0, y0, z, x0, y1, z, x1, y1, z, x1, y0, z, tex or 1, 1, 1, 1)
				s:ObjSetLit(id, false)
				return id
			end
			-- unlit columns, left to right, each a linear grey
			function bars(s, ...)
				local v, ids = { ... }, {}
				for i, c in ipairs(v) do
					local w = 8 / #v
					ids[i] = card(s, -4 + w * (i - 1), -4, -4 + w * i, 4, 4)
					local d = display(c); s:ObjSetTint(ids[i], d, d, d)
				end
				return ids
			end
			function draw(s, n) for _ = 1, n or 1 do s:FillRect(0, 0, s.Width, s.Height, 40, 60, 90, 255); s:Render(); s:Upload() end end

			-- one of everything the 3D picture is made of
			function full(s)
				s:SetLighting(true); s:SetAmbient(0.4, 0.4, 0.5); s:SetSun(0.4, 0.8, -0.4, 0.9, 0.8, 0.7); s:SetShadows(true); s:SetShadowFocus(0, 0, 0); s:SetShadowArea(12)
				s:SetCameraPosition(0, 3, -7); s:SetCameraAngles(0, -14); s:SetCameraFov(60); s:SetTime(1)
				s:SetSkyShader("void main(){ frag = vec4(mix(vec3(.9,.7,.5), vec3(.2,.35,.7), gl_FragCoord.y / uRes.y), 1.); }")
				local ground = s:NewObject()
				s:ObjAddQuadTex(ground, 0, 0, 0, 0, 0, 12, 12, 0, 12, 12, 0, 0, 2, 4, 4, 1)
				s:ObjSetTransform(ground, { 1, 0, 0, -6, 0, 1, 0, 0, 0, 0, 1, -4, 0, 0, 0, 1 })
				local p = {} for i = 1, 16 do p[i] = i % 2 == 0 and 0xFFC03000 or 0x00300CFF end s:SetSpriteRGBA(5, p, 4, 4)
				s:ObjSetTerrainSplat(ground, 5, 1, 2, 1, 2, 12, 12, 1)
				for i = 0, 3 do
					local b = s:NewObject()
					local x, y = -4 + i * 2.2, 1 + i * 0.4
					s:ObjAddQuadTex(b, x, 0, 1, x, y, 1, x + 1.4, y, 1, x + 1.4, 0, 1, 2, 1, 1, 0.9)
					if i == 2 then s:ObjSetEmissive(b, 0.5, 1.5, 2) end
				end
				local wave = s:NewObject()
				s:ObjAddQuadTex(wave, -4, 0.1, -3, -4, 0.1, -1, 0, 0.1, -1, 0, 0.1, -3, 1, 1, 1, 1)
				s:ObjSetScreenTex(wave, true); s:ObjSetSurfaceShader(wave, "void main(){ frag = vec4(vUV.x, .4, .8, .7); }")
				local person = s:NewObject(); s:ObjAddSprite(person, 1.5, 0, -1, 1, 1.6, 1, 1, 1)
				local pane = s:NewObject(); s:ObjAddSprite(pane, -1, 0.5, -2, 1.5, 1.5, 2, 1, 0); s:ObjSetPass(pane, 1, 255, 255, 255, 160)
				local ps = s:NewParticleSystem()
				s:PsSetSprite(ps, 2)
				for i = 0, 5 do s:PsEmit(ps, -3 + i, 2, -2, 0, 0, 0, 255, 160, 60, 0.7, 0.6, 0.6, 9, 0, 0, i % 2) end
				s:GrassSprite(1); for i = 0, 20 do s:GrassAdd(-5 + i * 0.5, 0, -2 + i % 3, 0.6, i, 0.8) end
				s:SetPostPass("tint", "void main(){ vec4 c = texelFetch(uTex, ivec2(gl_FragCoord.xy), 0); frag = vec4(c.rgb * vec3(1., .95, .9), c.a); }", 1, "replace", "opaque")
				s:SetPostPass("line", "void main(){ frag = vec4(1., 0., 0., step(gl_FragCoord.y, 2.)); }", 1, "alpha", "final")
			end
			""";

		/// <summary>A Lua state with the scene calls; its scenes go with it.</summary>
		internal sealed class Stage : IDisposable {
			private readonly Lua _lua = new();
			private readonly HashSet<Lua3DScene> _scenes = new();
			public Stage(string script = "") {
				_lua.State.Encoding = System.Text.Encoding.UTF8;
				_lua["SCENE3D"] = new Lua3DSceneFunc(_scenes);
				_lua.DoString(Tools, "tools");
				Do(script);
			}
			public void Do(string script) {
				try { _lua.DoString(script, "check"); } catch (NLua.Exceptions.LuaException e) when (e.InnerException != null) { throw new InvalidOperationException(e.Message + " " + e.InnerException.Message, e); }
				NoError();
			}
			public string Error(string script) { try { _lua.DoString(script, "check"); return ""; } catch (NLua.Exceptions.LuaException e) { return (e.InnerException ?? e).Message; } }
			public object Get(string value) => _lua.DoString("return " + value)[0];
			public Lua3DScene Scene(string name = "s") => (Lua3DScene)_lua[name];
			public byte[] Picture(string name = "s", int frames = 1) {
				Do($"draw({name}, {frames})");
				if (Builds(Scene(name))) {
					for (int i = 0; i < 6000 && Builds(Scene(name)); i++) { System.Threading.Thread.Sleep(5); Do($"draw({name}, 1)"); }
					Do($"draw({name}, {frames})");
				}
				return Read(Scene(name));
			}
			// material programs are on their way
			internal static bool Builds(Lua3DScene s) => typeof(Lua3DScene).GetField("_gpuRasterizer", Any)!.GetValue(s) is { } gpu
				&& (Regex.IsMatch(s.GetRenderCounters(), @"\bmatWaits=[1-9]") || gpu.GetType().GetMethod("BuildsLooks", Any, Type.EmptyTypes)!.Invoke(gpu, null) is true);
			public void Dispose() { foreach (var s in _scenes.ToList()) s.Dispose(); _lua.Dispose(); NoError(); }
		}

		internal static void NoError() => Assert.Equal(GLEnum.NoError, Game.Gl.GetError());

		internal static unsafe byte[] Read(Lua3DScene scene) {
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
		// middle of column i of n
		internal static int[] At(byte[] px, int i, int n) { int k = (Size / 2 * Size + (2 * i + 1) * Size / (2 * n)) * 4; return new int[] { px[k], px[k + 1], px[k + 2], px[k + 3] }; }
		internal static void Near(double want, int got, double by, string what) => Assert.True(Math.Abs(want - got) <= by, $"{what}: {want:0.#} expected, {got} drawn");
		internal static int[] Differ(byte[] a, byte[] b) {
			Assert.Equal(a.Length, b.Length);
			var most = new int[4];
			for (int i = 0; i < a.Length; i++) most[i & 3] = Math.Max(most[i & 3], Math.Abs(a[i] - b[i]));
			return most;
		}
		internal static void Same(byte[] a, byte[] b, int by, string what) { var d = Differ(a, b); Assert.True(d.Max() <= by, $"{what}: up to {string.Join('/', d)} steps apart"); }
		internal static void Other(byte[] a, byte[] b, string what) => Assert.True(Differ(a, b).Max() > 8, $"{what}: the picture did not change");
		internal static double Display(double c) => c <= 0.0031308 ? c * 12.92 : 1.055 * Math.Pow(c, 1 / 2.4) - 0.055;

		internal static object Renderer(Lua3DScene s) => typeof(Lua3DScene).GetField("_gpuRasterizer", Any)!.GetValue(s)!;
		internal static object? Part(object o, string name) => o.GetType().GetField(name, Any)!.GetValue(o);
		internal static string Format(Lua3DScene s) => Regex.Match(s.GetRenderCounters(), @"\bhdr=(\w+)").Groups[1].Value;
		internal static int Targets(Lua3DScene s) => int.Parse(Regex.Match(s.GetRenderCounters(), @"\btargetsTotal=(\d+)").Groups[1].Value);

		internal static void NeedFloats() { if (!GraphicsInfo.HalfFloatTargets) throw new GlSkip("no float targets"); }
		internal static void WithoutFloats(Action body) {
			GpuRasterizer.NoFloat = true;
			try { body(); } finally { GpuRasterizer.NoFloat = false; }
		}
		// both ways to draw a tone curve
		internal static void BothWays(Action<string> body) {
			if (GraphicsInfo.HalfFloatTargets) body("float");
			WithoutFloats(() => body("no float"));
		}

		// ── the picture without a curve ──
		private const string Colours = """
			s = new()
			card(s, -4, 0, 4, 4, 4, 2)
			for i = 0, 15 do local b = card(s, -4 + i / 2, -4, -3.5 + i / 2, -2, 4); s:ObjSetTint(b, i / 15, 1 - i / 15, (i * 7 % 16) / 15) end
			""";
		public static void ExactWithoutCurve() {
			NeedFloats();
			using var stage = new Stage(Colours);
			var plain = stage.Picture(frames: 2);
			Assert.Equal("", Format(stage.Scene()));
			stage.Do("s:SetToneMap{hdr = true}");
			var small = stage.Picture();
			string format = Format(stage.Scene());
			Assert.Equal(GraphicsInfo.PackedFloatTargets ? "r11f" : "rgba16f", format);
			var d = Differ(plain, small);
			Assert.True(d[0] <= 2 && d[1] <= 2 && d[2] <= 3 && d[3] == 0, $"{format}: {string.Join('/', d)}");
			stage.Do("s:SetToneMap{alpha = true}");
			var exact = stage.Picture();
			Assert.Equal("rgba16f", Format(stage.Scene()));
			Assert.Equal(new[] { 0, 0, 0, 0 }, Differ(plain, exact));
		}

		private static readonly double[] Greys = { 0.05, 0.18, 0.5, 1, 4 };
		private static readonly Dictionary<string, double[]> Curves = new() {
			["none"] = new[] { .248, .461, .735, 1, 1 }, ["neutral"] = new[] { .131, .410, .708, .940, .993 },
			["aces"] = new[] { .195, .499, .772, .888, .979 }, ["agx"] = new[] { .275, .501, .684, .792, .936 },
		};
		public static void CurveTable() => BothWays(way => {
			foreach (var (name, want) in Curves) {
				using var stage = new Stage($"s = new(); bars(s, {string.Join(", ", Greys.Select(g => g.ToString(System.Globalization.CultureInfo.InvariantCulture)))}); s:SetToneMap('{name}'); s:SetToneMap{{hdr = true}}");
				var px = stage.Picture();
				for (int i = 0; i < Greys.Length; i++) {
					var c = At(px, i, Greys.Length);
					for (int k = 0; k < 3; k++) Near(want[i] * 255, c[k], 1.2, $"{way}, {name} at {Greys[i]}");   // the table has three digits
				}
			}
		});

		// no channel falls while the light grows, and blue stays blue
		public static void CurvesOnlyRise() => BothWays(way => {
			const int n = 32;
			foreach (string name in Curves.Keys) foreach (string colour in new[] { "1, 1, 1", "0, 0, 1", "1, 0.5, 0.1" }) {
				using var stage = new Stage($$"""
					s = new(); local r, g, b = {{colour}}
					local ids = bars(s, table.unpack((function() local t = {} for i = 1, {{n}} do t[i] = 0 end return t end)()))
					for i, id in ipairs(ids) do local c = (i - 1) ^ 2 / {{(n - 1) * (n - 1)}} * 16; s:ObjSetTint(id, display(c * r), display(c * g), display(c * b)) end
					s:SetToneMap{curve = '{{name}}', hdr = true}
					""");
				var px = stage.Picture();
				for (int i = 1; i < n; i++) {
					int[] a = At(px, i - 1, n), c = At(px, i, n);
					for (int k = 0; k < 3; k++) Assert.True(c[k] >= a[k] - 1, $"{way}, {name}, {colour}: channel {k} falls from {a[k]} to {c[k]} at {i}");
					if (colour == "0, 0, 1") Assert.True(c[2] >= c[0] && c[2] >= c[1], $"{way}, {name}: blue became {string.Join('/', c)} at {i}");
				}
			}
		});

		// the same scene with and without float targets
		public static void BothWaysLookAlike() {
			NeedFloats();
			foreach (string name in new[] { "neutral", "aces", "agx" }) {
				using var stage = new Stage($$"""
					s = new(); s:SetLighting(true); s:SetAmbient(0.4, 0.4, 0.5); s:SetSun(0.4, 0.8, -0.4, 0.9, 0.8, 0.7); s:AddLightRanged(0, 0, 2, 1, 0.6, 0.3, 4, 6)
					for i = 0, 7 do local b = card(s, -4 + i, -4, -3 + i, 4, 4, 2); s:ObjSetLit(b, true); s:ObjSetTint(b, 0.4 + i * 0.3, 1, 1.2 - i * 0.1) end
					s:SetToneMap('{{name}}'); s:SetExposure(1.4)
					""");
				byte[] small = stage.Picture(frames: 2), shaders = small;
				WithoutFloats(() => shaders = stage.Picture());
				Same(small, shaders, 8, name + ", small format");
				stage.Do("s:SetToneMap{alpha = true}");
				Same(stage.Picture(), shaders, 2, name);
			}
		}

		public static void AlphaStays() {
			NeedFloats();
			using var stage = new Stage("""
				s = new(); s:SetToneMap{hdr = true}
				function back(...) s:ClearTransparent(); for i, a in ipairs { ... } do s:FillRect((i - 1) * 32, 0, 32, 96, 200, 90, 30, a) end end
				""");
			stage.Do("back(0, 128, 255); s:Upload()");
			var before = Read(stage.Scene());
			stage.Do("back(0, 128, 255); s:Render()");
			var after = Read(stage.Scene());
			Assert.Equal("rgba16f", Format(stage.Scene()));
			foreach (int i in new[] { 0, 1, 2 }) {
				int[] a = At(before, i, 3), b = At(after, i, 3);
				Near(a[3], b[3], 1, $"alpha of field {i}");
				if (a[3] > 0) for (int k = 0; k < 3; k++) Near(a[k], b[k], 1, $"colour of field {i}");
			}
			Assert.Equal(new[] { 0, 255 }, new[] { At(after, 0, 3)[3], At(after, 2, 3)[3] });
		}

		// a figure on an empty canvas, over a light and a dark background
		public static void EdgesOnAnEmptyCanvas() {
			NeedFloats();
			using var stage = new Stage("""
				s = new()
				local body = s:NewObject(); s:ObjAddSprite(body, -1.3, -2.2, 4, 2.3, 3.1, 1, 0, 1); s:ObjSetTint(body, 0.9, 0.5, 0.2); s:ObjSetLit(body, false)
				s:MakeSoftCircle(3, 32, 2)
				local halo = s:NewObject(); s:ObjAddSprite(halo, 2, 0, 4, 2.5, 2.5, 3, 0, 0); s:ObjSetPass(halo, 1, 255, 255, 255, 255); s:ObjSetLit(halo, false)
				s:SetOutline(20, 10, 30, 2)
				function empty() for _ = 1, 3 do s:ClearTransparent(); s:Render(); s:Upload() end end
				""");
			stage.Do("empty()"); var plain = Read(stage.Scene());
			stage.Do("s:SetToneMap{hdr = true}; empty()"); var linear = Read(stage.Scene());
			int soft = 0;
			for (int i = 0; i < plain.Length; i += 4) {
				Near(plain[i + 3], linear[i + 3], 1, "alpha");
				if (plain[i + 3] is > 0 and < 255) soft++;
				foreach (int back in new[] { 0, 230 }) for (int k = 0; k < 3; k++) {
					double Over(byte[] px) => (px[i + k] * px[i + 3] + back * (255 - px[i + 3])) / 255.0;
					Assert.True(Over(linear) >= Over(plain) - 4, $"darker edge at {i / 4 % Size}, {i / 4 / Size}: {Over(plain):0} became {Over(linear):0}");
				}
			}
			Assert.True(soft > 50, $"only {soft} soft pixels");
		}

		// ── state changes ──
		private static readonly string[] States = {
			"s:SetToneMap{curve = 'none', hdr = false}; s:SetExposure(1)", "s:SetToneMap{curve = 'neutral', hdr = false}; s:SetExposure(1)", "s:SetToneMap{curve = 'none', hdr = true}; s:SetExposure(1)",
			"s:SetToneMap{curve = 'none', hdr = false}; s:SetExposure(2)", "s:SetToneMap{curve = 'agx', hdr = false}; s:SetExposure(0.7)",
			"s:SetToneMap{curve = 'custom', source = 'vec3 toneCurve(vec3 c){ return c.bgr / (1. + c.bgr); }', hdr = false}; s:SetExposure(1)",
		};
		public static void Switching() => BothWays(way => {
			var fresh = States.Select(state => { using var one = new Stage("s = new(); full(s); " + state); return one.Picture(frames: 3); }).ToArray();
			for (int i = 1; i < States.Length; i++) if (way == "float" || i != 2) Other(fresh[0], fresh[i], $"{way}, state {i}");
			using var stage = new Stage("s = new(); full(s)");
			for (int i = 0; i < States.Length; i++) { stage.Do(States[i]); stage.Picture(); }
			int made = Targets(stage.Scene());
			for (int round = 0; round < 10; round++) for (int i = 0; i < States.Length; i++) {
				stage.Do(States[i]);
				Same(fresh[i], stage.Picture(), 0, $"{way}, round {round}, state {i}");
			}
			Assert.Equal(made, Targets(stage.Scene()));
			Assert.Equal("", stage.Scene().GetShaderError());
		});

		// scenes share programs, not their state
		public static void TwoScenes() => BothWays(way => {
			string[] names = { "a", "b", "c" };
			string Build(int i) => $"s = new(); full(s); {States[i * 2]}; {names[i]} = s";
			var alone = names.Select((n, i) => { using var one = new Stage(Build(i)); return one.Picture(n, 3); }).ToArray();
			using var stage = new Stage(string.Join('\n', names.Select((_, i) => Build(i))));
			foreach (string n in names) stage.Picture(n, 3);
			for (int round = 0; round < 3; round++) for (int i = 0; i < 3; i++) Same(alone[i], stage.Picture(names[i]), 0, $"{way}, scene {names[i]}, round {round}");
		});

		public static void NothingNewWhenNotAsked() {
			using var stage = new Stage("s = new(); full(s); s:SetToneMap('none'); s:SetToneMap(nil); s:SetToneMap{}; s:SetExposure(1); s:SetToneUniform(0, 1, 2, 3, 4); s:SetToneMap{table = -1, bloom = '', hdr = false}");
			stage.Picture(frames: 3);
			object r = Renderer(stage.Scene()), size = Part(r, "_size")!;
			foreach (string name in new[] { "Hdr", "DispA", "DispB" }) Assert.Null(Part(size, name));
			Assert.Equal(0u, Part(r, "_progConvert"));
			Assert.Empty((System.Collections.IDictionary)Part(r, "_resolves")!);
			Assert.Equal(0, Part(r, "_color"));
			Assert.Equal("", Format(stage.Scene()));
		}

		public static void WithoutFloatTargets() => WithoutFloats(() => {
			using var stage = new Stage("s = new(); full(s)");
			var plain = stage.Picture(frames: 3);
			int made = Targets(stage.Scene());
			stage.Do("s:SetToneMap{hdr = true}");
			Same(plain, stage.Picture(), 0, "hdr alone");
			stage.Do("s:SetToneMap('none'); s:SetExposure(2)");
			Other(plain, stage.Picture(), "exposure 2");
			Assert.Equal((made, ""), (Targets(stage.Scene()), Format(stage.Scene())));
		});

		// ── values above 1 ──
		public static void MirrorKeepsBrightValues() {
			NeedFloats();
			// the bright card is behind the camera; the first view comes before the first frame
			using var stage = new Stage("""
				s = new(); s:SetExposure(0.125)
				local lamp = card(s, -9, -9, 9, 9, -3); local d = display(4); s:ObjSetTint(lamp, d, d, d)
				s:RenderView(21, 0, 0, 0, 180, 0, 90, 0, 0, 0, 0)
				card(s, -4, -4, 4, 4, 4, 21)
				""");
			Near(Display(0.5) * 255, At(stage.Picture(), 0, 1)[0], 1, "4 times 0.125");
			Assert.True((bool)stage.Get("s:GetReflectionGpu()"));
		}

		// a curve that shows a value that is no number as magenta
		private const string Finder = "s:SetToneMap{curve = 'custom', source = 'vec3 toneCurve(vec3 c){ return any(isnan(c)) || any(isinf(c)) ? vec3(1.,0.,1.) : c / (1. + c); }'}";
		public static void HugeValues() => BothWays(way => {
			foreach (int value in new[] { 10000, -10000 }) foreach (bool lit in new[] { false, true }) foreach (string curve in new[] { Finder, "s:SetToneMap{curve = 'none', hdr = true}", "s:SetToneMap('neutral')", "s:SetToneMap('aces')", "s:SetToneMap('agx')" }) {
				using var stage = new Stage($$"""
					s = new(); s:SetLighting({{(lit ? "true" : "false")}}); s:SetAmbient(1, 1, 1)
					local a = card(s, -4, -4, -2, 4, 4); s:ObjSetTint(a, {{value}}, {{value}}, {{value}})
					local b = card(s, -2, -4, 0, 4, 4); s:ObjSetEmissive(b, {{value}}, {{value}}, {{value}}); s:ObjSetTint(b, {{Math.Abs(value)}}, {{Math.Abs(value)}}, {{Math.Abs(value)}})
					local c = s:NewObject(); s:ObjAddSprite(c, 1, -4, 4, 2, 8, 1, 0, 1); s:ObjSetTint(c, {{value}}, {{value}}, {{value}})
					local d = card(s, 2, -4, 4, 4, 4); s:ObjSetTint(d, 1, 1, 1)
					for _, o in ipairs { a, b, c, d } do s:ObjSetLit(o, {{(lit ? "true" : "false")}}) end
					-- half see-through, over all four
					local e = s:NewObject(); s:ObjAddSprite(e, 0, -4, 3, 8, 3, 2, 0, 0); s:ObjSetPass(e, 1, 255, 255, 255, 255); s:ObjSetTint(e, 0.5, 0.5, 0.5)
					{{curve}}
					""");
				var px = stage.Picture();
				string what = $"{way}, {value}, {(lit ? "lit" : "unlit")}, {curve}";
				for (int i = 0; i < 4; i++) {
					var c = At(px, i, 4);
					Assert.True(c[0] == c[1] && c[1] == c[2] || c.Take(3).Max() - c.Take(3).Min() <= 2, $"{what}: field {i} is {string.Join('/', c)}");
					if (i < 3 && value > 0) Assert.True(c[0] >= 200, $"{what}: field {i} is {c[0]}");
					if (i is 0 or 2 && value < 0) Assert.True(c[0] <= 25, $"{what}: field {i} is {c[0]}");   // agx starts above 0
					if (i == 3) Assert.True(c[0] >= 100, $"{what}: the plain field is {c[0]}");
				}
				for (int i = 0; i < px.Length; i += 4) Assert.False(px[i] > 150 && px[i + 1] < 40 && px[i + 2] > 150, $"{what}: not a number at {i / 4 % Size}, {i / 4 / Size}");
			}
		});

		// colours below 0 and alpha outside 0 to 1 are cut as on the 8-bit canvas
		public static void OutputStaysInRange() => BothWays(way => {
			const string back = "s = new(); local c = card(s, -4, -4, 4, 4, 5); s:ObjSetTint(c, 0.6, 0.6, 0.6); ";
			string Pass(string name, string value, string blend) => $"s:SetPostPass('{name}', 'void main(){{ vec4 c = texelFetch(uTex, ivec2(gl_FragCoord.xy), 0); frag = {value}; }}', 1, '{blend}', 'opaque'); ";
			foreach (string script in new[] {
				"wall = card(s, -4, -4, 4, 4, 4); s:ObjSetScreenTex(wall, true); s:ObjSetPass(wall, 1, 255, 255, 255, 255); s:ObjSetSurfaceShader(wall, 'void main(){ frag = vec4(vec3(.5), 1.5); }')",
				"wall = card(s, -4, -4, 4, 4, 4); s:ObjSetScreenTex(wall, true); s:ObjSetPass(wall, 1, 255, 255, 255, 255); s:ObjSetSurfaceShader(wall, 'void main(){ frag = vec4(vec3(.5), -.5); }')",
				"local p = s:NewParticleSystem(); s:PsSetSprite(p, 1); s:PsEmit(p, 0, 0, 4, 0, 0, 0, 100, 100, 100, 1.8, 6, 6, 9, 0, 0, 0)",
				Pass("a", "vec4(vec3(.5), 2.)", "alpha"), Pass("a", "vec4(vec3(-.4), 1.)", "add"), Pass("a", "vec4(c.rgb - .8, 1.)", "replace") + Pass("b", "vec4(c.rgb + .5, 1.)", "replace"),
				// in a mirror
				"""
				local lamp = card(s, -9, -9, 9, 9, -3); s:ObjSetTint(lamp, 0.8, 0.8, 0.8)
				local e = s:NewObject(); s:ObjAddSprite(e, 0, -4, -2, 8, 8, 2, 0, 0); s:ObjSetPass(e, 1, 255, 255, 255, 255); s:ObjSetTint(e, -1, -1, -1)
				s:SetReflectionGpu(true); s:RenderView(21, 0, 0, 0, 180, 0, 90, 0, 0, 0, 0); card(s, -4, -4, 4, 4, 4, 21)
				""",
			}) {
				using var plain = new Stage(back + script);
				using var linear = new Stage(back + "s:SetToneMap{curve = 'custom', source = 'vec3 toneCurve(vec3 c){ return c; }'}; " + script);
				int[] want = At(plain.Picture(frames: 2), 0, 1), got = At(linear.Picture(frames: 2), 0, 1);
				for (int k = 0; k < 4; k++) Near(want[k], got[k], 2, $"{way}, channel {k} of {script}");
			}
		});

		public static void MasksOfHooks() {
			NeedFloats();
			using var stage = new Stage("""
				s = new(); card(s, -4, -4, 4, 4, 4); s:SetStyleHook("world", "Output", "if (vWorld.x < 0.) color.a = 0.5;")
				s:SetPostPass("mask", "void main(){ frag = vec4(texelFetch(uTex, ivec2(gl_FragCoord.xy), 0).aaa, 1.); }", 1, "replace", "opaque")
				""");
			var plain = stage.Picture(frames: 2);
			Assert.Equal(128, At(plain, 0, 2)[0]);
			stage.Do("s:SetToneMap{hdr = true}");
			Same(plain, stage.Picture(), 1, "mask");
		}

		public static void TargetsAreFreed() {
			NeedFloats();
			using var stage = new Stage("s = new(16); full(s); s:SetToneMap('aces')");
			stage.Picture();
			object size = Part(Renderer(stage.Scene()), "_size")!;
			void Made(params bool[] want) => Assert.Equal(want, new[] { "Hdr", "DispA", "DispB" }.Select(name => Part(size, name) != null));
			Made(true, true, true);
			stage.Do("s:RemovePostPass('tint')"); stage.Picture(frames: 800);
			Made(true, false, false);
			stage.Do("s:SetToneMap('none')"); stage.Picture(frames: 800);
			Made(false, false, false);
			stage.Do("s:SetToneMap('aces')"); stage.Picture();
			Made(true, false, false);
		}

		public static void LinearShaders() {
			const string sky = "void main(){ frag = vec4(vec3(4.), 1.); }", half = "void main(){ frag = vec4(vec3(.5), 1.); }";
			int bright = (int)Math.Round(Display(0.5) * 255);
			BothWays(way => {
				using var stage = new Stage($"s = new(); s:SetSkyShader('{sky}', {{space = 'linear', opaque = true}}); s:SetExposure(0.125)");
				Near(bright, At(stage.Picture(), 0, 1)[0], 1, way + ", sky");
				if (way == "float" && GraphicsInfo.PackedFloatTargets) Assert.Equal("r11f", Format(stage.Scene()));
				stage.Do($"s:SetSkyShader(nil); wall = card(s, -4, -4, 4, 4, 4); s:ObjSetScreenTex(wall, true); s:ObjSetSurfaceShader(wall, '{sky}', {{space = 'linear'}})");
				Near(bright, At(stage.Picture(), 0, 1)[0], 1, way + ", surface");
			});
			// without tone settings the value is encoded for the screen
			using (var stage = new Stage($"s = new(); s:SetSkyShader('{half}', {{space = 'linear'}})")) {
				Near(bright, At(stage.Picture(), 0, 1)[0], 1, "plain scene, sky");
				Assert.Equal("", Format(stage.Scene()));
				stage.Do($"s:SetSkyShader('{half}')");
				Near(127.5, At(stage.Picture(), 0, 1)[0], 1, "plain scene, display sky");
				stage.Do($"wall = card(s, -4, -4, 4, 4, 4); s:ObjSetScreenTex(wall, true); s:ObjSetSurfaceShader(wall, '{half}', {{space = 'linear'}})");
				Near(bright, At(stage.Picture(), 0, 1)[0], 1, "plain scene, surface");
				stage.Do($"s:ObjSetSurfaceShader(wall, '{half}')");
				Near(127.5, At(stage.Picture(), 0, 1)[0], 1, "plain scene, display surface");
			}
		}

		public static void AfterPostKeepsItsColour() => BothWays(way => {
			using var stage = new Stage("s = new(); bars(s, 0.5); c = s:NewObject(); s:ObjAddSprite(c, 0, -2, 3, 4, 4, 1, 0, 1); s:ObjSetTint(c, 0.6, 0.6, 0.6); s:ObjSetAfterPost(c, true)");
			int plain = At(stage.Picture(), 0, 1)[0];
			stage.Do("s:SetToneMap('aces'); s:SetExposure(0.2)");
			var px = stage.Picture();
			Near(plain, At(px, 0, 1)[0], 0, way);
			Assert.True(px[(Size / 2 * Size + 2) * 4] < 120, "the wall keeps its brightness");
		});

		// ── own curve, colour table ──
		public static void OwnCurve() => BothWays(way => {
			using var stage = new Stage("s = new(); bars(s, 0.25)");
			var plain = stage.Picture();
			stage.Do("s:SetToneMap{curve = 'custom', source = 'vec3 toneCurve(vec3 c){ return c * uToneUser[1].y + uTime * uToneUser[3].w; }'}; s:SetToneUniform(1, 0, 2, 0, 0)");
			Near(Display(0.5) * 255, At(stage.Picture(), 0, 1)[0], 1, way + ", first value");
			stage.Do("s:SetToneUniform(1, 0, 0.5, 0, 0); s:SetToneUniform(3, 0, 0, 0, 0.5); s:SetTime(1)");
			Near(Display(0.625) * 255, At(stage.Picture(), 0, 1)[0], 1, way + ", second value and time");
			stage.Do("s:SetToneMap{source = 'vec3 toneCurve(vec3 c){ return broken; }'}");
			Same(plain, stage.Picture(), way == "float" ? 3 : 0, way + ", broken curve");
			string error = stage.Scene().GetShaderError();
			Assert.StartsWith("tone curve: ", error); Assert.Contains("broken", error); Assert.Contains(":1:", error);
			stage.Do("s:SetToneMap{source = 'vec3 toneCurve(vec3 c){ return c * 2.; }'}");
			Near(Display(0.5) * 255, At(stage.Picture(), 0, 1)[0], 1, way + ", repaired");
		});

		public static void ColourTable() {
			NeedFloats();
			using var stage = new Stage(Colours + """

				-- blocks of red and green side by side, blue to the right
				function lut(id, n, f)
					local p = {}
					for g = 0, n - 1 do for b = 0, n - 1 do for r = 0, n - 1 do
						local x, y, z = f(r / (n - 1), g / (n - 1), b / (n - 1))
						p[#p + 1] = math.floor(x * 255 + 0.5) * 65536 + math.floor(y * 255 + 0.5) * 256 + math.floor(z * 255 + 0.5)
					end end end
					s:RegisterTexture(id, p, n * n, n)
				end
				lut(30, 16, function(r, g, b) return r, g, b end)
				lut(31, 16, function(r, g, b) return 1 - b, 1 - g, 1 - r end)
				s:SetToneMap{hdr = true, alpha = true}
				""");
			var plain = stage.Picture(frames: 3);
			stage.Do("s:SetToneMap{table = 30}");
			Same(plain, stage.Picture(frames: 3), 1, "table without a change");
			foreach (var (amount, tableSize) in new[] { (1.0, 0), (0.5, 16) }) {
				stage.Do(FormattableString.Invariant($"s:SetToneMap{{table = 31, tableAmount = {amount}, tableSize = {tableSize}}}"));
				var turned = stage.Picture(frames: 3);
				for (int i = 0; i < plain.Length; i += 4) for (int k = 0; k < 3; k++)
					Near(plain[i + k] * (1 - amount) + (255 - plain[i + 2 - k]) * amount, turned[i + k], 1.5, $"table, amount {amount}");
			}
			stage.Do("s:SetToneMap{table = 77, tableAmount = 1}");
			Same(plain, stage.Picture(), 0, "table that is not there");
			stage.Do("s:SetToneMap{table = -1}");
			Same(plain, stage.Picture(), 0, "table taken away");
		}

		// ── the calls ──
		public static void Arguments() {
			using var stage = new Stage("s = new()");
			void Fails(string call, string text) { string e = stage.Error(call); Assert.True(e.Contains(text), $"{call} said: {e}"); }
			Fails("s:SetToneMap('film')", "unknown curve 'film'");
			Fails("s:SetToneMap{curve = 'film'}", "unknown curve 'film'");
			Fails("s:SetToneMap{curv = 'aces'}", "unknown key 'curv'");
			Fails("s:SetToneMap{'aces'}", "unknown key '1'");
			Fails("s:SetToneMap{hdr = 1}", "'hdr' must be true or false");
			Fails("s:SetToneMap{tableAmount = 2}", "'tableAmount' must be from 0 to 1");
			Fails("s:SetToneMap{curve = 'custom'}", "needs 'source'");
			Fails("s:SetExposure(0 / 0)", "not a number");
			Fails("s:SetSkyShader('void main(){}', {space = 'srgb'})", "'space' must be");
			Fails("s:ObjSetSurfaceShader(0, 'void main(){}', {opaque = true})", "unknown key 'opaque'");
			var scene = stage.Scene();
			Assert.False(scene.AsksHdr);   // a wrong call changes nothing
			stage.Do("s:SetToneMap('aces'); s:SetToneMap{table = 3, hdr = true}; s:SetExposure(-1); s:SetToneUniform(4, 1, 1, 1, 1)");
			Assert.Equal((2, 3, true, 0.0), (scene._tone, scene._table, scene._forceHdr, scene._exposure));
			Fails("s:SetToneMap{curve = 'agx', table = 'x'}", "'table' must be a number");
			Assert.Equal((2, 3), (scene._tone, scene._table));
			stage.Do("s:SetToneMap('agx')");
			Assert.Equal((3, 3, true), (scene._tone, scene._table, scene._forceHdr));
			stage.Do("s:SetToneMap(nil); s:SetToneMap{table = -1, hdr = false}; s:SetExposure(1)");
			Assert.False(scene.AsksHdr);
		}

		public static void CanvasOpaque() {
			using var stage = new Stage("s = new()");
			var canvas = stage.Scene()._canvas;
			(bool, bool) After(string script) { stage.Do(script); return (canvas.Opaque, canvas.Flat != null); }
			Assert.Equal((false, true), After("s:ClearTransparent()"));
			Assert.Equal((true, true), After("s:FillRect(0, 0, 96, 96, 10, 20, 30, 255)"));
			Assert.Equal(0xFF1E140Au, canvas.Flat);
			Assert.Equal((true, false), After("s:FillRect(0, 0, 96, 40, 10, 20, 30, 255)"));
			Assert.Equal((false, true), After("s:FillRect(0, 0, 96, 96, 10, 20, 30, 200)"));
			// bands of a painted sky
			Assert.Equal((false, false), After("s:ClearTransparent(); s:FillRect(0, 0, 96, 50, 1, 2, 3, 255)"));
			Assert.Equal((false, false), After("s:FillRect(0, 50, 95, 46, 1, 2, 3, 255)"));
			Assert.Equal((true, false), After("s:FillRect(0, 50, 96, 46, 1, 2, 3, 255)"));
		}
	}
}
