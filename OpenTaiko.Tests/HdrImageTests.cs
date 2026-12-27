using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// .hdr files written here: packed and flat lines, header fields, broken ones
	public class HdrImageTests {
		private static byte[] File(string size, IEnumerable<byte> body, string head = "#?RADIANCE\n# note\nFORMAT=32-bit_rle_rgbe\n") =>
			[.. Encoding.ASCII.GetBytes(head + "\n" + size + "\n"), .. body];

		private static byte[] Pixels(int w, int h, int seed) {
			var random = new Random(seed);
			var p = new byte[w * h * 4];
			for (int i = 0; i < p.Length; i += 4) {
				if (i > 0 && random.Next(3) > 0) { p.AsSpan(i - 4, 4).CopyTo(p.AsSpan(i)); continue; }
				p[i] = (byte)random.Next(256); p[i + 1] = (byte)random.Next(2, 256); p[i + 2] = (byte)random.Next(256);
				p[i + 3] = (byte)(random.Next(12) == 0 ? 0 : random.Next(105, 150));
			}
			return p;
		}

		// one line in the packed form, channel by channel
		private static List<byte> Packed(ReadOnlySpan<byte> line) {
			int w = line.Length / 4;
			var o = new List<byte> { 2, 2, (byte)(w >> 8), (byte)w };
			for (int c = 0; c < 4; c++)
				for (int x = 0; x < w;) {
					int n = 1;
					while (x + n < w && n < 127 && line[(x + n) * 4 + c] == line[x * 4 + c]) n++;
					if (n > 2) { o.Add((byte)(128 + n)); o.Add(line[x * 4 + c]); x += n; continue; }
					n = Math.Min(Math.Min(5, w - x), 128);
					o.Add((byte)n);
					for (int i = 0; i < n; i++) o.Add(line[(x + i) * 4 + c]);
					x += n;
				}
			return o;
		}

		// repeats as 1 1 1 n, two of them for long runs
		private static List<byte> Repeats(ReadOnlySpan<byte> line) {
			var o = new List<byte>();
			for (int x = 0; x < line.Length;) {
				int n = 1;
				while (x + n * 4 < line.Length && line.Slice(x + n * 4, 4).SequenceEqual(line.Slice(x, 4))) n++;
				o.AddRange(line.Slice(x, 4));
				x += n * 4; n--;
				if (n > 0) o.AddRange([1, 1, 1, (byte)n]);
				if (n > 255) o.AddRange([1, 1, 1, (byte)(n >> 8)]);
			}
			return o;
		}

		private static double Value(byte m, byte e) => e == 0 ? 0 : m * Math.Pow(2, e - 136);

		private static void Same(byte[] rgbe, HdrImage image, double exposure = 1) {
			Assert.Equal(rgbe.Length, image.Pixels.Length);
			for (int i = 0; i < rgbe.Length; i++)
				Assert.Equal(i % 4 == 3 ? 1f : (float)(Half)(float)Math.Min(Value(rgbe[i], rgbe[i | 3]) / exposure, 65504), (float)BitConverter.UInt16BitsToHalf(image.Pixels[i]));
		}

		private static HdrImage Read(byte[] file, int max = 4096) {
			var image = HdrImage.Parse(file, max, out string error);
			Assert.Equal("", error);
			return image!;
		}

		[Theory]
		[InlineData(1, 1)]
		[InlineData(7, 3)]
		[InlineData(8, 4)]
		[InlineData(300, 5)]
		[InlineData(1000, 2)]
		public void AllLineFormsGiveTheSameNumbers(int w, int h) {
			var p = Pixels(w, h, w);
			string size = $"-Y {h} +X {w}";
			var lines = Enumerable.Range(0, h).ToArray();
			var flat = Read(File(size, p));
			Assert.Equal((w, h), (flat.Width, flat.Height));
			Same(p, flat);
			Same(p, Read(File(size, lines.SelectMany(y => Repeats(p.AsSpan(y * w * 4, w * 4))))));
			if (w >= 8) Same(p, Read(File(size, lines.SelectMany(y => Packed(p.AsSpan(y * w * 4, w * 4))))));
			// bottom line first
			Same(p, Read(File($"+Y {h} +X {w}", lines.Reverse().SelectMany(y => p.Skip(y * w * 4).Take(w * 4)))));
		}

		[Fact]
		public void NumbersFollowTheExponent() {
			var image = Read(File("-Y 1 +X 5", [128, 64, 0, 129, 128, 128, 128, 132, 255, 255, 255, 255, 255, 1, 1, 0, 1, 2, 3, 1], "#?RGBE\r\nFORMAT=32-bit_rle_rgbe\r\n\r"));
			float At(int x, int c) => (float)BitConverter.UInt16BitsToHalf(image.Pixels[x * 4 + c]);
			Assert.Equal((1f, 0.5f, 0f, 1f), (At(0, 0), At(0, 1), At(0, 2), At(0, 3)));
			Assert.Equal(8f, At(1, 0));
			Assert.Equal(65504f, At(2, 1));
			Assert.Equal(0f, At(3, 0));
			Assert.Equal(0f, At(4, 2));
		}

		[Fact]
		public void ExposureIsDividedOut() {
			var p = Pixels(20, 2, 3);
			Same(p, Read(File("-Y 2 +X 20", p, "#?RADIANCE\nEXPOSURE=4\nFORMAT=32-bit_rle_rgbe\nEXPOSURE= 0.5\n")), 2);
			Same(p, Read(File("-Y 2 +X 20", p, "#?RADIANCE\nFORMAT=32-bit_rle_rgbe\nEXPOSURE=1e-30\n")), 1e-30);
		}

		[Theory]
		[InlineData("-Y")]
		[InlineData("+Y")]
		public void LargePicturesShrinkByAWholeFactor(string y) {
			// 9 x 5 to at most 4: factor 3, last line and column from fewer pixels
			var p = new byte[9 * 5 * 4];
			for (int i = 0; i < 45; i++) { p[i * 4] = (byte)(i % 9 / 3 * 32); p[i * 4 + 1] = (byte)((y == "-Y" ? i / 9 : 4 - i / 9) / 3 * 64); p[i * 4 + 2] = (byte)(i % 3 * 64); p[i * 4 + 3] = 136; }
			var image = Read(File($"{y} 5 +X 9", p), 4);
			Assert.Equal((3, 2), (image.Width, image.Height));
			for (int i = 0; i < 6; i++)
				Assert.Equal((i % 3 * 32f, i / 3 * 64f, 64f, 1f), ((float)BitConverter.UInt16BitsToHalf(image.Pixels[i * 4]), (float)BitConverter.UInt16BitsToHalf(image.Pixels[i * 4 + 1]),
					(float)BitConverter.UInt16BitsToHalf(image.Pixels[i * 4 + 2]), (float)BitConverter.UInt16BitsToHalf(image.Pixels[i * 4 + 3])));
			Assert.Equal((9, 5), (Read(File($"{y} 5 +X 9", p), 9).Width, Read(File($"{y} 5 +X 9", p), 9).Height));
		}

		[Fact]
		public void BrokenFilesGiveAReason() {
			void Fails(byte[] file, string part) {
				Assert.Null(HdrImage.Parse(file, 4096, out string error));
				Assert.Contains(part, error);
			}
			var p = Pixels(16, 2, 1);
			byte[] line = Packed(p.AsSpan(0, 64)).ToArray();
			Fails([], "not a .hdr");
			Fails(Encoding.ASCII.GetBytes("#?RADIANCE"), "header");
			Fails(Encoding.ASCII.GetBytes("#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n"), "header");
			Fails(File("-Y 2 +X 16", p, "#?RADIANCE\nFORMAT=32-bit_rle_xyze\n"), "32-bit_rle_xyze");
			Fails(File("-Y 2 +X 16", p, "#?RADIANCE\nEXPOSURE=0\n"), "exposure");
			Fails(File("+X 16 -Y 2", p), "+X 16 -Y 2");
			Fails(File("-Y 2 -X 16", p), "-X 16");
			Fails(File("-Y 0 +X 16", p), "outside");
			Fails(File("-Y 2 +X 99999", p), "outside");
			Fails(File("-Y 2 +X -5", p), "outside");
			Fails(File("-Y 2 +X 16", p[..100]), "too early");
			Fails(File("-Y 1 +X 16", line[..^1]), "too early");
			// a few bytes that claim a large picture take no memory for it
			long before = GC.GetAllocatedBytesForCurrentThread();
			Fails(File("-Y 16384 +X 16384", p), "too early");
			Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 1 << 20);
			Fails(File("-Y 1 +X 17", line), "width");
			Fails(File("-Y 1 +X 16", [2, 2, 0, 16, 0]), "broken");
			Fails(File("-Y 1 +X 16", [2, 2, 0, 16, 128 + 17, 5]), "broken");
			Fails(File("-Y 1 +X 4", [1, 1, 1, 4]), "broken");
			Fails(File("-Y 1 +X 4", [9, 9, 9, 9, 1, 1, 1, 200]), "broken");
			Fails(File("-Y 1 +X 4", [9, 9, 9, 9, 1, 1, 1, 0, 1, 1, 1, 0, 1, 1, 1, 0, 1, 1, 1, 0, 1, 1, 1, 0]), "broken");
			Assert.Null(HdrImage.Read(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".hdr"), 4096, out string missing));
			Assert.NotEqual("", missing);
			// any cut and any changed byte: a picture or a reason, no throw
			var whole = File("-Y 2 +X 16", [.. line, .. Packed(p.AsSpan(64))]);
			for (int i = 0; i < whole.Length; i++) {
				Assert.Null(HdrImage.Parse(whole[..i], 4096, out string error));
				Assert.NotEqual("", error);
				foreach (byte v in new byte[] { 0, 1, 129, 255 }) {
					var copy = (byte[])whole.Clone();
					copy[i] = v;
					Assert.Equal(HdrImage.Parse(copy, 4096, out error) == null, error != "");
				}
			}
		}

		[Fact]
		public void ReadsFromDisk() {
			string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".hdr");
			var p = Pixels(16, 2, 1);
			System.IO.File.WriteAllBytes(path, File("-Y 2 +X 16", p));
			try { Same(p, HdrImage.Read(path, 4096, out string error)!); Assert.Equal("", error); }
			finally { System.IO.File.Delete(path); }
		}
	}
}
