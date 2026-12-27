using System;
using System.IO;
using System.Linq;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// SetTextureMemory without a graphics context
	public class TextureMemoryTests {
		[Theory]
		[InlineData(1024, 1024, 1024, 1024, false, 0)]
		[InlineData(1024, 1024, 512, 512, false, 1)]
		[InlineData(1024, 1024, 300, 300, false, 1)]
		[InlineData(1024, 1024, 100, 1000, false, 3)]   // seen from the side: the usual filter blurs
		[InlineData(1024, 1024, 100, 1000, true, 0)]
		[InlineData(1024, 512, 5000, 5000, false, 0)]
		public void LevelsBySize(int w, int h, double u, double v, bool aniso, int skip) => Assert.Equal(skip, GpuRasterizer.SkipFor(w, h, u, v, aniso));

		[Fact]
		public void BlocksKeepSidesOfFour() {
			Assert.Equal(4, StreamPicture.SkipTo(1024, 1024, 64, true));
			Assert.Equal(1, StreamPicture.SkipTo(24, 8, 4, true));   // 12 x 4, then 6 x 2
			Assert.Equal(2, StreamPicture.SkipTo(24, 8, 6, false));
			Assert.Equal(2, StreamPicture.SkipTo(1024, 1024, 64, false, 3));   // three levels in the file
			Assert.Equal(1, StreamPicture.SkipTo(4096, 2, 64, false));   // never less than one texel
		}

		[Fact]
		public void SmallerPicturesKeepTheirAverage() {
			var px = Enumerable.Range(0, 128 * 128).Select(i => (i + i / 128) % 2 == 0 ? 0xFFFFFF : 0).ToArray();
			var numbers = StreamPicture.Of(px, 128, 128, 0, 1, false);
			Assert.Equal((64, 64, 1, 64 * 64 * 4), (numbers.W, numbers.H, numbers.Skip, numbers.Data.Length));
			Assert.InRange(numbers.Data[0], 127, 128);
			Assert.InRange(StreamPicture.Of(px, 128, 128, 0, 1, true).Data[0], 187, 188);   // half the light
			Assert.Equal(255, numbers.Data[3]);
			var small = StreamPicture.SmallOf(px, 128, 128, 0);
			Assert.Equal((64, 64), (small.W, small.H));
			Assert.InRange(small.Data[40], 127, 128);
		}

		[Fact]
		public void LimitsAreChecked() {
			using var s = new Lua3DScene();
			foreach (object bad in new object[] { 0L, 5L, -1L, 1e9, "much", true, double.NaN }) Assert.Throws<ArgumentException>(() => s.SetTextureMemory(bad));
			s.SetTextureMemory(256L); Assert.Equal(256L << 20, s._texLimit);
			s.SetTextureMemory(64.5); Assert.Equal((long)(64.5 * 1048576), s._texLimit);
			s.SetTextureMemory("auto"); Assert.InRange(s._texLimit, 128L << 20, 1024L << 20);
			s.SetTextureMemory(null); Assert.Equal(0, s._texLimit);
			Assert.True(Lua3DScene.AutoTextures("low") < Lua3DScene.AutoTextures("high"));
		}

		[Fact]
		public void ReportNamesTheFile() {
			string dir = Path.Combine(Path.GetTempPath(), "texmem-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(dir);
			try {
				using var bmp = new SkiaSharp.SKBitmap(200, 100);
				using (var png = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100)) File.WriteAllBytes(Path.Combine(dir, "wall.png"), png.ToArray());
				using var s = new Lua3DScene() { _dir = dir };
				Assert.True(s.LoadTexture(4, "wall.png"));
				s.RegisterTexturePixels(5, new int[300 * 300], 300, 300);
				s.RegisterTexturePixels(6, new int[4], 2, 2);
				var lines = s.GetTextureReport(2).Split('\n', StringSplitOptions.RemoveEmptyEntries);
				Assert.Equal(new[] { "tex 5 300x300 0.3 0.0 generated", "tex 4 200x100 0.1 0.0 wall.png" }, lines);
			} finally { Directory.Delete(dir, true); }
		}
	}
}
