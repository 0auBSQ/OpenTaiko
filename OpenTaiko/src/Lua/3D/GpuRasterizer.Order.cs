using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace OpenTaiko {
	// draw order of the merged buckets
	internal sealed partial class GpuRasterizer {
		// near first; touching buckets keep their order (LEQUAL)
		// or all in exact reverse (LESS, triangles last to first)
		private struct OrderBox { public double X, Y, Z, Hx, Hy, Hz, Eps, Dist; public int Wait, Edge; }
		private const int MaxOrdered = 512;   // 500 take about 1 ms
		private const int MaxPairs = 4096;
		private OrderBox[] _orderBoxes = new OrderBox[64];
		private double[] _orderLeft = new double[64];
		private int[] _orderByX = new int[64];
		private readonly List<int> _mergeOrder = new(256);
		private readonly List<(int a, int b)> _orderPairs = new(1024);         // touching buckets, a before b in _mergeVis
		private readonly List<(int to, int next)> _orderEdges = new(1024);
		private readonly PriorityQueue<int, double> _orderReady = new();

		// Vulkan (Intel): hidden neighbour pixels change mipmap levels and normal maps
		private bool CanReorder(Lua3DScene s) {
			if (FDK.GraphicsInfo.Backend is "gl" or "d3d11") return true;
			if (_arrays.Exists(a => a.Kind.Filter >= 2)) return false;
			foreach (var (tex, _) in _mergeVis)
				if (s._tex.TryGetValue(tex, out var e) && (e.Normal >= 0 || e.Filter >= 2)) return false;
			return true;
		}

		// fills _mergeOrder; true: reversed
		private bool OrderMerged(Lua3DScene s) {
			_mergeOrder.Clear();
			int n = _mergeVis.Count;
			if (n < 2 || n > MaxOrdered || !CanReorder(s)) { for (int i = 0; i < n; i++) _mergeOrder.Add(i); return false; }
			if (_orderBoxes.Length < n) { int size = Math.Max(n, 2 * _orderBoxes.Length); _orderBoxes = new OrderBox[size]; _orderLeft = new double[size]; _orderByX = new int[size]; }
			_orderPairs.Clear(); _orderEdges.Clear();
			var box = _orderBoxes.AsSpan(0, n);
			var vis = CollectionsMarshal.AsSpan(_mergeVis);
			for (int i = 0; i < n; i++) {
				ref readonly var m = ref vis[i].mb;
				double z = Math.Max(1, _view.FarDepth(m.Cx, m.Cy, m.Cz, m.Hx, m.Hy, m.Hz));
				// depth error between equal surfaces
				double eps = (_view.Ortho ? 32 * (_far - s._near) / (1 << 24) + 1 / (64 * s._scale) : 32 * z * z / (s._near * (1 << 24)) + z / (64 * s._scale))
					+ 1e-3 + 1e-6 * (Math.Abs(m.Cx) + Math.Abs(m.Cy) + Math.Abs(m.Cz) + m.Hx + m.Hy + m.Hz);
				box[i] = new OrderBox { X = m.Cx, Y = m.Cy, Z = m.Cz, Hx = m.Hx, Hy = m.Hy, Hz = m.Hz, Eps = eps, Dist = _view.DistSq(m.Cx, m.Cy, m.Cz), Edge = -1 };
				_orderLeft[i] = m.Cx - m.Hx; _orderByX[i] = i;
			}
			Array.Sort(_orderLeft, _orderByX, 0, n);
			int nearer = 0;
			for (int k = 0; k < n; k++) {
				int i = _orderByX[k];
				ref var a = ref box[i];
				double right = a.X + a.Hx + a.Eps;
				for (int l = k + 1; l < n && _orderLeft[l] <= right; l++) {
					int j = _orderByX[l];
					ref var b = ref box[j];
					double e = Math.Min(a.Eps, b.Eps);
					if (Math.Abs(a.Z - b.Z) > a.Hz + b.Hz + e || Math.Abs(a.X - b.X) > a.Hx + b.Hx + e || Math.Abs(a.Y - b.Y) > a.Hy + b.Hy + e) continue;
					if (_orderPairs.Count >= MaxPairs) { for (int q = 0; q < n; q++) _mergeOrder.Add(q); return false; }
					_orderPairs.Add(i < j ? (i, j) : (j, i));
					nearer += (a.Dist < b.Dist) == (i < j) ? -1 : 1;
				}
			}
			// LESS needs the far plane behind everything drawn
			bool back = nearer > 0 && _far < FAR && s._farSet == 0 && (_view.Ortho || 0.02 * s._near / _far * (1 << 24) > 4);
			foreach (var (a, b) in _orderPairs) {
				int from = back ? b : a, to = back ? a : b;
				_orderEdges.Add((to, box[from].Edge));
				box[from].Edge = _orderEdges.Count - 1;
				box[to].Wait++;
			}
			_orderReady.Clear();
			for (int i = 0; i < n; i++) if (box[i].Wait == 0) _orderReady.Enqueue(i, box[i].Dist);
			while (_orderReady.TryDequeue(out int i, out _)) {
				_mergeOrder.Add(i);
				for (int e = box[i].Edge; e >= 0; e = _orderEdges[e].next) {
					int to = _orderEdges[e].to;
					if (--box[to].Wait == 0) _orderReady.Enqueue(to, box[to].Dist);
				}
			}
			return back;
		}
	}
}
