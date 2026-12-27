using System;
using System.Collections.Generic;

namespace OpenTaiko {
	/// <summary>Places rects on square pages. A rect stays where it is until Clear.</summary>
	internal sealed class RtPages {
		private sealed class Page { public readonly List<int> X = new(), Y = new(), W = new(); }   // the skyline: x, top and width of its parts
		private readonly List<Page> _pages = new();
		public int Size { get; private set; }
		public int Count => _pages.Count;

		public void Clear(int size, int pages) {
			Size = size; _pages.Clear();
			for (int i = 0; i < pages; i++) { var p = new Page(); p.X.Add(0); p.Y.Add(0); p.W.Add(size); _pages.Add(p); }
		}

		/// <summary>Room for a rect on the first page that has some, as low as it goes there.</summary>
		public bool Place(int w, int h, out int page, out int x, out int y) {
			for (page = 0; page < _pages.Count; page++) if (Put(_pages[page], w, h, out x, out y)) return true;
			page = x = y = 0;
			return false;
		}

		private bool Put(Page p, int w, int h, out int x, out int y) {
			x = 0; y = int.MaxValue; int at = -1;
			for (int s = 0; s < p.X.Count && p.X[s] + w <= Size; s++) {
				int top = 0;
				for (int k = s, span = 0; span < w; k++) { top = Math.Max(top, p.Y[k]); span += p.W[k]; }
				if (top < y) { y = top; x = p.X[s]; at = s; }
			}
			if (at < 0 || y + h > Size) { x = y = 0; return false; }
			int end = x + w;
			p.X.Insert(at, x); p.Y.Insert(at, y + h); p.W.Insert(at, w);
			for (int j = at + 1; j < p.X.Count && p.X[j] < end;) {   // the parts under it
				int last = p.X[j] + p.W[j];
				if (last <= end) { p.X.RemoveAt(j); p.Y.RemoveAt(j); p.W.RemoveAt(j); }
				else { p.W[j] = last - end; p.X[j] = end; }
			}
			for (int k = p.X.Count - 1; k > 0; k--)
				if (p.Y[k] == p.Y[k - 1]) { p.W[k - 1] += p.W[k]; p.X.RemoveAt(k); p.Y.RemoveAt(k); p.W.RemoveAt(k); }
			return true;
		}
	}
}
