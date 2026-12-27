using System;
using System.Threading.Tasks;

namespace OpenTaiko {
	// bc6h blocks without sign as half floats
	internal static class Bc6h {
		// per mode: bits of the first corner, bits of the steps for r, g, b, the fields in file order.
		// a field is a channel, a corner, its first bit and the count; a negative count is read from the top
		private sealed record Mode(int Bits, int R, int G, int B, bool Steps, int Corners, (int C, int E, int At, int N)[] Fields);
		private static readonly Mode?[] s_modes = new Mode?[32];

		static Bc6h() {
			void Add(int number, int bits, int r, int g, int b, bool steps, int corners, string fields) {
				string[] rows = fields.Split(' ');
				var f = new (int, int, int, int)[rows.Length];
				for (int i = 0; i < rows.Length; i++) {
					// g2:0+4 is channel, corner, first bit, count
					string s = rows[i]; int plus = s.IndexOf('+');
					int at = int.Parse(s.AsSpan(3, (plus < 0 ? s.Length : plus) - 3)), n = plus < 0 ? 1 : int.Parse(s.AsSpan(plus + 1));
					f[i] = ("rgb".IndexOf(s[0]), s[1] - '0', at, n);
				}
				s_modes[number] = new Mode(bits, r, g, b, steps, corners, f);
			}
			const string first = "r0:0+10 g0:0+10 b0:0+10 ";
			Add(0, 10, 5, 5, 5, true, 4, "g2:4 b2:4 b3:4 " + first + "r1:0+5 g3:4 g2:0+4 g1:0+5 b3:0 g3:0+4 b1:0+5 b3:1 b2:0+4 r2:0+5 b3:2 r3:0+5 b3:3");
			Add(1, 7, 6, 6, 6, true, 4, "g2:5 g3:4 g3:5 r0:0+7 b3:0 b3:1 b2:4 g0:0+7 b2:5 b3:2 g2:4 b0:0+7 b3:3 b3:5 b3:4 r1:0+6 g2:0+4 g1:0+6 g3:0+4 b1:0+6 b2:0+4 r2:0+6 r3:0+6");
			Add(2, 11, 5, 4, 4, true, 4, first + "r1:0+5 r0:10 g2:0+4 g1:0+4 g0:10 b3:0 g3:0+4 b1:0+4 b0:10 b3:1 b2:0+4 r2:0+5 b3:2 r3:0+5 b3:3");
			Add(6, 11, 4, 5, 4, true, 4, first + "r1:0+4 r0:10 g3:4 g2:0+4 g1:0+5 g0:10 g3:0+4 b1:0+4 b0:10 b3:1 b2:0+4 r2:0+4 b3:0 b3:2 r3:0+4 g2:4 b3:3");
			Add(10, 11, 4, 4, 5, true, 4, first + "r1:0+4 r0:10 b2:4 g2:0+4 g1:0+4 g0:10 b3:0 g3:0+4 b1:0+5 b0:10 b2:0+4 r2:0+4 b3:1 b3:2 r3:0+4 b3:4 b3:3");
			Add(14, 9, 5, 5, 5, true, 4, "r0:0+9 b2:4 g0:0+9 g2:4 b0:0+9 b3:4 r1:0+5 g3:4 g2:0+4 g1:0+5 b3:0 g3:0+4 b1:0+5 b3:1 b2:0+4 r2:0+5 b3:2 r3:0+5 b3:3");
			Add(18, 8, 6, 5, 5, true, 4, "r0:0+8 g3:4 b2:4 g0:0+8 b3:2 g2:4 b0:0+8 b3:3 b3:4 r1:0+6 g2:0+4 g1:0+5 b3:0 g3:0+4 b1:0+5 b3:1 b2:0+4 r2:0+6 r3:0+6");
			Add(22, 8, 5, 6, 5, true, 4, "r0:0+8 b3:0 b2:4 g0:0+8 g2:5 g2:4 b0:0+8 g3:5 b3:4 r1:0+5 g3:4 g2:0+4 g1:0+6 g3:0+4 b1:0+5 b3:1 b2:0+4 r2:0+5 b3:2 r3:0+5 b3:3");
			Add(26, 8, 5, 5, 6, true, 4, "r0:0+8 b3:1 b2:4 g0:0+8 b2:5 g2:4 b0:0+8 b3:5 b3:4 r1:0+5 g3:4 g2:0+4 g1:0+5 b3:0 g3:0+4 b1:0+6 b2:0+4 r2:0+5 b3:2 r3:0+5 b3:3");
			Add(30, 6, 6, 6, 6, false, 4, "r0:0+6 g3:4 b3:0 b3:1 b2:4 g0:0+6 g2:5 b2:5 b3:2 g2:4 b0:0+6 g3:5 b3:3 b3:5 b3:4 r1:0+6 g2:0+4 g1:0+6 g3:0+4 b1:0+6 b2:0+4 r2:0+6 r3:0+6");
			Add(3, 10, 10, 10, 10, false, 2, first + "r1:0+10 g1:0+10 b1:0+10");
			Add(7, 11, 9, 9, 9, true, 2, first + "r1:0+9 r0:10 g1:0+9 g0:10 b1:0+9 b0:10");
			Add(11, 12, 8, 8, 8, true, 2, first + "r1:0+8 r0:10+-2 g1:0+8 g0:10+-2 b1:0+8 b0:10+-2");
			Add(15, 16, 4, 4, 4, true, 2, first + "r1:0+4 r0:10+-6 g1:0+4 g0:10+-6 b1:0+4 b0:10+-6");
		}

		// second half of a split block, one bit per texel
		private static readonly ushort[] s_splits = {
			0xCCCC, 0x8888, 0xEEEE, 0xECC8, 0xC880, 0xFEEC, 0xFEC8, 0xEC80, 0xC800, 0xFFEC, 0xFE80, 0xE800, 0xFFE8, 0xFF00, 0xFFF0, 0xF000,
			0xF710, 0x008E, 0x7100, 0x08CE, 0x008C, 0x7310, 0x3100, 0x8CCE, 0x088C, 0x3110, 0x6666, 0x366C, 0x17E8, 0x0FF0, 0x718E, 0x399C,
		};
		// texel of the second half whose index is one bit shorter
		private static readonly byte[] s_short = { 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 2, 8, 2, 2, 8, 8, 15, 2, 8, 2, 2, 8, 8, 2, 2 };
		private static readonly byte[] s_eighths = { 0, 9, 18, 27, 37, 46, 55, 64 }, s_sixteenths = { 0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64 };
		private const ushort ONE = 0x3C00;

		/// <summary>The largest level as rgba half floats.</summary>
		internal static ushort[] Decode(ReadOnlySpan<byte> data, int w, int h) {
			int across = (w + 3) / 4, down = (h + 3) / 4;
			var blocks = data[..Math.Min(data.Length, across * down * 16)].ToArray();
			var px = new ushort[w * h * 4];
			Parallel.For(0, down, by => {
				Span<ushort> block = stackalloc ushort[64];
				for (int bx = 0; bx < across; bx++) {
					int at = (by * across + bx) * 16;
					if (at + 16 > blocks.Length) return;
					Block(blocks.AsSpan(at, 16), block);
					for (int y = 0; y < 4 && by * 4 + y < h; y++) {
						int n = Math.Min(4, w - bx * 4);
						block.Slice(y * 16, n * 4).CopyTo(px.AsSpan(((by * 4 + y) * w + bx * 4) * 4));
					}
				}
			});
			return px;
		}

		internal static void Block(ReadOnlySpan<byte> data, Span<ushort> px) {
			ulong low = BitConverter.ToUInt64(data), high = BitConverter.ToUInt64(data[8..]);
			int place = 0;
			int Next(int n) {
				int v = 0;
				for (int i = 0; i < n; i++, place++) v |= (int)((place < 64 ? low >> place : high >> (place - 64)) & 1) << i;
				return v;
			}
			int number = Next(2);
			if (number > 1) number |= Next(3) << 2;
			if (s_modes[number] is not { } m) {   // reserved: black
				for (int i = 0; i < 16; i++) { px[i * 4] = px[i * 4 + 1] = px[i * 4 + 2] = 0; px[i * 4 + 3] = ONE; }
				return;
			}
			Span<int> e = stackalloc int[12];   // corner * 3 + channel
			e.Clear();
			foreach (var (c, corner, from, n) in m.Fields) {
				if (n > 0) e[corner * 3 + c] |= Next(n) << from;
				else for (int i = -n - 1; i >= 0; i--) e[corner * 3 + c] |= Next(1) << (from + i);
			}
			int split = m.Corners == 4 ? Next(5) : 0, mask = m.Corners == 4 ? s_splits[split] : 0, most = (1 << m.Bits) - 1;
			for (int c = 0; c < 3; c++) {
				int bits = c == 0 ? m.R : c == 1 ? m.G : m.B;
				for (int k = 1; m.Steps && k < m.Corners; k++) e[k * 3 + c] = e[c] + (e[k * 3 + c] << (32 - bits) >> (32 - bits)) & most;
				for (int k = 0; k < m.Corners; k++) {
					int v = e[k * 3 + c];
					e[k * 3 + c] = m.Bits >= 15 || v == 0 ? v : v == most ? 0xFFFF : ((v << 16) + 0x8000) >> m.Bits;
				}
			}
			var weights = m.Corners == 4 ? s_eighths : s_sixteenths; int size = m.Corners == 4 ? 3 : 4;
			for (int i = 0; i < 16; i++) {
				int half = mask >> i & 1;
				bool shorter = i == 0 || m.Corners == 4 && half == 1 && i == s_short[split];
				int w = weights[Next(shorter ? size - 1 : size)];
				for (int c = 0; c < 3; c++) px[i * 4 + c] = (ushort)((e[half * 6 + c] * (64 - w) + e[half * 6 + 3 + c] * w + 32 >> 6) * 31 >> 6);
				px[i * 4 + 3] = ONE;
			}
		}
	}
}
