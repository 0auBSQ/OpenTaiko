using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace OpenTaiko {
	// equal objects get equal second uvs, for drawing them together
	internal static partial class LightCharts {
		private const int ALIKE_KINDS = 64, ALIKE_FACES = 4096;   // shapes with one number of faces; faces of an object

		// per shape the charts of each object, in one order. Objects that share a chart with another one stay out
		private static List<int[][]> Alike(List<Face> faces, List<Chart> charts, List<(int First, int Count)> spans) {
			var found = new List<int[][]>();
			if (spans.Count < GpuRasterizer.COPIES) return found;
			var of = new List<int>[spans.Count]; var shared = new bool[spans.Count];
			for (int i = 0; i < of.Length; i++) of[i] = new();
			for (int i = 0; i < charts.Count; i++) {
				var c = charts[i]; int o = faces[c.Faces[0]].Object;
				if (c.Own >= 0) shared[o] = true;
				else if (c.Faces.TrueForAll(f => faces[f].Object == o)) of[o].Add(i);
				else foreach (int f in c.Faces) shared[faces[f].Object] = true;
			}
			var kinds = new Dictionary<int, List<List<int>>>();
			for (int o = 0; o < of.Length; o++) {
				if (shared[o] || of[o].Count == 0 || spans[o].Count > ALIKE_FACES) continue;
				of[o].Sort((a, b) => charts[a].Faces.Min().CompareTo(charts[b].Faces.Min()));
				if (!kinds.TryGetValue(spans[o].Count, out var list)) kinds[spans[o].Count] = list = new();
				if (list.Find(k => Same(k[0], o)) is { } kind) kind.Add(o);
				else if (list.Count < ALIKE_KINDS) list.Add(new() { o });
			}
			foreach (var list in kinds.Values) foreach (var kind in list) {
				if (kind.Count < GpuRasterizer.COPIES) continue;
				int first = kind[0];
				foreach (int o in kind) {
					if (o == first || Turn(first, o) is not { } turn) continue;
					for (int j = 0; j < of[o].Count; j++) {
						Chart a = charts[of[first][j]], b = charts[of[o][j]];
						(b.U, b.V) = (turn.Of(a.U), turn.Of(a.V));
						Extent(b, faces);
						(b.Wide, b.High) = (a.Wide, a.High);
					}
				}
				found.Add(kind.Select(o => of[o].ToArray()).ToArray());
			}
			return found;

			Turned? Turn(int a, int b) {
				int at = 0;
				while (at < spans[a].Count && faces[spans[a].First + at].Area <= 1e-10) at++;
				return at < spans[a].Count ? new Turned(faces[spans[a].First + at], faces[spans[b].First + at]) : null;
			}
			bool Same(int a, int b) {
				if (of[a].Count != of[b].Count || Turn(a, b) is not { } turn) return false;
				for (int i = 0; i < spans[a].Count; i++) {
					var f = faces[spans[a].First + i]; var g = faces[spans[b].First + i];
					if (f.Corners != g.Corners || f.Area <= 1e-10 != g.Area <= 1e-10) return false;
					for (int k = 0; k < f.Corners; k++) if (!(Vector3.Distance(turn.At(f.P(k)), g.P(k)) < 2e-3f)) return false;
					if (f.Area > 1e-10 && !(Vector3.Dot(turn.Of(f.Flat), g.Flat) > 0.999f)) return false;
				}
				for (int j = 0; j < of[a].Count; j++) {
					var one = charts[of[a][j]].Faces.Select(f => f - spans[a].First).Order();
					if (!one.SequenceEqual(charts[of[b][j]].Faces.Select(f => f - spans[b].First).Order())) return false;
				}
				return true;
			}
		}
		// from one object to an equal one: turned and moved
		private sealed class Turned {
			private readonly Vector3 _from, _to;
			private readonly (Vector3 X, Vector3 Y, Vector3 Z) _a, _b;
			internal Turned(in Face a, in Face b) { (_from, _to) = (a.P0, b.P0); (_a, _b) = (Axes(a), Axes(b)); }
			private static (Vector3, Vector3, Vector3) Axes(in Face f) {
				var x = Vector3.Normalize(f.P1 - f.P0); var z = Vector3.Normalize(Vector3.Cross(f.P1 - f.P0, f.P2 - f.P0));
				return (x, Vector3.Cross(z, x), z);
			}
			internal Vector3 Of(Vector3 v) => _b.X * Vector3.Dot(v, _a.X) + _b.Y * Vector3.Dot(v, _a.Y) + _b.Z * Vector3.Dot(v, _a.Z);
			internal Vector3 At(Vector3 p) => _to + Of(p - _from);
		}

		// the charts of an equal object lie the same way in one rectangle
		private static bool Pack(int[] w, int[] h, List<int[][]> alike, int most, int[] px, int[] py, out int pw, out int ph) {
			if (alike.Count == 0) return Pack(w, h, most, px, py, out pw, out ph);
			pw = ph = 4;
			var held = new bool[w.Length]; var zero = new int[1]; long area = 0;
			var wide = new List<int>(); var high = new List<int>(); var parts = new List<(int[] Charts, int[] X, int[] Y)>();
			void Add(int[] charts, int[] x, int[] y, int a, int b) { wide.Add(a); high.Add(b); parts.Add((charts, x, y)); area += (long)a * b; }
			foreach (var objects in alike) {
				var one = objects[0]; int[] x = new int[one.Length], y = new int[one.Length];
				if (!Pack(Array.ConvertAll(one, c => w[c]), Array.ConvertAll(one, c => h[c]), most, x, y, out _, out _)) return false;
				int a = one.Select((c, j) => x[j] + w[c]).Max(), b = one.Select((c, j) => y[j] + h[c]).Max();
				foreach (var charts in objects) { Add(charts, x, y, a, b); foreach (int c in charts) held[c] = true; }
			}
			for (int i = 0; i < w.Length; i++) if (!held[i]) Add(new[] { i }, zero, zero, w[i], h[i]);
			int[] atX = new int[parts.Count], atY = new int[parts.Count];
			if (area > (long)most * most || !Pack(wide.ToArray(), high.ToArray(), most, atX, atY, out pw, out ph)) return false;
			for (int i = 0; i < parts.Count; i++) for (int j = 0; j < parts[i].Charts.Length; j++) {
				px[parts[i].Charts[j]] = atX[i] + parts[i].X[j]; py[parts[i].Charts[j]] = atY[i] + parts[i].Y[j];
			}
			return true;
		}
	}
}
