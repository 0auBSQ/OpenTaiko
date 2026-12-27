// tangent space per triangle corner, altered C# version of mikktspace.c (triangles only, sign turned for glTF)
/*
 *  Copyright (C) 2011 by Morten S. Mikkelsen
 *
 *  This software is provided 'as-is', without any express or implied
 *  warranty.  In no event will the authors be held liable for any damages
 *  arising from the use of this software.
 *
 *  Permission is granted to anyone to use this software for any purpose,
 *  including commercial applications, and to alter it and redistribute it
 *  freely, subject to the following restrictions:
 *
 *  1. The origin of this software must not be misrepresented; you must not
 *     claim that you wrote the original software. If you use this software
 *     in a product, an acknowledgment in the product documentation would be
 *     appreciated but is not required.
 *  2. Altered source versions must be plainly marked as such, and must not be
 *     misrepresented as being the original software.
 *  3. This notice may not be removed or altered from any source distribution.
 */
using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenTaiko {
	internal static class Tangents {
		private const int ANY = 1, ORIENT = 2;   // ANY: no usable uv area, joins every group
		private const int CELLS = 2048;
		private const int MANY = 1024;   // triangles at one corner, more are not compared with each other
		private const uint SEED = 39871946;
		private const float TINY = 1.17549435e-38f;

		// a corner is triangle * 3 + 0, 1, 2
		private readonly ref struct Mesh {
			internal readonly ReadOnlySpan<int> Index;
			internal readonly ReadOnlySpan<float> Pos, Normal, Uv;
			internal readonly int Corners;
			internal Mesh(ReadOnlySpan<int> index, ReadOnlySpan<float> pos, ReadOnlySpan<float> normal, ReadOnlySpan<float> uv) {
				Index = index; Pos = pos; Normal = normal; Uv = uv;
				Corners = (index.IsEmpty ? pos.Length / 3 : index.Length) / 3 * 3;
			}
			private int V(int corner) => Index.IsEmpty ? corner : Index[corner];
			internal Vector3 P(int corner) { int v = V(corner) * 3; return new(Pos[v], Pos[v + 1], Pos[v + 2]); }
			internal Vector3 N(int corner) { int v = V(corner) * 3; return new(Normal[v], Normal[v + 1], Normal[v + 2]); }
			internal Vector2 T(int corner) { int v = V(corner) * 2; return new(Uv[v], Uv[v + 1]); }
		}
		private struct Tri {
			internal int Face, Flags;   // Face: number in the mesh
			internal Vector3 S, T;      // directions of u and v
		}
		private struct Group { internal int Corner, First, Count; internal bool Orient; }

		// plain sums, the order of the additions counts
		private static float Dot(Vector3 a, Vector3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
		private static bool NotZero(float x) => MathF.Abs(x) > TINY;
		private static Vector3 Unit(Vector3 v) =>
			NotZero(v.X) || NotZero(v.Y) || NotZero(v.Z) ? 1 / MathF.Sqrt(Dot(v, v)) * v : v;
		private static Vector3 Across(Vector3 n, Vector3 v) => Unit(v - Dot(n, v) * n);

		/// <summary>x, y, z, w per corner; cross(normal, tangent) * w points to smaller v. Unit normals; an empty index means
		/// three vertices per triangle.</summary>
		internal static float[] Make(ReadOnlySpan<int> index, ReadOnlySpan<float> pos, ReadOnlySpan<float> normal, ReadOnlySpan<float> uv) {
			var m = new Mesh(index, pos, normal, uv);
			var result = new float[m.Corners / 3 * 12];
			for (int c = 0; c < result.Length; c += 4) { result[c] = 1; result[c + 3] = 1; }
			var list = Weld(m);
			var tris = Triangles(m, list, out int[] flat);
			var next = Neighbours(tris.Length, list);
			var groups = Groups(tris, list, next, out int[] owner, out int[] members);
			Spaces(m, tris, list, groups, owner, members, result);
			Flat(tris, list, flat, result);
			for (int c = 0; c < result.Length; c += 4)
				if (!float.IsFinite(result[c] + result[c + 1] + result[c + 2])) { result[c] = 1; result[c + 1] = result[c + 2] = 0; }
			return result;
		}

		/// <summary>tangents of a file: w becomes 1 or -1. False when one is zero, then the whole part needs Make.</summary>
		internal static bool Usable(Span<float> tangents) {
			for (int i = 0; i < tangents.Length; i += 4) {
				float l = tangents[i] * tangents[i] + tangents[i + 1] * tangents[i + 1] + tangents[i + 2] * tangents[i + 2];
				if (!(l > 1e-12f && float.IsFinite(l))) return false;
				tangents[i + 3] = tangents[i + 3] < 0 ? -1 : 1;
			}
			return true;
		}

		/// <summary>one packed tangent per vertex. Vertices with several are copied to the end:
		/// Remap[vertex] = source vertex, the first ones keep their number.</summary>
		internal static (int[] Index, int[] Remap, ushort[] Packed) Split(ReadOnlySpan<int> index, ReadOnlySpan<uint> normals, ReadOnlySpan<float> corners) {
			int vertices = normals.Length;
			var output = new int[corners.Length / 4];
			var remap = new List<int>(vertices); var packed = new List<ushort>(vertices); var next = new List<int>(vertices);
			for (int v = 0; v < vertices; v++) { remap.Add(v); packed.Add(0); next.Add(-2); }   // -2: no tangent yet, -1: last copy
			for (int c = 0; c < output.Length; c++) {
				int source = index.IsEmpty ? c : index[c], v = source;
				ushort t = VertexPack.Tangent(normals[source], corners[c * 4], corners[c * 4 + 1], corners[c * 4 + 2], corners[c * 4 + 3]);
				if (next[v] == -2) { next[v] = -1; packed[v] = t; }
				while (packed[v] != t) {
					if (next[v] < 0) { next[v] = remap.Count; remap.Add(source); packed.Add(t); next.Add(-1); }
					v = next[v];
				}
				output[c] = v;
			}
			return (output, remap.ToArray(), packed.ToArray());
		}

		// ---- equal corners get one number ----
		private struct Entry { internal Vector3 P; internal int Corner; }

		private static int Cell(float min, float max, float v) {
			float at = CELLS * ((v - min) / (max - min));
			return at >= CELLS ? CELLS - 1 : at >= 0 ? (int)at : 0;
		}

		private static int[] Weld(in Mesh m) {
			var list = new int[m.Corners];
			for (int i = 0; i < list.Length; i++) list[i] = i;
			if (list.Length == 0) return list;
			Vector3 min = m.P(0), max = min;
			for (int i = 1; i < list.Length; i++) {
				var p = m.P(i);
				for (int a = 0; a < 3; a++) {
					if (min[a] > p[a]) min[a] = p[a];
					else if (max[a] < p[a]) max[a] = p[a];
				}
			}
			var size = max - min;
			int axis = size.Y > size.X && size.Y > size.Z ? 1 : size.Z > size.X ? 2 : 0;
			var start = new int[CELLS + 1];
			for (int i = 0; i < list.Length; i++) start[Cell(min[axis], max[axis], m.P(i)[axis]) + 1]++;
			for (int k = 0; k < CELLS; k++) start[k + 1] += start[k];
			var entries = new Entry[list.Length];
			var filled = new int[CELLS];
			for (int i = 0; i < list.Length; i++) {
				var p = m.P(i);
				int k = Cell(min[axis], max[axis], p[axis]);
				entries[start[k] + filled[k]++] = new Entry { P = p, Corner = i };
			}
			for (int k = 0; k < CELLS; k++)
				if (filled[k] > 1) Merge(m, list, entries.AsSpan(start[k], filled[k]));
			return list;
		}

		private static void Merge(in Mesh m, int[] list, Span<Entry> e) {
			Vector3 min = e[0].P, max = min;
			for (int i = 1; i < e.Length; i++)
				for (int a = 0; a < 3; a++) {
					if (min[a] > e[i].P[a]) min[a] = e[i].P[a];
					if (max[a] < e[i].P[a]) max[a] = e[i].P[a];
				}
			var size = max - min;
			int axis = size.Y > size.X && size.Y > size.Z ? 1 : size.Z > size.X ? 2 : 0;
			float middle = 0.5f * (max[axis] + min[axis]);
			if (!float.IsFinite(middle)) return;
			if (middle >= max[axis] || middle <= min[axis]) {
				if (e.Length > 32) {   // many corners at one place
					var first = new Dictionary<(Vector3, Vector3, Vector2), int>(e.Length);
					foreach (var x in e) {
						var key = (m.P(x.Corner), m.N(x.Corner), m.T(x.Corner));
						if (!first.TryAdd(key, x.Corner)) list[x.Corner] = first[key];
					}
					return;
				}
				for (int i = 0; i < e.Length; i++) {
					int c = list[e[i].Corner];
					var p = m.P(c); var n = m.N(c); var t = m.T(c);
					for (int j = 0; j < i; j++) {
						int d = list[e[j].Corner];
						if (p != m.P(d) || n != m.N(d) || t != m.T(d)) continue;
						list[e[i].Corner] = d;
						break;
					}
				}
				return;
			}
			int left = 0, right = e.Length - 1;
			while (left < right) {
				while (left < right && e[left].P[axis] < middle) left++;
				while (left < right && !(e[right].P[axis] < middle)) right--;
				if (left < right) { (e[left], e[right]) = (e[right], e[left]); left++; right--; }
			}
			if (left == right) { if (e[right].P[axis] < middle) left++; else right--; }
			if (right > 0) Merge(m, list, e[..(right + 1)]);
			if (left < e.Length - 1) Merge(m, list, e[left..]);
		}

		// ---- triangles ----
		// the ones with two equal corners leave the list and return in flat
		private static Tri[] Triangles(in Mesh m, int[] list, out int[] flat) {
			int count = list.Length / 3, good = 0;
			var tris = new Tri[count];
			var bad = new List<int>();
			for (int f = 0; f < count; f++) {
				int a = list[f * 3], b = list[f * 3 + 1], c = list[f * 3 + 2];
				Vector3 p = m.P(a), q = m.P(b), r = m.P(c);
				if (p == q || p == r || q == r) { bad.Add(a); bad.Add(b); bad.Add(c); bad.Add(f); continue; }
				list[good * 3] = a; list[good * 3 + 1] = b; list[good * 3 + 2] = c;
				ref var t = ref tris[good++];
				t = new Tri { Face = f, Flags = ANY };
				Vector2 u = m.T(a), v = m.T(b), w = m.T(c);
				float t21x = v.X - u.X, t21y = v.Y - u.Y, t31x = w.X - u.X, t31y = w.Y - u.Y;
				Vector3 d1 = q - p, d2 = r - p;
				float area = t21x * t31y - t21y * t31x;
				if (area > 0) t.Flags |= ORIENT;
				if (!NotZero(area)) continue;
				Vector3 s = t31y * d1 - t21y * d2, o = -t31x * d1 + t21x * d2;
				float ls = MathF.Sqrt(Dot(s, s)), lt = MathF.Sqrt(Dot(o, o)), sign = area > 0 ? 1 : -1;
				if (NotZero(ls)) t.S = sign / ls * s;
				if (NotZero(lt)) t.T = sign / lt * o;
				if (NotZero(ls / MathF.Abs(area)) && NotZero(lt / MathF.Abs(area))) t.Flags &= ~ANY;
			}
			flat = bad.ToArray();
			Array.Resize(ref tris, good);
			return tris;
		}

		// ---- shared edges ----
		private struct Edge {
			internal int A, B, Face;
			internal readonly int Key(int by) => by == 0 ? A : by == 1 ? B : Face;
		}

		// triangle across each edge, -1 none
		private static int[] Neighbours(int tris, int[] list) {
			var next = new int[tris * 3];
			Array.Fill(next, -1);
			var edges = new Edge[tris * 3];
			for (int i = 0; i < edges.Length; i++) {
				int a = list[i], b = list[i % 3 < 2 ? i + 1 : i - 2];
				edges[i] = new Edge { A = Math.Min(a, b), B = Math.Max(a, b), Face = i / 3 };
			}
			if (edges.Length > 0) Sort(edges, 0, SEED);
			// the last range stays unsorted, as in the original
			for (int i = 1, first = 0; i < edges.Length; i++)
				if (edges[first].A != edges[i].A) { Sort(edges.AsSpan(first, i - first), 1, SEED); first = i; }
			for (int i = 1, first = 0; i < edges.Length; i++)
				if (edges[first].A != edges[i].A || edges[first].B != edges[i].B) { Sort(edges.AsSpan(first, i - first), 2, SEED); first = i; }
			// at most 64 triangles at one edge are tried
			for (int i = 0; i < edges.Length; i++) {
				var e = edges[i];
				int from = Side(list, e, out int a, out int b);
				ref int mine = ref next[e.Face * 3 + from];
				if (mine != -1) continue;
				for (int j = i + 1; j < edges.Length && j <= i + 64 && edges[j].A == e.A && edges[j].B == e.B; j++) {
					int to = Side(list, edges[j], out int c, out int d);
					ref int other = ref next[edges[j].Face * 3 + to];
					if (a != d || b != c || other != -1) continue;
					mine = edges[j].Face; other = e.Face;
					break;
				}
			}
			return next;
		}
		// which edge of its triangle, from corner a to b
		private static int Side(int[] list, in Edge e, out int a, out int b) {
			int f = e.Face * 3, p = list[f], q = list[f + 1], r = list[f + 2];
			if (p != e.A && p != e.B) { a = q; b = r; return 1; }
			if (q == e.A || q == e.B) { a = p; b = q; return 0; }
			a = r; b = p; return 2;
		}
		// its order for equal keys decides who is paired in the unsorted range
		private static void Sort(Span<Edge> e, int by, uint seed) {
			if (e.Length < 2) return;
			if (e.Length == 2) { if (e[0].Key(by) > e[1].Key(by)) (e[0], e[1]) = (e[1], e[0]); return; }
			int turn = (int)(seed & 31);
			seed += (seed << turn | seed >> 32 - turn) + 3;
			int left = 0, right = e.Length - 1, middle = e[(int)(seed % (uint)e.Length)].Key(by);
			do {
				while (e[left].Key(by) < middle) left++;
				while (e[right].Key(by) > middle) right--;
				if (left <= right) { (e[left], e[right]) = (e[right], e[left]); left++; right--; }
			} while (left <= right);
			if (right > 0) Sort(e[..(right + 1)], by, seed);
			if (left < e.Length - 1) Sort(e[left..], by, seed);
		}

		// ---- triangles around a corner that share a space ----
		private static List<Group> Groups(Tri[] tris, int[] list, int[] next, out int[] owner, out int[] members) {
			var groups = new List<Group>();
			var open = new Stack<int>();
			members = new int[tris.Length * 3];
			owner = new int[tris.Length * 3];
			Array.Fill(owner, -1);
			int used = 0;
			for (int f = 0; f < tris.Length; f++)
				for (int i = 0; i < 3; i++) {
					if ((tris[f].Flags & ANY) != 0 || owner[f * 3 + i] >= 0) continue;
					var g = new Group { Corner = list[f * 3 + i], First = used, Orient = (tris[f].Flags & ORIENT) != 0 };
					open.Push(f);
					while (open.Count > 0) {
						int t = open.Pop();
						ref var tri = ref tris[t];
						int o = t * 3, k = list[o] == g.Corner ? 0 : list[o + 1] == g.Corner ? 1 : 2;
						if (owner[o + k] >= 0) continue;
						if ((tri.Flags & ANY) != 0 && owner[o] < 0 && owner[o + 1] < 0 && owner[o + 2] < 0)
							tri.Flags = g.Orient ? tri.Flags | ORIENT : tri.Flags & ~ORIENT;
						if ((tri.Flags & ORIENT) != 0 != g.Orient) continue;
						members[used++] = t;
						owner[o + k] = groups.Count;
						int a = next[o + k], b = next[o + (k > 0 ? k - 1 : 2)];
						if (b >= 0) open.Push(b);
						if (a >= 0) open.Push(a);
					}
					g.Count = used - g.First;
					Array.Sort(members, g.First, g.Count);
					groups.Add(g);
				}
			return groups;
		}

		private static void Spaces(in Mesh m, Tri[] tris, int[] list, List<Group> groups, int[] owner, int[] members, float[] result) {
			var s = new List<Vector3>(); var t = new List<Vector3>();
			var mine = new List<int>();
			var known = new List<(int[] Members, Vector3 S)>();
			for (int g = 0; g < groups.Count; g++) {
				var group = groups[g];
				var n = m.N(group.Corner);
				var faces = members.AsSpan(group.First, group.Count);
				s.Clear(); t.Clear(); known.Clear();
				foreach (int f in faces) { s.Add(Across(n, tris[f].S)); t.Add(Across(n, tris[f].T)); }
				bool many = faces.Length > MANY;
				if (many) known.Add((Array.Empty<int>(), Space(m, tris, list, faces, group.Corner, n)));
				for (int i = 0, k = 0; i < faces.Length; i++) {
					if (!many) {
						mine.Clear();
						for (int j = 0; j < faces.Length; j++)   // only exact opposites part
							if (i == j || ((tris[faces[i]].Flags | tris[faces[j]].Flags) & ANY) != 0 || (Dot(s[i], s[j]) > -1 && Dot(t[i], t[j]) > -1))
								mine.Add(faces[j]);
						var set = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(mine);
						k = 0;
						while (k < known.Count && !set.SequenceEqual(known[k].Members)) k++;
						if (k == known.Count) known.Add((mine.ToArray(), Space(m, tris, list, set, group.Corner, n)));
					}
					int o = faces[i] * 3, at = (tris[faces[i]].Face * 3 + (owner[o] == g ? 0 : owner[o + 1] == g ? 1 : 2)) * 4;
					var space = known[k].S;
					result[at] = space.X; result[at + 1] = space.Y; result[at + 2] = space.Z;
					result[at + 3] = group.Orient ? -1 : 1;
				}
			}
		}

		// mean direction of u, weighted by the angle at the corner
		private static Vector3 Space(in Mesh m, Tri[] tris, int[] list, ReadOnlySpan<int> faces, int corner, Vector3 n) {
			var sum = Vector3.Zero;
			foreach (int f in faces) {
				if ((tris[f].Flags & ANY) != 0) continue;
				int i = list[f * 3] == corner ? 0 : list[f * 3 + 1] == corner ? 1 : 2;
				Vector3 p = m.P(list[f * 3 + i]);
				Vector3 a = Across(n, m.P(list[f * 3 + (i > 0 ? i - 1 : 2)]) - p), b = Across(n, m.P(list[f * 3 + (i < 2 ? i + 1 : 0)]) - p);
				float cos = Dot(a, b);
				cos = cos > 1 ? 1 : cos < -1 ? -1 : cos;
				sum += (float)Math.Acos(cos) * Across(n, tris[f].S);
			}
			return Unit(sum);
		}

		// triangles without a surface take over the space of an equal corner
		private static void Flat(Tri[] tris, int[] list, int[] flat, float[] result) {
			if (flat.Length == 0) return;
			var first = new Dictionary<int, int>();
			for (int i = 0; i < tris.Length * 3; i++) first.TryAdd(list[i], i);
			for (int k = 0; k < flat.Length; k += 4)
				for (int i = 0; i < 3; i++)
					if (first.TryGetValue(flat[k + i], out int c))
						Array.Copy(result, (tris[c / 3].Face * 3 + c % 3) * 4, result, (flat[k + 3] * 3 + i) * 4, 4);
		}
	}
}
