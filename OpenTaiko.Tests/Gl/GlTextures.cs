using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using FDK;
using OpenTaiko;
using Silk.NET.OpenGLES;
using Xunit;

namespace OpenTaikoTests.Gl {
	// textures from files on real GL, read back through a small shader
	internal static unsafe class GlTextures {
		private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
		private static GL Gl => Game.Gl;

		private sealed class Bench : IDisposable {
			internal readonly Lua3DScene Scene = new();
			internal readonly GpuRasterizer Gpu;
			internal readonly string Dir = Path.Combine(Path.GetTempPath(), "OpenTaiko.Tests", "tex-" + Guid.NewGuid().ToString("N"));
			internal Bench() {
				Directory.CreateDirectory(Dir);
				Scene._dir = Dir;
				Scene.SetMode("raster");
				Gpu = (GpuRasterizer)typeof(Lua3DScene).GetField("_gpuRasterizer", Any)!.GetValue(Scene)!;
				typeof(GpuRasterizer).GetField("_scene", Any)!.SetValue(Gpu, Scene);
			}
			internal string Write(string name, byte[] data) { File.WriteAllBytes(Path.Combine(Dir, name), data); return name; }
			internal string Png(string name, int w, int h, Func<int, int, SkiaSharp.SKColor> f) {
				using var bmp = new SkiaSharp.SKBitmap(w, h, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Unpremul);
				for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) bmp.SetPixel(x, y, f(x, y));
				using var png = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
				return Write(name, png.ToArray());
			}
			internal void Load(int id, string file, string options = "") {
				if (options.Length == 0) { Assert.True(Scene.LoadTexture(id, file)); return; }
				using var lua = new NLua.Lua();
				Assert.True(Scene.LoadTexture(id, file, (NLua.LuaTable)lua.DoString("return {" + options + "}")[0]));
			}
			internal TexEntry this[int id] => Scene._tex[id];
			internal uint Map(int id, bool display = false) { uint t = Gpu.MapFor(Scene, id, out bool d); Assert.Equal(display, d); Assert.NotEqual(0u, t); return t; }
			internal uint Tex(int id) { uint t = Gpu.TexFor(Scene, id); Assert.NotEqual(0u, t); return t; }
			public void Dispose() {
				Gpu.Invalidate();
				Scene.Dispose();
				Assert.Equal(GLEnum.NoError, Gl.GetError());
				try { Directory.Delete(Dir, true); } catch (IOException) { }
			}
		}

		private const string Vs = "#version 300 es\nvoid main(){ vec2 p = vec2((gl_VertexID << 1) & 2, gl_VertexID & 2); gl_Position = vec4(p * 2.0 - 1.0, 0.0, 1.0); }";

		// value is GLSL for a vec4, px the pixel. half: a float target, else rgba8
		private static float[] Draw(uint tex, int w, int h, bool half, string value) {
			if (half && !GraphicsInfo.HalfFloatTargets) throw new GlSkip("no float targets");
			uint program = ShaderHelper.CreateShaderProgramFromSource(Vs, ShaderSources.Expand(
				"#version 300 es\nprecision highp float;\nuniform sampler2D uTex; out vec4 o;\n//#curve\nvoid main(){ ivec2 px = ivec2(gl_FragCoord.xy); o = " + value + "; }"));
			uint target = Gl.GenTexture(), fbo = Gl.GenFramebuffer(), vao = Gl.GenVertexArray();
			Gl.ActiveTexture(TextureUnit.Texture0);
			Gl.BindTexture(TextureTarget.Texture2D, target);
			Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)(half ? InternalFormat.Rgba16f : InternalFormat.Rgba8), (uint)w, (uint)h, 0, PixelFormat.Rgba, half ? PixelType.HalfFloat : PixelType.UnsignedByte, null);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
			Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, target, 0);
			Assert.Equal(GLEnum.FramebufferComplete, Gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer));
			Gl.Disable(EnableCap.Blend); Gl.Disable(EnableCap.DepthTest);
			Gl.Viewport(0, 0, (uint)w, (uint)h);
			Gl.BindTexture(TextureTarget.Texture2D, tex);
			Gl.UseProgram(program);
			Gl.BindVertexArray(vao);
			Gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
			var back = new float[w * h * 4];
			if (half) fixed (float* p = back) Gl.ReadPixels(0, 0, (uint)w, (uint)h, PixelFormat.Rgba, PixelType.Float, p);
			else {
				var bytes = new byte[back.Length];
				fixed (byte* p = bytes) Gl.ReadPixels(0, 0, (uint)w, (uint)h, PixelFormat.Rgba, PixelType.UnsignedByte, p);
				for (int i = 0; i < back.Length; i++) back[i] = bytes[i];
			}
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0); Gl.BindVertexArray(0); Gl.UseProgram(0); Gl.BindTexture(TextureTarget.Texture2D, 0);
			Gl.DeleteFramebuffer(fbo); Gl.DeleteTexture(target); Gl.DeleteVertexArray(vao); Gl.DeleteProgram(program);
			Assert.Equal(GLEnum.NoError, Gl.GetError());
			return back;
		}
		private static float[] At(uint tex, string uv, int level = 0) => Draw(tex, 1, 1, false, $"textureLod(uTex, vec2({uv}), {level}.0)")[..4];
		private static void Near(float want, float got, float by, string what = "") => Assert.True(MathF.Abs(want - got) <= by, $"{what} expected {want}, got {got}");
		private static byte[] Halfs(params float[] v) => v.SelectMany(x => BitConverter.GetBytes((Half)x)).ToArray();

		public static void Grey() {
			using var b = new Bench();
			b.Load(1, b.Png("grey.png", 256, 1, (x, _) => new((byte)x, (byte)x, (byte)x)), "filter='nearest'");
			// linear light in a float target, then shown
			uint map = b.Map(1);
			Assert.NotEqual(map, b.Tex(1));
			var light = Draw(map, 256, 1, true, "texelFetch(uTex, px, 0)");
			for (int i = 1; i < 256; i++) Assert.True(light[i * 4] > light[i * 4 - 4]);
			Near(0.2140f, light[128 * 4], 0.004f);
			uint hold = Gl.GenTexture();
			Gl.BindTexture(TextureTarget.Texture2D, hold);
			var half = light.Select(v => (Half)v).ToArray();
			fixed (Half* p = half) Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)InternalFormat.Rgba16f, 256, 1, 0, PixelFormat.Rgba, PixelType.HalfFloat, p);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
			var shown = Draw(hold, 256, 1, false, "vec4(toDisplay(texelFetch(uTex, px, 0).rgb), 1.0)");
			Gl.DeleteTexture(hold);
			for (int i = 0; i < 256; i++) Assert.Equal((i, i, i), ((int)shown[i * 4], (int)shown[i * 4 + 1], (int)shown[i * 4 + 2]));
			// the plain copy as today
			var plain = Draw(b.Tex(1), 256, 1, false, "texelFetch(uTex, px, 0)");
			for (int i = 0; i < 256; i++) Assert.Equal(i, (int)plain[i * 4]);
		}

		public static void Mips() {
			using var b = new Bench();
			string file = b.Png("checker.png", 64, 64, (x, y) => (x + y) % 2 == 0 ? SkiaSharp.SKColors.White : SkiaSharp.SKColors.Black);
			b.Load(1, file);
			b.Load(2, file, "kind='data'");
			for (int level = 1; level <= 6; level++) {
				float color = Draw(b.Map(1), 1, 1, false, $"vec4(toDisplay(textureLod(uTex, vec2(.5), {level}.0).rgb), 1.0)")[0] / 255;
				Near(.735f, color, .004f, "color");
				Near(.5f, At(b.Map(2), ".5", level)[0] / 255, .004f, "data");
				Near(.5f, At(b.Tex(1), ".5", level)[0] / 255, .004f, "old");
			}
			Assert.Equal(b.Tex(2), b.Map(2));
		}

		public static void AlphaAndWrap() {
			using var b = new Bench();
			b.Load(1, b.Png("alpha.png", 256, 1, (x, _) => new(200, 100, 50, (byte)x)), "filter='nearest'");
			Assert.Equal(1, b[1].Fmt);
			foreach (uint t in new[] { b.Tex(1), b.Map(1) }) {
				var p = Draw(t, 256, 1, false, "texelFetch(uTex, px, 0)");
				for (int i = 0; i < 256; i++) Assert.Equal(i, (int)p[i * 4 + 3]);
			}
			// left red, right green
			string two = b.Png("two.png", 2, 2, (x, _) => x == 0 ? SkiaSharp.SKColors.Red : SkiaSharp.SKColors.Lime);
			void Reads(string options, float outside, float below) {
				b.Load(2, two, "filter='nearest'," + options);
				Assert.Equal(0, b[2].Fmt);
				Assert.Equal((outside, below), (At(b.Tex(2), "1.25, .5")[0], At(b.Map(2), "-.25, .5")[0]));
			}
			Reads("wrap='repeat'", 255, 0);
			Reads("wrap='clamp'", 0, 255);
			Reads("wrap='mirror'", 0, 255);
			Reads("wrap={'clamp','repeat'}", 0, 255);
			b.Scene.RegisterTexturePixels(2, new[] { 0xff0000, 0x00ff00 }, 2, 1);   // back to repeat
			Assert.Equal(255, At(b.Tex(2), "1.25, .5")[0]);
		}

		public static void Hdr() {
			using var b = new Bench();
			byte[] rgbe = [128, 64, 0, 129, 128, 128, 128, 133, 200, 3, 90, 122, 0, 0, 0, 0];
			b.Write("sky.hdr", [.. "#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y 1 +X 4\n"u8, .. rgbe]);
			b.Load(1, "sky.hdr", "filter='nearest'");
			b.Load(2, "sky.hdr", "filter='nearest', kind='data'");
			b.Load(3, "sky.hdr");
			float Value(int x, int c) => rgbe[x * 4 + 3] == 0 ? 0 : (float)(rgbe[x * 4 + c] * Math.Pow(2, rgbe[x * 4 + 3] - 136));
			var light = Draw(b.Map(1), 4, 1, true, "texelFetch(uTex, px, 0)");
			var data = Draw(b.Map(2), 4, 1, true, "texelFetch(uTex, px, 0)");
			var shown = Draw(b.Tex(1), 4, 1, true, "vec4(toLinear(texelFetch(uTex, px, 0).rgb), 1.0)");
			for (int x = 0; x < 4; x++) for (int c = 0; c < 3; c++) {
				float want = (float)(Half)Value(x, c);
				Assert.Equal(want, light[x * 4 + c]);
				Assert.Equal(want, data[x * 4 + c]);
				Near(want, shown[x * 4 + c], want * .003f + 1e-5f);
			}
			Near((Value(0, 0) + Value(1, 0) + Value(2, 0)) / 4, Draw(b.Map(3), 1, 1, true, "textureLod(uTex, vec2(.5), 2.0)")[0], .02f, "smallest mip");
			// nothing stays in memory, a CPU renderer reads the file again
			Assert.True(b[1].Half == null && b[1].Pix == null);
			b.Scene.SetMode("raster_cpu");
			Assert.Equal(new[] { 0x7fff0000 | 188 << 8, 0x7fffffff, 0x7f000000 }, new[] { b[1].Pix![0], b[1].Pix![1], b[1].Pix![3] });
			Assert.Equal(0x7fff8000, b[2].Pix![0]);
			b.Scene.SetMode("raster");
			Assert.Equal(Value(1, 0), Draw(b.Map(1), 4, 1, true, "texelFetch(uTex, px, 0)")[4]);
		}

		// one 4x4 block repeated, red 1 and the rest 0 where the format is easy to write by hand
		private static byte[] Block(string name) => name switch {
			"bc1" => [0, 0xF8, 0, 0xF8, 0, 0, 0, 0],
			"bc3" => [255, 255, 0, 0, 0, 0, 0, 0, 0, 0xF8, 0, 0xF8, 0, 0, 0, 0],
			"bc4" => [255, 255, 0, 0, 0, 0, 0, 0],
			"bc5" => [255, 255, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0],
			"rgba8" => [255, 0, 0, 255],
			"rgba16f" => Halfs(1, 0, 0, 1),
			_ => new byte[KtxFormat.All.Single(f => f.Name == name).Bytes]
		};
		private static byte[] KtxFile(KtxFormat f, bool srgb, int w, int h, int levels) => Ktx2Tests.File(srgb ? f.VkSrgb : f.Vk, w, h, Enumerable.Range(0, levels).Select(i => {
			var block = Block(f.Name);
			var data = new byte[f.Size(Math.Max(1, w >> i), Math.Max(1, h >> i))];
			for (int at = 0; at < data.Length; at += block.Length) block.CopyTo(data, at);
			return data;
		}).ToArray());

		public static void Ktx() {
			using var b = new Bench();
			var card = TextureBlocks.Probe(Gl);
			int read = 0;
			foreach (var f in KtxFormat.All) {
				bool plain = f.Block == 1, can = plain || card.Contains((BlockFormat)f.Gl);
				string file = b.Write(f.Name + ".ktx2", KtxFile(f, f.VkSrgb != 0, 16, 8, 5));
				Assert.True(can == b.Scene.LoadTexture(1, file), f.Name);
				if (!can) continue;
				read++;
				bool display = f.GlSrgb == 0 && !f.Hdr;   // block formats without an srgb twin
				uint map = b.Map(1, display), old = b.Tex(1);
				Assert.Equal(f.GlSrgb == 0 && !f.Hdr, map == old);
				Assert.Equal(f.TwoChannel, b[1].TwoChannel);
				Assert.True(b[1].Blocks == null && b[1].Pix == null);
				if (Block(f.Name).Any(v => v != 0)) foreach (uint t in new[] { map, old }) for (int level = 0; level < 5; level += 2) {
					var p = At(t, ".5", level);
					var want = f.Name switch { "bc4" => new float[] { 255, 255, 255, 255 }, "bc5" => new float[] { 255, 0, 255, 255 }, _ => new float[] { 255, 0, 0, 255 } };
					Assert.True(want.SequenceEqual(p), $"{f.Name} level {level}: {string.Join(" ", p)}");
				}
				// one level and part of the levels: still complete with a mipmap filter
				foreach (int levels in new[] { 1, 3 }) {
					b.Load(2, b.Write(f.Name + levels + ".ktx2", KtxFile(f, false, 16, 8, levels)), "kind='data'");
					Assert.Equal(At(b.Map(2), ".5"), At(b.Map(2), ".5", 4));
					if (Block(f.Name)[0] == 255) Assert.Equal(255, At(b.Map(2), ".5", 4)[0]);
				}
			}
			Assert.True(read >= 9, $"only {read} formats");
			// 24 x 8 at 16 would start at 12 x 4, 20 x 12 at 16 at 10 x 6: the larger level stays
			var bc = KtxFormat.All.First(f => f.Block == 4 && card.Contains((BlockFormat)f.Gl));
			b.Load(3, b.Write("a.ktx2", KtxFile(bc, false, 24, 8, 5)), "maxSize=16, kind='data'");
			Assert.Equal((12, 4), (b[3].W, b[3].H)); b.Map(3);
			b.Load(3, b.Write("b.ktx2", KtxFile(bc, false, 20, 12, 5)), "maxSize=16, kind='data'");
			Assert.Equal((20, 12), (b[3].W, b[3].H)); b.Map(3);
			// CPU renderers: plain formats read, blocks grey
			b.Load(4, "rgba8.ktx2"); b.Load(5, "rgba16f.ktx2");
			b.Map(4); b.Map(5);
			b.Scene.SetMode("raster_cpu");
			Assert.Equal((0x7fff0000, 0x7fff0000, 0x808080), (b[4].Pix![0], b[5].Pix![0], b[3].Pix![0]));
		}

		// light in blocks: every mode as the card reads it, shown as a colour elsewhere
		public static void Bc6() {
			if (!TextureBlocks.Probe(Gl).Contains(BlockFormat.bc6h)) throw new GlSkip("no bc6h");
			using var b = new Bench();
			var f = KtxFormat.All.Single(k => k.Name == "bc6h");
			var random = new Random(5);
			int[] modes = [0, 1, 2, 6, 10, 14, 18, 22, 26, 30, 3, 7, 11, 15];
			const int Across = 64;
			var data = new byte[f.Size(Across * 4, modes.Length * 4)];
			random.NextBytes(data);
			for (int m = 0; m < modes.Length; m++) for (int x = 0; x < Across; x++) {
				int keep = modes[m] < 2 ? 2 : 5; ref byte first = ref data[(m * Across + x) * 16];
				first = (byte)(first >> keep << keep | modes[m]);
			}
			b.Load(1, b.Write("modes.ktx2", Ktx2Tests.File(f.Vk, Across * 4, modes.Length * 4, [data])), "filter='nearest', kind='data'");
			int w = b[1].W, h = b[1].H;
			var card = Draw(b.Map(1), w, h, true, "texelFetch(uTex, px, 0)");
			var own = Bc6h.Decode(data, w, h);
			var bad = new int[modes.Length];
			// one step of a half float apart
			for (int i = 0; i < own.Length; i++) if (Math.Abs(BitConverter.HalfToInt16Bits((Half)card[i]) - own[i]) > 1) bad[i / 4 / w / 4]++;
			Assert.True(bad.All(n => n == 0), "values off per mode: " + string.Join(" ", bad.Select((n, m) => $"{modes[m]}:{n}")));

			// one grey: 429 of 10 bits is a light of .2505, 137 of 255 when shown
			var block = new byte[16];
			void Put(int at, int bits, int value) { for (int i = 0; i < bits; i++) if ((value >> i & 1) != 0) block[(at + i) / 8] |= (byte)(1 << (at + i) % 8); }
			Put(0, 5, 3);
			for (int i = 0; i < 6; i++) Put(5 + i * 10, 10, 429);
			string grey = b.Write("grey.ktx2", Ktx2Tests.File(f.Vk, 8, 8, [[.. block, .. block, .. block, .. block], block, block, block]));
			b.Load(2, grey);
			Near(.2505f, Draw(b.Map(2), 1, 1, true, "textureLod(uTex, vec2(.5), 0.0)")[0], .001f, "light");
			foreach (int level in new[] { 0, 2 }) Near(137, At(b.Tex(2), ".5", level)[0], 1, $"shown, level {level}");
			Near(.537f, b[2].AvR, .005f, "average");
			b.Load(3, grey, "kind='data'");
			Near(64, At(b.Tex(3), ".5")[0], 1, "data");
			b.Scene.SetMode("raster_cpu");
			Assert.InRange(b[2].Pix![0] & 255, 136, 138);
		}

		public static void Pool() {
			using var b = new Bench();
			b.Scene.SetUploadOptions(false, true, 0);
			string file = b.Png("mid.png", 32, 32, (_, _) => new(128, 128, 128));
			b.Load(1, file, "filter='linear'");
			uint map = b.Map(1);
			b.Scene.UnregisterTexture(1);
			b.Load(2, file, "filter='linear'");
			Assert.NotEqual(map, b.Tex(2));
			Assert.Equal(128, At(b.Tex(2), ".5")[0]);
			Assert.Equal(map, b.Map(2));   // the right one is used again
			Near(55, At(b.Map(2), ".5")[0], 1);
			uint plain = b.Tex(2);
			b.Scene.UnregisterTexture(2);
			b.Load(3, file, "filter='linear'");
			Assert.Equal(plain, b.Tex(3));
			// a float copy never becomes an 8 bit one in place
			b.Write("dot.hdr", [.. "#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y 1 +X 1\n"u8, 128, 128, 128, 129]);
			b.Load(4, "dot.hdr"); b.Tex(4); b.Map(4);
			b.Scene.RegisterTexturePixels(4, new[] { 0x204060 }, 1, 1);
			Assert.Equal(new float[] { 32, 64, 96, 255 }, At(b.Tex(4), ".5"));
			Near(4, At(b.Map(4), ".5")[0], 1);
		}

		public static void Copies() {
			using var b = new Bench();
			var size = b.Gpu.TextureTotals();
			b.Load(1, b.Png("two.png", 64, 64, (x, _) => new((byte)(x * 4), 0, 0, (byte)(x < 32 ? 255 : 90))), "filter='nearest'");
			b.Map(1);
			Assert.Equal(b.Map(1), b.Gpu.AlphaFor(b.Scene, 1));
			Assert.Equal((size.bytes + 16384, size.count + 1), b.Gpu.TextureTotals());
			b[1].ReleaseUploaded();   // as SetGpuOnlyPixels does later
			var p = Draw(b.Tex(1), 64, 1, false, "texelFetch(uTex, px, 0)");
			Assert.Equal(new float[] { 200, 0, 0, 90 }, p[(50 * 4)..(51 * 4)]);
			// both counted, one row
			Assert.Equal((size.bytes + 32768, size.count + 2), b.Gpu.TextureTotals());
			var row = Assert.Single(b.Gpu.UploadedImages());
			Assert.Equal((1, 32768L, 0L), (row.id, row.bytes, row.mips));
			// a new picture reaches both, dropping frees both
			uint a = b.Tex(1), m = b.Map(1);
			b.Scene.RegisterTexturePixels(1, Enumerable.Repeat(0x102030, 4096).ToArray(), 64, 64);
			Assert.Equal((a, m), (b.Tex(1), b.Map(1)));
			Assert.Equal(16, At(b.Tex(1), ".5")[0]);
			b.Scene.UnregisterTexture(1);
			Assert.False(Gl.IsTexture(a) || Gl.IsTexture(m));
			Assert.Equal(size, b.Gpu.TextureTotals());
			// pixels gone and the file too: one copy serves both
			b.Scene.RegisterTexturePixels(2, new int[4096], 64, 64);
			uint only = b.Map(2);
			b[2].ReleaseUploaded();
			Assert.Equal(only, b.Tex(2));
			// a broken file after loading: no throw, no picture
			b.Write("gone.hdr", [.. "#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y 1 +X 1\n"u8, 128, 128, 128, 129]);
			b.Load(3, "gone.hdr");
			uint first = b.Map(3);
			File.Delete(Path.Combine(b.Dir, "gone.hdr"));
			Assert.Equal((0u, 0u), (b.Gpu.TexFor(b.Scene, 3), b.Gpu.TexFor(b.Scene, 3)));
			Assert.Equal(first, b.Map(3));
			b.Scene.SetMode("raster_cpu");
			Assert.False(b.Scene.TryTex(3, out _));
		}

		// cache files named and written as the released ones
		public static void Cache() {
			using var b = new Bench();
			b.Scene.SetTextureCache("texture-cache");
			var card = b.Scene._formats;
			if (!card.Contains(BlockFormat.bc3)) throw new GlSkip("no bc3");
			Directory.CreateDirectory(Path.Combine(b.Dir, "texture-cache"));
			string Store(string file, int w, int h, string kind, string format) {
				var f = KtxFormat.All.Single(k => k.Name == format);
				var block = Block(format);
				var data = new byte[TextureBlocks.Chain((BlockFormat)f.Gl, w, h)];
				for (int at = 0; at < data.Length; at += block.Length) block.CopyTo(data, at);
				string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(b.Dir, file))));
				return b.Write($"texture-cache/{hash}-{w}x{h}{kind}.{format}", [.. data, .. SHA256.HashData(data)]);
			}
			SkiaSharp.SKColor Blue(int x, int y) => SkiaSharp.SKColors.Blue;
			string blue = b.Png("blue.png", 256, 128, Blue);
			string cached = Store(blue, 256, 128, "", "bc3");
			void Is(int id, bool red) => Assert.Equal((red ? 255f : 0f, red ? 0f : 255f), (At(b.Map(id), ".5", 3)[0], At(b.Tex(id), ".5", 3)[2]));
			b.Load(1, blue); Is(1, true);
			// data has its own files
			b.Load(2, blue, "kind='data'"); Is(2, false);
			// limited size: the lower levels of the full file
			string wide = b.Png("wide.png", 512, 256, (x, y) => new(0, 0, (byte)(x < 0 ? 0 : 255)));
			Store(wide, 512, 256, "", "bc3");
			b.Load(3, wide, "maxSize=256");
			Assert.Equal((256, 128), (b[3].W, b[3].H)); Is(3, true);
			// a damaged or missing file: the picture itself
			var bytes = File.ReadAllBytes(Path.Combine(b.Dir, cached)); bytes[5] ^= 1; b.Write(cached, bytes);
			b.Load(4, blue); Is(4, false);
			b.Scene.SetTextureCache(null);
			b.Load(5, wide, "maxSize=256"); Is(5, false);
			// no alpha in bc1: not for a picture with alpha
			b.Scene.SetTextureCache("texture-cache");
			string holes = b.Png("holes.png", 128, 128, (x, _) => new(0, 0, 255, (byte)(x < 64 ? 0 : 255)));
			Store(holes, 128, 128, "", "bc1");
			b.Load(6, holes);
			Assert.Equal(0, At(b.Map(6), ".25, .5")[3]);
			// two channels
			if (!card.Contains(BlockFormat.bc5)) return;
			Store(blue, 256, 128, "-data", "bc5");
			b.Load(7, blue, "kind='data'");
			Assert.Equal(new float[] { 255, 0, 255, 255 }, At(b.Map(7), ".5", 2));
			Assert.True(b[7].TwoChannel);
		}
		private static object? Call(GpuRasterizer gpu, string name, params object[] args) => typeof(GpuRasterizer).GetMethod(name, Any)!.Invoke(gpu, args);
		private static void Frames(GpuRasterizer gpu, int n) { var f = typeof(GpuRasterizer).GetField("_frame", Any)!; f.SetValue(gpu, (int)f.GetValue(gpu)! + n); }

		// second copies and ids used again after pixels or settings changed
		public static void Reuse() {
			using var b = new Bench();
			var bad = new List<string>();
			void Want(bool ok, string what) { if (!ok) bad.Add(what); }
			SkiaSharp.SKColor Grey(int x, int y) => new(128, 128, 128);
			string grey = b.Png("grey.png", 128, 128, Grey), alpha = b.Png("alpha.png", 128, 128, (_, _) => new(128, 128, 128, 200));
			var ktx = KtxFormat.All.Single(f => f.Name == "rgba8");
			string red = b.Write("red.ktx2", KtxFile(ktx, true, 128, 128, 8));

			// the average of a KTX2 file, not of the picture before it
			b.Load(9, grey); b[9].AvR = b[9].AvG = b[9].AvB = 0;
			b.Load(9, red);
			Want((b[9].AvR, b[9].AvG, b[9].AvB) == (1f, 0f, 0f), $"average {b[9].AvR} {b[9].AvG} {b[9].AvB}");

			// loaded but not drawn yet: in the report
			using (var seen = new Lua3DScene(16, 16) { _dir = b.Dir }) {
				double Report() => double.Parse(seen.GetMemoryReport().Split(' ').Single(p => p.StartsWith("sceneTex="))[9..], System.Globalization.CultureInfo.InvariantCulture);
				double before = Report();
				Assert.True(seen.LoadTexture(1, b.Write("big.ktx2", KtxFile(ktx, true, 512, 512, 1))));
				Want(Report() - before > .9, $"report {before} to {Report()}");
			}

			// registered pixels without a file, map first, then released
			b.Scene.SetGpuOnlyPixels(1);
			b.Scene.RegisterTexturePixels(1, Enumerable.Repeat(0x808080, 512 * 512).ToArray(), 512, 512);
			b.Map(1); Frames(b.Gpu, 3); Call(b.Gpu, "ReleaseGpuOnly", b.Scene);
			Want(At(b.Tex(1), ".5")[0] == 128, $"old copy after the map: {At(b.Tex(1), ".5")[0]}");
			b.Scene.SetGpuOnlyPixels(0);

			// a color map that becomes data
			b.Load(2, grey, "filter='nearest'"); b.Map(2);
			var size = b.Gpu.TextureTotals();
			b.Load(2, grey, "filter='nearest', kind='data'"); b.Map(2);
			Want(b.Gpu.TextureTotals() == size, $"unused srgb copy: {size} to {b.Gpu.TextureTotals()}");

			// a rectangle of an earlier capture says nothing about a file
			b.Load(3, grey); b[3].SubRev = 4;
			b.Load(3, grey);
			Want(b[3].SubRev == 0, "capture rectangle kept");

			// cache switched off between the copies
			b.Scene.SetTextureCache("cache");
			if (b.Scene._formats.Contains(BlockFormat.bc3)) {
				Directory.CreateDirectory(Path.Combine(b.Dir, "cache"));
				var data = Enumerable.Repeat(Block("bc3"), TextureBlocks.Chain(BlockFormat.bc3, 128, 128) / 16).SelectMany(v => v).ToArray();
				b.Write($"cache/{Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(b.Dir, grey))))}-128x128.bc3", [.. data, .. SHA256.HashData(data)]);
				b.Load(4, grey);
				Want(At(b.Tex(4), ".5")[0] == 255, "cached copy");
				b[4].ReleaseUploaded();
				b.Scene.SetTextureCache(null);
				uint map = b.Gpu.MapFor(b.Scene, 4, out bool display);
				Want(!display && MathF.Abs(At(map, ".5")[0] - 55) <= 1, $"cache off: display {display}, {At(map, ".5")[0]}");
			}
			b.Scene.SetTextureCache(null);

			// a worker keeps alpha
			b.Scene.SetTravelStreaming(true, false);
			void Read(int id) {
				Call(b.Gpu, "RequestImage", b.Scene, id, b[id], false);
				for (int i = 0; i < 500 && b.Gpu.FinishReads(b.Scene) > 0; i++) System.Threading.Thread.Sleep(10);
			}
			b.Load(5, alpha); b[5].EvictPixels(); Read(5);
			Want(b[5].Pix != null && (byte)((b[5].Pix![0] >> 24) ^ 128) == 200, $"alpha from a worker: {b[5].Pix?[0]:X8}");
			// a picture read for a map is in use
			b.Load(6, grey); b[6].EvictPixels(); Read(6);
			b.Map(6); Frames(b.Gpu, 9); b.Gpu.FinishReads(b.Scene);
			Want(b[6].Pix != null, "pixels in use thrown away");
			// cancelled: the id got another picture meanwhile
			b.Load(7, grey); b[7].EvictPixels();
			Call(b.Gpu, "RequestImage", b.Scene, 7, b[7], false);
			b.Load(7, red); Read(7);
			Want(At(b.Tex(7), ".5")[1] == 0 && b[7].FileOnly, "late picture");
			b.Load(8, grey); b[8].EvictPixels();
			Call(b.Gpu, "RequestImage", b.Scene, 8, b[8], false);
			b.Scene.UnregisterTexture(8); b.Load(8, alpha); Read(8);
			Want(At(b.Tex(8), ".5")[3] == 200, "late picture of a removed id");

			// CPU renderers: one copy in memory
			b.Scene.SetMode("raster_cpu");
			b.Load(11, red);
			Want(b[11].Pix != null && b[11].Blocks == null, "blocks kept beside the pixels");
			b.Scene.SetMode("raster");
			Want(At(b.Map(11), ".5")[0] == 255, "back on the card");

			// sides that are not multiples of 4: refused, D3D11 cannot take them
			foreach (var f in KtxFormat.All) {
				string six = b.Write(f.Name + "6.ktx2", KtxFile(f, false, 6, 6, 3));
				Want(b.Scene.LoadTexture(12, six) == (f.Block == 1), f.Name + " 6x6");
			}
			// one level, larger than the card takes
			var most = typeof(GraphicsInfo).GetProperty("MaxTextureSize")!;
			int real = GraphicsInfo.MaxTextureSize;
			try { most.SetValue(null, 64); Want(!b.Scene.LoadTexture(13, b.Write("wide.ktx2", KtxFile(ktx, true, 128, 128, 1))), "over the card's size"); }
			finally { most.SetValue(null, real); }
			Assert.True(bad.Count == 0, string.Join(" | ", bad));
		}
	}
}
