using System;
using System.Collections;
using System.Linq;
using System.Runtime.CompilerServices;
using FDK;
using OpenTaiko;
using Xunit;
using static OpenTaikoTests.Gl.HdrChecks;

namespace OpenTaikoTests.Gl {
	// what stays built and what is let go when a scene switches things on and off
	internal static partial class GlWarmChecks {
		private const string Hooked = "s:SetStyleHook('world', 'Finish', 'col *= .9;'); s:SetLighting(true); s:SetSun(.4, .8, -.4, .9, .8, .7); ";

		public static void OneVariant() {
			byte[] both;
			using (var t = new Stage("fill(s); " + Hooked + "s:SetShadows(true)")) both = t.Picture();
			using var one = new Stage("fill(s); " + Hooked);
			one.Picture();
			var gpu = Renderer(one.Scene);
			Assert.NotEqual(0u, (uint)Part(gpu, "_progExt")!);
			Assert.Equal(0u, (uint)Part(gpu, "_progExtSh")!);
			one.Do("s:SetShadows(true)");
			Assert.Equal(both, one.Picture());
			Assert.NotEqual(0u, (uint)Part(gpu, "_progExtSh")!);
			one.Do("s:SetStyleHook('world', 'Finish', 'col *= .5;')");
			Assert.NotEqual(both, one.Picture());
		}

		public static void SwitchedPasses() {
			using var t = new Stage("fill(s); s:SetPostPass('blast', 'void main(){ frag = vec4(texture(uDepth, gl_FragCoord.xy / 64.).r, 1., 0., 1.); }'); s:EnablePostPass('blast', false); s:Warm()");
			t.Finish();
			t.Do("s:EnablePostPass('blast', true)");
			var on = t.Picture();
			Assert.Equal(0, t.Counter("programCompiles"));
			int targets = Targets(t.Scene);
			for (int i = 0; i < 6; i++) { t.Do($"s:EnablePostPass('blast', {(i % 2 == 0 ? "false" : "true")})"); t.Picture(); }
			Assert.Equal(targets, Targets(t.Scene));
			Assert.Equal(on, t.Picture());
			// a switch does not compose the engine's sources again
			t.Do("s:EnablePostPass('blast', false)");
			long before = GC.GetAllocatedBytesForCurrentThread();
			t.Scene.Render();
			long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
			Assert.True(bytes < 65536, $"{bytes} bytes in a frame with a switch");
		}

		public static void SwitchedMirrors() {
			using var t = new Stage("fill(s); function both() s:SetReflectionGpu(true); s:RenderViewReflect(50, 0, -2, 0, 0, 1, 0, 90, 90, 90); s:SetReflectionGpu(false) end");
			for (int i = 0; i < 3; i++) t.Do("both(); draw(s)");
			t.Do("both()");
			object? view = Part(Renderer(t.Scene), "_gathered");
			t.Do("draw(s)");
			if (!GraphicsInfo.ParallelCompile) {   // no list, programs are built at first use
				Assert.Null(view);
				Assert.Equal(0, t.Counter("programCompiles"));
				return;
			}
			Assert.NotNull(view);
			Assert.Equal(view, Part(Renderer(t.Scene), "_gathered"));
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		private static WeakReference[] Drawn(Stage t) {
			for (int i = 0; i < 125; i++) t.Scene.Render();
			var all = t.Scene._objects.Values.Select(o => new WeakReference(o)).ToArray();
			Assert.NotEmpty(all);
			t.Do("s:ClearObjects(); draw(s)");
			return all;
		}
		public static void ClearedObjects() {
			foreach (string mode in new[] { "", "; s:SetMode('raster_cpu')" }) {
				using var t = new Stage("fill(s)" + mode);
				var all = Drawn(t);
				GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
				Assert.Equal(0, all.Count(o => o.IsAlive));
			}
		}

		public static void ManyTouching() {
			byte[] Draw(int kinds) {
				using var t = new Stage("");
				t.Do($"for i = 1, {kinds} do s:RegisterTexture(100 + i, {{ i * 700, i * 90, i, i * 7000 }}, 2, 2); local o = s:NewObject(); local x = i % 20 / 5 - 2; s:ObjAddQuadTex(o, x - 3, -3, 6, x - 3, 3, 6 + i / 99, x + 3, 3, 6, x + 3, -3, 6 + i / 99, 100 + i, 1, 1, 1) end");
				t.Do("draw(s)"); var px = t.Picture();
				int pairs = ((ICollection)Part(Renderer(t.Scene), "_orderPairs")!).Count;
				Assert.InRange(pairs, 1, 4096);
				if (kinds > 200) Assert.Equal(0, t.Counter("mergedBack"));
				return px;
			}
			Draw(20); Draw(300);
		}

		public static void SceneBytes() {
			using var t = new Stage("local p = {} for i = 1, 65536 do p[i] = i end s:RegisterTexture(1, p, 256, 256); o = s:NewObject(); s:ObjAddQuadTex(o, -1, -1, 2, -1, 1, 2, 1, 1, 2, 1, -1, 2, 1, 1, 1, 1); draw(s)");
			var scene = t.Scene;
			Assert.True(scene.GpuBytes >= 262144, $"{scene.GpuBytes}");
			t.Do("s:Dispose()");
			Assert.Equal(0, scene.GpuBytes);
		}
	}
}
