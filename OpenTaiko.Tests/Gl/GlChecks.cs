using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using FDK;
using Silk.NET.OpenGLES;
using Xunit;

namespace OpenTaikoTests.Gl {
	// checks run in the child process of GlRun
	internal static class GlChecks {
		private const string Vs = "#version 300 es\nvoid main(){ gl_Position = vec4(0.); }";
		private const string Fs = "#version 300 es\nprecision highp float; uniform float uKey; out vec4 o; void main(){ o = vec4(uKey); }";
		private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

		private static void NoError() => Assert.Equal(GLEnum.NoError, Game.Gl.GetError());
		private static uint Wait(PendingProgram p) {
			var end = DateTime.UtcNow.AddSeconds(60);
			while (!p.Ready) { Assert.True(DateTime.UtcNow < end, "the program never became ready"); Thread.Sleep(1); }
			return p.Finish();
		}
		private static void Usable(uint program) {
			Assert.True(Game.Gl.IsProgram(program));
			Game.Gl.UseProgram(program);
			Assert.True(Game.Gl.GetUniformLocation(program, "uKey") >= 0);
			Game.Gl.UseProgram(0);
			NoError();
			Game.Gl.DeleteProgram(program);
		}

		// ── shaders ──
		private static string Join(List<string> errors) => $"{errors.Count} shaders failed:\n" + string.Join("\n", errors);

		private static void Build(IEnumerable<(string Name, Func<PendingProgram> Begin)> list) {
			var errors = new List<string>();
			// a few at a time, the driver compiles them side by side
			foreach (var group in list.Chunk(8)) {
				var pending = group.Select(p => (p.Name, Program: p.Begin())).ToList();
				foreach (var (name, program) in pending) {
					try { Game.Gl.DeleteProgram(program.Finish()); } catch (Exception e) { errors.Add($"{name}: {e.Message}"); }
				}
			}
			if (errors.Count > 0) Assert.Fail(Join(errors));
			NoError();
		}
		public static void RasterShaders() => Build(GlShaders.Raster().Select(p => (p.Name, (Func<PendingProgram>)(() => ShaderHelper.BeginProgram(p.Vertex, p.Fragment)))));

		// all compiled, few linked: linking takes minutes on Direct3D
		public static void TracerShaders(string backend) {
			if (!GraphicsInfo.Compute) throw new GlSkip("no compute shaders");
			var all = GlShaders.Tracer().ToList();
			var errors = new List<string>();
			foreach (var (name, source) in all) {
				try { Game.Gl.DeleteShader(ShaderHelper.CreateShader(source, ShaderType.ComputeShader)); } catch (Exception e) { errors.Add($"{name}: {e.Message}"); }
			}
			if (errors.Count > 0) Assert.Fail(Join(errors));
			var link = new List<(string Name, string Source)> { all.MinBy(s => s.Source.Length) };
			link.AddRange(GlShaders.Volume());
			if (backend is "gl" or "vulkan") link.Add(all.MaxBy(s => s.Source.Length));
			Build(link.Select(p => (p.Name, (Func<PendingProgram>)(() => ShaderHelper.BeginComputeProgram(p.Source)))));
		}

		public static void LiteralShaders() {
			var errors = new List<string>(); int count = 0;
			foreach (var assembly in new[] { typeof(OpenTaiko.OpenTaiko).Assembly, typeof(Game).Assembly }) foreach (string s in GlShaders.Literals(assembly)) {
				count++;
				if (s.Contains("local_size_x")) {
					if (GraphicsInfo.Compute) try { Game.Gl.DeleteShader(ShaderHelper.CreateShader(s, ShaderType.ComputeShader)); } catch (Exception e) { errors.Add(e.Message + "\n" + s); }
					continue;
				}
				var type = s.Contains("gl_Position") ? ShaderType.VertexShader : ShaderType.FragmentShader;
				try { Game.Gl.DeleteShader(ShaderHelper.CreateShader(s, type)); } catch (Exception e) { errors.Add(e.Message + "\n" + s); }
			}
			Assert.True(count >= 10, $"only {count} shader texts found");
			if (errors.Count > 0) Assert.Fail(Join(errors));
		}

		// ── programs in the making ──
		public static void PendingFinishes() {
			var p = ShaderHelper.BeginProgram(Vs, Fs);
			Assert.False(p.FromCache);
			Usable(Wait(p));
			Assert.Throws<InvalidOperationException>(() => p.Finish());
			p.Dispose();
			if (GraphicsInfo.Compute) Game.Gl.DeleteProgram(Wait(ShaderHelper.BeginComputeProgram("#version 310 es\nlayout(local_size_x=1) in; layout(std430,binding=0) buffer B { float v[]; }; void main(){ v[0] = 1.; }")));
			NoError();
		}

		public static void PendingErrors() {
			string Error(string vs, string fs) {
				var p = ShaderHelper.BeginProgram(vs, fs);
				string text = Assert.ThrowsAny<Exception>(() => { Wait(p); }).Message;
				Assert.Throws<InvalidOperationException>(() => p.Finish());
				return text;
			}
			string vertex = Error("#version 300 es\nvoid main(){ gl_Position = brokenVertex; }", Fs);
			Assert.StartsWith("VertexShader failed to compile:", vertex); Assert.Contains("brokenVertex", vertex);
			string fragment = Error(Vs, "#version 300 es\nprecision highp float; out vec4 o; void main(){ o = brokenFragment; }");
			Assert.StartsWith("FragmentShader failed to compile:", fragment); Assert.Contains("brokenFragment", fragment);
			string link = Error(Vs, "#version 300 es\nprecision highp float; in vec2 vMissing; out vec4 o; void main(){ o = vMissing.xyxy; }");
			Assert.StartsWith("Program failed to link:", link); Assert.Contains("vMissing", link);
			NoError();
			Usable(Wait(ShaderHelper.BeginProgram(Vs, Fs)));
		}

		public static void PendingDispose() {
			var slow = GlShaders.Raster().First(p => p.Name.Contains("ROOM_SOLIDS"));
			for (int i = 0; i < 4; i++) {
				// another text each time, so the driver has work to do
				var p = ShaderHelper.BeginProgram(slow.Vertex, slow.Fragment + $"\n// {i}\n");
				uint id = (uint)typeof(PendingProgram).GetField("_program", Any)!.GetValue(p)!;
				Assert.True(Game.Gl.IsProgram(id));
				p.Dispose(); p.Dispose();
				Assert.False(Game.Gl.IsProgram(id));
				Assert.Throws<InvalidOperationException>(() => p.Finish());
				NoError();
			}
			Usable(Wait(ShaderHelper.BeginProgram(Vs, Fs)));
		}

		// ── programs on disk ──
		private static string NewFolder() => Path.Combine(Path.GetTempPath(), "OpenTaiko.Tests", "cache-" + Guid.NewGuid().ToString("N"));
		private static string[] Files(string folder) => Directory.GetFiles(folder, "*.bin");
		private static void WithCache(Action<string> body) {
			if (!GraphicsInfo.ProgramBinary) throw new GlSkip("the driver gives no program binaries");
			string folder = NewFolder();
			try {
				ShaderCache.Open(folder);
				Assert.True(ShaderCache.Enabled);
				body(folder);
			} finally {
				ShaderCache.Close();
				try { Directory.Delete(folder, true); } catch (IOException) { }
			}
		}
		// build once and wait for its file
		private static string Stored(string folder, string fragment) {
			var before = Files(folder);
			var p = ShaderHelper.BeginProgram(Vs, fragment);
			Assert.False(p.FromCache);
			Usable(Wait(p));
			var end = DateTime.UtcNow.AddSeconds(30);
			string[] added;
			while ((added = Files(folder).Except(before).ToArray()).Length == 0) { Assert.True(DateTime.UtcNow < end, "no file was written"); Thread.Sleep(5); }
			return Free(Assert.Single(added));
		}
		// a new file may still be held for a moment
		private static string Free(string file) {
			for (var end = DateTime.UtcNow.AddSeconds(30); ; Thread.Sleep(5))
				try { using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) return file; }
				catch (IOException) when (DateTime.UtcNow < end) { }
		}
		private static void Expect(int hits, int misses, Action body) {
			int h = ShaderCache.Hits, m = ShaderCache.Misses;
			body();
			Assert.Equal((hits, misses), (ShaderCache.Hits - h, ShaderCache.Misses - m));
		}
		private static void Load(string fragment, bool fromCache) {
			var p = ShaderHelper.BeginProgram(Vs, fragment);
			Assert.Equal(fromCache, p.FromCache);
			if (fromCache) Assert.True(p.Ready);
			Usable(Wait(p));
		}

		public static void CacheHitAndMiss() => WithCache(folder => {
			string file = "";
			Expect(0, 1, () => file = Stored(folder, Fs));
			File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-5));
			Expect(1, 0, () => Load(Fs, true));
			Assert.True(File.GetLastWriteTimeUtc(file) > DateTime.UtcNow.AddHours(-1), "a hit renews the date");
			Expect(1, 0, () => Load(Fs, true));
			Assert.Single(Files(folder));
			ShaderCache.Close();
			Expect(0, 0, () => Load(Fs, false));
		});

		public static void CacheOtherKey() => WithCache(folder => {
			string first = Stored(folder, Fs);
			Expect(0, 1, () => Assert.NotEqual(first, Stored(folder, Fs + "\n")));
			var renderer = typeof(GraphicsInfo).GetProperty("Renderer")!; object was = renderer.GetValue(null)!;
			try {
				// another card, same text
				renderer.SetValue(null, was + " other");
				Expect(0, 1, () => Stored(folder, Fs));
			} finally { renderer.SetValue(null, was); }
			Assert.Equal(3, Files(folder).Length);
			Expect(1, 0, () => Load(Fs, true));
		});

		public static void CacheDamagedFile() => WithCache(folder => {
			void Damage(Func<byte[], byte[]> change) {
				string file = Files(folder) is { Length: > 0 } have ? have[0] : Stored(folder, Fs);
				File.WriteAllBytes(file, change(File.ReadAllBytes(file)));
				Expect(0, 1, () => {
					var p = ShaderHelper.BeginProgram(Vs, Fs);
					Assert.False(p.FromCache);
					Assert.False(File.Exists(file), "the damaged file stays");
					Usable(Wait(p));
				});
				var end = DateTime.UtcNow.AddSeconds(30);
				while (Files(folder).Length == 0) { Assert.True(DateTime.UtcNow < end, "no new file"); Thread.Sleep(5); }
				Free(Files(folder)[0]);
				Expect(1, 0, () => Load(Fs, true));
			}
			Damage(d => { d[^1] ^= 0xFF; return d; });
			Damage(d => d[..20]);
			Damage(_ => Array.Empty<byte>());
			// right checksum, wrong content
			Damage(d => {
				for (int i = 40; i < d.Length; i++) d[i] = (byte)(i * 7);
				System.Security.Cryptography.SHA256.HashData(d.AsSpan(40)).CopyTo(d, 8);
				return d;
			});
		});

		public static void CacheFolderNotWritable() {
			if (!GraphicsInfo.ProgramBinary) throw new GlSkip("the driver gives no program binaries");
			// a file is in the way of the folder
			string file = NewFolder();
			Directory.CreateDirectory(Path.GetDirectoryName(file)!);
			File.WriteAllText(file, "");
			try {
				ShaderCache.Open(file);
				Assert.False(ShaderCache.Enabled);
				Expect(0, 0, () => Load(Fs, false));
			} finally { ShaderCache.Close(); File.Delete(file); }
			// the folder is gone when the program is stored
			string gone = NewFolder();
			ShaderCache.Open(gone);
			try {
				Thread.Sleep(200);
				Directory.Delete(gone, true);
				Expect(0, 2, () => { Load(Fs, false); Thread.Sleep(200); Load(Fs, false); });
				Assert.False(Directory.Exists(gone));
			} finally { ShaderCache.Close(); }
		}

		public static void Detected(string backend, int minor) {
			Assert.Equal(backend == "warp" ? "d3d11" : backend, GraphicsInfo.Backend);
			Assert.Equal((3, minor), (GraphicsInfo.Major, GraphicsInfo.Minor));
			Assert.Equal(minor >= 1, GraphicsInfo.Compute);
			Assert.True(GraphicsInfo.TextureUnits >= 16 && GraphicsInfo.MaxTextureSize >= 2048 && GraphicsInfo.MaxSamples >= 4 && GraphicsInfo.MaxAnisotropy >= 1);
			Assert.True(GraphicsInfo.AtLeast(3, 0));
			Assert.False(GraphicsInfo.AtLeast(3, minor + 1));
			Assert.False(GraphicsInfo.Has("GL_none"));
		}
	}
}
