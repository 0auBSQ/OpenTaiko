using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace OpenTaiko {
	// one picture format of a KTX2 file. Gl: internal format, GlSrgb 0: linear only. Block 1: plain pixels
	internal sealed record KtxFormat(string Name, uint Gl, uint GlSrgb, int Vk, int VkSrgb, int Block, int Bytes) {
		internal bool Hdr => Name is "bc6h" or "rgba16f";
		internal bool TwoChannel => Name is "bc5" or "eac2";

		internal static readonly KtxFormat[] All = [
			new("bc1", 0x83F0, 0x8C4C, 131, 132, 4, 8),
			new("bc3", 0x83F3, 0x8C4F, 137, 138, 4, 16),
			new("bc4", 0x8DBB, 0, 139, 0, 4, 8),
			new("bc5", 0x8DBD, 0, 141, 0, 4, 16),
			new("bc6h", 0x8E8F, 0, 143, 0, 4, 16),
			new("bc7", 0x8E8C, 0x8E8D, 145, 146, 4, 16),
			new("etc2", 0x9274, 0x9275, 147, 148, 4, 8),
			new("etc2a", 0x9278, 0x9279, 151, 152, 4, 16),
			new("eac1", 0x9270, 0, 153, 0, 4, 8),
			new("eac2", 0x9272, 0, 155, 0, 4, 16),
			new("astc", 0x93B0, 0x93D0, 157, 158, 4, 16),
			new("rgba8", 0x8058, 0x8C43, 37, 43, 1, 4),
			new("rgba16f", 0x881A, 0, 97, 0, 1, 8),
		];

		internal long Size(int w, int h) => (long)((w + Block - 1) / Block) * ((h + Block - 1) / Block) * Bytes;
	}

	/// <summary>2D picture of a KTX2 file, still packed for the GPU.</summary>
	internal sealed class Ktx2 {
		internal KtxFormat Format { get; private init; } = KtxFormat.All[0];
		internal bool Srgb { get; private init; }          // as the file says
		internal int Width { get; private init; }
		internal int Height { get; private init; }
		internal int Levels { get; private init; }
		internal byte[] Data { get; private init; } = [];   // levels one after another, largest first
		internal bool FullChain => Levels == LevelsOf(Width, Height);

		private const int LIMIT = 16384;
		private static readonly byte[] s_magic = [0xAB, 0x4B, 0x54, 0x58, 0x20, 0x32, 0x30, 0xBB, 0x0D, 0x0A, 0x1A, 0x0A];

		internal static int LevelsOf(int w, int h) => System.Numerics.BitOperations.Log2((uint)Math.Max(w, h)) + 1;
		internal static bool Is(ReadOnlySpan<byte> file) => file.StartsWith(s_magic);

		/// <summary>null and a reason when the file cannot be read. Levels over maxSize are left out while smaller ones exist.</summary>
		internal static Ktx2? Read(string path, int maxSize, out string error) {
			try { using var file = File.OpenRead(path); return Read(file, maxSize, out error); }
			catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) {
				error = e.Message;
				return null;
			}
		}

		internal static Ktx2? Read(Stream file, int maxSize, out string error) {
			error = "";
			try { return Load(file, maxSize); }
			catch (EndOfStreamException) { error = "KTX2 file ends too early"; }
			catch (Exception e) when (e is InvalidDataException or IOException) { error = e.Message; }
			return null;
		}

		private static Ktx2 Load(Stream file, int maxSize) {
			var head = new byte[80];
			if (file.ReadAtLeast(head, 12, false) < 12 || !Is(head)) throw new InvalidDataException("not a KTX2 file");
			if (file.Length < 80) throw new EndOfStreamException();
			uint U(int at) => BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(at));
			uint vk = U(12), w = U(20), h = U(24), depth = U(28), layers = U(32), faces = U(36), levels = U(40), scheme = U(44);
			if (scheme == 1 || vk == 0) throw new InvalidDataException("KTX2 without a GPU format (Basis) is not supported");
			if (scheme == 2) throw new InvalidDataException("KTX2 with Zstandard compression is not supported, only none or ZLIB");
			if (scheme is not (0 or 3)) throw new InvalidDataException($"KTX2 compression {scheme} is not supported, only none or ZLIB");
			var format = KtxFormat.All.FirstOrDefault(f => f.Vk == vk || (f.VkSrgb != 0 && f.VkSrgb == vk));
			if (vk is 133 or 134) throw new InvalidDataException("KTX2 bc1 with alpha is not supported, use bc3 or bc7");
			if (format == null)
				throw new InvalidDataException($"KTX2 format {vk} is not supported, only {string.Join(", ", KtxFormat.All.Select(f => f.Name))}");
			if (depth != 0 || h == 0) throw new InvalidDataException("KTX2 file is not a 2D picture");
			if (faces != 1) throw new InvalidDataException($"KTX2 with {faces} faces is not supported, only 1");
			if (layers > 1) throw new InvalidDataException($"KTX2 with {layers} layers is not supported, only 1");
			if (w is 0 or > LIMIT || h > LIMIT) throw new InvalidDataException($"KTX2 size {w}x{h} is outside 1 to {LIMIT}");
			int count = (int)Math.Min(Math.Max(levels, 1), 32);
			if (count > LevelsOf((int)w, (int)h)) throw new InvalidDataException($"KTX2 with {levels} levels at {w}x{h}");

			var index = new byte[count * 24];
			file.Position = 80;
			file.ReadExactly(index);
			int first = 0;
			while (first < count - 1 && Math.Max(w >> first, h >> first) > maxSize) first++;
			long total = 0;
			for (int i = first; i < count; i++) {
				ulong at = Entry(index, i, 0), length = Entry(index, i, 8), plain = Entry(index, i, 16);
				long size = format.Size(Side(w, i), Side(h, i));
				if (plain != (ulong)size || (scheme == 0 && length != plain)) throw new InvalidDataException($"KTX2 level {i} has {plain} bytes, expected {size}");
				if (length > (ulong)file.Length || at > (ulong)file.Length - length) throw new EndOfStreamException();
				if (size / 1100 > (long)length) throw new InvalidDataException($"KTX2 level {i} is broken");   // over the ZLIB maximum
				total += size;
			}
			if (total > Array.MaxLength) throw new InvalidDataException($"KTX2 with {total} bytes is too large");

			var data = new byte[total];
			int to = 0;
			for (int i = first; i < count; i++) {
				int size = (int)format.Size(Side(w, i), Side(h, i));
				file.Position = (long)Entry(index, i, 0);
				if (scheme == 0) file.ReadExactly(data, to, size);
				else {
					var packed = new byte[Entry(index, i, 8)];
					file.ReadExactly(packed);
					using var zlib = new ZLibStream(new MemoryStream(packed), CompressionMode.Decompress);
					zlib.ReadExactly(data, to, size);
				}
				to += size;
			}
			return new Ktx2 { Format = format, Srgb = vk == format.VkSrgb, Width = Side(w, first), Height = Side(h, first), Levels = count - first, Data = data };
		}

		private static int Side(uint size, int level) => Math.Max(1, (int)(size >> level));
		private static ulong Entry(byte[] index, int level, int at) => BinaryPrimitives.ReadUInt64LittleEndian(index.AsSpan(level * 24 + at));
	}
}
