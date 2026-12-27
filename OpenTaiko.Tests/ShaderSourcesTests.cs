using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// The GLSL sources embedded from src/Lua/3D/Shaders: they load, hold only ASCII (ANGLE rejects any other byte,
	// comments included), and the path tracer kernel's constants follow the layout the C# side writes.
	public class ShaderSourcesTests {
		private static string[] Files => typeof(ShaderSources).Assembly.GetManifestResourceNames()
			.Where(n => n.StartsWith(ShaderSources.Prefix, StringComparison.Ordinal)).Select(n => n[ShaderSources.Prefix.Length..]).ToArray();

		[Fact]
		public void EveryShaderIsEmbeddedAndPureAscii() {
			Assert.Contains("world.frag", Files);
			Assert.Contains("raytrace.comp", Files);
			foreach (var f in Files) {
				string src = ShaderSources.Get(f);
				Assert.NotEqual("", src.Trim());
				Assert.False(src.Any(c => c > 127), f + " holds a non-ASCII character");
				Assert.Same(src, ShaderSources.Get(f));   // read once
			}
		}

		[Fact]
		public void EveryShaderFileOfTheProjectIsEmbedded() {
			string folder = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "OpenTaiko", "src", "Lua", "3D", "Shaders");
			Assert.Equal(Directory.GetFiles(folder).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal), Files.Order(StringComparer.Ordinal));
			foreach (string name in new[] { "curve", "color", "light", "tonemap", "vertex" }) Assert.Contains(name + ".glsl", Files);
		}

		[Fact]
		public void IncludesAreNestedAndComeOnce() {
			string color = ShaderSources.Full("color.glsl"), curve = ShaderSources.Get("curve.glsl");
			Assert.DoesNotContain("//#", color);
			Assert.StartsWith(curve, color);
			Assert.Contains("// tone user", color);
			Assert.Equal("a\n" + color + "b\nc\n", ShaderSources.Expand("a\n//#color\r\nb\n//#curve\n//#color\nc\n"));
			// the engine's files first, then the stage's
			string? Stage(string name) => name == "noise" ? "//#light\nfloat noise;" : name == "light" ? "wrong" : null;
			Assert.Equal(ShaderSources.Get("light.glsl") + "float noise;\nend", ShaderSources.Expand("//#noise\n//#light\nend", Stage));
			foreach (string same in new[] { "", "a //#color\n", " //#color\n", "//# color\n", "//#ifdef A\nb" }) Assert.Equal(same, ShaderSources.Expand(same));
			Assert.Same(curve, ShaderSources.Expand(curve));
		}

		[Fact]
		public void AnUnknownIncludeNamesFileAndLine() {
			string Error(string src, Func<string, string?>? stage = null) => Assert.Throws<InvalidOperationException>(() => ShaderSources.Expand(src, stage, "water.frag")).Message;
			Assert.Equal("water.frag:3: unknown shader include 'nope'", Error("a\n//#color\n//#nope\n"));
			Assert.Equal("waves:2: unknown shader include 'nope'", Error("a\n//#waves\n", n => n == "waves" ? "b\r\n//#nope\r\n" : null));
		}

		[Theory]
		[InlineData("world.frag")]
		[InlineData("terrain.frag")]
		[InlineData("grass.frag")]
		[InlineData("grasstile.frag")]
		[InlineData("particle.frag")]
		public void ColorOutWrapsTheSource(string file) {
			string src = "#version 300 es\n#define X\n" + ShaderSources.Get(file).Replace("#version 300 es", "").Replace("\r", "");
			foreach (int off in new[] { 0, 2, 12 }) Assert.Same(src, ShaderSources.ColorOut(src, off, true));
			string s = ShaderSources.ColorOut(src, 1 | 3 << 2, true);
			Assert.StartsWith("#version 300 es\n#define COLOR_OUT\n#define LINEAR_LIGHT\n#define TONE 2\n#define X\n", s);
			const string calls = "\n//#color\n//#light\n#define main mainBody\n", end = "\n#undef main\nvoid main(){ mainBody(); frag = vec4(outColor(frag.rgb), clamp(frag.a, 0.0, 1.0)); }\n";
			Assert.EndsWith(end, s);
			Assert.Contains("out vec4 frag;" + calls, s);
			if (s.Contains("// style globals")) Assert.True(s.IndexOf("//#color") < s.IndexOf("// style globals"));
			// nothing else is touched
			Assert.Equal(src, s[..^end.Length].Replace(calls, "").Replace("#define COLOR_OUT\n#define LINEAR_LIGHT\n#define TONE 2\n", ""));
			Assert.DoesNotContain("#define TONE", ShaderSources.ColorOut(src, 1, false));
			Assert.DoesNotContain("#define LINEAR_LIGHT", ShaderSources.ColorOut(src, 3, false));
		}

		// without LINEAR_LIGHT: no line of the linear path is left
		[Theory]
		[InlineData("world.frag")]
		[InlineData("terrain.frag")]
		[InlineData("grass.frag")]
		[InlineData("grasstile.frag")]
		[InlineData("grasstile.vert")]
		public void LinearLightIsLeftOutWhenOff(string file) {
			string src = ShaderSources.Get(file).Replace("\r", "");
			string Kept(bool linear) {
				var kept = new System.Text.StringBuilder();
				var open = new System.Collections.Generic.Stack<bool?>();   // null: another switch
				foreach (string line in src.Split('\n')) {
					if (line.StartsWith("#if")) open.Push(line == "#ifdef LINEAR_LIGHT" ? linear : null);
					else if (line == "#else" && open.Peek() is { } on) { open.Pop(); open.Push(!on); continue; }
					else if (line == "#endif" && open.Pop() != null) continue;
					if (line != "#ifdef LINEAR_LIGHT" && !open.Contains(false)) kept.Append(line).Append('\n');
				}
				Assert.Empty(open);
				return kept.ToString();
			}
			string[] names = { "LINEAR_LIGHT", "lightFall(", "toLinear(", "toDisplay(", "uOut" };
			string off = Kept(false);
			foreach (string name in names) Assert.DoesNotContain(name, off);
			Assert.NotEqual(off, Kept(true));
			Assert.Contains(names[1..], name => Kept(true).Contains(name));
		}

		[Fact]
		public void LinearVertexKeepsTheVersionFirst() {
			string s = ShaderSources.LinearVertex("#version 300 es\n#define X\nvoid main(){}");
			Assert.StartsWith("#version 300 es\n#define LINEAR_LIGHT\n", s);
			Assert.EndsWith("\n#define X\nvoid main(){}", s);
			Assert.Contains("float lightFall(", s);
			Assert.DoesNotContain("//#", s);
		}

		[Fact]
		public void ColorOutLeavesStageTextUnscanned() {
			const string src = "#version 300 es\n// out vec4 no;\n/* out vec4\nno; */ layout(location=0) out highp vec4 c; void main(void){\n//#region\n c = vec4(1.); }";
			string s = ShaderSources.ColorOut(src, 1, false, userCode: true);
			Assert.StartsWith(src[..src.IndexOf(" void main")] + "\n#define COLOR_OUT\n", s);
			Assert.Contains("#define main mainBody\n#line 4\n void main(void){\n//#region\n c = vec4(1.); }\n#undef main\n", s);
			Assert.EndsWith("c = vec4(outColor(c.rgb), clamp(c.a, 0.0, 1.0)); }\n", s);
			Assert.Contains("vec3 outColor(vec3 c){", s);
			const string none = "#version 300 es\nout vec3 c; void main(){ c = vec3(1.); }";
			Assert.Same(none, ShaderSources.ColorOut(none, 1, false, userCode: true));
			Assert.Same(none, ShaderSources.Limited(none));
			s = ShaderSources.Limited(src);
			Assert.StartsWith(src[..src.IndexOf(" void main")] + "\n#define main mainBody\n#line 4\n void main(void){\n//#region\n", s);
			Assert.EndsWith("\n#undef main\nvoid main(){ mainBody(); c = vec4(max(c.rgb, vec3(0.0)), clamp(c.a, 0.0, 1.0)); }\n", s);
		}

		[Fact]
		public void PostPassOrderAndInputsAreSceneLocal() {
			using var scene = new Lua3DScene();
			Assert.Empty(scene._effects);
			scene.SetPostShader("legacy");
			scene.SetPostPass("a", "first", .5, "add", "opaque");
			scene.SetPostPass("b", "second");
			scene.EnablePostPass("a", false);
			scene.SetPassUniform("a", "gain", .75);
			scene.SetPassTexture("a", "paper", 7);
			scene.MovePostPass("b", 1);
			Assert.Equal("b", scene._effects[0].Name);
			var a = scene._effects[1];
			Assert.False(a.Enabled);
			Assert.True(a.Opaque);
			Assert.Equal(.5, a.Scale);
			Assert.Equal("add", a.Blend);
			Assert.Equal(1, a.Inputs.Values["gain"].Size);
			Assert.Equal(.75f, a.Inputs.Values["gain"].X);
			Assert.Equal(7, a.Inputs.Textures["paper"]);
			scene.SetPostPass("a", "changed");
			Assert.Same(a, scene._effects[1]);
			scene.SetPassTexture("a", "paper", -1);
			Assert.Empty(a.Inputs.Textures);
			scene.RemovePostPass("b");
			scene.SetPostPass("a", "");
			Assert.Empty(scene._effects);
			Assert.Equal("legacy", scene._postSrc);
			Assert.Throws<ArgumentException>(() => scene.SetPostPass("a", "bad", double.NaN));
		}

		[Fact]
		public void HookEditsLeaveOtherTargetsAndDefaultsIntact() {
			using var scene = new Lua3DScene();
			var world = ShaderSources.Get("world.frag");
			var terrain = ShaderSources.Get("terrain.frag");
			Assert.Same(world, ShaderSources.Compose(scene, "world", world));
			scene.SetStyleHook("world", "globals", "uniform vec3 testTint;");
			scene.SetStyleHook("world", "Finish", "if (uTag == 42) col *= testTint;");
			int revision = scene._styleRevision;
			scene.SetStyleUniform("testTint", 1, .5, .25);
			Assert.Equal(3, scene._styleInputs.Values["testTint"].Size);
			Assert.Equal(revision, scene._styleRevision);
			Assert.Contains("col *= testTint;", ShaderSources.Compose(scene, "world", world));
			Assert.Same(terrain, ShaderSources.Compose(scene, "terrain", terrain));
			Assert.Throws<ArgumentException>(() => scene.SetStyleHook("world", "Missing", "return;"));
			scene.SetStyleHook("world", "Finish", "");
			scene.SetStyleHook("world", "globals", "");
			Assert.Same(world, ShaderSources.Compose(scene, "world", world));
		}

		[Fact]
		public void KernelConstantsFollowTheTracerLayout() {
			string k = ShaderSources.Full("raytrace.comp");
			Assert.StartsWith("#version 310 es\n", k);
			// sizes in floats, or in vec4 for a kernel that reads vec4
			int Const(string name) => int.Parse(Regex.Match(k, $@"\b{name}=(\d+)").Groups[1].Value);
			int unit = Const("TRI") == RtScene.TRI ? 1 : 4;
			foreach (var (name, floats) in new[] { ("TRI", RtScene.TRI), ("NODE", RtScene.NODE), ("INST", RtScene.INST), ("PRM", RtScene.PRM),
				("MTL", RtScene.MTL), ("LGT", RtScene.LGT), ("RECT", GpuRaytracer.RECT), ("TGLOW", RtScene.TGLOW) }) Assert.Equal((name, floats), (name, Const(name) * unit));
			Assert.Equal(RtScene.Stack + 16, Const("DEPTH"));   // its trees split leaves further
			Assert.Contains($"const float BOX_SLACK={Num(RtScene.BoxSlack)}, DET_EPS={Num(RtScene.DetEps)}, NOHIT=1e30;\n", k);
			Assert.Equal(1e30, RtScene.NoHit);
			// the kernel folds the CPU tracer's 33 gem facets
			Assert.Contains("float c8=max(m,(m+n)*0.707106781), c16=m*0.923879533+n*0.382683432;", k);
			Assert.Contains("max(max(z-0.42, 0.545*c8+0.838*z-0.62), max(max(c8,c16)-0.5, 0.643*c16-0.766*z-0.5))", k);
			var f = Raytracer.GemFacets;
			Assert.Equal(33 * 4, f.Length);
			var rng = new Random(5);
			for (int n = 0; n < 5000; n++) {
				double x = rng.NextDouble() * 4 - 2, y = rng.NextDouble() * 4 - 2, z = rng.NextDouble() * 4 - 2, table = double.MinValue;
				for (int i = 0; i < f.Length; i += 4) table = Math.Max(table, f[i] * x + f[i + 1] * y + f[i + 2] * z - f[i + 3]);
				Assert.Equal(table, Folded(x, y, z), 1e-7);
			}
			// the variants put their #defines right after the #version line
			foreach (var (name, source) in Gl.GlShaders.Tracer())
				Assert.True(k == Regex.Replace(source, @"\A(#version 310 es\n)(#define \w+\n)+", "$1"), name);
		}

		private static string Num(double v) => v.ToString("0.0##########", CultureInfo.InvariantCulture);
		private static double Folded(double x, double y, double z) {
			double m = Math.Max(Math.Abs(x), Math.Abs(y)), n = Math.Min(Math.Abs(x), Math.Abs(y));
			double c8 = Math.Max(m, (m + n) * 0.707106781), c16 = m * 0.923879533 + n * 0.382683432;
			return Math.Max(Math.Max(z - 0.42, 0.545 * c8 + 0.838 * z - 0.62), Math.Max(Math.Max(c8, c16) - 0.5, 0.643 * c16 - 0.766 * z - 0.5));
		}
	}
}
