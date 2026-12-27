using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace OpenTaiko {
	// Radiance .hdr picture as RGBA half floats
	internal sealed class HdrImage {
		internal int Width { get; private init; }
		internal int Height { get; private init; }
		internal ushort[] Pixels { get; private init; } = [];   // 4 per pixel, top row first, alpha 1

		private const int LIMIT = 16384;
		private const ushort ONE = 0x3C00;

		/// <summary>null and a reason when the file cannot be read. Over maxSize the picture shrinks by a whole factor.</summary>
		internal static HdrImage? Read(string path, int maxSize, out string error) {
			try { return Parse(File.ReadAllBytes(path), maxSize, out error); }
			catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) {
				error = e.Message;
				return null;
			}
		}

		internal static HdrImage? Parse(byte[] data, int maxSize, out string error) {
			error = "";
			try { return new Reader(data).Image(Math.Max(1, maxSize)); }
			catch (InvalidDataException e) { error = e.Message; return null; }
		}

		private sealed class Reader(byte[] data) {
			private int _at;

			private byte Next() => _at < data.Length ? data[_at++] : throw new InvalidDataException(".hdr file ends too early");
			private string Line() {
				int end = Array.IndexOf(data, (byte)'\n', _at);
				if (end < 0 || end - _at > 4096) throw new InvalidDataException(".hdr header is broken");
				string line = Encoding.Latin1.GetString(data, _at, end - _at).TrimEnd('\r');
				_at = end + 1;
				return line;
			}

			internal HdrImage Image(int maxSize) {
				if (!data.AsSpan().StartsWith("#?RADIANCE"u8) && !data.AsSpan().StartsWith("#?RGBE"u8))
					throw new InvalidDataException("not a .hdr file");
				Line();
				double exposure = 1;
				for (string line = Line(); line.Length > 0; line = Line()) {
					if (line.StartsWith("FORMAT=", StringComparison.Ordinal) && line[7..].Trim() != "32-bit_rle_rgbe")
						throw new InvalidDataException($".hdr format {line[7..].Trim()} is not supported, only 32-bit_rle_rgbe");
					if (!line.StartsWith("EXPOSURE=", StringComparison.Ordinal)) continue;
					if (!double.TryParse(line.AsSpan(9), NumberStyles.Float, CultureInfo.InvariantCulture, out double k) || !(k > 0 && double.IsFinite(k)))
						throw new InvalidDataException($".hdr exposure \"{line[9..]}\" is not a number above 0");
					exposure *= k;   // several lines multiply
				}
				string size = Line();
				var part = size.Split(' ', StringSplitOptions.RemoveEmptyEntries);
				if (part.Length != 4 || part[0] is not ("-Y" or "+Y") || part[2] != "+X")
					throw new InvalidDataException($".hdr size line \"{size}\" is not supported, only -Y height +X width");
				if (!int.TryParse(part[1], NumberStyles.None, CultureInfo.InvariantCulture, out int h) || !int.TryParse(part[3], NumberStyles.None, CultureInfo.InvariantCulture, out int w)
					|| w is < 1 or > LIMIT || h is < 1 or > LIMIT)
					throw new InvalidDataException($".hdr size \"{size}\" is outside 1 to {LIMIT}");
				if ((data.Length - _at) / 4 < h) throw new InvalidDataException(".hdr file ends too early");   // a line has 4 bytes or more
				bool up = part[0] == "+Y";

				var scale = new float[256];   // 0 stays black
				for (int e = 1; e < 256; e++) scale[e] = (float)Math.Min(Math.ScaleB(1, e - 136) / exposure, float.MaxValue / 255);

				int by = (int)(((long)Math.Max(w, h) + maxSize - 1) / maxSize), tw = (w + by - 1) / by, th = (h + by - 1) / by;
				var pixels = new ushort[tw * th * 4];
				var row = new byte[w * 4];
				var sum = by > 1 ? new float[tw * 3] : [];
				for (int y = 0; y < h; y++) {
					Row(row, w);
					int target = up ? h - 1 - y : y, to = target / by * tw * 4;
					if (by == 1) {
						for (int x = 0; x < row.Length; x += 4, to += 4) {
							float k = scale[row[x + 3]];
							pixels[to] = Half(row[x] * k); pixels[to + 1] = Half(row[x + 1] * k); pixels[to + 2] = Half(row[x + 2] * k);
							pixels[to + 3] = ONE;
						}
						continue;
					}
					for (int x = 0; x < w; x++) {
						float k = scale[row[x * 4 + 3]];
						for (int c = 0; c < 3; c++) sum[x / by * 3 + c] += Math.Min(row[x * 4 + c] * k, 65504);
					}
					if (up ? target % by != 0 : target % by != by - 1 && target != h - 1) continue;
					int rows = Math.Min(by, h - target / by * by);
					for (int x = 0; x < tw; x++, to += 4) {
						float k = 1f / (rows * Math.Min(by, w - x * by));
						for (int c = 0; c < 3; c++) pixels[to + c] = Half(sum[x * 3 + c] * k);
						pixels[to + 3] = ONE;
					}
					Array.Clear(sum);
				}
				return new HdrImage { Width = tw, Height = th, Pixels = pixels };
			}

			private static ushort Half(float v) => BitConverter.HalfToUInt16Bits((System.Half)Math.Min(v, 65504));

			private void Row(byte[] row, int w) {
				if (w is >= 8 and <= 32767 && _at + 4 <= data.Length && data[_at] == 2 && data[_at + 1] == 2 && data[_at + 2] < 128) {
					if ((data[_at + 2] << 8 | data[_at + 3]) != w) throw new InvalidDataException(".hdr line has another width");
					_at += 4;
					for (int c = 0; c < 4; c++)
						for (int x = 0; x < w;) {
							int n = Next();
							bool run = n > 128;
							if (run) n -= 128;
							if (n == 0 || x + n > w) throw new InvalidDataException(".hdr line is broken");
							byte v = run ? Next() : (byte)0;
							for (; n > 0; n--, x++) row[x * 4 + c] = run ? v : Next();
						}
					return;
				}
				// flat pixels, 1 1 1 n repeats the last one
				int shift = 0;
				for (int x = 0; x < w;) {
					byte r = Next(), g = Next(), b = Next(), e = Next();
					if (r != 1 || g != 1 || b != 1) {
						row[x * 4] = r; row[x * 4 + 1] = g; row[x * 4 + 2] = b; row[x * 4 + 3] = e;
						x++; shift = 0;
						continue;
					}
					long n = shift > 24 ? long.MaxValue : (long)e << shift;
					if (x == 0 || n > w - x) throw new InvalidDataException(".hdr line is broken");
					for (; n > 0; n--, x++) row.AsSpan(x * 4 - 4, 4).CopyTo(row.AsSpan(x * 4));
					shift += 8;
				}
			}
		}
	}
}
