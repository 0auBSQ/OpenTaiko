using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenTaiko {
	// closed pieces among the triangles of the path tracers, for baking
	internal sealed partial class RtScene {
		internal const int MostBaked = 2_000_000;  // triangles
		/// <summary>Objects that give no light of their own: -1, or -2 when lamps shine through them. Set before Update.</summary>
		internal Dictionary<SceneObject, float>? Dark;
		private sbyte[] _marks = Array.Empty<sbyte>();   // per triangle: 1 front looks out of a closed piece, -1 into it, 0 open
		private bool _solids;

		/// <summary>Marks closed pieces, also those that only lack a flat underside. A piece around one of the places in open stays open.
		/// Once, after the last Update.</summary>
		internal void MarkSolids(IReadOnlyList<Vector3>? open = null) {
			if (NumTri > MostBaked) throw new InvalidOperationException($"{NumTri} triangles, at most {MostBaked} can be baked");
			var weld = new Weld { At = new Vector3d[NumTri * 3], Id = new int[NumTri * 3] };
			var marks = new sbyte[NumTri];
			var left = new List<int>();
			foreach (var e in _live) {
				var place = new int[e.TriCount];   // in the order they were added
				for (int j = 0; j < e.TriCount; j++) place[e.Order[j]] = e.TriBase + j;
				for (int j = 0; j < e.TriCount; j++) {
					GlowTri(e, j, out var a, out var u, out var v);
					int at = (e.TriBase + j) * 3;
					weld.Put(at, a); weld.Put(at + 1, new(a.X + u.X, a.Y + u.Y, a.Z + u.Z)); weld.Put(at + 2, new(a.X + v.X, a.Y + v.Y, a.Z + v.Z));
				}
				// pieces added one after the other
				var edges = new Dictionary<(int, int), int>(); int first = 0, loose = 0;
				for (int i = 0; i < place.Length; i++) {
					for (int k = 0; k < 3; k++) {
						int a = weld.Id[place[i] * 3 + k], b = weld.Id[place[i] * 3 + (k + 1) % 3];
						if (a == b) continue;
						if (edges.TryGetValue((b, a), out int n)) { if (n == 1) edges.Remove((b, a)); else edges[(b, a)] = n - 1; loose--; }
						else { edges[(a, b)] = edges.GetValueOrDefault((a, b)) + 1; loose++; }
					}
					if (loose != 0) continue;
					Judge(weld, new ArraySegment<int>(place, first, i + 1 - first), default, open, marks);
					first = i + 1;
				}
				Pieces(weld, new ArraySegment<int>(place, first, place.Length - first), open, marks, left);
			}
			Pieces(weld, left, open, marks, null);   // walls of a box as objects of their own
			_marks = marks; _solids = Array.Exists(marks, m => m != 0);
		}

		// corners, and the same number for corners in one place
		private sealed class Weld {
			internal Vector3d[] At = Array.Empty<Vector3d>(); internal int[] Id = Array.Empty<int>();
			private readonly Dictionary<(long, long, long), int> _ids = new();
			internal void Put(int i, Vector3d p) {
				static long Cell(double v) => (long)Math.Floor(v * 4096 + 0.37);
				At[i] = p;
				var key = (Cell(p.X), Cell(p.Y), Cell(p.Z));
				if (!_ids.TryGetValue(key, out int id)) _ids[key] = id = _ids.Count;
				Id[i] = id;
			}
		}

		// triangles that share an edge, each group judged on its own. The open ones go to left
		private static void Pieces(Weld w, IReadOnlyList<int> tris, IReadOnlyList<Vector3>? open, sbyte[] marks, List<int>? left) {
			if (tris.Count == 0) return;
			var own = new Dictionary<(int, int), int>();   // edge to its triangle, -1 = several
			for (int i = 0; i < tris.Count; i++) for (int k = 0; k < 3; k++) {
				int a = w.Id[tris[i] * 3 + k], b = w.Id[tris[i] * 3 + (k + 1) % 3];
				if (a != b) own[(a, b)] = own.ContainsKey((a, b)) ? -1 : i;
			}
			var up = new int[tris.Count];
			for (int i = 0; i < up.Length; i++) up[i] = i;
			int Root(int i) { while (up[i] != i) i = up[i] = up[up[i]]; return i; }
			var rim = new List<(int Tri, int Corner)>();
			for (int i = 0; i < tris.Count; i++) for (int k = 0; k < 3; k++) {
				int a = w.Id[tris[i] * 3 + k], b = w.Id[tris[i] * 3 + (k + 1) % 3];
				if (a == b) continue;
				if (own[(a, b)] >= 0 && own.TryGetValue((b, a), out int j) && j >= 0) { int x = Root(i), y = Root(j); if (x != y) up[Math.Max(x, y)] = Math.Min(x, y); }
				else { rim.Add((i, k)); rim.Add((i, (k + 1) % 3)); }
			}
			var groups = new SortedDictionary<int, (List<int> Tris, List<int> Rim)>();
			for (int i = 0; i < tris.Count; i++) {
				int r = Root(i);
				if (!groups.TryGetValue(r, out var g)) groups[r] = g = (new(), new());
				g.Tris.Add(tris[i]);
			}
			foreach (var (i, k) in rim) groups[Root(i)].Rim.Add(tris[i] * 3 + k);
			foreach (var g in groups.Values) if (!Judge(w, g.Tris, g.Rim, open, marks)) left?.AddRange(g.Tris);
		}

		// marks one piece. rim: corners of its open edges, fine when they lie on a plane
		private static bool Judge(Weld w, IReadOnlyList<int> tris, List<int>? rim, IReadOnlyList<Vector3>? open, sbyte[] marks) {
			if (tris.Count < 4) return false;
			bool cap = rim is { Count: > 0 };
			var o = w.At[cap ? rim![0] : tris[0] * 3];
			double volume = 0, area = 0, nx = 0, ny = 0, nz = 0, x0 = 1e30, y0 = 1e30, z0 = 1e30, x1 = -1e30, y1 = -1e30, z1 = -1e30;
			foreach (int t in tris) {
				Vector3d a = w.At[t * 3], b = w.At[t * 3 + 1], c = w.At[t * 3 + 2];
				double ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z, vx = c.X - a.X, vy = c.Y - a.Y, vz = c.Z - a.Z;
				double x = uy * vz - uz * vy, y = uz * vx - ux * vz, z = ux * vy - uy * vx;
				volume += ((a.X - o.X) * x + (a.Y - o.Y) * y + (a.Z - o.Z) * z) / 6; area += Math.Sqrt(x * x + y * y + z * z) / 2;
				nx += x; ny += y; nz += z;
				for (int k = 0; k < 3; k++) {
					var p = w.At[t * 3 + k];
					x0 = Math.Min(x0, p.X); y0 = Math.Min(y0, p.Y); z0 = Math.Min(z0, p.Z); x1 = Math.Max(x1, p.X); y1 = Math.Max(y1, p.Y); z1 = Math.Max(z1, p.Z);
				}
			}
			if (cap) {
				double l = Math.Sqrt(nx * nx + ny * ny + nz * nz);
				if (l < 1e-4 * area || volume > 0 && ny < 0.9 * l) return false;   // else an open box would hide what lies in it
				foreach (int c in rim!) if (Math.Abs((w.At[c].X - o.X) * nx + (w.At[c].Y - o.Y) * ny + (w.At[c].Z - o.Z) * nz) > 1e-3 * l) return false;
			}
			if (!(Math.Abs(volume) > 1e-4 * area)) return false;   // two sides in one place
			if (volume > 0 && open != null) foreach (var p in open) {
				if (p.X <= x0 || p.X >= x1 || p.Y <= y0 || p.Y >= y1 || p.Z <= z0 || p.Z >= z1) continue;
				double turn = 0;   // solid angle of the piece from there
				foreach (int t in tris) turn += Angle(w.At[t * 3], w.At[t * 3 + 1], w.At[t * 3 + 2], p);
				if (Math.Abs(turn) > Math.PI) return true;
			}
			foreach (int t in tris) marks[t] = (sbyte)(volume > 0 ? 1 : -1);
			return true;
		}
		private static double Angle(Vector3d a, Vector3d b, Vector3d c, Vector3 p) {
			double ax = a.X - p.X, ay = a.Y - p.Y, az = a.Z - p.Z, bx = b.X - p.X, by = b.Y - p.Y, bz = b.Z - p.Z, cx = c.X - p.X, cy = c.Y - p.Y, cz = c.Z - p.Z;
			double la = Math.Sqrt(ax * ax + ay * ay + az * az), lb = Math.Sqrt(bx * bx + by * by + bz * bz), lc = Math.Sqrt(cx * cx + cy * cy + cz * cz);
			double det = ax * (by * cz - bz * cy) - ay * (bx * cz - bz * cx) + az * (bx * cy - by * cx);
			return 2 * Math.Atan2(det, la * lb * lc + (ax * bx + ay * by + az * bz) * lc + (bx * cx + by * cy + bz * cz) * la + (cx * ax + cy * ay + cz * az) * lb);
		}

		/// <summary>Whether a point lies in a closed piece. normal: of the surface it lies on, 0 = in the air.</summary>
		internal bool Inside(Vector3 at, Vector3 normal) {
			if (!_solids) return false;
			bool air = normal == default;
			var n = air ? new Vector3(0.36f, 0.8f, 0.48f) : normal;
			var side = Vector3.Normalize(Vector3.Cross(n, Math.Abs(n.X) > 0.7f ? Vector3.UnitY : Vector3.UnitX));
			var tilted = Vector3.Normalize(n + side * 0.31f + Vector3.Cross(n, side) * 0.23f);
			float gap = air ? 0 : MathF.Max(2e-4f, 2e-5f * MathF.Max(MathF.Abs(at.X), MathF.Max(MathF.Abs(at.Y), MathF.Abs(at.Z))));
			at += n * gap;
			return Behind(at, n) && Behind(at, tilted);
		}
		// the nearest closed piece shows its back
		private bool Behind(Vector3 o, Vector3 d) {
			double from = 0;
			for (int i = 0; i < 256; i++) {
				double t = NoHit;
				if (!ClosestTri(o.X, o.Y, o.Z, d.X, d.Y, d.Z, from, ref t, out int inst, out int tri, out _, out _)) return false;
				int g = TriOff + tri * TRI, q = InstOff + inst * INST; int mark = _marks[tri];
				if (mark != 0) {
					double x = Geo[g + 4] * Geo[g + 8] - Geo[g + 5] * Geo[g + 7], y = Geo[g + 5] * Geo[g + 6] - Geo[g + 3] * Geo[g + 8], z = Geo[g + 3] * Geo[g + 7] - Geo[g + 4] * Geo[g + 6];
					double toward = ((Top[q] * x + Top[q + 4] * y + Top[q + 8] * z) * d.X + (Top[q + 1] * x + Top[q + 5] * y + Top[q + 9] * z) * d.Y + (Top[q + 2] * x + Top[q + 6] * y + Top[q + 10] * z) * d.Z) * Top[q + 27];
					if (toward < 0) return false;
					if (mark > 0) return true;   // else a room seen from behind
				}
				from = t;
			}
			return false;
		}
	}
}
