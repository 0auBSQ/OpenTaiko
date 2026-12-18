using System;
using System.Buffers.Binary;

namespace OpenTaiko {
	// lossless upload runs for offscreen images, no file reads on first draw
	internal sealed class PendingImage {
		private readonly byte[] _data;
		internal readonly bool Opaque;
		internal int Bytes => _data.Length;

		private PendingImage(byte[] data, bool opaque) { _data = data; Opaque = opaque; }

		internal static PendingImage? Pack(int[] pixels, bool sprite, long limit = 0) {
			bool opaque = !sprite && !Array.Exists(pixels, p => p < 0);
			int stride = opaque ? 3 : 4;
			int Write(Span<byte> output) {
				int pos = 0;
				for (int i = 0; i < pixels.Length;) {
					int start = i++;
					while (i < pixels.Length && pixels[i] == pixels[start]) i++;
					bool repeat = i - start >= 4;
					if (!repeat) {
						while (i < pixels.Length && !(i + 3 < pixels.Length && pixels[i] == pixels[i + 1]
							&& pixels[i] == pixels[i + 2] && pixels[i] == pixels[i + 3])) i++;
					}
					int count = repeat ? 1 : i - start;
					if (!output.IsEmpty) {
						BinaryPrimitives.WriteInt32LittleEndian(output.Slice(pos), repeat ? start - i : i - start);
						for (int j = 0, at = pos + 4; j < count; j++, at += stride) {
							int p = pixels[start + j];
							output[at] = (byte)(p >> 16);
							output[at + 1] = (byte)(p >> 8);
							output[at + 2] = (byte)p;
							if (!opaque) output[at + 3] = sprite ? (byte)(p >> 24) : p < 0 ? (byte)0 : (byte)255;
						}
					}
					pos += 4 + count * stride;
				}
				return pos;
			}
			int bytes = Write(default);
			if (bytes >= pixels.Length * 4 || (limit > 0 && bytes > limit)) return null;
			var data = new byte[bytes];
			Write(data);
			return new PendingImage(data, opaque) { _sprite = sprite };
		}

		private bool _sprite;
		internal void Expand(Span<byte> rgba) {
			int stride = Opaque ? 3 : 4;
			for (int pos = 0; pos < _data.Length;) {
				int n = BinaryPrimitives.ReadInt32LittleEndian(_data.AsSpan(pos));
				pos += 4;
				int size = Math.Abs(n) * 4;
				if (n < 0) {
					var p = _data.AsSpan(pos, stride);
					uint color = (uint)(p[0] | (p[1] << 8) | (p[2] << 16) | ((Opaque ? 255 : p[3]) << 24));
					if (!BitConverter.IsLittleEndian) color = BinaryPrimitives.ReverseEndianness(color);
					System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(rgba[..size]).Fill(color);
					pos += stride;
				} else if (!Opaque) {
					_data.AsSpan(pos, size).CopyTo(rgba);
					pos += size;
				} else {
					for (int i = 0; i < size; i += 4) {
						rgba[i] = _data[pos++]; rgba[i + 1] = _data[pos++]; rgba[i + 2] = _data[pos++]; rgba[i + 3] = 255;
					}
				}
				rgba = rgba[size..];
			}
		}

		internal int[] Pixels(int count) {
			var result = new int[count];
			var bytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes(result.AsSpan());
			Expand(bytes);
			for (int i = 0, j = 0; i < count; i++, j += 4)
				result[i] = (bytes[j] << 16) | (bytes[j + 1] << 8) | bytes[j + 2]
					| (_sprite ? bytes[j + 3] << 24 : bytes[j + 3] == 0 ? int.MinValue : 0);
			return result;
		}
	}
}
