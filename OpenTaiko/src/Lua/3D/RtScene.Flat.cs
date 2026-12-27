using System;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace OpenTaiko {
	// one tree over the triangles of every object in the world, for bakes
	internal sealed partial class RtScene {
		private const int HOLES = 1, GLASS = 2, LAMPS = 4;   // LAMPS: lets the rays of lamps through
		private bool _flat;
		private float[] _flatNodes = Array.Empty<float>();
		private float[] _flatTris = Array.Empty<float>();    // A(3) e1(3) e2(3) length of e1 x e2
		private (int Inst, int Tri, int Flags)[] _flatFrom = Array.Empty<(int, int, int)>();

		/// <summary>ClosestTri and AnyTri use the one tree from here on. After the last Update, objects must not move.</summary>
		internal void Flatten() {
			if (NumTri == 0) return;
			var boxes = new float[NumTri * 6]; var tris = new float[NumTri * 10]; var from = new (int, int, int)[NumTri]; int n = 0;
			for (int i = 0; i < NumInst; i++) {
				var e = _live[_instOrder[i]]; int ib = InstOff + i * INST, mat = (int)Top[ib + 23]; bool cut = Top[ib + 37] >= 0;
				int all = (GlassMat(mat) ? GLASS : 0) | (EmissiveMat(mat) || Top[ib + 38] < -1.5f ? LAMPS : 0);
				for (int j = 0; j < e.TriCount; j++, n++) {
					GlowTri(e, j, out var a, out var u, out var v); int b = n * 10, q = n * 6;
					tris[b] = (float)a.X; tris[b + 1] = (float)a.Y; tris[b + 2] = (float)a.Z; tris[b + 3] = (float)u.X; tris[b + 4] = (float)u.Y; tris[b + 5] = (float)u.Z;
					tris[b + 6] = (float)v.X; tris[b + 7] = (float)v.Y; tris[b + 8] = (float)v.Z; tris[b + 9] = (float)(2 * Area(u, v));
					for (int c = 0; c < 3; c++) {
						double p = tris[b + c], p1 = p + tris[b + c + 3], p2 = p + tris[b + c + 6];
						boxes[q + c] = Down(Math.Min(p, Math.Min(p1, p2))); boxes[q + c + 3] = Up(Math.Max(p, Math.Max(p1, p2)));
					}
					int slot = Top[ib + 39] >= 0 ? (int)Top[ib + 39] : (int)e.Tris[j * TRI + 10];
					from[n] = (i, e.TriBase + j, all | (cut && SlotCut(slot) != 0 ? HOLES : 0));
				}
			}
			var order = new int[n]; Build(boxes, n, order, ref _flatNodes, Stack);
			_flatTris = new float[n * 10]; _flatFrom = new (int, int, int)[n];
			for (int i = 0; i < n; i++) { Array.Copy(tris, order[i] * 10, _flatTris, i * 10, 10); _flatFrom[i] = from[order[i]]; }
			_flat = true;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static Vector128<float> Lanes(double x, double y, double z) => Vector128.Create((float)x, (float)y, (float)z, 0);
		// distance to a node's box, NoHit when missed. The lane behind x, y, z holds 0 and tmax
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static float Enter(ref float node, Vector128<float> o, Vector128<float> inv, Vector128<float> most) {
			var a = (Vector128.LoadUnsafe(ref node) - o) * inv; var b = (Vector128.LoadUnsafe(ref node, 3) - o) * inv;
			var near = Vector128.Min(a, b); var far = Vector128.Max(a, b) + most;
			near = Vector128.Max(near, Vector128.Shuffle(near, Vector128.Create(2, 3, 0, 1))); near = Vector128.Max(near, Vector128.Shuffle(near, Vector128.Create(1, 0, 3, 2)));
			far = Vector128.Min(far, Vector128.Shuffle(far, Vector128.Create(2, 3, 0, 1))); far = Vector128.Min(far, Vector128.Shuffle(far, Vector128.Create(1, 0, 3, 2)));
			return near.ToScalar() <= far.ToScalar() * 1.00001f ? near.ToScalar() : (float)NoHit;
		}
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static bool FlatHit(ref float g, double ox, double oy, double oz, double dx, double dy, double dz, double dl, double tmin, double tmax, out double t, out double u, out double v) {
			double e1x = Unsafe.Add(ref g, 3), e1y = Unsafe.Add(ref g, 4), e1z = Unsafe.Add(ref g, 5), e2x = Unsafe.Add(ref g, 6), e2y = Unsafe.Add(ref g, 7), e2z = Unsafe.Add(ref g, 8);
			double px = dy * e2z - dz * e2y, py = dz * e2x - dx * e2z, pz = dx * e2y - dy * e2x, det = e1x * px + e1y * py + e1z * pz;
			t = u = v = 0;
			if (Math.Abs(det) <= DetEps * dl * Unsafe.Add(ref g, 9)) return false;
			double idet = 1 / det, tx = ox - g, ty = oy - Unsafe.Add(ref g, 1), tz = oz - Unsafe.Add(ref g, 2);
			u = (tx * px + ty * py + tz * pz) * idet; if (u < 0 || u > 1) return false;
			double qx = ty * e1z - tz * e1y, qy = tz * e1x - tx * e1z, qz = tx * e1y - ty * e1x;
			v = (dx * qx + dy * qy + dz * qz) * idet; if (v < 0 || u + v > 1) return false;
			t = (e2x * qx + e2y * qy + e2z * qz) * idet;
			return t > tmin && t < tmax;
		}
		private bool FlatHole(int inst, int tri, double u, double v) {
			int ib = InstOff + inst * INST;
			return CutOut(tri, u, v, Top[ib + 37], (int)Top[ib + 39], (int)Top[ib + 23]);
		}

		[SkipLocalsInit]
		private bool FlatClosest(double ox, double oy, double oz, double dx, double dy, double dz, double tmin, ref double tBest, out int hInst, out int hTri, out double hu, out double hv) {
			hInst = hTri = -1; hu = hv = 0;
			ref float nodes = ref _flatNodes[0], tris = ref _flatTris[0]; var from = _flatFrom;
			Span<int> st = stackalloc int[Stack + 1]; int sp = 0, node = 0; double dl = Math.Sqrt(dx * dx + dy * dy + dz * dz);
			Vector128<float> o = Lanes(ox, oy, oz), inv = Lanes(SafeInv(dx), SafeInv(dy), SafeInv(dz)), most = Vector128.Create(0, 0, 0, (float)tBest);
			while (true) {
				ref float at = ref Unsafe.Add(ref nodes, node * NODE);
				int first = (int)Unsafe.Add(ref at, 6), count = (int)Unsafe.Add(ref at, 7);
				if (count > 0) {
					for (int i = first; i < first + count; i++) {
						if (!FlatHit(ref Unsafe.Add(ref tris, i * 10), ox, oy, oz, dx, dy, dz, dl, tmin, tBest, out double t, out double u, out double v)) continue;
						var (inst, tri, flags) = from[i];
						if ((flags & HOLES) != 0 && FlatHole(inst, tri, u, v)) continue;
						tBest = t; hInst = inst; hTri = tri; hu = u; hv = v; most = Vector128.Create(0, 0, 0, (float)t);
					}
				} else {
					ref float left = ref Unsafe.Add(ref nodes, first * NODE);
					float a = Enter(ref left, o, inv, most), b = Enter(ref Unsafe.Add(ref left, NODE), o, inv, most);
					if (a < 1e30f || b < 1e30f) {
						int near = b < a ? first + 1 : first;
						if (a < 1e30f && b < 1e30f) st[sp++] = first + first + 1 - near;
						node = near; continue;
					}
				}
				if (sp == 0) return hInst >= 0;
				node = st[--sp];
			}
		}

		[SkipLocalsInit]
		private bool FlatAny(double ox, double oy, double oz, double dx, double dy, double dz, double tmin, double tmax, bool lamps, Span<double> vis) {
			ref float nodes = ref _flatNodes[0], tris = ref _flatTris[0]; var from = _flatFrom;
			Span<int> st = stackalloc int[Stack + 1]; int sp = 0, node = 0; double dl = Math.Sqrt(dx * dx + dy * dy + dz * dz);
			Vector128<float> o = Lanes(ox, oy, oz), inv = Lanes(SafeInv(dx), SafeInv(dy), SafeInv(dz)), most = Vector128.Create(0, 0, 0, (float)tmax);
			while (true) {
				ref float at = ref Unsafe.Add(ref nodes, node * NODE);
				int first = (int)Unsafe.Add(ref at, 6), count = (int)Unsafe.Add(ref at, 7);
				if (count > 0) {
					for (int i = first; i < first + count; i++) {
						if (!FlatHit(ref Unsafe.Add(ref tris, i * 10), ox, oy, oz, dx, dy, dz, dl, tmin, tmax, out _, out double u, out double v)) continue;
						var (inst, tri, flags) = from[i];
						if (flags == 0) return true;
						if (lamps && (flags & LAMPS) != 0 || (flags & HOLES) != 0 && FlatHole(inst, tri, u, v)) continue;
						if ((flags & GLASS) == 0 || vis.Length == 0) return true;
						int b = i * 10; var g = _flatTris;
						double x = g[b + 4] * g[b + 8] - g[b + 5] * g[b + 7], y = g[b + 5] * g[b + 6] - g[b + 3] * g[b + 8], z = g[b + 3] * g[b + 7] - g[b + 4] * g[b + 6];
						GlassFace((int)Top[InstOff + inst * INST + 23], (x * dx + y * dy + z * dz) / (dl * g[b + 9]), vis, InstOff + inst * INST);
					}
				} else {
					ref float left = ref Unsafe.Add(ref nodes, first * NODE);
					bool a = Enter(ref left, o, inv, most) < 1e30f, b = Enter(ref Unsafe.Add(ref left, NODE), o, inv, most) < 1e30f;
					if (a || b) {
						if (a && b) st[sp++] = first + 1;
						node = a ? first : first + 1; continue;
					}
				}
				if (sp == 0) return false;
				node = st[--sp];
			}
		}
	}
}
