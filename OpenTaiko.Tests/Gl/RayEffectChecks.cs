using System;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using FDK;
using OpenTaiko;
using Silk.NET.OpenGLES;
using Xunit;
using static OpenTaikoTests.Gl.HdrChecks;

namespace OpenTaikoTests.Gl {
	// rays added to the normal picture
	internal static class RayEffectChecks {
		private static int Of(Lua3DScene s, string counter) => int.TryParse(Regex.Match(s.GetRenderCounters(), $@"\b{counter}=(\d+)").Groups[1].Value, out int n) ? n : 0;
		private static int[] Pixel(byte[] px, int x, int y) { int k = (y * Size + x) * 4; return new int[] { px[k], px[k + 1], px[k + 2] }; }
		private static void NeedCompute() { NeedFloats(); if (!GraphicsInfo.Compute) throw new GlSkip("no compute shaders"); }
		private static void Fixed(int rung, Action body) {
			GpuRasterizer.TestRung = rung;
			try { body(); } finally { GpuRasterizer.TestRung = -1; }
		}
		// until its programs are there, then some frames
		private static byte[] Settled(Stage stage, int frames = 24) {
			var time = Stopwatch.StartNew();
			do stage.Picture(frames: 2); while (Of(stage.Scene(), "rayBuilding") > 0 && time.Elapsed.TotalSeconds < 120);
			Assert.Equal(0, Of(stage.Scene(), "rayBuilding"));
			var px = stage.Picture(frames: frames);
			Assert.Equal("", stage.Scene().GetShaderError());
			return px;
		}

		// a floor under a wall, a block that hangs over the floor
		private const string Room = """
			s = new(); s:SetLighting(true); s:SetAmbient(0.6, 0.6, 0.6); s:SetSun(0, 1, 0, 0, 0, 0)
			m = s:CreateMaterial { roughness = 1 }
			ground = s:NewObject(); s:ObjAddQuadTex(ground, -4, -2, 0, -4, -2, 6, 4, -2, 6, 4, -2, 0, 1, 1, 1, 1)
			wall = s:NewObject(); s:ObjAddQuadTex(wall, -4, -2, 6, -4, 4, 6, 4, 4, 6, 4, -2, 6, 1, 1, 1, 1)
			lid = s:NewObject(); s:ObjAddQuadTex(lid, -1, 0, 3, -1, 0, 5, 1, 0, 5, 1, 0, 3, 1, 1, 1, 1)
			for _, o in ipairs { ground, wall, lid } do s:ObjSetMaterial(o, m) end
			""";

		public static void Off() {
			using var stage = new Stage(Room);
			var plain = stage.Picture(frames: 3);
			Assert.DoesNotContain("rays=", stage.Scene().GetRenderCounters());
			stage.Do("for _, n in ipairs { 'occlusion', 'shadow', 'lampShadow', 'reflection', 'bounce' } do s:SetRayEffect(n, nil); s:SetRayEffect(n, false) end");
			Same(plain, stage.Picture(), 0, "off");
			Assert.Null(Part(Renderer(stage.Scene()), "_rayRt"));
			WithoutFloats(() => { stage.Do("s:SetRayEffect('occlusion', {})"); stage.Picture(frames: 3); Assert.DoesNotContain("rays=", stage.Scene().GetRenderCounters()); });
			stage.Do("s:SetRayEffect('occlusion', nil)");
			Same(plain, stage.Picture(frames: 3), 0, "off again");
		}

		public static void Occlusion() => Fixed(1, () => {
			NeedCompute();
			using var stage = new Stage(Room);
			var plain = stage.Picture(frames: 2);
			stage.Do("s:SetRayEffect('occlusion', { radius = 1.5 })");
			var dark = Settled(stage);
			// floor 0.18 before the wall: open 0.61, 0.83 after the blur, 153 to 140
			double Corner(byte[] from) => Enumerable.Range(56, 13).Average(x => (double)Pixel(from, x, 64)[0]);
			Assert.True(Corner(dark) < Corner(plain) - 7, $"the corner stays bright: {Corner(plain):0.0} without, {Corner(dark):0.0} with rays");
			Near(Pixel(plain, 48, 24)[0], Pixel(dark, 48, 24)[0], 6, "open wall");
			Assert.Equal(1, Of(stage.Scene(), "rays"));
			// the ray origins must clear a surface seen from the side
			Assert.True(Pixel(dark, 12, 88)[0] > Pixel(plain, 12, 88)[0] * 0.75, "the open floor is dark");
			stage.Do("s:SetRayEffect('occlusion', nil)");
			Same(plain, stage.Picture(frames: 3), 0, "off again");
			Assert.Null(Part(Renderer(stage.Scene()), "_rayRt"));
		});

		public static void Shadows() => Fixed(1, () => {
			NeedCompute();
			using var stage = new Stage(Room + "\ns:SetAmbient(0.1, 0.1, 0.1); s:SetSun(0, 1, 0, 0.8, 0.8, 0.8)");
			var plain = stage.Picture(frames: 2);
			stage.Do("s:SetRayEffect('shadow', { size = 0 })");
			var px = Settled(stage);
			// the floor at (0, -2, 4) and at (3, -2, 4)
			Assert.True(Pixel(px, 48, 72)[0] < Pixel(plain, 48, 72)[0] / 2, "no shadow under the block");
			Near(Pixel(plain, 82, 72)[0], Pixel(px, 82, 72)[0], 4, "beside the block");
			stage.Do("s:SetRayEffect('shadow', nil); s:SetSun(0, 1, 0, 0, 0, 0); s:CreateLight { position = { 0, 2, 4 }, color = { 1, 1, 1 }, intensity = 6, range = 12 }");
			plain = stage.Picture(frames: 3);
			stage.Do("s:SetRayEffect('lampShadow', { size = 0 })");
			px = Settled(stage);
			Assert.True(Pixel(px, 48, 72)[0] < Pixel(plain, 48, 72)[0] * 0.7, "the lamp shines through the block");
			Near(Pixel(plain, 90, 70)[0], Pixel(px, 90, 70)[0], 4, "beside the block, lamp");   // 10 texels from the shadow, past the blur
		});

		private const string RedFloor = """
			s = new(); s:SetLighting(true); s:SetAmbient(0.05, 0.05, 0.05); s:SetSun(0, 1, 0, 1, 1, 1)
			red = s:CreateMaterial { color = { 1, 0.05, 0.05 }, roughness = 1 }; white = s:CreateMaterial { roughness = 1 }
			ground = s:NewObject(); s:ObjAddQuadTex(ground, -4, -2, 0, -4, -2, 8, 4, -2, 8, 4, -2, 0, 1, 1, 1, 1); s:ObjSetMaterial(ground, red)
			wall = s:NewObject(); s:ObjAddQuadTex(wall, -1, -1, 4, -1, 1, 4, 1, 1, 4, 1, -1, 4, 1, 1, 1, 1); s:ObjSetMaterial(wall, white)
			""";
		private const string BounceOn = "s:SetRayEffect('bounce', { quality = 'ultra', probes = { { min = { -2, -1.8, 2 }, max = { 2, 2, 5 }, spacing = 1 } } })";
		private const string BounceOff = "s:SetRayEffect('bounce', nil)";

		public static void Bounce() => Fixed(0, () => {
			NeedCompute();
			using var stage = new Stage(RedFloor);
			var c = Pixel(stage.Picture(frames: 2), 48, 48);
			Near(c[0], c[1], 2, "grey before");
			stage.Do(BounceOn);
			var px = Settled(stage, 60);
			for (int i = 0; i < 20 && stage.Scene()._liveProbes == null; i++) px = stage.Picture(frames: 10);
			c = Pixel(px, 48, 48);
			Assert.True(c[0] > c[1] + 20, $"no red light from the ground: {c[0]} {c[1]}");
			stage.Do(BounceOff); stage.Picture(frames: 3);
			Assert.Null(stage.Scene()._liveProbes);
		});

		// work for the card, nothing waits for it
		private static unsafe void Queue(double ms) {
			var gl = Game.Gl;
			uint program = ShaderHelper.CreateComputeProgramFromSource("""
				#version 310 es
				precision highp float;
				layout(local_size_x=64) in;
				layout(std430, binding=0) buffer Values { float v[]; };
				void main(){
					float a = v[gl_LocalInvocationIndex] + float(gl_GlobalInvocationID.x);
					for (int i = 0; i < 20000; i++) a = sin(a * 1.7 + 0.3);
					v[gl_LocalInvocationIndex] = a;
				}
				""");
			uint buffer = gl.GenBuffer();
			gl.BindBuffer(BufferTargetARB.ShaderStorageBuffer, buffer);
			gl.BufferData(BufferTargetARB.ShaderStorageBuffer, 256, null, BufferUsageARB.DynamicCopy);
			gl.BindBufferBase(BufferTargetARB.ShaderStorageBuffer, 0, buffer);
			gl.UseProgram(program);
			void Go(int n) { for (int i = 0; i < n; i++) { gl.DispatchCompute(64, 1, 1); gl.MemoryBarrier((uint)MemoryBarrierMask.ShaderStorageBarrierBit); } }
			Go(1); gl.Finish();
			var time = Stopwatch.StartNew();
			Go(4); gl.Finish();
			int left = (int)Math.Clamp(ms * 4 / Math.Max(time.Elapsed.TotalMilliseconds, 0.1), 1, 5000), part = left / 30 + 1;
			for (; left > 0; left -= part) { Go(Math.Min(part, left)); gl.Flush(); }   // short parts, the driver stops a long one
			gl.UseProgram(0); gl.BindBufferBase(BufferTargetARB.ShaderStorageBuffer, 0, 0); gl.BindBuffer(BufferTargetARB.ShaderStorageBuffer, 0);
			gl.DeleteBuffer(buffer); gl.DeleteProgram(program);
			NoError();
		}
		// the card far behind the frames
		public static void Late() => Fixed(0, () => {
			NeedCompute();
			using var stage = new Stage(RedFloor);
			var s = stage.Scene();
			stage.Do(BounceOn); Settled(stage);   // the programs are there from here on
			void Again() { stage.Do(BounceOff); stage.Picture(frames: 3); Assert.Null(s._liveProbes); Queue(1500); stage.Do(BounceOn); }
			Again();
			int frames = 0;
			for (; frames < 100 && s._liveProbes == null; frames++) {
				stage.Do("draw(s, 1)");
				if (s._liveProbes == null) Assert.True(Of(s, "rayBuilding") > 0, "counts as done without light");
			}
			Assert.True(s._liveProbes != null, $"no light after {frames} frames");
			// a rest between the rays and their light
			Again();
			var gpu = Renderer(s);
			for (int i = 0; i < 20 && (nint)Part(gpu, "_prFence")! == 0; i++) stage.Do("draw(s, 1)");
			var work = ((Array)Part(gpu, "_rayWork")!).GetValue(Lua3DScene.RAY_BOUNCE)!;
			work.GetType().GetField("RestUntil", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(work, int.MaxValue);
			GpuRasterizer.TestRung = -1;
			Game.Gl.Finish();
			stage.Do("draw(s, 3)");
			Assert.True(s._liveProbes != null, "no light while the effect rests");
		});

		// an effect that costs too much leaves and comes back in steps
		public static void Fades() {
			NeedCompute();
			foreach (string screen in new[] { "", "s:SetAmbientOcclusion{ radius = 1.5 }" }) Fade(screen);
		}
		private static void Fade(string screen) {
			using var stage = new Stage(Room + "\n" + screen);
			stage.Do("s:SetRayEffect('occlusion', { radius = 1.5, budgetMs = 33 })");
			Settled(stage, 60);
			var s = stage.Scene(); var gpu = Renderer(s);
			const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
			var work = ((Array)Part(gpu, "_rayWork")!).GetValue(0)!;
			object Get(string name) => work.GetType().GetField(name, any)!.GetValue(work)!;
			void Set(string name, object value) => work.GetType().GetField(name, any)!.SetValue(work, value);
			double Corner() { var px = stage.Picture(frames: 1); return Enumerable.Range(56, 13).Average(x => (double)Pixel(px, x, 64)[0]); }
			Assert.Equal(1f, (float)Get("Shown"));
			var path = new System.Collections.Generic.List<double>();
			double last = Corner(), dark = last, light = last, most = 0;
			Set("Leaving", true);
			void Step() { double now = Corner(); path.Add(now); most = Math.Max(most, Math.Abs(now - last)); light = Math.Max(light, now); last = now; }
			for (int i = 0; i < 40; i++) Step();
			Assert.True((int)Get("RestUntil") > 0 && (float)Get("Shown") == 0, "no rest after the fade");
			if (screen == "") Assert.True(light > dark + 5, $"the corner stays at {dark:0.0}, {light:0.0} at most");
			else Assert.True(light < Math.Max(dark, last) + 2, $"{dark:0.0} with rays, {last:0.0} without, {light:0.0} between them");
			Set("RestUntil", 0);
			for (int i = 0; i < 60; i++) Step();
			Assert.Equal(1f, (float)Get("Shown"));
			Assert.True(Math.Abs(last - dark) < 3, $"{dark:0.0} before the rest, {last:0.0} after it");
			Assert.True(most < Math.Max(3, (path.Max() - path.Min()) / 12), $"{screen} a step of {most:0.0} in one frame: {dark:0.0}, {string.Join(' ', path.Select(x => x.ToString("0.0")))}");
		}

		// another size keeps the earlier frames
		public static void Resized() {
			NeedCompute();
			double Most(int from, int to, bool forget) {
				double most = 0;
				Fixed(from, () => {
					using var stage = new Stage(Room);
					stage.Do("s:SetRayEffect('occlusion', { radius = 1.5 })");
					var last = Settled(stage, 60);
					if (forget) { var work = ((Array)Part(Renderer(stage.Scene()), "_rayWork")!).GetValue(0)!; work.GetType().GetField("Last", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(work, int.MinValue); }
					GpuRasterizer.TestRung = to;
					for (int i = 0; i < 8; i++) {
						var px = stage.Picture(frames: 1);
						double sum = 0; for (int k = 0; k < px.Length; k += 4) sum += Math.Abs(px[k] - last[k]);
						most = Math.Max(most, sum / (px.Length / 4)); last = px;
					}
					NoError();
				});
				return most;
			}
			// a new size of the picture, alone and in the frame of a new step
			foreach (string filter in new[] { "temporal", "sharp" }) foreach (var (scale, to) in new[] { (0.8, 3), (0.8, 4), (1.0, 3) }) Fixed(3, () => {
				using var stage = new Stage(Room + $"\ns:SetRenderScale(0.9, '{filter}', 0)");
				stage.Do("s:SetRayEffect('occlusion', { radius = 1.5 })");
				Settled(stage, 60);
				var s = stage.Scene(); var work = ((Array)Part(Renderer(s), "_rayWork")!).GetValue(0)!;
				int Frames() => (int)work.GetType().GetField("Frames", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(work)!;
				double Corner() { var px = stage.Picture(frames: 1); int w = s._canvas._w, h = s._canvas._h; double sum = 0; int n = 0; for (int x = w * 56 / Size; x < w * 69 / Size; x++) { sum += px[(h * 64 / Size * w + x) * 4]; n++; } return sum / n; }
				double before = Corner();
				int frames = Frames();
				stage.Do(FormattableString.Invariant($"s:SetRenderScale({scale}, '{filter}', 0)")); GpuRasterizer.TestRung = to;
				double after = Corner();
				Assert.True(Frames() > Math.Min(frames, 63), $"{filter} {scale}: {frames} frames before, {Frames()} after");
				Assert.True(Math.Abs(after - before) < 4, $"{filter} {scale}: {before:0.0} before, {after:0.0} after");
				stage.Picture(frames: 2); NoError();
				Assert.Equal("", s.GetShaderError());
			});
			foreach (var (from, to) in new[] { (3, 4), (4, 5), (5, 4), (4, 3) }) {
				double kept = Most(from, to, false), lost = Most(from, to, true);
				Assert.True(kept < lost * 0.6 && kept < 1, $"step {from} to {to}: {kept:0.00} a frame, {lost:0.00} without the earlier frames");
			}
		}

		// reflections and bounced light over a new size
		public static void ResizedOthers() => Fixed(3, () => {
			NeedCompute();
			using var stage = new Stage(Room + "\ns:ObjSetMaterial(ground, s:CreateMaterial { roughness = 0.1, metalness = 1 }); s:SetRenderScale(0.9, 'temporal', 0); s:SetScreenReflections{ quality = 'high' }; s:SetRayEffect('reflection', {}); s:SetRayEffect('bounce', { probes = { { min = { -2, -1.8, 2 }, max = { 2, 2, 5 }, spacing = 1 } } })");
			Settled(stage, 60);
			var gpu = Renderer(stage.Scene()); var work = ((Array)Part(gpu, "_rayWork")!).GetValue(Lua3DScene.RAY_SHINE)!;
			int Frames() => (int)work.GetType().GetField("Frames", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(work)!;
			int frames = Frames(), edits = (int)Part(gpu, "_prEdits")!;
			Assert.True(frames > 20, $"{frames} frames");
			foreach (double scale in new[] { 0.8, 1.0, 0.9 }) {
				stage.Do(FormattableString.Invariant($"s:SetRenderScale({scale}, 'temporal', 0); draw(s, 1)"));
				Assert.True(Frames() >= Math.Min(frames, 60), $"{scale}: {frames} frames before, {Frames()} after");
			}
			Assert.Equal(edits, (int)Part(gpu, "_prEdits")!);
			stage.Do("s:SetSun(0, 1, 0, 1, 1, 1); draw(s, 2)");
			Assert.NotEqual(edits, (int)Part(gpu, "_prEdits")!);
		});

		// a little over the budget: the effect stays. Far over it: a rest
		public static void Rests() {
			var learn = typeof(GpuRasterizer).GetMethod("Learn", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
			NeedCompute();
			using var stage = new Stage(Room);
			stage.Do("s:SetRayEffect('occlusion', { budgetMs = 33 })");
			Settled(stage, 4);
			var s = stage.Scene(); var gpu = Renderer(s); var fx = s._rays[0]!;
			var type = ((Array)Part(gpu, "_rayWork")!).GetType().GetElementType()!;
			const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
			(bool Leaving, int Rung) After(double share, bool once = false) {
				var w = Activator.CreateInstance(type, true)!;
				type.GetField("Rung", any)!.SetValue(w, 5);
				for (int i = 0; i < 100; i++) {
					type.GetField("OverFrame", any)!.SetValue(w, int.MinValue);   // another frame
					learn.Invoke(gpu, new object[] { 0, w, fx, fx.Ms * (once && i != 60 ? 0.9 : share) });
				}
				return ((bool)type.GetField("Leaving", any)!.GetValue(w)!, (int)type.GetField("Rung", any)!.GetValue(w)!);
			}
			Assert.Equal((false, 5), After(1.6));
			Assert.Equal((true, 5), After(2.5));
			Assert.False(After(9, once: true).Leaving, "one slow frame ends the effect");
		}

		// how much of new light one update takes
		public static void Shares() {
			Assert.Equal(0.3f, GpuRasterizer.LeastShare(true, 1, 0));
			Assert.Equal(0.1f, GpuRasterizer.LeastShare(true, 9, 0));
			float last = 1;
			for (int calm = 0; calm < 200; calm++) { float share = GpuRasterizer.LeastShare(false, 0, calm); Assert.True(share <= last && share >= 0.01f); last = share; }
			Assert.Equal(0.01f, last);
		}

		// two scenes, sizes, an orthographic camera, every step of the ladder
		public static void Sizes() {
			NeedCompute();
			for (int rung = 0; rung < 6; rung++) Fixed(rung, () => {
				using var stage = new Stage(Room + "\na = s; " + Room + "\ns:SetCameraOrtho(6); a:SetRayEffect('occlusion', {}); s:SetRayEffect('occlusion', {}); s:SetRayEffect('shadow', {})");
				Settled(stage, 6);
				stage.Picture("a", 4); stage.Picture("s", 4);
				Assert.Equal("", stage.Scene("a").GetShaderError());
				Assert.True(Of(stage.Scene(), "rayBytes") > 0);
			});
		}

		public static void Arguments() {
			using var stage = new Stage("s = new()");
			void Fails(string call, string text) { string e = stage.Error(call); Assert.True(e.Contains(text), $"{call} said: {e}"); }
			Fails("s:SetRayEffect('sun', {})", "'occlusion'"); Fails("s:SetRayEffect('shadow', 3)", "a table of options"); Fails("s:SetRayEffect('shadow', { radius = 1 })", "'radius'");
			Fails("s:SetRayEffect('occlusion', { quality = 'best' })", "'quality' must be"); Fails("s:SetRayEffect('occlusion', { budgetMs = 100 })", "'budgetMs'");
			Fails("s:SetRayEffect('bounce', { probes = 4 })", "'probes'"); Fails("s:SetRayEffect('bounce', { probes = { { min = { 0, 0, 0 } } } })", "max");
			var s = stage.Scene();
			Assert.All(s._rays, Assert.Null);
			stage.Do("s:SetRayEffect('occlusion', {}); s:SetRayEffect('reflection', { quality = 'low', length = 5, budgetMs = 0.5 }); s:SetRayEffect('bounce', { probes = { { min = { 0, 0, 0 }, max = { 2, 2, 2 } } } })");
			Assert.Equal((0.8, 1.0, null, false), (s._rays[0]!.Length, s._rays[0]!.Strength, s._rays[0]!.Quality, s._rays[0]!.Plain));
			Assert.Equal((5.0, 0.5, 0.5, 1.0), (s._rays[3]!.Length, s._rays[3]!.Rough, s._rays[3]!.Ms, s._rays[3]!.Strength));
			var boxes = s._rays[4]!.Boxes; Assert.Single(boxes); Assert.Equal(1.0, boxes[0].Spacing);
			stage.Do("s:SetRayEffect('bounce', { quality = 'high', probes = { { min = { 0, 0, 0 }, max = { 2, 2, 2 } } } })");
			Assert.Same(boxes, s._rays[4]!.Boxes);
		}

		public static void Kernels() {
			NeedCompute();
			var failed = new System.Collections.Generic.List<string>();
			foreach (var (name, source) in GlShaders.Rays()) {
				Assert.All(source, c => Assert.True(c < 128, name));
				try { Game.Gl.DeleteShader(ShaderHelper.CreateShader(source, Silk.NET.OpenGLES.ShaderType.ComputeShader)); } catch (Exception e) { failed.Add(name + ": " + e.Message); }
			}
			Assert.True(failed.Count == 0, string.Join('\n', failed));
			NoError();
		}
	}
}
