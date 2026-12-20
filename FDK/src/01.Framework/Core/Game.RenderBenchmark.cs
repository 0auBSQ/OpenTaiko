using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Silk.NET.Maths;
using Silk.NET.OpenGLES;

namespace FDK;

public abstract partial class Game {
	private unsafe void RunRenderBenchmark() {
		int width = BenchmarkOption("WIDTH", 640, 64, 4096);
		int height = BenchmarkOption("HEIGHT", 360, 64, 4096);
		int frames = BenchmarkOption("FRAMES", 120, 10, 10000);
		int draws = BenchmarkOption("DRAWS", 400, 1, 20000);
		int warmup = BenchmarkOption("WARMUP", 100, 1, 10000);
		uint framebuffer = Gl.GenFramebuffer();
		uint target = Gl.GenTexture();
		var textures = new CTexture[4];
		try {
			Gl.BindTexture(TextureTarget.Texture2D, target);
			Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)InternalFormat.Rgba8, (uint)width, (uint)height, 0, PixelFormat.Rgba, PixelType.UnsignedByte, (void*)0);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, framebuffer);
			Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, target, 0);
			if (Gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer) != GLEnum.FramebufferComplete)
				throw new InvalidOperationException("Render benchmark framebuffer is incomplete.");
			Gl.Viewport(0, 0, (uint)width, (uint)height);
			GameWindowSize.Width = width;
			GameWindowSize.Height = height;
			Camera = Matrix4X4<float>.Identity;
			dbTimeMs = 42;
			Gl.ClearColor(0.1f, 0.2f, 0.3f, 1);
			for (int index = 0; index < textures.Length; index++) {
				byte[] pixels = new byte[32 * 32 * 4];
				for (int pixel = 0; pixel < 32 * 32; pixel++) {
					pixels[pixel * 4] = (byte)((pixel * 13 + index * 71) % 256);
					pixels[pixel * 4 + 1] = (byte)((pixel * 7 + index * 53) % 256);
					pixels[pixel * 4 + 2] = (byte)((pixel * 3 + index * 29) % 256);
					pixels[pixel * 4 + 3] = (byte)(100 + pixel % 156);
				}
				textures[index] = new CTexture();
				textures[index].UpdatePixelBuffer(pixels, 32, 32);
			}
			byte[] clearPixels = new byte[width * height * 4];
			Gl.Clear(ClearBufferMask.ColorBufferBit);
			fixed (byte* pixels = clearPixels)
				Gl.ReadPixels(0, 0, (uint)width, (uint)height, PixelFormat.Rgba, PixelType.UnsignedByte, pixels);
			string[] scenarios = ["static", "mixed", "rotated", "noise", "song_objects", "song_rotated", "camera_changes", "gradient", "cropped_flipped", "scaled"];
			foreach (string scenario in scenarios) {
				foreach (CTexture texture in textures) {
					if (scenario == "gradient") texture.SetGradientMap(textures[3].Pointer, 0.7f);
					else texture.ClearGradientMap();
				}
				var submit = new double[frames];
				var complete = new double[frames];
				long allocBefore = 0;
				int gc0 = 0, gc1 = 0, gc2 = 0;
				for (int frame = -warmup; frame < frames; frame++) {
					if (frame == 0) {
						allocBefore = GC.GetAllocatedBytesForCurrentThread();
						gc0 = GC.CollectionCount(0); gc1 = GC.CollectionCount(1); gc2 = GC.CollectionCount(2);
					}
					long start = Stopwatch.GetTimestamp();
					Gl.Clear(ClearBufferMask.ColorBufferBit);
					for (int draw = 0; draw < draws; draw++) {
						CTexture texture = textures[scenario == "static" ? 0 : draw % textures.Length];
						texture.bUseNoiseEffect = scenario == "noise" || (scenario == "mixed" && draw % 11 == 0);
						texture.fZAxisCenterRotate = scenario is "rotated" or "song_rotated" ? (draw % 8) * 0.1f : 0;
						texture.blendType = scenario == "mixed" ? (BlendType)(draw % 5) : BlendType.Normal;
						float scale = scenario == "scaled" ? (draw % 5 - 2) * 0.5f : 1f;
						texture.vcScaleRatio = new Vector3D<float>(scale, scenario == "scaled" ? 1f - scale : 1f, 1f);
						if (scenario == "camera_changes") Camera = Matrix4X4.CreateTranslation((draw % 3) * 0.01f, 0f, 0f);
						int x = draw * 37 % (width - 32), y = draw * 19 % (height - 32);
						if (scenario is "song_objects" or "song_rotated") texture.t2DDrawSongObj(x, y, 1, 1);
						else if (scenario == "cropped_flipped") texture.t2DDraw(x, y, 1f, new RectangleF(4, 4, 24, 24), flipX: draw % 2 == 0, flipY: draw % 3 == 0, rollMode: draw % 5 == 0);
						else texture.t2DDraw(x, y, 1f, new RectangleF(0, 0, 32, 32));
					}
					long submitted = Stopwatch.GetTimestamp();
					Gl.Finish();
					long finished = Stopwatch.GetTimestamp();
					if (frame >= 0) {
						submit[frame] = Stopwatch.GetElapsedTime(start, submitted).TotalMilliseconds;
						complete[frame] = Stopwatch.GetElapsedTime(start, finished).TotalMilliseconds;
					}
				}
				long allocated = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
				gc0 = GC.CollectionCount(0) - gc0; gc1 = GC.CollectionCount(1) - gc1; gc2 = GC.CollectionCount(2) - gc2;
				byte[] result = new byte[width * height * 4];
				fixed (byte* pixels = result)
					Gl.ReadPixels(0, 0, (uint)width, (uint)height, PixelFormat.Rgba, PixelType.UnsignedByte, pixels);
				if (result.AsSpan().SequenceEqual(clearPixels)) throw new InvalidOperationException($"Render benchmark produced a blank image: {scenario}.");
				double[] sortedSubmit = (double[])submit.Clone(), sortedComplete = (double[])complete.Clone();
				Array.Sort(sortedSubmit);
				Array.Sort(sortedComplete);
				Console.WriteLine("[renderbench] " + JsonSerializer.Serialize(new {
					scenario, width, height, warmup, frames, draws, allocatedBytes = allocated, gc0, gc1, gc2,
					submitP50Ms = Percentile(sortedSubmit, 0.50), submitP95Ms = Percentile(sortedSubmit, 0.95), submitP99Ms = Percentile(sortedSubmit, 0.99),
					completeP50Ms = Percentile(sortedComplete, 0.50), completeP95Ms = Percentile(sortedComplete, 0.95), completeP99Ms = Percentile(sortedComplete, 0.99), completeMaxMs = sortedComplete[^1],
					over8ms = complete.Count(ms => ms > 1000.0 / 120), over16ms = complete.Count(ms => ms > 1000.0 / 60), over33ms = complete.Count(ms => ms > 1000.0 / 30),
					submitSamplesMs = submit, completeSamplesMs = complete,
					sha256 = Convert.ToHexString(SHA256.HashData(result))
				}));
				Camera = Matrix4X4<float>.Identity;
			}
		} finally {
			foreach (CTexture? texture in textures) texture?.Dispose();
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
			Gl.DeleteFramebuffer(framebuffer);
			Gl.DeleteTexture(target);
		}
	}

	private static double Percentile(double[] sorted, double fraction) => sorted[(int)Math.Ceiling(fraction * sorted.Length) - 1];

	private static int BenchmarkOption(string name, int fallback, int minimum, int maximum) {
		string? value = Environment.GetEnvironmentVariable("OPENTAIKO_RENDER_" + name);
		if (value == null) return fallback;
		if (!int.TryParse(value, out int result) || result < minimum || result > maximum)
			throw new ArgumentException($"OPENTAIKO_RENDER_{name} must be between {minimum} and {maximum}.");
		return result;
	}
}