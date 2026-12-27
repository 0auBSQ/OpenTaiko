using System.Collections.Generic;
using System.Numerics;

namespace OpenTaiko {
	// square tiles in a square, sides are powers of two
	internal sealed class TileAtlas {
		internal const int LEAST = 64;
		internal readonly int Size;
		private readonly List<(int X, int Y)>[] _free;   // per level, each half as wide as the one before

		internal TileAtlas(int size) {
			Size = size;
			_free = new List<(int, int)>[Level(LEAST) + 1];
			for (int i = 0; i < _free.Length; i++) _free[i] = new();
			_free[0].Add((0, 0));
		}
		private int Level(int side) => BitOperations.Log2((uint)Size) - BitOperations.Log2((uint)side);

		internal bool Take(int side, out int x, out int y) {
			x = y = 0;
			int want = Level(side), at = want;
			if (want < 0 || want >= _free.Length) return false;
			while (at >= 0 && _free[at].Count == 0) at--;
			if (at < 0) return false;
			(x, y) = _free[at][^1];
			_free[at].RemoveAt(_free[at].Count - 1);
			for (; at < want; at++) {
				int half = Size >> at + 1;
				_free[at + 1].Add((x + half, y + half)); _free[at + 1].Add((x, y + half)); _free[at + 1].Add((x + half, y));
			}
			return true;
		}
		internal void Give(int side, int x, int y) {
			int at = Level(side);
			for (; at > 0; at--) {
				int s = Size >> at, px = x & ~(2 * s - 1), py = y & ~(2 * s - 1), found = 0;
				foreach (var f in _free[at]) if ((f.X & ~(2 * s - 1)) == px && (f.Y & ~(2 * s - 1)) == py) found++;
				if (found < 3) break;
				_free[at].RemoveAll(f => (f.X & ~(2 * s - 1)) == px && (f.Y & ~(2 * s - 1)) == py);
				(x, y) = (px, py);
			}
			_free[at].Add((x, y));
		}
	}
}
