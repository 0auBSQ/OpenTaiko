using System;
using System.Globalization;
using System.Linq;
using System.Text;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// The GLSL sources embedded from src/Lua/3D/Shaders: they load, hold only ASCII (ANGLE rejects any other byte,
	// comments included), and the path tracer kernel's constants follow the layout the C# side writes.
	public class ShaderSourcesTests {
		private static readonly string[] Files = {
			"world.vert", "world.frag", "depth.vert", "depth.frag", "depth_sprite.vert", "depth_sprite.frag",
			"particle.vert", "particle.frag", "fullscreen.vert", "sky.vert", "post.frag", "outline.frag", "diorama.frag", "lighting.frag",
			"grass.vert", "grass.frag", "grasstile.vert", "grasstile.frag", "terrain.frag", "terrain_cells.vert", "overlay2d.vert", "overlay2d.frag", "rt_present.vert", "rt_present.frag", "raytrace.comp",
		};

		[Fact]
		public void EveryShaderIsEmbeddedAndPureAscii() {
			var embedded = typeof(ShaderSources).Assembly.GetManifestResourceNames()
				.Where(n => n.StartsWith(ShaderSources.Prefix, StringComparison.Ordinal)).OrderBy(n => n, StringComparer.Ordinal);
			Assert.Equal(Files.Select(f => ShaderSources.Prefix + f).OrderBy(n => n, StringComparer.Ordinal), embedded);
			foreach (var f in Files) {
				string src = ShaderSources.Get(f);
				Assert.Contains(f == "lighting.frag" ? "vec3 shoulder" : "void main", src);
				Assert.False(src.Any(c => c > 127), f + " holds a non-ASCII character");
				Assert.Same(src, ShaderSources.Get(f));   // read once
			}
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
			string k = ShaderSources.Get("raytrace.comp");
			Assert.StartsWith("#version 310 es\n", k);
			Assert.Contains($"const int TRI={RtScene.TRI}, NODE={RtScene.NODE}, INST={RtScene.INST}, PRM={RtScene.PRM}, MTL={RtScene.MTL}, "
				+ $"LGT={RtScene.LGT}, RECT={GpuRaytracer.RECT}, MAXD={Raytracer.MaxDepth}, STK={RtScene.Stack};\n", k);
			Assert.Contains($"const float BOX_SLACK={Num(RtScene.BoxSlack)}, DET_EPS={Num(RtScene.DetEps)}, NOHIT=1e30;\n", k);
			Assert.Equal(1e30, RtScene.NoHit);
			// the gem's facets: the CPU tracer's table
			var f = Raytracer.GemFacets;
			Assert.Equal(33 * 4, f.Length);
			var gem = new StringBuilder("const vec4 GEM[33]=vec4[33](");
			for (int i = 0; i < f.Length; i += 4) gem.Append(i == 0 ? "" : ",").Append($"vec4({G(f[i])},{G(f[i + 1])},{G(f[i + 2])},{G(f[i + 3])})");
			gem.Append(");");
			Assert.Contains(gem.ToString(), k);
			// the variants put their #defines right after the #version line
			Assert.Equal(k, GpuRaytracer.BuildComputeSourceLean());
			Assert.Equal("#version 310 es\n#define HAS_SDF\n#define HAS_NMAP\n#define HAS_CUT\n" + k.Substring("#version 310 es\n".Length), GpuRaytracer.BuildComputeSource());
		}

		private static string Num(double v) => v.ToString("0.0##########", CultureInfo.InvariantCulture);
		// a GLSL float literal with a decimal point and no exponent, tiny magnitudes as 0.0
		private static string G(double v) => Math.Abs(v) < 1e-7 ? "0.0" : v.ToString("0.0########", CultureInfo.InvariantCulture);
	}
}
