using System;
using System.IO;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// paths a stage gives: inside its folder, or anywhere for models and textures
	public class StageFilesTests {
		private static readonly string s_dir = Path.Combine(Path.GetTempPath(), "stages", "one");

		[Theory]
		[InlineData("look/noise.glsl", "look/noise.glsl")]
		[InlineData("./a.glsl", "a.glsl")]
		[InlineData("look/../a.glsl", "a.glsl")]
		[InlineData("../one/a.glsl", "a.glsl")]
		[InlineData("..a.glsl", "..a.glsl")]
		public void InsideTheFolder(string path, string file) {
			string want = Path.GetFullPath(Path.Combine(s_dir, file));
			Assert.Equal(want, StageFiles.Full(s_dir, path));
			Assert.Equal(want, StageFiles.Full(s_dir + Path.DirectorySeparatorChar, path));
			Assert.Equal(want, StageFiles.Full(s_dir, want));
		}

		[Theory]
		[InlineData("../two/a.glsl")]
		[InlineData("../one.glsl")]
		[InlineData("../onemore/a.glsl")]
		[InlineData("look/../../a.glsl")]
		[InlineData("..")]
		[InlineData(".")]
		[InlineData("")]
		[InlineData(" ")]
		[InlineData(null)]
		[InlineData("a\0b")]
		[InlineData("/etc/a.glsl")]
		public void OutsideIsAnError(string path) {
			var e = Assert.Throws<ArgumentException>(() => StageFiles.Full(s_dir, path));
			Assert.Contains($"\"{path}\"", e.Message);
		}

		[Fact]
		public void WindowsPathsOutsideAreErrorsToo() {
			if (!OperatingSystem.IsWindows()) return;
			Assert.Equal(Path.Combine(s_dir, "look", "a.glsl"), StageFiles.Full(s_dir, "look\\a.glsl"));
			foreach (string path in new[] { "..\\two\\a.glsl", "look\\..\\..\\a.glsl", "\\a.glsl", "Q:a.glsl", "Q:\\a.glsl", "\\\\host\\share\\a.glsl", "\\\\?\\C:\\a.glsl" })
				Assert.Throws<ArgumentException>(() => StageFiles.Full(s_dir, path));
		}

		[Fact]
		public void ModelsMayLeaveTheFolder() {
			Assert.Equal(Path.Combine(s_dir, "../../shared/a.glb"), StageFiles.Any(s_dir, "../../shared/a.glb"));
			string rooted = Path.Combine(Path.GetTempPath(), "a.glb");
			Assert.Equal(rooted, StageFiles.Any(s_dir, rooted));
		}
	}
}
