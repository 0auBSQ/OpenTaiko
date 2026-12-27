using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// KTX2 files written here: each format, level choice, ZLIB, broken ones
	public class Ktx2Tests {
		private static byte[] Level(KtxFormat f, int w, int h, int i) {
			var b = new byte[f.Size(Math.Max(1, w >> i), Math.Max(1, h >> i))];
			new Random(i + 1).NextBytes(b);
			return b;
		}

		// levels are stored smallest first
		internal static byte[] File(int vk, int w, int h, byte[][] levels, int scheme = 0, int stated = -1, int depth = 0, int layers = 0, int faces = 1) {
			var head = new byte[80 + levels.Length * 24];
			byte[] magic = [0xAB, 0x4B, 0x54, 0x58, 0x20, 0x32, 0x30, 0xBB, 0x0D, 0x0A, 0x1A, 0x0A];
			magic.CopyTo(head, 0);
			int[] fields = [vk, 1, w, h, depth, layers, faces, stated < 0 ? levels.Length : stated, scheme];
			for (int i = 0; i < fields.Length; i++) BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(12 + i * 4), fields[i]);
			var body = new MemoryStream();
			for (int i = levels.Length - 1; i >= 0; i--) {
				long at = body.Length;
				if (scheme == 3) { using var z = new ZLibStream(body, CompressionLevel.Optimal, true); z.Write(levels[i]); }
				else body.Write(levels[i]);
				BinaryPrimitives.WriteInt64LittleEndian(head.AsSpan(80 + i * 24), head.Length + at);
				BinaryPrimitives.WriteInt64LittleEndian(head.AsSpan(88 + i * 24), body.Length - at);
				BinaryPrimitives.WriteInt64LittleEndian(head.AsSpan(96 + i * 24), levels[i].Length);
			}
			return [.. head, .. body.ToArray()];
		}

		private static Ktx2 Read(byte[] file, int max = 4096) {
			var image = Ktx2.Read(new MemoryStream(file), max, out string error);
			Assert.Equal("", error);
			return image!;
		}

		[Fact]
		public void LightBlocksAreRead() {
			var px = new ushort[64];
			// a mode of the future is black
			Bc6h.Block(new byte[] { 0x13, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255 }, px);
			for (int i = 0; i < 64; i++) Assert.Equal(i % 4 == 3 ? 0x3C00 : 0, px[i]);
			// one half, both ends the largest value
			var most = new byte[16]; Array.Fill(most, (byte)255); most[0] = 0xE3;
			Bc6h.Block(most, px);
			for (int i = 0; i < 64; i++) Assert.Equal(i % 4 == 3 ? 0x3C00 : 0x7BFF, px[i]);
			// sizes that end inside a block
			Assert.Equal(5 * 3 * 4, Bc6h.Decode(new byte[32], 5, 3).Length);
			Assert.Equal(4 * 8 * 4, Bc6h.Decode(new byte[16], 4, 8).Length);
		}

		public static TheoryData<string> Names() => new(KtxFormat.All.Select(f => f.Name));

		[Theory]
		[MemberData(nameof(Names))]
		public void EveryFormatReads(string name) {
			var f = KtxFormat.All.Single(k => k.Name == name);
			var levels = Enumerable.Range(0, 5).Select(i => Level(f, 20, 12, i)).ToArray();
			var all = levels.SelectMany(b => b).ToArray();
			foreach (int scheme in new[] { 0, 3 }) {
				foreach (int vk in new[] { f.Vk, f.VkSrgb }.Where(v => v != 0)) {
					var image = Read(File(vk, 20, 12, levels, scheme));
					Assert.Equal((f, vk == f.VkSrgb, 20, 12, 5, true), (image.Format, image.Srgb, image.Width, image.Height, image.Levels, image.FullChain));
					Assert.Equal(all, image.Data);
				}
				// one level, "make the others yourself"
				var single = Read(File(f.Vk, 20, 12, levels[..1], scheme, 0));
				Assert.Equal((1, false), (single.Levels, single.FullChain));
				Assert.Equal(levels[0], single.Data);
				// large levels are left out
				var small = Read(File(f.Vk, 20, 12, levels, scheme), 10);
				Assert.Equal((10, 6, 4, true), (small.Width, small.Height, small.Levels, small.FullChain));
				Assert.Equal(levels.Skip(1).SelectMany(b => b), small.Data);
				Assert.Equal((20, 1), (Read(File(f.Vk, 20, 12, levels[..1], scheme), 10).Width, Read(File(f.Vk, 20, 12, levels, scheme), 1).Width));
			}
		}

		[Fact]
		public void SizesMatchTheCacheReader() {
			foreach (var format in Enum.GetValues<BlockFormat>().Distinct()) {
				var f = KtxFormat.All.Single(k => k.Name == format.ToString());
				Assert.Equal((uint)format, f.Gl);
				foreach (var (w, h) in new[] { (1, 1), (5, 3), (64, 128), (511, 2) }) {
					Assert.Equal(TextureBlocks.Bytes(format, w, h), f.Size(w, h));
					Assert.Equal(TextureBlocks.Chain(format, w, h), Enumerable.Range(0, Ktx2.LevelsOf(w, h)).Sum(i => f.Size(Math.Max(1, w >> i), Math.Max(1, h >> i))));
				}
			}
		}

		[Fact]
		public void BrokenFilesGiveAReason() {
			void Fails(byte[] file, string part) {
				Assert.Null(Ktx2.Read(new MemoryStream(file), 4096, out string error));
				Assert.Contains(part, error);
			}
			var f = KtxFormat.All.Single(k => k.Name == "bc7");
			byte[][] one = [Level(f, 8, 8, 0)], full = [Level(f, 8, 8, 0), Level(f, 8, 8, 1), Level(f, 8, 8, 2), Level(f, 8, 8, 3)];
			Fails([], "not a KTX2");
			Fails(new byte[200], "not a KTX2");
			Fails(File(0, 8, 8, one), "Basis");
			Fails(File(145, 8, 8, one, 1), "Basis");
			Fails(File(145, 8, 8, one, 2), "Zstandard");
			Fails(File(145, 8, 8, one, 9), "compression 9");
			Fails(File(133, 8, 8, one), "bc1 with alpha");
			Fails(File(135, 8, 8, one), "format 135");
			Fails(File(145, 8, 8, one, depth: 2), "2D");
			Fails(File(145, 8, 0, one), "2D");
			Fails(File(145, 8, 8, one, faces: 6), "6 faces");
			Fails(File(145, 8, 8, one, layers: 3), "3 layers");
			Fails(File(145, 0, 8, one), "outside");
			Fails(File(145, 1 << 20, 8, one), "outside");
			Fails(File(145, -8, 8, one), "outside");
			Fails(File(145, 8, 8, [.. full, one[0]]), "5 levels");
			Fails(File(145, 8, 8, full, stated: -5 & int.MaxValue), "levels");
			Fails(File(145, 16, 8, one), "expected 128");
			Fails(File(97, 16384, 16384, [one[0]], 3), "expected");
			Fails(File(145, 8, 8, one)[..^1], "too early");
			var lie = File(97, 16384, 16384, [one[0]], 3);   // a small file that claims two gigabytes
			BinaryPrimitives.WriteInt64LittleEndian(lie.AsSpan(96), 16384L * 16384 * 8);
			Fails(lie, "broken");
			var far = File(145, 8, 8, one);
			BinaryPrimitives.WriteInt64LittleEndian(far.AsSpan(80), -8);
			Fails(far, "too early");
			Assert.Null(Ktx2.Read(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".ktx2"), 4096, out string missing));
			Assert.NotEqual("", missing);
			// any cut and any changed byte: a picture or a reason, no throw
			foreach (int scheme in new[] { 0, 3 }) {
				var whole = File(145, 8, 8, full, scheme);
				for (int i = 0; i < whole.Length; i++) {
					Assert.Null(Ktx2.Read(new MemoryStream(whole[..i]), 4096, out string error));
					Assert.NotEqual("", error);
					foreach (byte v in new byte[] { 0, 1, 128, 255 }) {
						var copy = (byte[])whole.Clone();
						copy[i] = v;
						Assert.Equal(Ktx2.Read(new MemoryStream(copy), 4096, out error) == null, error != "");
					}
				}
			}
		}

		[Fact]
		public void ReadsFromDisk() {
			string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".ktx2");
			var f = KtxFormat.All.Single(k => k.Name == "bc5");
			var level = Level(f, 8, 8, 0);
			System.IO.File.WriteAllBytes(path, File(141, 8, 8, [level]));
			try {
				var image = Ktx2.Read(path, 4096, out string error)!;
				Assert.Equal("", error);
				Assert.True(image.Format.TwoChannel);
				Assert.Equal(level, image.Data);
			} finally { System.IO.File.Delete(path); }
		}
	}
}
