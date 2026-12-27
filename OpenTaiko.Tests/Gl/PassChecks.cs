using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using FDK;
using OpenTaiko;
using Silk.NET.OpenGLES;
using Xunit;
using static OpenTaikoTests.Gl.HdrChecks;

namespace OpenTaikoTests.Gl {
	// named targets, passes in linear space, bloom, automatic exposure
	internal static class PassChecks {
		private const string Copy = "vec4 c = texelFetch(uTex, ivec2(gl_FragCoord.xy), 0); ";
		private static string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);
		private static double Linear(double d) => d <= 0.04045 ? d / 12.92 : Math.Pow((d + 0.055) / 1.055, 2.4);

		private static object? Named(Lua3DScene s, string name) {
			foreach (object n in (IEnumerable)Part(Renderer(s), "_named")!) if (((SceneTarget)Part(n, "Spec")!).name == name) return n;
			return null;
		}
		private static unsafe float[] Floats(object target) {
			var gl = Game.Gl; int w = (int)Part(target, "Width")!, h = (int)Part(target, "Height")!;
			var px = new float[w * h * 4];
			gl.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)Part(target, "Fbo")!);
			fixed (float* p = px) gl.ReadPixels(0, 0, (uint)w, (uint)h, PixelFormat.Rgba, PixelType.Float, p);
			gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
			return px;
		}
		private static float[] Texels(Lua3DScene s, string name) { object n = Named(s, name)!; return Floats(((Array)Part(n, "Pictures")!).GetValue((int)Part(n, "At")!)!); }
		private static void Close(double want, double got, double by, string what) => Assert.True(Math.Abs(want - got) <= by, $"{what}: {want:0.#####} expected, {got:0.#####} found");

		// ── passes ──
		public static void OutputLeavesTheScene() => BothWays(way => {
			const string side = "s:SetPostPass('{0}', {{ source = 'void main(){{ frag = vec4(1., 0., 1., .3); }}', output = 't', phase = '{1}', blend = '{2}', space = '{3}' }}); ";
			foreach (string state in new[] { "", "s:SetToneMap{curve = 'aces', hdr = true}; " }) {
				using var stage = new Stage("s = new(); full(s); s:SetSkyShader(nil); " + state + "s:CreateTarget('t', {scale = 0.5})");
				var plain = stage.Picture(frames: 3);
				foreach (string phase in new[] { "opaque", "final" }) foreach (string space in new[] { "display", "linear" }) foreach (int at in new[] { 1, 2, 9 }) {
					if (space == "linear" && state == "") continue;   // that one changes the scene to linear light
					stage.Do(string.Format(side, "side", phase, at == 2 ? "add" : "replace", space) + $"s:MovePostPass('side', {at})");
					Same(plain, stage.Picture(), 0, $"{way}, {state}{phase}, {space}, position {at}");
				}
				if (way == "float") Assert.True(Texels(stage.Scene(), "t")[0] > 0.2f, way + ": nothing was written");
				// no pass left that writes the scene
				stage.Do("s:RemovePostPass('line'); s:RemovePostPass('side'); s:RemovePostPass('tint')");
				plain = stage.Picture();
				stage.Do(string.Format(side, "side", "final", "replace", "display"));
				Same(plain, stage.Picture(), 0, $"{way}, {state}alone");
				if (state != "") { stage.Do(string.Format(side, "side", "final", "replace", "linear")); Same(plain, stage.Picture(), 0, $"{way}, linear, alone"); }
				stage.Do("s:SetAntialias(true)"); var smooth = stage.Picture();
				stage.Do("s:RemovePostPass('side')"); Same(smooth, stage.Picture(), 0, $"{way}, {state}with FXAA");
				Assert.Equal("", stage.Scene().GetShaderError());
			}
		});

		public static void Spaces() => BothWays(way => {
			using var stage = new Stage("s = new(); bars(s, 0.25); s:SetToneMap{hdr = true}");
			double value = Linear(Display(0.25));   // linear
			var steps = new (string Name, string Phase, bool Linear, double Mul, double Add)[] {
				("a", "opaque", false, .5, 0), ("b", "opaque", true, 2, 0), ("c", "opaque", false, 1, .1), ("d", "opaque", true, 1.5, 0), ("e", "opaque", true, 1.2, 0),
				("f", "final", true, .8, .02), ("g", "final", false, .9, 0), ("h", "final", true, 1.1, 0), ("i", "final", false, 1, .05),
			};
			foreach (var p in steps) {
				stage.Do($"s:SetPostPass('{p.Name}', {{ source = 'uniform vec2 k; void main(){{ {Copy}frag = vec4(c.rgb * k.x + k.y, 1.); }}', phase = '{p.Phase}', space = '{(p.Linear ? "linear" : "display")}', uniforms = {{ k = {{ {N(p.Mul)}, {N(p.Add)} }} }} }})");
				double v = value;
				// linear final passes run before the display ones
				foreach (var q in steps.TakeWhile(q => q != p).Append(p).OrderBy(q => q.Phase == "final" ? q.Linear ? 1 : 2 : 0)) {
					if (q.Linear) { if (way == "float") v = v * q.Mul + q.Add; }
					else v = Linear(Display(v) * q.Mul + q.Add);
				}
				Near(Display(v) * 255, At(stage.Picture(), 0, 1)[0], 4, $"{way}, up to {p.Name}");
			}
			Assert.Equal("", stage.Scene().GetShaderError());
		});

		public static void History() {
			NeedFloats();
			const string count = "s:SetPostPass('count', { source = 'uniform highp sampler2D before; void main(){ frag = vec4(uHistory, texelFetch(before, ivec2(gl_FragCoord.xy), 0).g + 1., 0., 1.); }', output = 'h', inputs = { before = 'h.last' } })";
			using var stage = new Stage("s = new(); h = s:CreateTarget('h', { history = true, filter = 'nearest' }); " + count);
			var scene = stage.Scene();
			void Is(double history, double g, string what) {
				stage.Picture();
				var px = Texels(scene, "h");
				foreach (int i in new[] { 0, px.Length - 4 }) { Close(history, px[i], 0, what + ", uHistory"); Close(g, px[i + 1], 0, what + ", counter"); }
			}
			Is(0, 1, "first frame"); Is(1, 2, "second frame"); Is(1, 3, "third frame");
			// another pass comes, goes, and changes
			stage.Do($"s:SetPostPass('other', 'void main(){{ {Copy}frag = c; }}', 0.5, 'replace', 'opaque')"); Is(1, 4, "with another pass");
			stage.Do("s:EnablePostPass('other', false)"); Is(1, 5, "another pass off");
			// a second write in one frame goes into the same picture
			stage.Do("s:SetPostPass('more', { source = 'void main(){ frag = vec4(0., .5, 0., 1.); }', output = 'h', blend = 'add' })"); Is(1, 6.5, "written twice"); Is(1, 8, "written twice again");
			stage.Do("s:RemovePostPass('more')"); Is(1, 9, "written once");
			scene.ResetHistory(); Is(0, 1, "after a cut"); Is(1, 2, "after a cut, second");
			stage.Do("s:SetRenderScale(0.5)"); Is(0, 1, "new size"); Is(1, 2, "new size, second");
			stage.Do("s:SetRenderScale(1)"); Is(0, 1, "old size");
			stage.Do("h = s:CreateTarget('h', { history = true, format = 'rg16f' })"); Is(0, 1, "replaced"); Is(1, 2, "replaced, second");
			// blended into what the target held
			foreach (string history in new[] { "false", "true" }) {
				stage.Do($"s:RemovePostPass('count'); s:CreateTarget('a', {{ history = {history} }}); s:SetPostPass('sum', {{ source = 'void main(){{ frag = vec4(.25, 0., 0., 1.); }}', output = 'a', blend = 'add' }})");
				for (int i = 1; i <= 4; i++) { stage.Picture(); Close(.25 * i, Texels(scene, "a")[0], 0, $"sum, history {history}, frame {i}"); }
			}
			Assert.Equal("", scene.GetShaderError());
		}

		public static void Inputs() {
			NeedFloats();
			using var stage = new Stage("""
				s = new(); local c = card(s, -4, -4, 4, 4, 4); s:ObjSetTint(c, 0.6, 0.6, 0.6)
				t = s:CreateTarget('t', { width = 7, height = 5 }); u = s:CreateTarget('u'); r = s:CreateTarget('r', { format = 'rgba8' })
				local p = {} for i = 1, 4 do p[i] = 0x3366CC end s:RegisterTexture(8, p, 2, 2)
				s:SetPostPass('t', { source = 'void main(){ frag = vec4(uRes, 3., 1.); }', output = 't' })
				s:SetPostPass('dark', 'void main(){ frag = vec4(0., 0., 0., 1.); }')
				""");
			var scene = stage.Scene();
			const string read = "void main(){ vec2 uv = gl_FragCoord.xy / uRes; frag = vec4(texture(col, uv).r, abs(texture(dep, uv).r - textureLod(uDepth, uv, 0.).r) < 1e-6 ? 1. : 0., texture(small, uv).b, texture(own, uv).b + texture(shade, uv).r); }";
			foreach (string space in new[] { "display", "linear" }) {
				stage.Do($"s:SetPostPass('u', {{ source = 'uniform highp sampler2D col, dep, small, own, shade; {read}', output = 'u', space = '{space}', inputs = {{ col = 'color', dep = 'depth', small = 't', shade = 'sunShadow' }} }}); s:SetPassTexture('u', 'own', 8)");
				stage.Picture(frames: 2);
				var px = Texels(scene, "u");
				Close(space == "linear" ? Linear(.6) : .6, px[0], .004, space + ", color"); Close(1, px[1], 0, space + ", depth");
				Close(3, px[2], 0, space + ", target"); Close(.8, px[3], .004, space + ", texture");
			}
			Assert.Equal(new[] { 7f, 5f }, Texels(scene, "t")[..2]);
			// a target shown by an object
			stage.Do("s:SetPostPass('r', { source = 'void main(){ frag = vec4(.2, .6, .9, 1.); }', output = 'r' }); s:RemovePostPass('dark'); s:RemovePostPass('u'); card(s, -4, -4, 4, 4, 3, r.texture)");
			var shown = At(stage.Picture(frames: 3), 0, 1);
			Near(51, shown[0], 1, "shown"); Near(153, shown[1], 1, "shown"); Near(230, shown[2], 1, "shown");
			// no sampler is left behind
			for (int unit = 0; unit < 16; unit++) { Game.Gl.ActiveTexture(TextureUnit.Texture0 + unit); Assert.Equal(0, Game.Gl.GetInteger(GLEnum.SamplerBinding)); }
			Game.Gl.ActiveTexture(TextureUnit.Texture0);
			Assert.Equal("", scene.GetShaderError());
		}

		public static void Formats() => BothWays(way => {
			using var stage = new Stage("s = new(); s:CreateTarget('first', { width = 4, height = 4 }); s:SetPostPass('first', { source = 'void main(){ frag = vec4(1.); }', output = 'first' })");
			var scene = stage.Scene();
			stage.Picture();
			int before = Targets(scene);
			foreach (string format in new[] { "rgba8", "r8", "r16f", "rg16f", "r11f", "rgba16f" }) {
				stage.Do($"t = s:CreateTarget('t', {{ format = '{format}', scale = 0.25 }}); s:SetPostPass('fill', {{ source = 'void main(){{ frag = vec4(1., .5, .25, 1.); }}', output = 't' }})");
				stage.Picture(frames: 2);
				object n = Named(scene, "t")!;
				Assert.Equal((Size / 4, Size / 4), ((int)Part(n, "W")!, (int)Part(n, "H")!));
				string got = Part(((Array)Part(n, "Pictures")!).GetValue(0)!, "Format")!.ToString()!.ToLowerInvariant();
				if (way == "no float" && format.EndsWith('f')) Assert.StartsWith("rgba8", got);
				else Assert.True(got.StartsWith(format) || got == "rgba16f", $"{format} became {got}");
			}
			Assert.Equal(before + 6, Targets(scene));
			// switching passes makes nothing new
			stage.Do("s:SetPostPass('b', 'void main(){ frag = vec4(1.); }')"); stage.Picture();
			before = Targets(scene);
			for (int i = 0; i < 6; i++) { stage.Do($"s:EnablePostPass('fill', {(i % 2 == 0 ? "false" : "true")})"); stage.Picture(); }
			Assert.Equal(before, Targets(scene));
			uint gone = (uint)Part(((Array)Part(Named(scene, "t")!, "Pictures")!).GetValue(0)!, "Texture")!;
			stage.Do("t:Dispose(); t:Dispose()");
			Assert.False(Game.Gl.IsTexture(gone));
			Assert.Null(Named(scene, "t"));
			stage.Picture(frames: 2);   // the pass is skipped
			stage.Do("t = s:CreateTarget('t')"); stage.Picture();
			Assert.NotNull(Named(scene, "t"));
			Assert.Equal("", scene.GetShaderError());
		});

		// a pass that reads depth under any name ends msaa
		public static void Samples() {
			NeedFloats();
			using var stage = new Stage("s = new(); s:CreateTarget('t'); card(s, -2, -2, 2, 2, 4)");
			var scene = stage.Scene();
			if ((string)stage.Get("s:SetAntialias('msaa4')") != "msaa4") throw new GlSkip("no 4 samples");
			stage.Do("s:SetPostPass('far', { source = 'uniform highp sampler2D d; void main(){ frag = vec4(texelFetch(d, ivec2(gl_FragCoord.xy), 0).r, 0., 0., 1.); }', output = 't', inputs = { d = 'depth' } })");
			Assert.Equal("fxaa", stage.Get("s:SetAntialias('msaa4')"));
			stage.Picture(); var smooth = Texels(scene, "t");
			stage.Do("s:SetAntialias('none')"); stage.Picture();
			Assert.Equal(Texels(scene, "t"), smooth);
			// a low automatic exposure still reaches white
			stage.Do("s:RemovePostPass('far'); local d = display(40); s:ObjSetTint(card(s, -5, -5, 5, 5, 3), d, d, d); s:SetExposure{ auto = true }");
			Assert.Equal("msaa4", stage.Get("s:SetAntialias('msaa4')"));
			Near(255, At(stage.Picture(frames: 2), 0, 1)[0], 1, "bright wall");
		}

		// an object made late, its target still empty in the first frame
		public static void Shadow() {
			using var stage = new Stage("""
				function make(target)
					local s, tex = new(), 1
					s:SetLighting(true); s:SetAmbient(0.4, 0.4, 0.4); s:SetSun(0.4, 0.8, -0.4, 0.9, 0.9, 0.9); s:SetShadows(true); s:SetShadowFocus(0, 0, 0); s:SetShadowArea(12)
					s:SetCameraPosition(0, 3, -7); s:SetCameraAngles(0, -14); s:SetCameraFov(60)
					s:ObjAddQuadTex(s:NewObject(), -6, 0, -6, -6, 0, 6, 6, 0, 6, 6, 0, -6, 1, 1, 1, 1)
					draw(s, 70)
					if target then
						tex = s:CreateTarget('t', { width = 4, height = 4, format = 'rgba8' }).texture
						s:SetPostPass('t', { source = 'void main(){ frag = vec4(1.); }', output = 't' })
					end
					local wall = s:NewObject()
					s:ObjAddQuadTex(wall, -1, 0.5, 0, -1, 2, 0, 1, 2, 0, 1, 0.5, 0, tex, 1, 1, 1)
					s:ObjSetTransform(wall, { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 })
					draw(s, 3)
					return s
				end
				a = make(false); b = make(true)
				""");
			var plain = Read(stage.Scene("a"));
			Same(plain, Read(stage.Scene("b")), 1, "target on the wall");
			stage.Do("a:SetShadows(false)"); Other(plain, stage.Picture("a"), "without shadows");
		}

		public static void Table() {
			NeedFloats();
			using var stage = new Stage("s = new(); bars(s, 0.5); t = s:CreateTarget('t', { width = 4, height = 2, format = 'rgba8' }); s:SetPostPass('t', { source = 'void main(){ frag = vec4(1., 0., 0., 1.); }', output = 't' }); s:SetToneMap{table = t.texture}");
			Near(Display(.5) * 255, At(stage.Picture(), 0, 1)[1], 2, "table not drawn yet");
			var px = At(stage.Picture(), 0, 1);
			Near(255, px[0], 1, "red"); Near(0, px[1], 1, "green");
		}

		public static void Arguments() {
			using var stage = new Stage("s = new(); t = s:CreateTarget('t'); h = s:CreateTarget('h', { history = true })");
			var scene = stage.Scene();
			const string pass = "s:SetPostPass('p', { source = 'x', ";
			void Fails(string call, string text) { string e = stage.Error(call); Assert.True(e.Contains(text), $"{call} said: {e}"); }
			Fails("s:CreateTarget('a.b')", "without a point"); Fails("s:CreateTarget('')", "a name");
			foreach (string name in new[] { "color", "depth", "normal", "motion", "objectId", "sunShadow" }) Fails($"s:CreateTarget('{name}')", "taken by the engine");
			Fails("s:CreateTarget('a', 5)", "a table of options"); Fails("s:CreateTarget('a', { format = 'rgb' })", "unknown format 'rgb'"); Fails("s:CreateTarget('a', { filter = 'soft' })", "unknown filter 'soft'");
			Fails("s:CreateTarget('a', { scale = 2 })", "'scale' must be from 0.01 to 1"); Fails("s:CreateTarget('a', { width = 8 })", "go together"); Fails("s:CreateTarget('a', { size = 8 })", "unknown key 'size'");
			Fails("s:SetPostPass('p', {})", "'source' is missing"); Fails(pass + "phase = 'late' })", "'phase' must be"); Fails(pass + "blend = 'sub' })", "'blend' must be"); Fails(pass + "space = 'srgb' })", "'space' must be");
			Fails(pass + "output = 'no' })", "unknown target 'no'"); Fails(pass + "inputs = { a = 'no' } })", "unknown input 'no'"); Fails(pass + "inputs = { a = 't.last' } })", "'t' has no history");
			foreach (string name in new[] { "normal", "objectId", "motion" }) Assert.Equal("", stage.Error(pass + $"inputs = {{ a = '{name}' }} }}); s:RemovePostPass('p')"));
			Fails(pass + "output = 't', inputs = { a = 't' } })", "reads and writes 't'"); Fails(pass + "inputs = { uTex = 't' } })", "set by the engine"); Fails(pass + "inputs = { 't' } })", "'inputs' must be");
			Fails(pass + "uniforms = { a = 'x' } })", "uniform 'a'"); Fails(pass + "uniforms = { a = { 1, 2, 3, 4, 5 } } })", "uniform 'a'"); Fails(pass + "inputs = 5 })", "'inputs' must be a table");
			string many = string.Join(", ", Enumerable.Range(0, 13).Select(i => $"i{i} = 't'"));
			Fails(pass + $"inputs = {{ {many} }} }})", "at most 12 inputs");
			Assert.Empty(scene._effects);   // a wrong call changes nothing
			stage.Do(pass + "output = 'h', space = 'linear', phase = 'opaque', blend = 'add', inputs = { a = 'h.last', b = 't', c = 'color' }, uniforms = { x = 2, v = { 1, 2, 3 } } })");
			var p = scene._effects[0];
			Assert.Equal(("h", true, true, "add", 3), (p.Output, p.Linear, p.Opaque, p.Blend, p.Reads.Count));
			Assert.Contains(new PassRead("a", "h", true), p.Reads);
			Assert.Equal((1, 2f), (p.Inputs.Values["x"].Size, p.Inputs.Values["x"].X)); Assert.Equal((3, 3f), (p.Inputs.Values["v"].Size, p.Inputs.Values["v"].Z));
			Assert.True(scene.AsksHdr);
			Fails("s:SetPassTexture('p', 'z', h.texture)", "reads and writes 'h'");
			stage.Do("for i = 1, 9 do s:SetPassTexture('p', 'z' .. i, i) end"); Fails("s:SetPassTexture('p', 'z10', 10)", "At most 9");
			stage.Do("s:EnablePostPass('p', false)"); Assert.False(scene.AsksHdr);
			// the old form takes the new settings back
			stage.Do("s:EnablePostPass('p', true); s:SetPostPass('p', 'y')");
			Assert.Equal(("", false, false, "replace", 0), (p.Output, p.Linear, p.Opaque, p.Blend, p.Reads.Count));
			Assert.False(scene.AsksHdr);
			stage.Do("s:SetPostPass('p', { source = '' })"); Assert.Empty(scene._effects);
			// the id follows the name
			int id = Convert.ToInt32(stage.Get("t.texture"));
			stage.Do("old = t; t = s:CreateTarget('t', { scale = 0.5 }); old:Dispose()");
			Assert.Equal(id, Convert.ToInt32(stage.Get("t.texture"))); Assert.True(scene._targets.ContainsKey("t"));

			Fails("s:SetExposure{ min = 5, max = 2 }", "'min' is above 'max'"); Fails("s:SetExposure{ auto = 1 }", "'auto' must be"); Fails("s:SetExposure{ k = 1 }", "unknown key 'k'"); Fails("s:SetExposure('x')", "a number or a table");
			stage.Do("s:SetExposure{ auto = true, key = 0.2 }; s:SetExposure{ speed = 5 }");
			Assert.Equal((true, .2, 5.0, 4.0), (scene._autoExposure, scene._autoKey, scene._autoSpeed, scene._autoMax)); Assert.True(scene.AsksHdr);
			stage.Do("s:SetExposure(2)"); Assert.Equal((false, 2.0), (scene._autoExposure, scene._exposure));
			stage.Do("s:SetExposure{ auto = true }; s:SetExposure{ auto = false }"); Assert.False(scene.AsksHdr);
		}

		// ── bloom library ──
		private static string Library() {
			string lib = Path.Combine(Environment.GetEnvironmentVariable("OPENTAIKO_GLOBAL") ?? Path.Combine(AppContext.BaseDirectory, "Global"), "Modules", "Lib").Replace('\\', '/');
			if (!File.Exists(lib + "/World/OWM3d/bloom.lua")) throw new GlSkip("no World library in " + lib);
			return $"package.path = '{lib}/?.lua'; Bloom = require('World.OWM3d.bloom'); ";
		}
		private static double Sum(float[] px) { double sum = 0; for (int i = 0; i < px.Length; i += 4) sum += px[i]; return sum; }

		public static void BloomSpread() {
			NeedFloats();
			const int n = 512;
			// 4x4 pixels of 16 in the middle
			using var stage = new Stage(Library() + $"s = new({n}); s:SetBlackSky(true); local c = card(s, -2 / 64, -2 / 64, 2 / 64, 2 / 64, 4); local d = display(16); s:ObjSetTint(c, d, d, d); s:SetToneMap{{hdr = true}}");
			var scene = stage.Scene();
			stage.Picture(frames: 2);
			double light = Sum(Floats(Part(Part(Renderer(scene), "_size")!, "Hdr")!));
			Close(16 * 16, light, 5, "light of the point");
			foreach (var (first, levels, format) in new[] { (.5, 6, "rgba16f"), (.5, 6, "r11f"), (.25, 4, "rgba16f") }) {
				stage.Do($"bloom = Bloom.new(s, {{ steady = false, amount = 0.05, first = {N(first)}, levels = {levels}, format = '{format}' }})");
				var px = stage.Picture(frames: 2);
				Assert.Equal("", scene.GetShaderError());
				var glow = Texels(scene, "bloom1");
				int w = (int)(n * first);
				double added = Sum(glow) / (first * first) * scene._bloomAmount;
				Close(.05, added / light, format == "r11f" ? .0025 : .001, $"share of the light, {levels} levels, {format}");   // r11f rounds down in every pass
				// falls outwards, the same on all sides
				float G(int x, int y) => glow[(y * w + x) * 4];
				for (int i = 0; i < w / 2; i++) {
					float right = G(w / 2 + i, w / 2), left = G(w / 2 - 1 - i, w / 2), up = G(w / 2, w / 2 + i);
					Close(right, left, right * .03 + 1e-5, $"left and right at {i}"); Close(right, up, right * .03 + 1e-5, $"up and right at {i}");
					if (i > 0) Assert.True(right <= G(w / 2 + i - 1, w / 2) * 1.02f + 1e-5f, $"{levels} levels: the glow grows from {G(w / 2 + i - 1, w / 2)} to {right} at {i}");
				}
				int near = px[(n / 2 * n + n / 2 + 8) * 4];
				Close(Display(G(w / 2 + (int)(8 * first), w / 2) * scene._bloomAmount) * 255, near, 4, "glow in the picture");
				stage.Do("bloom:dispose(); bloom:dispose()");
				Assert.Empty(scene._effects); Assert.Empty(scene._targets); Assert.Null(scene._bloomFrom);
			}
		}

		public static void BloomBlack() => BothWays(way => {
			using var stage = new Stage(Library() + "s = new(); s:SetBlackSky(true); s:SetToneMap{curve = 'aces', hdr = true}");
			var plain = stage.Picture();
			stage.Do("bloom = Bloom.new(s, { amount = 0.5 })");
			Same(plain, stage.Picture(frames: 2), 0, way + ", black");
			stage.Do("local c = card(s, -1, -1, 1, 1, 4); s:ObjSetTint(c, 2, 2, 2)");
			var lit = stage.Picture(frames: 2);
			if (way == "float") Assert.True(At(lit, 0, 8)[0] > At(plain, 0, 8)[0] + 4, "no glow beside the card");
			stage.Do("bloom:setAmount(0)"); var none = stage.Picture();
			stage.Do("bloom:dispose()"); Same(none, stage.Picture(), 0, way + ", amount 0");
			// a second one takes the place of the first
			stage.Do("bloom = Bloom.new(s, { levels = 6 }); other = Bloom.new(s, { levels = 4 }); bloom:dispose()");
			Assert.Equal((7, 4, "bloom1"), (stage.Scene()._effects.Count, stage.Scene()._targets.Count, stage.Scene()._bloomFrom));
			stage.Do("other:dispose()"); Assert.Empty(stage.Scene()._effects); Assert.Null(stage.Scene()._bloomFrom);
			Assert.Equal("", stage.Scene().GetShaderError());
		});

		// ── automatic exposure ──
		private static double Exposure(Lua3DScene s) {
			object r = Renderer(s);
			var px = Floats(((Array)Part(r, "_exposures")!).GetValue((int)Part(r, "_exposureAt")!)!);
			return Math.Pow(2, px[0] + px[1]);
		}
		private const string Grey = "s = new(); wall = card(s, -5, -5, 5, 5, 4); time = 0; function grey(c) local d = display(c); s:ObjSetTint(wall, d, d, d) end; function go(sec, fps) for _ = 1, sec * fps do time = time + 1 / fps; s:SetTime(time); draw(s) end end; ";

		public static void AutoExposure() {
			NeedFloats();
			using var stage = new Stage(Grey + "s:SetExposure{ auto = true, min = 0.01, max = 100 }; grey(0.02); go(0.05, 60)");
			var scene = stage.Scene();
			Close(1, Exposure(scene) * .02 / .18, .03, "first frame");
			foreach (int fps in new[] { 20, 60, 240 }) foreach (double level in new[] { .6, .01 }) {
				stage.Do($"grey({N(level)}); go(3, {fps})");
				Close(1, Exposure(scene) * level / .18, .03, $"{fps} per second, grey {level}");
				Near(Display(.18) * 255, At(Read(scene), 0, 1)[0], 3, $"picture, {fps} per second, grey {level}");
			}
			stage.Do("s:SetExposure{ bias = 1 }; go(3, 60)"); Close(1, Exposure(scene) * .01 / .36, .03, "bias 1");
			stage.Do("s:SetExposure{ bias = 0, max = 5 }; go(3, 60)"); Close(5, Exposure(scene), .15, "most");
			stage.Do("s:SetExposure{ min = 2 }; grey(4); go(3, 60)"); Close(2, Exposure(scene), .06, "least");
			// values that are no number do not stay
			stage.Do("s:SetPostPass('bad', { source = 'void main(){ float z = 0. * uTime; frag = vec4(vec3(z / z), 1.); }', space = 'linear' }); go(0.5, 60); s:RemovePostPass('bad'); go(3, 60)");
			Close(2, Exposure(scene), .06, "after broken pixels");
			int made = Targets(scene);
			stage.Do("s:SetExposure(1); s:SetToneMap{hdr = true}; go(1, 10); s:SetExposure{ auto = true }; go(1, 10)");
			Assert.Equal(made, Targets(scene));
			Assert.Equal("", scene.GetShaderError());
			WithoutFloats(() => { stage.Picture(); Assert.Equal("", scene.GetShaderError()); });
		}

		// empty parts of a see-through canvas do not count
		public static void AutoExposureCanvas() {
			NeedFloats();
			const string auto = ":SetExposure{ auto = true, min = 0.01, max = 100 }; ";
			using var stage = new Stage("s = new(); e = new(); local d = display(0.18); s:ObjSetTint(card(s, -1, -1, 1, 1, 4), d, d, d); s" + auto + "e" + auto + "function clear(s) s:ClearTransparent(); s:Render(); s:Upload() end; clear(s); clear(e)");
			Close(1, Exposure(stage.Scene()), .1, "small card");
			Close(1, Exposure(stage.Scene("e")), .01, "nothing drawn");
			stage.Do("local d = display(0.09); s:ObjSetTint(card(s, -1, -1, 1, 1, 3), d, d, d); s:CameraCut(); clear(s)");
			Close(2, Exposure(stage.Scene()), .2, "darker card");
		}

		public static void AutoExposureSteps() {
			NeedFloats();
			using var stage = new Stage(Grey + "s:SetExposure{ auto = true, min = 0.01, max = 100 }; grey(0.18); go(0.05, 60); grey(0.36)");
			var scene = stage.Scene();
			stage.Do("time = time + 0.1; s:SetTime(time); draw(s)");
			double share = 1 - Math.Exp(-.2);
			Close(Math.Pow(2, -share), Exposure(scene), .01, "0.1 s");
			stage.Do("draw(s, 5)"); Close(Math.Pow(2, -share), Exposure(scene), .01, "clock stands");
			stage.Do("time = time + 60; s:SetTime(time); draw(s)"); Close(Math.Pow(2, -1 + Math.Exp(-.4)), Exposure(scene), .01, "at most 0.1 s in one step");
			scene.ResetHistory(); stage.Do("draw(s)"); Close(.5, Exposure(scene), .01, "after a cut");
			stage.Do("grey(0.09); s:SetRenderScale(0.5); draw(s)"); Close(2, Exposure(scene), .04, "new size");
			stage.Do("s:SetExposure(1); draw(s); grey(0.72); s:SetExposure{ auto = true }; draw(s)"); Close(.25, Exposure(scene), .01, "on again");
		}
	}
}
