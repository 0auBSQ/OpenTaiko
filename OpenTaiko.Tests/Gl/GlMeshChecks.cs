using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using FDK;
using OpenTaiko;
using Silk.NET.Maths;
using Silk.NET.OpenGLES;
using Xunit;

namespace OpenTaikoTests.Gl {
	// packed meshes on real GL
	internal static unsafe partial class GlMeshChecks {
		private const int W = 256, H = 128;
		private static bool s_ready;
		private static GL Gl => Game.Gl;

		private static Lua3DScene Scene() {
			if (!s_ready) {
				s_ready = true;
				Game.Camera = Matrix4X4<float>.Identity;
				Game.ViewPortSize = new(1280, 720);
				Gl.Enable(GLEnum.Blend);
				BlendHelper.SetBlend(BlendType.Normal);
				CTexture.Init();
				GpuRasterizer.CheckVao = true;
			}
			var s = new Lua3DScene(W, H);
			var stone = new int[256]; var holes = new int[256];
			for (int i = 0; i < 256; i++) { stone[i] = (i * 7919 & 0x7F7F7F) + 0x404040; holes[i] = (i % 16 / 4 + i / 64) % 2 == 0 ? 0xE0B040 : -1; }
			s.RegisterTexturePixels(1, stone, 16, 16);
			s.RegisterTexturePixels(2, holes, 16, 16);
			s.RegisterTexturePixels(3, stone.Reverse().ToArray(), 16, 16);
			return s;
		}
		private static byte[] Draw(Lua3DScene s, int frames = 1) {
			for (int i = 0; i < frames; i++) {
				s.SetTime(1);
				s.FillRect(0, 0, W, H, 40, 60, 90, 255);
				s.Render(); s.Upload();
			}
			Assert.Equal("raster", s.GetMode());
			Assert.DoesNotContain("failing", s.GetRendererStats());
			Assert.Equal("", ((GpuRasterizer)Field(s, "_gpuRasterizer")!).LastShaderError);
			var px = Read(s._canvas.Pointer, s._canvas._w, s._canvas._h);
			Assert.Equal(GLEnum.NoError, Gl.GetError());
			return px;
		}
		private static byte[] Read(uint texture, int w, int h) {
			var px = new byte[w * h * 4];
			uint fbo = Gl.GenFramebuffer();
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
			Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, texture, 0);
			fixed (byte* p = px) Gl.ReadPixels(0, 0, (uint)w, (uint)h, PixelFormat.Rgba, PixelType.UnsignedByte, p);
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
			Gl.DeleteFramebuffer(fbo);
			return px;
		}
		private static object? Field(object o, string name) => o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(o);
		private static int Counter(Lua3DScene s, string name) => int.Parse(Regex.Match(s.GetRenderCounters(), $@"\b{name}=(\d+)").Groups[1].Value);

		// ── vertices ──
		// a point per vertex, the bits of the unpacked values
		private static float[][] Unpack(byte[] packed, int n, float[] unpack, float[] uv, float[] uv2, float[] light) {
			string vs = "#version 300 es\n#define TANGENTS\n" + ShaderSources.Full("vertex.glsl") + @"
uniform int uPick;
flat out uvec4 vBits;
void main(){
    unpackVertex();
    vec4 v = uPick == 0 ? vec4(aPos, aShade) : uPick == 1 ? vec4(aUV, aUV2) : uPick == 2 ? vec4(aNormal, 0.) : uPick == 3 ? aColor : aTangent;
    vBits = floatBitsToUint(v);
    gl_PointSize = 1.;
    gl_Position = vec4((float(gl_VertexID) + .5) / " + n + @".0 * 2. - 1., 0., 0., 1.);
}";
			const string fs = "#version 300 es\nprecision highp float; precision highp int; flat in highp uvec4 vBits; out uvec4 o; void main(){ o = vBits; }";
			uint program = ShaderHelper.BeginProgram(vs, fs).Finish();
			uint tex = Gl.GenTexture(), fbo = Gl.GenFramebuffer(), vao = Gl.GenVertexArray(), vbo = Gl.GenBuffer();
			var result = new float[5][];
			try {
				Gl.BindTexture(TextureTarget.Texture2D, tex);
				Gl.TexStorage2D(TextureTarget.Texture2D, 1, SizedInternalFormat.Rgba32ui, (uint)n, 1);
				Gl.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
				Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, tex, 0);
				Gl.Viewport(0, 0, (uint)n, 1);
				Gl.Disable(EnableCap.Blend); Gl.Disable(EnableCap.DepthTest); Gl.Disable(EnableCap.ScissorTest);
				Gl.BindVertexArray(vao); Gl.BindBuffer(BufferTargetARB.ArrayBuffer, vbo);
				Gl.BufferData<byte>(BufferTargetARB.ArrayBuffer, packed, BufferUsageARB.StaticDraw);
				nint at = VertexPack.AttrAt(n, 0);
				void Attribute(uint i, int size, VertexAttribPointerType type, uint stride, nint from) { Gl.EnableVertexAttribArray(i); Gl.VertexAttribPointer(i, size, type, true, stride, (void*)from); }
				Attribute(0, 4, VertexAttribPointerType.UnsignedShort, 8, 0);
				Attribute(1, 2, VertexAttribPointerType.UnsignedShort, 16, at);
				Attribute(2, 2, VertexAttribPointerType.UnsignedShort, 16, at + 4);
				Attribute(3, 2, VertexAttribPointerType.Short, 16, at + 8);
				Attribute(4, 4, VertexAttribPointerType.UnsignedByte, 16, at + 12);
				Gl.UseProgram(program);
				void Send(string name, float[] v) => Gl.Uniform4(Gl.GetUniformLocation(program, name), v[0], v[1], v[2], v[3]);
				Send("uUnpack", unpack); Send("uUvUnpack", uv); Send("uUv2Unpack", uv2); Send("uShadeL", light);
				for (int pick = 0; pick < 5; pick++) {
					Gl.Uniform1(Gl.GetUniformLocation(program, "uPick"), pick);
					Gl.DrawArrays(PrimitiveType.Points, 0, (uint)n);
					result[pick] = new float[n * 4];
					fixed (float* p = result[pick]) Gl.ReadPixels(0, 0, (uint)n, 1, PixelFormat.RgbaInteger, PixelType.UnsignedInt, p);
				}
				Assert.Equal(GLEnum.NoError, Gl.GetError());
			} finally {
				Gl.UseProgram(0); Gl.BindVertexArray(0); Gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0); Gl.Enable(EnableCap.Blend);
				Gl.DeleteProgram(program); Gl.DeleteTexture(tex); Gl.DeleteFramebuffer(fbo); Gl.DeleteVertexArray(vao); Gl.DeleteBuffer(vbo);
			}
			return result;
		}

		public static void Vertices() {
			const int n = 2000;
			var random = new Random(3);
			float Next(double from, double to) => (float)(from + random.NextDouble() * (to - from));
			var pos = Enumerable.Range(0, n * 3).Select(i => Next(-3, 41)).ToArray();
			var normals = new uint[n]; var tangents = new ushort[n]; var colors = new uint[n];
			for (int i = 0; i < n; i++) {
				// the poles, axes and folds of the octahedron first
				normals[i] = i < 27 ? VertexPack.Normal(i % 3 - 1, i / 3 % 3 - 1, i / 9 - 1) : VertexPack.Normal(Next(-1, 1), Next(-1, 1), Next(-1, 1));
				tangents[i] = VertexPack.Tangent(normals[i], Next(-1, 1), Next(-1, 1), Next(-1, 1), i % 2 * 2 - 1);
				colors[i] = (uint)random.NextInt64(1L << 32);
			}
			var grid = VertexPack.GridOf(pos);
			ModelPlacement.Light(33, out double lx, out double ly, out double lz);
			foreach (string kind in new[] { "narrow", "wide", "solid" }) foreach (int sign in new[] { 1, -1 }) {
				bool wide = kind == "wide";
				var uv = Enumerable.Range(0, n * 2).Select(i => wide ? Next(-300, 9000) : Next(-1, 3)).ToArray();
				var uv2 = Enumerable.Range(0, n * 2).Select(i => Next(0, 1)).ToArray();
				var g = VertexPack.UvGrid(uv); var g2 = VertexPack.UvGrid(uv2, false);
				Assert.Equal(wide, g.Wide);
				var packed = new byte[n * VertexPack.Bytes]; var uvs = new ulong[n];
				for (int i = 0; i < n; i++) {
					VertexPack.WritePosition(packed.AsSpan(i * 8), grid, pos[i * 3], pos[i * 3 + 1], pos[i * 3 + 2], tangents[i]);
					uvs[i] = VertexPack.Uv(g, uv[i * 2], uv[i * 2 + 1]) | (wide ? 0 : VertexPack.Uv(g2, uv2[i * 2], uv2[i * 2 + 1]) << 32);
					VertexPack.WriteAttributes(packed.AsSpan(VertexPack.AttrAt(n, i)), uvs[i], normals[i], colors[i]);
				}
				var got = Unpack(packed, n, new[] { sign * grid.X, sign * grid.Y, sign * grid.Z, sign * grid.Step },
					new[] { g.U, g.V, g.Step, kind == "solid" ? 1f : wide ? 2 : 0 }, new[] { g2.U, g2.V, g2.Step, 0 }, new[] { (float)lx, (float)ly, (float)lz, 1 });
				void Near(float expected, float actual, double limit, string what) => Assert.True(Math.Abs((double)expected - actual) <= limit, $"{kind} {what}: {expected:R} expected, {actual:R} read");
				for (int i = 0; i < n; i++) {
					var p = VertexPack.ReadPosition(packed.AsSpan(i * 8), grid); var normal = VertexPack.Normal(normals[i]);
					// the last bit of a sum may round the other way
					Near(sign * p.X, got[0][i * 4], 4e-6, "x"); Near(sign * p.Y, got[0][i * 4 + 1], 4e-6, "y"); Near(sign * p.Z, got[0][i * 4 + 2], 4e-6, "z");
					Near((float)(.5 + .5 * Math.Abs(normal.X * lx + normal.Y * ly + normal.Z * lz)), got[0][i * 4 + 3], 1e-6, "shade");
					if (kind == "solid") {
						Assert.Equal((colors[i] & 0xFFFF, colors[i] >> 16 & 0xFF), ((uint)got[1][i * 4], (uint)got[1][i * 4 + 1]));
					} else {
						var t = VertexPack.Uv(g, uvs[i]);
						Near(t.U, got[1][i * 4], wide ? 3e-3 : 1e-6, "u"); Near(t.V, got[1][i * 4 + 1], wide ? 3e-3 : 1e-6, "v");
						var t2 = wide ? default : VertexPack.Uv(g2, uvs[i] >> 32);
						Near(t2.U, got[1][i * 4 + 2], 1e-6, "u2"); Near(t2.V, got[1][i * 4 + 3], 1e-6, "v2");
					}
					Near(normal.X, got[2][i * 4], 1e-6, "nx"); Near(normal.Y, got[2][i * 4 + 1], 1e-6, "ny"); Near(normal.Z, got[2][i * 4 + 2], 1e-6, "nz");
					for (int k = 0; k < 4; k++) Assert.Equal(colors[i] >> k * 8 & 0xFF, (uint)MathF.Round(got[3][i * 4 + k] * 255));
					var tangent = VertexPack.Tangent(normals[i], tangents[i]);
					Near(sign * tangent.X, got[4][i * 4], 1e-4, "tx"); Near(sign * tangent.Y, got[4][i * 4 + 1], 1e-4, "ty"); Near(sign * tangent.Z, got[4][i * 4 + 2], 1e-4, "tz");
					Assert.Equal(sign * tangent.Hand, got[4][i * 4 + 3]);
				}
			}
		}

		// ── solid colours ──
		public static void SolidParts() {
			using var s = Scene();
			const int parts = 20;
			var random = new Random(9);
			var colors = Enumerable.Range(0, parts).Select(i => i switch { 0 => 0, 1 => 0xFFFFFF, 2 => 0xFF0000, 3 => 0x00FF00, 4 => 0x0000FF, _ => random.Next(0x1000000) }).ToArray();
			var pos = new float[parts * 12];
			for (int i = 0; i < parts; i++) for (int k = 0; k < 4; k++) {
				pos[i * 12 + k * 3] = i % 5 * 2 - 5 + (k is 1 or 2 ? 2 : 0);
				pos[i * 12 + k * 3 + 1] = i / 5 - 2 + (k >= 2 ? 1 : 0);
			}
			var grid = VertexPack.GridOf(pos); int n = parts * 4;
			var mesh = new MeshGeometry { Vertices = n, Grid = grid, Packed = new byte[n * 24], Index16 = new ushort[parts * 6], Parts = new MeshPart[parts] };
			for (int i = 0; i < parts; i++) {
				new[] { 0, 2, 1, 0, 3, 2 }.Select(k => (ushort)(i * 4 + k)).ToArray().CopyTo(mesh.Index16, i * 6);
				mesh.Parts[i] = new MeshPart { First = i * 6, Count = 6, Solid = true, Rgb = colors[i], Texture = -1, Material = -1, MinX = -5, MinY = -2, MaxX = 5, MaxY = 2 };
			}
			for (int v = 0; v < n; v++) {
				int c = colors[v / 4];
				VertexPack.WritePosition(mesh.Packed.AsSpan(v * 8), grid, pos[v * 3], pos[v * 3 + 1], pos[v * 3 + 2], 0);
				VertexPack.WriteAttributes(mesh.Packed.AsSpan(VertexPack.AttrAt(n, v)), 0, VertexPack.Normal(0, 0, -1), (uint)(c >> 16 | c & 0xFF00 | (c & 0xFF) << 16) | 0xFF000000);
			}
			int id = s.NewObject();
			s.SetMesh(s._objects[id], mesh, null);
			s.SetCameraPosition(0, 0, -6); s.SetCameraAngles(0, 0);
			var px = Draw(s);
			Assert.Equal(1, Counter(s, "modelDraws"));
			Assert.Equal(parts * 6, Counter(s, "modelVertices"));
			var seen = new Dictionary<int, int>();
			for (int i = 0; i < px.Length; i += 4) { int c = px[i] << 16 | px[i + 1] << 8 | px[i + 2]; seen[c] = seen.GetValueOrDefault(c) + 1; }
			foreach (int c in colors) Assert.True(seen.GetValueOrDefault(c) > 100, $"{c:X6} shows on {seen.GetValueOrDefault(c)} pixels");
			Assert.Equal(colors.Append(0x283C5A).Order(), seen.Keys.Order());
		}

		// ── floats beside meshes ──
		private static byte[] Ring(float x, float y, float z, float uvMax, out byte[] index) {
			const int R = 32, S = 12;
			var v = new List<float>(); var ix = new List<uint>();
			for (int i = 0; i <= R; i++) for (int j = 0; j <= S; j++) {
				var (sa, ca) = MathF.SinCos(i * MathF.Tau / R); var (sb, cb) = MathF.SinCos(j * MathF.Tau / S);
				v.AddRange(new[] { x + (1.2f + .4f * cb) * ca, y + (1.2f + .4f * cb) * sa, z + .4f * sb, cb * ca, cb * sa, sb, i * uvMax / R, j * uvMax / S });
				if (i == R || j == S) continue;
				uint a = (uint)(i * (S + 1) + j), b = a + S + 1;
				ix.AddRange(new[] { a, b, a + 1, b, b + 1, a + 1 });
			}
			index = ix.SelectMany(BitConverter.GetBytes).ToArray();
			return v.SelectMany(BitConverter.GetBytes).ToArray();
		}
		internal static SceneMesh RingMesh(Lua3DScene s, float x, float y, float z, int texture, float uvMax) {
			using var lua = new NLua.Lua();
			var vertices = Ring(x, y, z, uvMax, out var index);
			var mesh = s.CreateMesh((NLua.LuaTable)lua.DoString($"return {{ attributes = {{ 'position', 'normal', 'uv' }}, count = {vertices.Length / 32}, texture = {texture} }}")[0]);
			mesh.SetVertices(vertices); mesh.SetIndices(index);
			return mesh;
		}
		private static void Quad(Lua3DScene s, int id, double x, double y, double z, double w, double h, double d, int tex, double uv, double shade = 1) =>
			s.ObjAddQuadTex(id, x, y, z, x, y + h, z + d, x + w, y + h, z + d, x + w, y, z, tex, uv, uv, shade);

		// every kind of draw on the right side, meshes on the left; the light comes from the right
		private static Lua3DScene Mixed(bool meshes, bool hooks) {
			var s = Scene();
			s.SetLighting(true); s.SetAmbient(.4, .4, .5); s.SetSun(.6, .8, -.1, .8, .8, .7);
			s.SetShadows(true); s.SetShadowFocus(0, 0, 0); s.SetShadowArea(12);
			s.SetCameraPosition(0, 4, -12); s.SetCameraAngles(0, -14);
			var weights = Enumerable.Range(0, 64).Select(i => unchecked((int)(0x10203040u + (uint)i * 0x01030201u))).ToArray();
			s._sprites[9] = new TexEntry { Pix = weights, W = 8, H = 8, Rev = 1 };
			int ground = s.NewObject();
			for (int z = 0; z < 8; z++) for (int x = 0; x < 8; x++) Quad(s, ground, x * 3 - 12, 0, z * 3 - 12, 3, 0, 3, 1, 1);
			s.ObjSetTerrainSplat(ground, 9, 1, 3, 1, 3, 24, 24, .5);
			if (hooks) s.ObjSetTerrainMaps(ground, -1, -1, 24);
			for (int i = 0; i < 4; i++) {
				int o = s.NewObject();
				Quad(s, o, 1 + i * 2, 0, i * 2 - 4, 1.5, 2, .2, i % 2 == 0 ? 1 : 2, i % 2 == 0 ? 10000 : 1.5, .9);
				if (i == 1) s.ObjSetTransform16(o, 1, 0, 0, .1, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1);
				if (i == 2) { s.ObjSetTint(o, .5, 3, 1); s.ObjSetEmissive(o, .2, 0, 1.5); }
				if (i == 3) { s.ObjSetPass(o, 1, 0, 0, 0, 120); s.ObjSetUVScroll(o, .3, .1); }
			}
			int flat = s.NewObject();
			s.ObjAddQuadFlat(flat, 6, 0, -3, 6, 1, -3, 7, 1, -3, 7, 0, -3);
			s.ObjSetPass(flat, 0, 200, 90, 30, 255);
			int surface = s.NewObject();
			Quad(s, surface, 2, .3, -6, 3, 0, 1.5, 3, 1);
			s.ObjSetScreenTex(surface, true);
			s.ObjSetSurfaceShader(surface, "void main(){ frag = vec4(fract(vWorld.xz), vUV.x * vShade, 1.); }");
			s.MakeSoftCircle(4, 16, 2);
			int sprite = s.NewObject();
			s.ObjAddSprite(sprite, 8, 0, -1, 1, 2, 4, 1, 1);
			if (hooks) {
				s.SetStyleHook("worldVertex", "globals", "out vec4 vRaw;");
				s.SetStyleHook("worldVertex", "Bend", "vRaw = vec4(aPos.xy, aUV);");
				s.SetStyleHook("world", "globals", "in vec4 vRaw;");
				s.SetStyleHook("world", "Finish", "if (uTag == 16777215) col = fract(vRaw.xyz * .37 + vRaw.w);");
				foreach (var o in s._objects.Values.Where(o => o.Kind == 0 && o.SplatSprite < 0 && !o.ScreenTex)) o.Tag = 16777215;
			}
			if (!meshes) return s;
			// sorted between the float objects by distance
			for (int i = 0; i < 4; i++) {
				int o = s.NewObject();
				s.ObjSetMesh(o, RingMesh(s, -8 + i * 1.5f, 2, i * 2 - 5, i % 2 == 0 ? 1 : 2, i < 2 ? 3 : 40));
				if (i == 3) s.ObjSetPass(o, 1, 0, 0, 0, 120);
			}
			return s;
		}
		private static void SameRightHalf(byte[] a, byte[] b) {
			int differ = 0, left = 0;
			for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) for (int k = 0; k < 4; k++)
				if (a[(y * W + x) * 4 + k] != b[(y * W + x) * 4 + k]) { if (x >= W / 2) differ++; else left++; }
			Assert.Equal(0, differ);
			Assert.True(left > 1000, "the meshes do not show");
		}
		public static void FloatsBesideMeshes() {
			foreach (bool hooks in new[] { false, true }) {
				using var plain = Mixed(false, hooks); using var mixed = Mixed(true, hooks);
				// both first frames, then the settled scene
				SameRightHalf(Draw(plain), Draw(mixed));
				SameRightHalf(Draw(plain, 70), Draw(mixed, 70));
				Assert.True(Counter(mixed, "modelDraws") >= Counter(plain, "modelDraws") + 3);
				Assert.True(Counter(plain, "surfaceDraws") > 0);
			}
		}

		public static void SameProgramsForBothLayouts() {
			int Built(Lua3DScene s) { int n = 0; for (int i = 0; i < 5; i++) { Draw(s); n += Counter(s, "programCompiles"); } return n; }
			// a text of its own: nothing of it is built yet
			using var first = Mixed(false, true); using var plain = Mixed(false, true); using var mixed = Mixed(true, true);
			Built(first);   // the programs all scenes share
			foreach (var (s, own) in new[] { (plain, "1"), (mixed, "2") }) s.SetStyleHook("world", "globals", $"in vec4 vRaw; // {own}");
			int floats = Built(plain);
			Assert.True(floats > 0);
			Assert.Equal(floats, Built(mixed));
		}

		// ── a pass without a draw of the world program ──
		public static void ParticlesAlone() {
			byte[] Picture(bool quad) {
				using var s = Scene();
				s.SetCameraPosition(0, 1, -8); s.SetCameraAngles(0, 0);
				s.MakeSoftCircle(4, 16, 2);
				int ps = s.NewParticleSystem(); s.PsSetSprite(ps, 4);
				for (int i = 0; i < 20; i++) s.PsEmit(ps, 1 + i * .15, 1 + i % 3, 0, 0, 0, 0, 255, 150, 60, 1, .5, .5, 9, 0, 0, 0);
				if (quad) Quad(s, s.NewObject(), -4, 0, 0, 1, 1, 0, 1, 1);
				return Draw(s, 3);
			}
			var a = Picture(false); var b = Picture(true);
			int shown = 0;
			for (int y = 0; y < H; y++) for (int x = W / 2; x < W; x++) {
				int i = (y * W + x) * 4;
				Assert.Equal((b[i], b[i + 1], b[i + 2]), (a[i], a[i + 1], a[i + 2]));
				if (a[i] != 40) shown++;
			}
			Assert.True(shown > 300, $"{shown} pixels show particles");
		}

		// ── raw numbers ──
		public static void RawNumbers() {
			using var s = Scene();
			var values = new[] { -10000f, -1.5f, 0, .1f, 2.75f, 10000 };
			string list = string.Join(", ", values.Select(v => v.ToString("0.0###", System.Globalization.CultureInfo.InvariantCulture)));
			s.SetStyleHook("worldVertex", "globals", $"out vec3 vCheck; const float want[6] = float[6]({list});");
			s.SetStyleHook("worldVertex", "Bend", "int i = int(floor(aPos.x / 2. + .01)) + 3; float w = want[clamp(i, 0, 5)]; vCheck = vec3(aUV.x == w ? 1. : 0., aUV.y == w ? 1. : 0., aShade == w ? 1. : 0.);");
			s.SetStyleHook("world", "globals", "in vec3 vCheck; uniform float wantTag;");
			s.SetStyleHook("world", "Finish", "col = vCheck == vec3(1.) && uTag == int(wantTag) ? vec3(0., 1., 0.) : vec3(1., 0., 0.);");
			for (int i = 0; i < 6; i++) {
				int id = s.NewObject(); double x = i * 2 - 6, v = values[i];
				s.ObjAddTriTex(id, x, -1, 0, v, v, x, 1, 0, v, v, x + 1.8, 1, 0, v, v, 1, v);
			}
			int m = s.NewObject();
			s.ObjSetMesh(m, RingMesh(s, 0, 4.5f, 0, 1, 1));
			s.SetCameraPosition(0, 0, -7); s.SetCameraAngles(0, 0);
			void Check(string when) {
				var px = Draw(s, 3); int good = 0, bad = 0;
				// the ring above is not checked
				for (int i = 0; i < px.Length; i += 4) { int y = i / 4 / W; if (y < H / 4 || y >= H * 3 / 4) continue; if (px[i] == 0 && px[i + 1] == 255 && px[i + 2] == 0) good++; else if (px[i] == 255 && px[i + 1] == 0) bad++; }
				Assert.True(good > 1000 && bad == 0, $"{when}: {good} pixels right, {bad} wrong");
			}
			foreach (var o in s._objects.Values) o.Tag = 16777215;
			s.SetStyleUniform("wantTag", 16777215);
			Check("alone");
			Assert.Equal(0, Counter(s, "mergedDraws"));
			foreach (var o in s._objects.Values) o.Tag = 0;
			s.SetStyleUniform("wantTag", 0); s._geomRevision++;
			Draw(s, 80);
			Check("merged");
			Assert.True(Counter(s, "mergedDraws") > 0);
			Assert.Equal(1, Counter(s, "modelDraws"));   // the mesh stays out of the merge
			foreach (int texture in new[] { -1, 1 }) UvInHooks(texture);
		}
		// also without a texture, in a group of copies
		private static void UvInHooks(int texture) {
			using var s = Scene(); using var lua = new NLua.Lua();
			s.SetInstanceProps(true);
			var mesh = s.CreateMesh(lua.DoString($"return {{ attributes = {{ 'position', 'uv' }}, count = 3, texture = {texture} }}")[0]);
			mesh.SetVertices(new[] { -1f, -1, 0, .25f, .75f, 0, 1, 0, .25f, .75f, 1, -1, 0, .25f, .75f }.SelectMany(BitConverter.GetBytes).ToArray());
			for (int i = 0; i < 2; i++) {
				int id = s.NewObject();
				s.ObjSetMesh(id, mesh);
				s.ObjSetTransform16(id, 1, 0, 0, i * 3 - 1.5, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1);
			}
			s.SetStyleHook("world", "Material", "base = uv == vec2(.25, .75) ? vec3(0., 1., 0.) : vec3(1., 0., 0.);");
			s.SetCameraPosition(0, 0, -5); s.SetCameraAngles(0, 0);
			var px = Draw(s); int good = 0, bad = 0;
			for (int i = 0; i < px.Length; i += 4) if (px[i] == 0 && px[i + 1] == 255) good++; else if (px[i] == 255 && px[i + 1] == 0) bad++;
			Assert.Equal(1, Counter(s, "modelDraws"));
			Assert.True(good > 500 && bad == 0, $"texture {texture}: {good} pixels right, {bad} wrong");
		}

		// ── shadows ──
		private static byte[] ShadowMap(Lua3DScene s, out int size) {
			var raster = Field(s, "_gpuRasterizer")!;
			uint depth = (uint)Field(raster, "_shadowTex")!;
			size = (int)typeof(GpuRasterizer).GetField("SHADOW_SIZE", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
			Assert.NotEqual(0u, depth);
			const string vs = "#version 300 es\nvoid main(){ gl_Position = vec4(gl_VertexID == 1 ? 3. : -1., gl_VertexID == 2 ? 3. : -1., 0., 1.); }";
			const string fs = "#version 300 es\nprecision highp float; uniform highp sampler2D uTex; out vec4 o; void main(){ float d = texelFetch(uTex, ivec2(gl_FragCoord.xy), 0).r * 65535.; o = vec4(floor(d / 256.) / 255., floor(mod(d, 256.)) / 255., d < 65535. ? 1. : 0., 1.); }";
			uint program = ShaderHelper.BeginProgram(vs, fs).Finish(), tex = Gl.GenTexture(), fbo = Gl.GenFramebuffer(), vao = Gl.GenVertexArray();
			Gl.BindTexture(TextureTarget.Texture2D, tex);
			Gl.TexStorage2D(TextureTarget.Texture2D, 1, SizedInternalFormat.Rgba8, (uint)size, (uint)size);
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
			Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, tex, 0);
			Gl.Viewport(0, 0, (uint)size, (uint)size); Gl.Disable(EnableCap.Blend);
			Gl.BindTexture(TextureTarget.Texture2D, depth);
			Gl.UseProgram(program); Gl.BindVertexArray(vao);
			Gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
			Gl.UseProgram(0); Gl.BindVertexArray(0); Gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0); Gl.Enable(EnableCap.Blend);
			Gl.BindTexture(TextureTarget.Texture2D, 0);
			var px = Read(tex, size, size);
			Gl.DeleteProgram(program); Gl.DeleteTexture(tex); Gl.DeleteFramebuffer(fbo); Gl.DeleteVertexArray(vao);
			Assert.Equal(GLEnum.NoError, Gl.GetError());
			return px;
		}
		public static void SameShadows() {
			byte[] Map(bool packed, out int size) {
				using var s = Scene();
				s.SetLighting(true); s.SetSun(.4, .8, -.3, 1, 1, 1); s.SetShadows(true); s.SetShadowFocus(0, 0, 0); s.SetShadowArea(8);
				s.SetCameraPosition(0, 3, -9); s.SetCameraAngles(0, -14);
				int ground = s.NewObject();
				Quad(s, ground, -9, -1, -9, 18, 0, 18, 1, 9); s.ObjSetCastShadow(ground, false);
				for (int i = 0; i < 3; i++) {
					int o = s.NewObject();
					s.ObjSetMesh(o, RingMesh(s, i * 3 - 3, 1.5f, i, i + 1, i == 1 ? 12 : 3));   // 1: holes and a wide uv
					s.ObjSetTransform16(o, .9, 0, .2, 0, 0, 1, 0, 0, -.2, 0, .9, 0, 0, 0, 0, 1);
					if (!packed) SceneObjectToFloats(s._objects[o]);
				}
				Draw(s, 3);
				return ShadowMap(s, out size);
			}
			var a = Map(true, out int n); var b = Map(false, out _);
			int cast = 0, holes = 0;
			for (int y = 1; y < n - 1; y++) for (int x = 1; x < n - 1; x++) {
				int i = (y * n + x) * 4;
				if (a[i + 2] != 0) cast++; else if (a[i + 2 - 40] != 0 && a[i + 2 + 40] != 0) holes++;
				if (a[i + 2] == b[i + 2] && Math.Abs((a[i] << 8 | a[i + 1]) - (b[i] << 8 | b[i + 1])) <= 40) continue;
				bool A = false, B = false;   // each value has its like beside it in the other map
				for (int q = -1; q <= 1; q++) for (int p = -1; p <= 1; p++) {
					int j = ((y + q) * n + x + p) * 4;
					A |= a[i + 2] == b[j + 2] && Math.Abs((a[i] << 8 | a[i + 1]) - (b[j] << 8 | b[j + 1])) <= 400;
					B |= b[i + 2] == a[j + 2] && Math.Abs((b[i] << 8 | b[i + 1]) - (a[j] << 8 | a[j + 1])) <= 400;
				}
				Assert.True(A && B, $"texel {x}, {y}");
			}
			Assert.True(cast > 50000 && holes > 500, $"{cast} texels cast, {holes} in holes");
		}
		private static void SceneObjectToFloats(SceneObject o) {
			o.DetachGeometry(false);
			o.GeomVersion++;
			Assert.False(o.UsesMesh);
		}

		// ── buffers ──
		public static void Buffers() {
			using var s = Scene();
			s.SetCameraPosition(0, 1, -8); s.SetCameraAngles(0, 0);
			var mesh = RingMesh(s, 0, 1, 0, 1, 3);
			var vertices = Ring(0, 1, 0, 3, out _);
			int a = s.NewObject(), b = s.NewObject();
			s.ObjSetMesh(a, mesh); s.ObjSetMesh(b, mesh);
			s.ObjSetTransform16(b, 1, 0, 0, 3, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1);
			Draw(s);
			Assert.Equal(1, Report("meshN")); int once = Report("meshBytes");
			Assert.Equal(mesh.count * 24 + mesh.triangles * 6, once);
			Draw(s);
			Assert.Equal(0, Counter(s, "retainedBytes"));
			// moving: three buffers in turn
			for (int i = 0; i < 6; i++) { mesh.SetVertices(vertices); Draw(s); }
			Assert.Equal(mesh.count * 24 * 3 + mesh.triangles * 6, Report("meshBytes"));
			var before = Draw(s);
			s.ClearRenderCaches();
			Assert.Equal(-1, Report("meshN"));
			Assert.Equal(before, Draw(s));
			var other = RingMesh(s, 0, 1, 0, 1, 3);
			s.ObjSetMesh(a, other);
			Draw(s);
			Assert.Equal(2, Report("meshN"));
			mesh.Dispose();   // at once
			Assert.Equal((0, 1), (s._objects[b].N, Report("meshN")));
			var alone = Draw(s);
			// two prunes without a user, 120 frames apart
			s.DeleteObject(a);
			for (int i = 0; i < 260; i++) { s.Render(); }
			Assert.Equal(-1, Report("meshN"));
			Draw(s);
			// shown again
			s.ObjSetMesh(b, other); s.ObjClearTransform(b);
			Assert.Equal(alone, Draw(s));
			int Report(string name) => Regex.Match(s.GetMemoryReport(), $@"\b{name}=(\d+)") is { Success: true } m ? int.Parse(m.Groups[1].Value) : -1;
		}
	}
}
