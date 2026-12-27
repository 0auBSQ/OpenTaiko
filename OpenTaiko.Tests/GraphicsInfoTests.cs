using System;
using System.IO;
using System.Linq;
using System.Reflection;
using FDK;
using Xunit;

namespace OpenTaikoTests {
	// GL-free pieces of the graphics detection and the shader cache
	public class GraphicsInfoTests {
		private static object Call(Type type, string name, params object[] args)
			=> type.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!.Invoke(null, args)!;

		[Theory]
		[InlineData("OpenGL ES 3.1.0 (ANGLE 2.1.22176 git hash: ae3af8ee0c58)", 3, 1)]
		[InlineData("OpenGL ES 3.0.0 (ANGLE 2.1.22176 git hash: ae3af8ee0c58)", 3, 0)]
		[InlineData("OpenGL ES 3.2 v1.r32p1-01eac0.abc", 3, 2)]
		[InlineData("OpenGL ES 3.2 Mesa 23.2.1", 3, 2)]
		[InlineData("OpenGL ES 2.0", 2, 0)]
		[InlineData("OpenGL ES 3.10", 3, 10)]
		[InlineData("4.6.0 NVIDIA 551.86", 0, 0)]
		[InlineData("OpenGL ES ", 0, 0)]
		[InlineData("OpenGL ES 3", 0, 0)]
		[InlineData("OpenGL ES x.y", 0, 0)]
		[InlineData("", 0, 0)]
		public void VersionIsRead(string text, int major, int minor) => Assert.Equal((major, minor), ((int, int))Call(typeof(GraphicsInfo), "ParseVersion", text));

		[Theory]
		[InlineData("ANGLE (Intel, Intel(R) Iris(R) Xe Graphics (0x000046A6) Direct3D11 vs_5_0 ps_5_0, D3D11-32.0.101.7026)", "d3d11")]
		[InlineData("ANGLE (Intel, Intel(R) Iris(R) Xe Graphics, OpenGL 4.5.0 - Build 32.0.101.7026)", "gl")]
		[InlineData("ANGLE (Intel, Vulkan 1.4.323 (Intel(R) Iris(R) Xe Graphics (0x000046A6)), Intel Corporation-101.101.)", "vulkan")]
		[InlineData("ANGLE (Apple, ANGLE Metal Renderer: Apple M2, Version 14.4)", "metal")]
		[InlineData("ANGLE (Broadcom, V3D 4.2, OpenGL ES 3.1 Mesa 23.2.1)", "gles")]
		[InlineData("Adreno (TM) 740", "")]
		[InlineData("", "")]
		public void BackendIsRead(string renderer, string backend) => Assert.Equal(backend, Call(typeof(GraphicsInfo), "BackendOf", renderer));

		[Fact]
		public void TrimDropsOldFilesThenTheOldestAboveTheLimit() {
			string folder = Path.Combine(Path.GetTempPath(), "OpenTaiko.Tests", "trim-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(folder);
			try {
				void Add(string name, int bytes, double daysAgo) {
					string path = Path.Combine(folder, name);
					File.WriteAllBytes(path, new byte[bytes]);
					File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-daysAgo));
				}
				string Left() => string.Join(" ", Directory.GetFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
				Add("a.bin", 100, 0); Add("b.bin", 100, 1); Add("c.bin", 100, 2); Add("d.bin", 100, 90);
				Add("new.tmp", 10, 0); Add("old.tmp", 10, 1); Add("other.txt", 10, 400);
				var oldest = DateTime.UtcNow.AddDays(-60);
				Call(typeof(ShaderCache), "Trim", folder, 1000L, oldest);
				Assert.Equal("a.bin b.bin c.bin new.tmp other.txt", Left());
				Call(typeof(ShaderCache), "Trim", folder, 200L, oldest);
				Assert.Equal("a.bin b.bin new.tmp other.txt", Left());
				Call(typeof(ShaderCache), "Trim", folder, 99L, oldest);
				Assert.Equal("new.tmp other.txt", Left());
			} finally { Directory.Delete(folder, true); }
			Call(typeof(ShaderCache), "Trim", folder, 1L, DateTime.UtcNow);   // no such folder
		}

		[Fact]
		public void TrimGoesOnAfterALockedFile() {
			if (!OperatingSystem.IsWindows()) return;
			string folder = Directory.CreateTempSubdirectory("trim-").FullName, held = Path.Combine(folder, "held.bin");
			try {
				foreach (var (name, days) in new[] { ("held.bin", 90), ("older.bin", 99), ("old.tmp", 1) }) {
					File.WriteAllBytes(Path.Combine(folder, name), new byte[10]);
					File.SetLastWriteTimeUtc(Path.Combine(folder, name), DateTime.UtcNow.AddDays(-days));
				}
				File.SetAttributes(held, FileAttributes.ReadOnly);
				Call(typeof(ShaderCache), "Trim", folder, 1000L, DateTime.UtcNow.AddDays(-60));
				Assert.Equal(held, Assert.Single(Directory.GetFiles(folder)));
			} finally { File.SetAttributes(held, FileAttributes.Normal); Directory.Delete(folder, true); }
		}

		[Fact]
		public void CacheIsOffUntilItIsOpened() {
			Assert.False(ShaderCache.Enabled);
			ShaderCache.Open(Path.GetTempPath());   // no GL context, so no program binaries
			Assert.False(ShaderCache.Enabled);
		}
	}
}
