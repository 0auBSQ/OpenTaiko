using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using FDK;
using OpenTaiko;
using Xunit;
using static OpenTaikoTests.Gl.HdrChecks;

namespace OpenTaikoTests.Gl {
	// the path tracers beside the rasterizer
	internal static class RtChecks {
		private const int Size = 96;

		private static byte[] Traced(Stage stage, string mode, int samples) {
			if (!GraphicsInfo.Compute) throw new GlSkip("no compute shaders");
			var s = stage.Scene();
			stage.Do($"s:SetMode('{mode}')");
			var time = Stopwatch.StartNew();
			while (s.GetSampleCount() < samples) {
				stage.Do("s:Render(); s:Upload()");
				Assert.True(time.Elapsed.TotalSeconds < 60, s.GetRaytracerStatus());
				if (s.GetSampleCount() == 0) Thread.Sleep(5);
			}
			Assert.Equal(mode == "raytrace_cpu", s.GetRaytracerStatus().StartsWith("CPU"));
			return Read(s);
		}
		private static double[] Mean(byte[] px) => Enumerable.Range(0, 3).Select(c => Enumerable.Range(0, px.Length / 4).Average(i => (double)px[i * 4 + c])).ToArray();
		private static void Close(byte[] a, byte[] b, double by, string what) { var (x, y) = (Mean(a), Mean(b)); for (int c = 0; c < 3; c++) Near(x[c], (int)Math.Round(y[c]), by, what); }

		// a lamp of every kind over surfaces of every kind
		private const string All = """
			s = new(); s:SetSky(.1, .15, .3, .3, .25, .2, 1); s:SetSun(.4, .8, -.4, .9, .8, .7); s:SetAmbient(.05, .05, .05); s:AddLight(-1, 3, 3, 1, .8, .6, 6)
			s:SetCameraPosition(0, 2, -2); s:SetCameraAngles(0, -20); s:SetCameraFov(70)
			s:AddPlane(0, 0, 0, 0, 1, 0, s:CreateMaterial{color = {.8, .75, .7}, roughness = .5})
			s:AddSphere(-2, .7, 3, .7, s:CreateMaterial{metalness = 1, roughness = .3, color = {.95, .8, .5}})
			s:AddSphere(-.5, .7, 3, .7, s:CreateMaterial{color = {.7, .1, .1}, roughness = .8, clearcoat = 1})
			s:AddSphere(1, .7, 3, .7, s:CreateMaterial{transmission = 1, roughness = .2})
			s:AddBox(1.8, 0, 2.5, 2.8, 1.2, 3.5, s:CreateMaterial{color = {.1, .4, .9}, alphaMode = 'blend', opacity = .5})
			s:AddBox(-1, 2, 4, 1, 2.2, 4.4, s:CreateMaterial{color = {0, 0, 0}, emissive = {1, .8, .5}, emissiveStrength = 3})
			s:ObjSetMaterial(card(s, -3, 0, 3, 2, 6, 2), s:CreateMaterial{colorMap = {tex = 2, scale = {2, 2}, rotate = 20}, ormMap = 2})
			""";

		public static void BothAlike() {
			foreach (string more in new[] { "", "s:SetToneMap{curve = 'none', hdr = true}; s:SetExposure(1.5)", "s:SetEnvironment{from = 'image', texture = 2, strength = 1.5, rotation = 50}" }) {
				using var stage = new Stage(All + "\n" + more);
				var gpu = Traced(stage, "raytrace", 128); var cpu = Traced(stage, "raytrace_cpu", 64);
				Close(gpu, cpu, 1.5, more);
				Assert.True(Mean(gpu).Max() > 20, "a dark picture");
			}
		}

		public static void Ortho() {
			using var stage = new Stage("s = new(); s:SetSky(0, 0, 0, 0, 0, 0, 0); s:SetCameraOrtho(8); s:SetCameraAngles(20, -30); m = s:CreateMaterial{color = {0, 0, 0}, emissive = {1, 1, 1}, emissiveStrength = 9}; s:AddSphere(1.5, -1.5, 6, .5, m); s:AddSphere(6, -8, 12, .5, m)");
			var s = stage.Scene();
			foreach (string mode in new[] { "raytrace", "raytrace_cpu" }) {
				var px = Traced(stage, mode, 16);
				double area = 0;
				foreach (var (x, y, z) in new[] { (1.5, -1.5, 6.0), (6, -8, 12.0) }) {
					var (sx, sy, _) = s.WorldToScreen(x, y, z);
					bool White(double dx, double dy) => px[((int)(sy + dy) * Size + (int)(sx + dx)) * 4] > 200;
					// radius .5 of 8: 6 pixels at every distance
					Assert.True(White(0, 0) && White(4, 0) && White(-4, 0) && White(0, 4) && White(0, -4), $"{mode}: no ball at {sx:0}, {sy:0}");
					Assert.False(White(7.5, 0) || White(-7.5, 0) || White(0, 7.5) || White(0, -7.5), $"{mode}: the ball at {sx:0}, {sy:0} is too large");
				}
				for (int i = 0; i < px.Length; i += 4) if (px[i] > 232) area++;   // half covered
				Near(2 * Math.PI * 36, (int)area, 16, mode);
			}
		}

		// spot and rectangle light a matte wall as the rasterizer draws them
		public static void LampKinds() {
			using var stage = new Stage("""
				s = new(); s:SetSky(0, 0, 0, 0, 0, 0, 0); s:SetLighting(true); s:SetAmbient(0, 0, 0); s:SetSun(0, 1, 0, 0, 0, 0); s:SetLinearLight(true); s:SetToneMap{curve = 'none', hdr = true}
				s:RegisterTexture(9, {0xFFFFFF}, 1, 1); wall = card(s, -5, -5, 5, 5, 4, 9); s:ObjSetLit(wall, true); s:ObjSetMaterial(wall, s:CreateMaterial{specular = 0})
				s:CreateLight{type = 'spot', position = {-1.5, .5, 1}, direction = {-.1, 0, 1}, inner = 10, outer = 35, intensity = 1, range = 8}
				s:CreateLight{type = 'rect', position = {1.5, 0, 2.5}, direction = {.2, 0, 1}, size = {1.5, 1}, intensity = 1, range = 8}
				""");
			var drawn = stage.Picture(frames: 8);
			foreach (string mode in new[] { "raytrace", "raytrace_cpu" }) {
				var traced = Traced(stage, mode, 256);
				double most = 0; int light = 0;
				for (int y = 4; y < 92; y += 4) for (int x = 4; x < 92; x += 4) { int a = drawn[(y * Size + x) * 4], b = traced[(y * Size + x) * 4]; light = Math.Max(light, a); most = Math.Max(most, Math.Abs(a - b)); }
				Assert.True(light > 60 && most <= 12, $"{mode}: {most} steps apart, the brightest is {light}");
			}
		}

		// a flat mirror shows the same place of the picture in both
		public static void SameEnvironment() {
			foreach (int turn in new[] { 0, 130 }) {
				using var stage = new Stage($$"""
					s = new(); local p = {}
					for y = 0, 63 do for x = 0, 127 do p[#p + 1] = (128 + math.floor(100 * math.sin(x / 64 * math.pi))) * 65536 + y * 4 * 256 + 128 + math.floor(100 * math.cos(x / 64 * math.pi)) end end
					s:RegisterTexture(9, p, 128, 64); s:SetTextureFilter(9, 'linear')
					local id = s:NewObject(); s:ObjAddQuadTex(id, -4, -4, 4, -4, 4, 4, 4, 4, 5, 4, -4, 5, 1, 1, 1, 1)
					s:SetLighting(true); s:SetAmbient(0, 0, 0); s:SetSun(0, 1, 0, 0, 0, 0); s:SetToneMap{curve = 'none', hdr = true}
					s:ObjSetMaterial(id, s:CreateMaterial{metalness = 1, roughness = 0}); s:SetEnvironment{from = 'image', texture = 9, rotation = {{turn}}}
					""");
				var drawn = stage.Picture(frames: 8); var traced = Traced(stage, "raytrace", 16);
				double most = 0;
				for (int y = 14; y < 82; y += 4) for (int x = 6; x < 82; x += 4) for (int c = 0; c < 3; c++) most = Math.Max(most, Math.Abs(drawn[(y * Size + x) * 4 + c] - traced[(y * Size + x) * 4 + c]));
				Assert.True(most <= 10, $"turned by {turn}: {most} steps apart");
			}
		}

		private const string Lit = "s:SetSky(.3, .4, .6, .6, .5, .4, 1); s:SetSun(.4, .8, -.4, .9, .8, .7); s:SetAmbient(.1, .1, .1); s:SetCameraPosition(0, 0, -1);";

		// a ball from code is the ball of AddSphere; code that does not compile is left out alone
		public static void Shapes() {
			const string ground = "s = new(); " + Lit + " m = s:CreateMaterial{color = {.8, .4, .2}, roughness = 1}; s:AddPlane(0, -1, 0, 0, 1, 0, m); ";
			using var plain = new Stage(ground + "s:AddSphere(0, 0, 3, 1, m)");
			var want = Traced(plain, "raytrace", 64);
			using var stage = new Stage(ground + "ball = s:CreateShape{code = 'return ball(p) - size.x;', globals = 'float ball(vec3 q){ return length(q); }', step = .8}; s:AddSDF(ball, 0, 0, 3, 1, 1, 1, m)");
			Close(want, Traced(stage, "raytrace", 64), 1, "a ball from code");
			stage.Do("bad = s:CreateShape{code = 'return p.w;'}; s:AddSDF(bad, 0, 0, 2, 1, 1, 1, m); s:Render(); s:Upload()");
			Close(want, Traced(stage, "raytrace", 64), 1, "beside code that does not compile");
			Assert.NotEqual("", (string)stage.Get("bad:GetError()")); Assert.Equal("", (string)stage.Get("ball:GetError()"));
			stage.Do("bad:Dispose(); ball:Dispose(); s:Render(); s:Upload()");
			// blue of a pixel on the ball: 156 for the sky behind it. The mean of the picture hardly changes
			int Blue(byte[] from) => from[(40 * Size + 48) * 4 + 2];
			var gone = Traced(stage, "raytrace", 64);
			Assert.True(Blue(gone) > Blue(want) + 20, $"the ball is still there: {Blue(want)} before, {Blue(gone)} after");
			// the surface ends at the box
			using var cut = new Stage("s = new(); s:SetSky(0, 0, 0, 0, 0, 0, 0); m = s:CreateMaterial{color = {0, 0, 0}, emissive = {1, 1, 1}, emissiveStrength = 20}; s:AddSDF(s:CreateShape{code = 'return abs(p.z) - .1;'}, 0, 0, 4, 2, 1, .5, m)");
			var px = Traced(cut, "raytrace", 16); int lit = 0;
			for (int i = 0; i < px.Length; i += 4) if (px[i] > 243) lit++;   // half covered
			double side = Size / 2 / 3.9;   // pixels per unit at its near side
			Near(4 * 2 * side * side, lit, 60, "a slab in its box");
		}

		// new pixels, another picture, another size: only that one gets a new place
		public static void Pictures() {
			using var stage = new Stage("s = new(); " + Lit + " for i = 3, 12 do local p = {} for k = 1, 256 do p[k] = 0x404040 end s:RegisterTexture(i, p, 16, 16); s:ObjSetLit(card(s, i - 9, -2, i - 8, 2, 4, i), false) end");
			Traced(stage, "raytrace", 4);
			var any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
			var tracer = (GpuRaytracer)typeof(Lua3DScene).GetField("_gpuRaytracer", any)!.GetValue(stage.Scene())!;
			int packed = tracer.Repacks; var before = Traced(stage, "raytrace", 4);
			for (int i = 0; i < 4; i++) stage.Do($"local p = {{}} for k = 1, 256 do p[k] = 0xFFFFFF end s:RegisterTexture({5 + i}, p, 16, 16); s:RegisterTexture({9 + i}, p, 32, 8); s:Render(); s:Upload()");
			var after = Traced(stage, "raytrace", 4);
			Assert.Equal(packed, tracer.Repacks);
			Assert.True(Mean(after)[0] > Mean(before)[0] + 10, "the new pictures are not shown");
			// smaller copies: a fine pattern far away is even grey
			stage.Do("""
				t = new(); local p = {} for y = 0, 63 do for x = 0, 63 do p[#p + 1] = (x + y) % 2 == 0 and 0xFFFFFF or 0 end end
				t:RegisterTexture(9, p, 64, 64); t:SetTextureFilter(9, 'mipmap'); t:SetSky(1, 1, 1, 1, 1, 1, 1)
				local id = t:NewObject(); t:ObjAddQuadTex(id, -4, -4, 4, -4, 4, 4, 4, 4, 4, 4, -4, 4, 9, 40, 40, 1); s = t
				""");
			var grey = Traced(stage, "raytrace", 2); int lo = 255, hi = 0;
			for (int y = 20; y < 76; y++) for (int x = 20; x < 76; x++) { int v = grey[(y * Size + x) * 4]; lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
			Assert.True(hi - lo < 25, $"{lo} to {hi}");
		}

		// a mesh a worker builds, shown by two objects, beside the CPU's picture
		public static void LargeMesh() {
			using var stage = new Stage("s = new(); " + Lit + """
				 local v, n = {}, 64
				local function at(x, y) local a, b = x / n * 2 * math.pi, y / n * math.pi; return string.pack("<fff", math.sin(b) * math.cos(a), math.cos(b), math.sin(b) * math.sin(a) * (1 + .2 * math.sin(a * 5))) end
				for y = 0, n - 1 do for x = 0, n - 1 do v[#v + 1] = at(x, y) .. at(x, y + 1) .. at(x + 1, y + 1) .. at(x, y) .. at(x + 1, y + 1) .. at(x + 1, y) end end
				local mesh = s:CreateMesh{ attributes = { "position" }, count = #v * 6 }; mesh:SetVertices(table.concat(v))
				local m = s:CreateMaterial{color = {.7, .5, .3}, roughness = 1}
				for i = 0, 1 do local id = s:NewObject(); s:ObjSetMesh(id, mesh); s:ObjSetMaterial(id, m); s:ObjSetTransform16(id, .9, 0, 0, i * 2 - 1, 0, .9 - i * .3, 0, 0, 0, 0, .9, 3, 0, 0, 0, 1) end
				""");
			var gpu = Traced(stage, "raytrace", 64); var cpu = Traced(stage, "raytrace_cpu", 32);
			Close(gpu, cpu, 1.5, "a large mesh");
		}
	}
}
