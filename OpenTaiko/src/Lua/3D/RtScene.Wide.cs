using System;
using System.Collections.Generic;

namespace OpenTaiko {
	// trees as the GPU tracer reads them: four children a node, boxes in 8 bits
	internal static class WideTree {
		/// <summary>uints of a node: corner(3, float bits), step exponents(8 bits each) and order axis; low x, y, z and high x of the
		/// children(8 bits each); high y, z; first inner child and first item(24 bits each) with 3 bits per child on top:
		/// 0 none, 1 inner, 2 to 5 a leaf of 1 to 4 items. Inner children come first.</summary>
		internal const int NODE = 12;
		internal const int LeafItems = 4;
		internal delegate void ItemBox(int item, Span<float> box);

		private struct Kid {
			public int Node, First, Count;   // Node < 0: a part of a leaf
			public float X0, Y0, Z0, X1, Y1, Z1;
			public readonly double Area { get { double x = X1 - (double)X0, y = Y1 - (double)Y0, z = Z1 - (double)Z0; return x * y + y * z + z * x; } }
			public readonly float Low(int a) => a == 0 ? X0 : a == 1 ? Y0 : Z0;
			public readonly float High(int a) => a == 0 ? X1 : a == 1 ? Y1 : Z1;
		}

		/// <summary>Packs a tree of RtScene.Build. order: item at each place of the packed leaves. box: of an item, for leaves with
		/// more than leaf items. Returns the node count, root at 0.</summary>
		internal static int Pack(float[] nodes, int leaf, ItemBox box, ref uint[] to, int[] order, out int depth) {
			var work = new Stack<(Kid kid, int at, int level)>();
			work.Push((Real(nodes, 0), 0, 1));
			int used = 1, items = 0; depth = 0;
			Span<Kid> kids = stackalloc Kid[4];
			Span<uint> lo = stackalloc uint[3], hi = stackalloc uint[3];
			Span<float> min = stackalloc float[3], max = stackalloc float[3];
			while (work.Count > 0) {
				var (top, at, level) = work.Pop();
				depth = Math.Max(depth, level);
				int n = 1; kids[0] = top;
				while (n < 4) {
					int pick = -1; double best = -1;
					for (int i = 0; i < n; i++) if ((kids[i].Count == 0 || kids[i].Count > leaf) && kids[i].Area is var a && (a > best || pick < 0)) { best = a; pick = i; }
					if (pick < 0) break;
					Open(nodes, kids[pick], box, out var one, out var two);
					kids[pick] = one; kids[n++] = two;
				}
				int axis = 0; double wide = -1;
				for (int a = 0; a < 3; a++) {
					float l = float.MaxValue, h = float.MinValue; double c0 = double.MaxValue, c1 = double.MinValue;
					for (int i = 0; i < n; i++) {
						l = Math.Min(l, kids[i].Low(a)); h = Math.Max(h, kids[i].High(a));
						double c = kids[i].Low(a) + (double)kids[i].High(a); c0 = Math.Min(c0, c); c1 = Math.Max(c1, c);
					}
					min[a] = l; max[a] = h;
					if (c1 - c0 > wide) { wide = c1 - c0; axis = a; }
				}
				// inner ones first, then along the axis
				for (int i = 1; i < n; i++) for (int j = i; j > 0 && After(kids[j - 1], kids[j], leaf, axis); j--) (kids[j - 1], kids[j]) = (kids[j], kids[j - 1]);
				if (to.Length < (at + 1) * NODE) Array.Resize(ref to, Math.Max((at + 1) * NODE, to.Length * 2));
				uint steps = (uint)axis << 24;
				lo.Clear(); hi.Clear();
				for (int a = 0; a < 3; a++) {
					double step = Math.Max(Math.Max((max[a] - (double)min[a]) / 254, Math.Max(Math.Abs(min[a]), Math.Abs(max[a])) * (1.0 / (1 << 20))), 1e-30);
					int e = Math.ILogB(step); if (Math.ScaleB(1, e) < step) e++;
					double q = Math.ScaleB(1, e);
					float corner = (float)(min[a] - q * 0.5); if (corner > min[a] - q * 0.5) corner = MathF.BitDecrement(corner);
					to[at * NODE + a] = BitConverter.SingleToUInt32Bits(corner);
					steps |= (uint)Math.Clamp(e + 127, 1, 254) << a * 8;
					for (int i = 0; i < n; i++) {   // a quarter step of room for rounding on the GPU
						lo[a] |= (uint)Math.Clamp(Math.Floor((kids[i].Low(a) - (double)corner) / q - 0.25), 0, 255) << i * 8;
						hi[a] |= (uint)Math.Clamp(Math.Ceiling((kids[i].High(a) - (double)corner) / q + 0.25), 0, 255) << i * 8;
					}
				}
				uint codes = 0; int first = items, child = used;
				for (int i = 0; i < n; i++) {
					ref var k = ref kids[i];
					if (k.Count == 0 || k.Count > leaf) { codes |= 1u << i * 3; work.Push((k, used++, level + 1)); continue; }
					codes |= (uint)(k.Count + 1) << i * 3;
					for (int j = 0; j < k.Count; j++) order[items++] = k.First + j;
				}
				var o = to.AsSpan(at * NODE, NODE);
				o[3] = steps; o[4] = lo[0]; o[5] = lo[1]; o[6] = lo[2]; o[7] = hi[0]; o[8] = hi[1]; o[9] = hi[2];
				o[10] = (uint)child | (codes & 255) << 24; o[11] = (uint)first | codes >> 8 << 24;
			}
			return used;
		}
		private static bool After(in Kid a, in Kid b, int leaf, int axis) {
			bool x = a.Count > 0 && a.Count <= leaf, y = b.Count > 0 && b.Count <= leaf;
			return x != y ? x : a.Low(axis) + (double)a.High(axis) > b.Low(axis) + (double)b.High(axis);
		}
		private static Kid Real(float[] f, int node) {
			int b = node * RtScene.NODE;
			return new Kid { Node = node, First = (int)f[b + 6], Count = (int)f[b + 7], X0 = f[b], Y0 = f[b + 1], Z0 = f[b + 2], X1 = f[b + 3], Y1 = f[b + 4], Z1 = f[b + 5] };
		}
		private static void Open(float[] nodes, in Kid k, ItemBox box, out Kid one, out Kid two) {
			if (k.Count == 0) { one = Real(nodes, k.First); two = Real(nodes, k.First + 1); return; }
			int half = k.Count / 2;
			one = Part(k.First, half, box); two = Part(k.First + half, k.Count - half, box);
		}
		private static Kid Part(int first, int count, ItemBox box) {
			var k = new Kid { Node = -1, First = first, Count = count, X0 = float.MaxValue, Y0 = float.MaxValue, Z0 = float.MaxValue, X1 = float.MinValue, Y1 = float.MinValue, Z1 = float.MinValue };
			Span<float> b = stackalloc float[6];
			for (int i = first; i < first + count; i++) {
				box(i, b);
				k.X0 = Math.Min(k.X0, b[0]); k.Y0 = Math.Min(k.Y0, b[1]); k.Z0 = Math.Min(k.Z0, b[2]);
				k.X1 = Math.Max(k.X1, b[3]); k.Y1 = Math.Max(k.Y1, b[4]); k.Z1 = Math.Max(k.Z1, b[5]);
			}
			return k;
		}
		/// <summary>A node moved to other bases, for the tree at node nodeBase with items from itemBase on.</summary>
		internal static void Copy(ReadOnlySpan<uint> from, Span<uint> to, int nodeBase, int itemBase) {
			from.CopyTo(to);
			to[10] = (from[10] & 0xFF000000u) | ((from[10] & 0xFFFFFFu) + (uint)nodeBase);
			to[11] = (from[11] & 0xFF000000u) | ((from[11] & 0xFFFFFFu) + (uint)itemBase);
		}
	}

	internal sealed partial class RtScene {
		/// <summary>Floats of an item: rows world to object of an instance, or the PRM of a shape; then root node, instance or -1 - shape,
		/// alpha cut, 1 glows + 2 glass.</summary>
		internal const int ITEM = 16;
		internal float[] Items = new float[ITEM];
		/// <summary>Items without a box come first, each ray tries them one by one. The others are the leaves of WideTop.</summary>
		internal int NumItem, NumLoose;
		internal uint[] WideTop = Array.Empty<uint>(); internal int WideTopCount, WideDepth;
		/// <summary>Triangles from here on have no place on the GPU.</summary>
		internal int TriLimit = int.MaxValue;
		private float[] _wideNodes = Array.Empty<float>(), _wideBoxes = Array.Empty<float>();
		private int[] _wideOrder = Array.Empty<int>(), _wideLeaf = Array.Empty<int>(), _wideIds = Array.Empty<int>();

		/// <summary>Packs the trees that changed; WideBase is up to the caller.</summary>
		internal void PackTrees() {
			foreach (var t in _trees) {
				if (t.Packed) continue;
				if (t.WideOrder.Length < t.TriCount) t.WideOrder = new int[t.TriCount];
				t.WideCount = WideTree.Pack(t.Nodes, WideTree.LeafItems, (i, b) => TriBox(t.Tris, i, b), ref t.Wide, t.WideOrder, out t.WideDepth);
				t.Packed = true;
			}
		}

		/// <summary>The items and the tree over them. roots: node of a tree's root.</summary>
		internal void PackTop(Func<Tree, int> roots) {
			int room = NumInst + NumPrim;
			if (Items.Length < room * ITEM) Items = new float[room * ITEM + ITEM * 8];
			if (_wideBoxes.Length < room * 6) { _wideBoxes = new float[room * 6 + 48]; _wideOrder = new int[room + 8]; _wideLeaf = new int[room + 8]; _wideIds = new int[room + 8]; }
			int n = 0, at = 0;
			Span<double> box = stackalloc double[6];
			for (int i = 0; i < NumPrim; i++) {
				if (PrimBox(i, box)) {
					for (int k = 0; k < 6; k++) _wideBoxes[n * 6 + k] = k < 3 ? Down(box[k]) : Up(box[k]);
					_wideIds[n++] = -1 - i;
				} else PutItem(at++, -1 - i, 0);
			}
			NumLoose = at;
			int deep = 0;
			for (int i = 0; i < NumInst; i++) {
				var e = _live[_instOrder[i]];
				if (e.TriBase + (long)e.TriCount > TriLimit) continue;
				deep = Math.Max(deep, e.B.WideDepth);
				Array.Copy(e.Box, 0, _wideBoxes, n * 6, 6);
				_wideIds[n++] = i;
			}
			WideTopCount = 0; int top = 0;
			if (n > 0) {
				Build(_wideBoxes, n, _wideOrder, ref _wideNodes, BlasDepth, 1);
				WideTopCount = WideTree.Pack(_wideNodes, 1, (i, b) => _wideBoxes.AsSpan(_wideOrder[i] * 6, 6).CopyTo(b), ref WideTop, _wideLeaf, out top);
				for (int i = 0; i < n; i++) {
					int id = _wideIds[_wideOrder[_wideLeaf[i]]];
					PutItem(at++, id, id < 0 ? 0 : roots(_live[_instOrder[id]].B));
				}
				for (int i = 0; i < WideTopCount; i++) { var o = WideTop.AsSpan(i * WideTree.NODE, WideTree.NODE); WideTree.Copy(o.ToArray(), o, 0, NumLoose); }
			}
			NumItem = at; WideDepth = top + deep;
		}
		private void PutItem(int at, int id, int root) {
			int b = at * ITEM, from = id < 0 ? (-1 - id) * PRM : InstOff + id * INST, m = (int)Top[from + (id < 0 ? 7 : 23)];
			Array.Copy(Top, from, Items, b, 12);
			Items[b + 12] = root; Items[b + 13] = id; Items[b + 14] = id < 0 ? -1 : Top[from + 37];
			Items[b + 15] = (EmissiveMat(m) ? 1 : 0) + (GlassMat(m) ? 2 : 0);
		}

		// world box of shape i of Top; false: none (a plane, numbers that are not finite)
		private bool PrimBox(int i, Span<double> box) {
			int b = i * PRM; var f = Top; int kind = (int)f[b];
			if (kind == 1) return false;
			double x = f[b + 1], y = f[b + 2], z = f[b + 3], hx, hy, hz;
			double a = Math.Abs(f[b + 4]), c = Math.Abs(f[b + 5]), d = Math.Abs(f[b + 6]);
			if (kind == 2) {
				hx = f[b + 4]; hy = f[b + 5]; hz = f[b + 6];
				(x, hx) = ((x + hx) * 0.5, Math.Abs(hx - x) * 0.5); (y, hy) = ((y + hy) * 0.5, Math.Abs(hy - y) * 0.5); (z, hz) = ((z + hz) * 0.5, Math.Abs(hz - z) * 0.5);
			} else if (kind == 0) hx = hy = hz = a;
			else {
				int preset = (int)f[b + 8], axis = kind == 3 ? (int)f[b + 6] : 1;
				hx = hy = hz = f[b + 9];
				if (kind == 3 || preset == 2) (hx, hy, hz) = axis == 0 ? (c, a + c, a + c) : axis == 2 ? (a + c, a + c, c) : (a + c, c, a + c);
				else if (preset == 1 || preset >= ScenePrimitive.OwnShape) (hx, hy, hz) = (a, c, d);
				else if (preset == 3) (hx, hy, hz) = (c, a + c, c);
			}
			double more = kind < 3 ? 0 : 1e-3 * (1 + hx + hy + hz);   // a march ends a little in front of the surface
			hx += more; hy += more; hz += more;
			box[0] = x - hx; box[1] = y - hy; box[2] = z - hz; box[3] = x + hx; box[4] = y + hy; box[5] = z + hz;
			foreach (double v in box) if (!(Math.Abs(v) < 1e15)) return false;
			return true;
		}

		// ── shapes a ray of the CPU tracer can reach ──
		private float[] _primNodes = Array.Empty<float>(), _primBoxes = Array.Empty<float>();
		private int[] _primOrder = Array.Empty<int>(), _loosePrims = Array.Empty<int>();
		private int _numLoosePrims, _primNodeCount;
		private const int FewPrims = 6;

		private void BuildPrims() {
			_primNodeCount = 0;
			if (NumPrim <= FewPrims) return;
			if (_primOrder.Length < NumPrim) { _primOrder = new int[NumPrim]; _loosePrims = new int[NumPrim]; _primBoxes = new float[NumPrim * 6]; }
			var ids = new int[NumPrim]; int n = 0; _numLoosePrims = 0;
			Span<double> box = stackalloc double[6];
			for (int i = 0; i < NumPrim; i++) {
				if (!PrimBox(i, box)) { _loosePrims[_numLoosePrims++] = i; continue; }
				for (int k = 0; k < 6; k++) _primBoxes[n * 6 + k] = k < 3 ? Down(box[k]) : Up(box[k]);
				ids[n++] = i;
			}
			_primNodeCount = Build(_primBoxes, n, _primOrder, ref _primNodes, Stack);
			for (int i = 0; i < n; i++) _primOrder[i] = ids[_primOrder[i]];
			if (n == 0) _numLoosePrims = NumPrim;
		}

		/// <summary>Shapes whose box the ray reaches within (tmin, tmax), in the order of the scene. -1: more than list holds, or
		/// too few to look.</summary>
		internal int PrimsNear(double ox, double oy, double oz, double dx, double dy, double dz, double tmin, double tmax, Span<int> list) {
			if (_primNodeCount == 0) return -1;
			int n = 0;
			for (int i = 0; i < _numLoosePrims; i++) { if (n == list.Length) return -1; list[n++] = _loosePrims[i]; }
			double ix = SafeInv(dx), iy = SafeInv(dy), iz = SafeInv(dz);
			Span<int> st = stackalloc int[Stack + 2]; int sp = 0;
			st[sp++] = 0;
			while (sp > 0) {
				int b = st[--sp] * NODE;
				if (Slab(_primNodes, b, ox, oy, oz, ix, iy, iz, tmin, tmax) >= NoHit) continue;
				int first = (int)_primNodes[b + 6], count = (int)_primNodes[b + 7];
				if (count == 0) { st[sp++] = first + 1; st[sp++] = first; continue; }
				if (n + count > list.Length) return -1;
				for (int i = 0; i < count; i++) list[n++] = _primOrder[first + i];
			}
			list[..n].Sort();
			return n;
		}
	}
}
