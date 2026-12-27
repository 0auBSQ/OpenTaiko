using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text.RegularExpressions;
using FDK;
using NLua;
using OpenTaiko;
using Silk.NET.OpenGLES;
using Xunit;

namespace OpenTaikoTests.Gl {
	// environment light: the filtered panorama and its refresh, without materials
	internal static class EnvironmentChecks {
		private const string Tools = """
			function display(c) return c <= 0.0031308 and c * 12.92 or 1.055 * c ^ (1 / 2.4) - 0.055 end
			function plain(s, id, w, h, f) local p = {} for y = 0, h - 1 do for x = 0, w - 1 do p[#p + 1] = f(x, y) end end s:RegisterTexture(id, p, w, h) end
			-- light rises with each axis: .5 + .5 * direction
			SKY = [[
				float enc(float c){ return c <= .0031308 ? c * 12.92 : 1.055 * pow(c, 1. / 2.4) - .055; }
				void main(){
					vec2 uv = gl_FragCoord.xy / uRes * 2. - 1.;
					vec3 d = normalize(uUser[0].xyz + uUser[1].xyz * (uv.x * uUser[0].w * uUser[1].w) - uUser[2].xyz * (uv.y * uUser[0].w));
					frag = vec4(enc(.5 + .5 * d.x), enc(.5 + .5 * d.y), enc(.5 + .5 * d.z), 1.);
				}
			]]
			function new()
				local s = SCENE3D:CreateScene(96, 64)
				plain(s, 1, 4, 4, function() return 0xFFFFFF end)
				s:SetCameraPosition(5, 1, -3); s:SetCameraAngles(30, -10); s:SetCameraFov(60)
				return s
			end
			function sky(s)
				s:SetSkyShader(SKY)
				local fx, fy, fz = s:GetCameraForward()
				local rx, ry, rz = s:GetCameraRight()
				local ux, uy, uz = s:GetCameraUp()
				s:SetSkyUniform(0, fx, fy, fz, math.tan(math.rad(30))); s:SetSkyUniform(1, rx, ry, rz, 1.5); s:SetSkyUniform(2, ux, uy, uz, 0)
			end
			function card(s, x0, y0, x1, y1, z, r, g, b)
				local id = s:NewObject()
				s:ObjAddQuadTex(id, x0, y0, z, x0, y1, z, x1, y1, z, x1, y0, z, 1, 1, 1, 1)
				s:ObjSetTint(id, r, g, b); s:ObjSetLit(id, false)
				return id
			end
			function draw(s, n) for _ = 1, n or 1 do s:FillRect(0, 0, s.Width, s.Height, 40, 60, 90, 255); s:Render(); s:Upload() end end
			""";

		private sealed class Stage : IDisposable {
			private readonly Lua _lua = new();
			private readonly HashSet<Lua3DScene> _scenes = new();
			public Stage(string script) {
				_lua["SCENE3D"] = new Lua3DSceneFunc(_scenes);
				_lua.DoString(Tools, "tools");
				Do(script);
			}
			public void Do(string script) { _lua.DoString(script, "check"); Assert.Equal(GLEnum.NoError, Game.Gl.GetError()); }
			public string Error(string script) { try { _lua.DoString(script, "check"); return ""; } catch (NLua.Exceptions.LuaException e) { return (e.InnerException ?? e).Message; } }
			public Lua3DScene Scene(string name = "s") => (Lua3DScene)_lua[name];
			public void Dispose() { foreach (var s in _scenes.ToList()) s.Dispose(); _lua.Dispose(); Assert.Equal(GLEnum.NoError, Game.Gl.GetError()); }
		}

		private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
		private static GpuRasterizer Renderer(Lua3DScene s) => (GpuRasterizer)typeof(Lua3DScene).GetField("_gpuRasterizer", Any)!.GetValue(s)!;
		private static object? Part(Lua3DScene s, string name) => typeof(GpuRasterizer).GetField(name, Any)!.GetValue(Renderer(s));
		private static long Bytes(Lua3DScene s) => (long)typeof(GpuRasterizer).GetMethod("EnvironmentBytes", Any)!.Invoke(Renderer(s), null)!;
		private static int Steps(Lua3DScene s) => Regex.Match(s.GetRenderCounters(), @"\benvSteps=(\d+)") is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0;
		private static uint Front(Lua3DScene s) => Renderer(s).EnvironmentFor(s, out uint tex, out _) ? tex : 0;
		private static double Linear(double c) => c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);

		// both kinds of target
		private static void BothWays(Action<string, bool> body) {
			if (GraphicsInfo.HalfFloatTargets) body("float", false);
			GpuRasterizer.NoFloat = true;
			try { body("no float", true); } finally { GpuRasterizer.NoFloat = false; }
		}

		/// <summary>One finished layer as linear light.</summary>
		private sealed class Layer {
			private readonly float[] _px; private readonly int _w, _h;
			public unsafe Layer(uint tex, int layer, int w, int h, bool bytes) {
				var gl = Game.Gl; _w = w; _h = h; _px = new float[w * h * 4];
				uint fbo = gl.GenFramebuffer();
				gl.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
				gl.FramebufferTextureLayer(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, tex, 0, layer);
				if (bytes) {
					var b = new byte[_px.Length];
					fixed (byte* p = b) gl.ReadPixels(0, 0, (uint)w, (uint)h, PixelFormat.Rgba, PixelType.UnsignedByte, p);
					for (int i = 0; i < b.Length; i++) _px[i] = (float)Linear(b[i] / 255.0);
				} else fixed (float* p = _px) gl.ReadPixels(0, 0, (uint)w, (uint)h, PixelFormat.Rgba, PixelType.Float, p);
				gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
				gl.DeleteFramebuffer(fbo);
				Assert.Equal(GLEnum.NoError, gl.GetError());
			}
			public Vector3 At(Vector3 d) {
				d = Vector3.Normalize(d);
				return Pixel((int)((Math.Atan2(d.Z, d.X) / (2 * Math.PI) + .5) * _w) % _w, Math.Min((int)(Math.Acos(Math.Clamp(d.Y, -1, 1)) / Math.PI * _h), _h - 1));
			}
			public Vector3 Pixel(int x, int y) { int i = (y * _w + x) * 4; return new(_px[i], _px[i + 1], _px[i + 2]); }
			public (float Least, float Most) Range() { var v = _px.Where((_, i) => i % 4 != 3).ToArray(); return (v.Min(), v.Max()); }
		}
		private static Layer Read(Lua3DScene s, int layer, bool bytes) {
			uint tex = Front(s);
			Assert.NotEqual(0u, tex);
			int size = s._environment!.Source.Size;
			return new(tex, layer, size, size / 2, bytes);
		}
		private static void Near(Vector3 want, Vector3 got, double by, string what) {
			var d = Vector3.Abs(want - got);
			Assert.True(Math.Max(d.X, Math.Max(d.Y, d.Z)) <= by, $"{what}: {want:0.000} expected, {got:0.000} drawn");
		}

		public static void Even() => BothWays((way, bytes) => {
			foreach (string from in new[] { "{from = 'gradient', horizon = {.5, .5, .5}}", "{from = 'image', texture = 2}", "{from = 'sky'}", "{from = 'scene', size = 256}" }) {
				using var stage = new Stage("s = new(); plain(s, 2, 64, 32, function() return 0x808080 end)");
				stage.Do("s:SetEnvironment(" + from + "); s:FillRect(0, 0, 96, 64, 128, 128, 128, 255); s:Render()");
				double want = Linear(from.Contains("horizon") ? .5 : 128 / 255.0);
				for (int l = 0; l < 8; l++) {
					var (least, most) = Read(stage.Scene(), l, bytes).Range();
					Assert.True(least > want * .98 && most < want * 1.02, $"{way}, {from}, layer {l}: {least} to {most}, {want} expected");
				}
			}
		});

		private static readonly Vector3[] Around = (from x in new[] { -1, 0, 1 } from y in new[] { -1, 0, 1 } from z in new[] { -1, 0, 1 } where x != 0 || y != 0 || z != 0 select new Vector3(x, y, z)).ToArray();
		public static void Directions() => BothWays((way, bytes) => {
			foreach (string from in new[] { "sky", "scene" }) {
				using var stage = new Stage($"s = new(); sky(s); s:SetEnvironment{{from = '{from}'}}; draw(s)");
				Assert.Equal("", stage.Scene().GetShaderError());
				Layer sharp = Read(stage.Scene(), 0, bytes), diffuse = Read(stage.Scene(), 7, bytes);
				foreach (var v in Around) {
					var d = Vector3.Normalize(v);
					Near(new Vector3(.5f) + d * .5f, sharp.At(d), .02, $"{way}, {from}, {v}, sharp");
					Near(new Vector3(.5f) + d / 3, diffuse.At(d), .03, $"{way}, {from}, {v}, diffuse");
				}
				// rougher layers lose contrast
				float last = 2;
				for (int l = 0; l < 7; l++) {
					var layer = Read(stage.Scene(), l, bytes);
					float range = layer.At(Vector3.UnitY).Y - layer.At(-Vector3.UnitY).Y;
					Assert.True(range < last + .01, $"{way}, {from}, layer {l}: contrast {range} after {last}");
					last = range;
				}
			}
		});

		public static void SceneAround() {
			const string build = """
				s = new(); sky(s)
				s:SetLighting(true); s:SetAmbient(.4, .4, .5); s:SetSun(.4, .8, -.4, .9, .8, .7); s:SetShadows(true); s:SetShadowFocus(0, 0, 4); s:SetShadowArea(12)
				card(s, 1, 1, 3, 3, 4, 1, 0, 0)
				local b = card(s, -3, -2, 3, -1, 6, .3, .9, .4); s:ObjSetLit(b, true)
				""";
			using var with = new Stage(build + "s:SetEnvironment{from = 'scene', position = {0, 0, 0}, refresh = .001}");
			using var without = new Stage(build);
			for (int i = 0; i < 4; i++) { with.Do("draw(s)"); without.Do("draw(s)"); }
			Assert.Equal(Picture(without.Scene()), Picture(with.Scene()));
			var layer = Read(with.Scene(), 0, !GraphicsInfo.HalfFloatTargets);
			Near(new(1, 0, 0), layer.At(new(2, 2, 4)), .02, "the card");
			foreach (var v in new Vector3[] { new(-2, 2, 4), new(2, -2, 4), new(2, 2, -4) }) Near(new Vector3(.5f) + Vector3.Normalize(v) * .5f, layer.At(v), .1f, "sky beside the card");
			// an own position
			with.Do("s:SetEnvironment{position = {2, 2, 0}}; draw(s, 60)");
			Near(new(1, 0, 0), Read(with.Scene(), 0, !GraphicsInfo.HalfFloatTargets).At(new(0, 0, 4)), .02, "the card from beside");
			// an upright sprite beside the camera
			with.Do("local p = {} for i = 1, 16 do p[i] = 0xFFFFFFFF end s:SetSpriteRGBA(1, p, 4, 4); up = s:NewObject(); s:ObjAddSprite(up, 6, -3, 0, 6, 6, 1, 1, 1); s:ObjSetLit(up, false); s:SetEnvironment{position = {0, 0, 0}}; draw(s, 60)");
			Near(Vector3.One, Read(with.Scene(), 0, !GraphicsInfo.HalfFloatTargets).At(Vector3.UnitX), .1, "upright sprite");
		}
		private static unsafe byte[] Picture(Lua3DScene scene) {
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

		public static void Image() => BothWays((way, bytes) => {
			// red to the right, green down
			using var stage = new Stage("s = new(); plain(s, 2, 128, 64, function(x, y) return x * 2 * 65536 + y * 4 * 256 end); s:SetEnvironment{from = 'image', texture = 3}; draw(s)");
			Assert.Equal(0u, Front(stage.Scene()));   // texture 3 comes later
			stage.Do("plain(s, 3, 128, 64, function(x, y) return x * 2 * 65536 + y * 4 * 256 end); draw(s)");
			var layer = Read(stage.Scene(), 0, bytes);
			foreach (var (d, x, y) in new[] { (Vector3.UnitX, 64, 32), (Vector3.UnitZ, 96, 32), (-Vector3.UnitZ, 32, 32), (new Vector3(1, 1, 0), 64, 16), (new Vector3(1, -1, 0), 64, 48) })
				Near(new((float)Linear(x * 2 / 255.0), (float)Linear(y * 4 / 255.0), 0), layer.At(d), .02, $"{way}, {d}");
			// larger than the layer: averaged, not skipped
			stage.Do("plain(s, 4, 1024, 512, function(x, y) return (x + y) % 2 == 0 and 0xFFFFFF or 0 end); s:SetEnvironment{from = 'image', texture = 4}; draw(s, 60)");
			var (least, most) = Read(stage.Scene(), 0, bytes).Range();
			Assert.True(most - least < .02, $"{way}, fine checks: {least} to {most}");
			// a target of a pass, once it is written
			stage.Do("t = s:CreateTarget('half', {scale = 0.5}); s:SetEnvironment{from = 'image', texture = t.texture}; draw(s, 60); s:SetPostPass('fill', {output = 'half', source = 'void main(){ frag = vec4(gl_FragCoord.x < 8. ? 1. : 0., 1., 0., 1.); }'}); draw(s, 60)");
			Near(new(0, 1, 0), Read(stage.Scene(), 0, bytes).At(Vector3.UnitX), .02, $"{way}, target");
			// a live view holds display values
			stage.Do("s:SetReflectionGpu(true); s:RenderView(7, 0, 0, 0, 0, 0, 60, 128, 128, 128, 0); s:SetEnvironment{from = 'image', texture = 7}; draw(s, 60)");
			Near(new((float)Linear(128 / 255.0)), Read(stage.Scene(), 5, bytes).At(Vector3.UnitZ), .005, $"{way}, live view");
		});

		// a target that a pass fills
		public static void Target() => BothWays((way, bytes) => {
			using var stage = new Stage("s = new(); t = s:CreateTarget('t', { width = 128, height = 64, format = 'rgba8' }); s:SetPostPass('t', { source = 'void main(){ vec2 c = floor(gl_FragCoord.xy); frag = vec4(c.x * 2. / 255., c.y * 4. / 255., 0., 1.); }', output = 't' }); s:SetEnvironment{from = 'image', texture = t.texture}; draw(s)");
			Assert.Equal(0u, Front(stage.Scene()));   // the first pass comes later
			stage.Do("draw(s)");
			var layer = Read(stage.Scene(), 0, bytes);
			foreach (var (d, x, y) in new[] { (Vector3.UnitX, 64, 32), (Vector3.UnitZ, 96, 32), (new Vector3(1, 1, 0), 64, 16) })
				Near(new((float)Linear(x * 2 / 255.0), (float)Linear(y * 4 / 255.0), 0), layer.At(d), .02, $"{way}, {d}");
		});

		public static void Refresh() {
			int all = GpuRasterizer.StepCount(512), noFaces = all - 6;
			using var stage = new Stage("s = new(); sky(s); s:SetEnvironment{from = 'sky'}; draw(s)");
			var s = stage.Scene();
			if (s._environment!.Source.Size != 512) throw new GlSkip("low quality");
			Assert.Equal(all, Steps(s));   // the first picture at once
			long once = Bytes(s);
			Assert.True(once <= 512 * 256 * 8 * 8, $"{once} bytes kept");
			uint first = Front(s);
			// values that need no new picture
			stage.Do("s:SetEnvironment{strength = 2, diffuse = .5, rotation = 90}; draw(s)");
			Assert.Equal(0, Steps(s));
			Assert.True(Renderer(s).EnvironmentFor(s, out uint same, out var p));
			Assert.Equal(first, same);
			Near(new(0, 1, 2), new(p.X, p.Y, p.Z), 1e-6, "uEnvP"); Assert.Equal(.5f, p.W);
			stage.Do("s:SetEnvironment{from = 'sky'}; draw(s)");
			Assert.Equal(0, Steps(s));
			// a part each frame, the old picture until the end
			stage.Do("s:RefreshEnvironment()");
			for (int i = 0; i < all; i++) { Assert.Equal(first, Front(s)); stage.Do("draw(s)"); Assert.Equal(1, Steps(s)); }
			Assert.NotEqual(first, Front(s));
			stage.Do("draw(s)"); Assert.Equal(0, Steps(s)); Assert.Equal(once, Bytes(s));
			// auto: the camera is no change, the sun is
			stage.Do("s:SetEnvironment{refresh = 'auto'}; draw(s, 60); s:SetCameraAngles(80, 5); sky_rev = 1; s:SetSkyUniform(0, 1, 0, 0, .5); draw(s)");
			Assert.Equal(0, Steps(s));
			stage.Do("s:SetSun(1, 1, 0, 1, 1, 1); draw(s)");
			Assert.Equal(1, Steps(s));
			// another source starts over and has no faces
			stage.Do("s:SetEnvironment{from = 'gradient', horizon = {1, 0, 0}}");
			for (int i = 0; i < noFaces; i++) { stage.Do("draw(s)"); Assert.Equal(1, Steps(s)); }
			Near(new(1, 0, 0), Read(s, 3, !GraphicsInfo.HalfFloatTargets).At(Vector3.UnitX), .02, "new source");
			// a new colour every frame still gets through
			stage.Do($"for i = 1, {3 * noFaces} do s:SetEnvironment{{from = 'gradient', horizon = {{0, 1, i / 1000}}}}; draw(s) end");
			Near(new(0, 1, 0), Read(s, 3, !GraphicsInfo.HalfFloatTargets).At(Vector3.UnitX), .03, "colour of every frame");
			stage.Do("draw(s, 100)"); Assert.Equal(once, Bytes(s));
			// dropped caches come back at once
			stage.Do("s:ClearRenderCaches(); draw(s)");
			Assert.Equal(noFaces, Steps(s));
			stage.Do("s:SetEnvironment(nil); draw(s)");
			Assert.Equal(0u, Front(s)); Assert.Equal(0, Bytes(s));
		}

		public static void NotAsked() {
			using var stage = new Stage("s = new(); sky(s); card(s, -1, -1, 1, 1, 4, 1, 1, 1); draw(s, 3)");
			var s = stage.Scene();
			Assert.Null(Part(s, "_env")); Assert.Equal(0, Bytes(s)); Assert.Equal(0, Steps(s));
			Assert.False((bool)Part(s, "_envWanted")!);
			// strength 0 is the same as none for a material
			stage.Do("s:SetEnvironment{from = 'gradient', horizon = {1, 1, 1}, strength = 0}; draw(s)");
			Assert.Equal(0u, Front(s));
			stage.Do("s:SetEnvironment{strength = 1}");
			Assert.NotEqual(0u, Front(s));
			// also in the picture of a metal card
			byte[] Metal(string set) {
				using var one = new Stage("s = new(); s:SetLighting(true); s:SetAmbient(.4, .5, .6); s:SetCameraPosition(0, 0, 0); s:SetCameraAngles(0, 0); local c = card(s, -1, -1, 1, 1, 2, 1, 1, 1); s:ObjSetLit(c, true); s:ObjSetMaterial(c, s:CreateMaterial{metalness = 1, roughness = .3}); " + set + "; draw(s, 3)");
				return Picture(one.Scene());
			}
			var none = Metal("");
			Assert.Equal(none, Metal("s:SetEnvironment{from = 'gradient', horizon = {1, 1, 1}, strength = 0}"));
			Assert.NotEqual(none, Metal("s:SetEnvironment{from = 'gradient', horizon = {1, 1, 1}}"));
		}

		public static unsafe void Table() {
			if (!GraphicsInfo.HalfFloatTargets) throw new GlSkip("no float targets");
			using var stage = new Stage("s = new(); draw(s)");
			var gl = Game.Gl;
			uint tex = Renderer(stage.Scene()).ReflectionLut();
			Assert.Equal(tex, Renderer(stage.Scene()).ReflectionLut());
			var layer = new Layer(tex, 0, 64, 64, false);
			var want = ReflectionTable.Get();
			for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++) {
				int i = (y * 64 + x) * 4;
				Near(new((float)want[i], (float)want[i + 1], (float)want[i + 2]), layer.Pixel(x, y), 1e-4, $"column {x}, row {y}");
			}
		}

		public static void Arguments() {
			using var stage = new Stage("s = new()");
			foreach (var (table, part) in new[] {
				("5", "a table expected"), ("{strength = 1}", "'from' is missing"), ("{from = 'moon'}", "'from' must be"), ("{from = 'sky', strengh = 1}", "unknown key 'strengh'"),
				("{from = 'image'}", "needs 'texture'"), ("{from = 'gradient'}", "needs 'horizon'"), ("{from = 'gradient', horizon = {1, 1}}", "3 numbers"),
				("{from = 'gradient', horizon = {1, 1, 'a'}}", "3 numbers"), ("{from = 'sky', size = 300}", "256 or 512"), ("{from = 'sky', refresh = 0}", "'refresh' must be"),
				("{from = 'sky', refresh = 'often'}", "'refresh' must be"), ("{from = 'sky', strength = -1}", "'strength' must be"), ("{from = 'sky', diffuse = 0/0}", "'diffuse' must be"), ("{from = 'sky', rotation = 'a'}", "'rotation' must be") }) {
				Assert.Contains(part, stage.Error($"s:SetEnvironment({table})"));
				Assert.Null(stage.Scene()._environment);
			}
			// an error keeps what was set
			stage.Do("s:SetEnvironment{from = 'gradient', horizon = {1, 1, 1}, top = {0, 0, 1}, refresh = 2.5}");
			var before = stage.Scene()._environment;
			Assert.Contains("must be", stage.Error("s:SetEnvironment{strength = 2, size = 1}"));
			Assert.Equal(before, stage.Scene()._environment);
			Assert.Equal((new Vector3(0, 0, 1), Vector3.One, 2.5), (before!.Source.Top, before.Source.Bottom, before.Refresh));
			stage.Do("s:SetEnvironment(nil); s:Dispose(); s:SetEnvironment{from = 'sky'}; s:RefreshEnvironment()");
		}
	}
}
