using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Numerics;

namespace OpenTaiko {
	// a place to gather light at. Normal 0: in the air
	internal readonly record struct LightPoint(Vector3 At, Vector3 Flat, Vector3 Normal);

	// the page of a bake
	internal sealed class ChartMap {
		internal int Width, Height; internal double TexelsPerUnit;
		internal readonly List<BakedObject> Objects = new();
		internal int[] ChartOf = [];               // per texel with the border, -1 = none
		internal readonly List<(int X, int Y, int W, int H)> Rects = new();   // of each chart with its border
		internal Triangle[] Triangles = [];
		internal int[] First = [], Touching = [];  // triangles of texel t: Touching[First[t]] up to First[t + 1]
		internal Vector2[] Kept = [];              // page place of the points used, per texel
		internal Vector3[] Facing = [];            // their normal

		internal struct Triangle { internal Vector3 A, B, C, NA, NB, NC, Flat; internal Vector2 Pa, Pb, Pc; }   // P: texels on the page
	}

	// one place on a page for every surface
	internal static partial class LightCharts {
		internal const int BORDER = 2;             // texels on each side of a chart
		private static readonly double BEND = Math.Cos(35 * Math.PI / 180);

		/// <summary>Whether an object can have a lightmap. The others take probes.</summary>
		internal static bool Takes(SceneObject o) {
			if (o.N <= 0 || o.Kind is < 0 or > 2 || !o.Lit || o.Pass != 0 || o.A < 255 || o.Overlay || o.AfterOpaque || o.ScreenTex || o.SplatSprite >= 0 || o.Ground != null || o.SurfaceSrc != null || o.LookBlends) return false;
			if (o.Look?.Unlit == true || o.PartLooks?.Any(m => m?.Unlit == true) == true || o.FileLooks?.Any(m => m?.Unlit == true) == true) return false;
			if (o.Mesh == null) return o.Pose == null;
			if (o.HasNormal || (o.Mesh.Has & MatBits.Uv2) == 0) return false;
			for (int i = 0; i < (o.MeshParts?.Length ?? o.Mesh.Parts.Length); i++) {
				ref var part = ref o.Mesh.Parts[o.MeshParts?[i] ?? i];
				if (part.Count > 0 && ((part.Lacks & MatBits.Uv2) != 0 || part.Wide)) return false;
			}
			return true;
		}

		// a quad or triangle in the world
		private struct Face {
			internal int Object, Corners;
			internal Vector3 P0, P1, P2, P3, N0, N1, N2, N3, Flat, Mid; internal double Area;
			internal readonly Vector3 P(int i) => i switch { 0 => P0, 1 => P1, 2 => P2, _ => P3 };
			internal readonly Vector3 N(int i) => i switch { 0 => N0, 1 => N1, 2 => N2, _ => N3 };
			internal void Turn() { Flat = -Flat; N0 = -N0; N1 = -N1; N2 = -N2; N3 = -N3; }
		}
		private sealed class Chart {
			internal readonly List<int> Faces = new();
			internal Vector3 U, V; internal double U0, V0, Wide, High;   // axes and extent in units
			internal int Own = -1;             // object with its own second uv
			internal double PerUv;             // units per uv
			internal int W, H;                 // texels without the border
		}

		// objects: those that Takes let through. Their materials may change meanwhile
		internal static ChartMap Build(IReadOnlyList<(int Id, SceneObject O)> objects, RtScene rays, BakeSettings set) {
			var faces = new List<Face>(); var map = new ChartMap();
			var spans = new List<(int First, int Count)>();   // faces of each entry of map.Objects
			var charts = new List<Chart>(); var own = new List<Vector2[]?>();
			foreach (var (id, o) in objects) {
				int first = faces.Count, at = map.Objects.Count; Vector2[]? uv = null;
				if (o.Mesh != null && (uv = OwnUv(o)) == null) continue;
				Read(o, at, faces);
				if (uv != null) {
					double world = 0, flat = 0;
					for (int i = first; i < faces.Count; i++) world += faces[i].Area;
					for (int i = 0; i + 2 < uv.Length; i += 3) flat += Math.Abs(Cross(uv[i + 1] - uv[i], uv[i + 2] - uv[i])) / 2;
					string? wrong = uv.Any(p => !(p.X >= -1e-3f && p.X <= 1.001f && p.Y >= -1e-3f && p.Y <= 1.001f)) ? "outside 0 to 1" : !(flat > 0) || !(world > 0) ? "empty" : Overlaps(uv) ? "in one place twice" : null;
					if (wrong != null) {
						Trace.TraceInformation($"bake: the second uv of object {id} is {wrong}, it takes probes");
						faces.RemoveRange(first, faces.Count - first);
						continue;
					}
					var c = new Chart { Own = at, PerUv = Math.Sqrt(world / flat), Wide = 1, High = 1 };
					for (int i = first; i < faces.Count; i++) c.Faces.Add(i);
					charts.Add(c);
				}
				map.Objects.Add(new BakedObject { Id = id });
				spans.Add((first, faces.Count - first)); own.Add(uv);
			}
			var all = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(faces);
			if (set.Room is { Length: 6 } room) for (int i = 0; i < all.Length; i++) if (LooksOut(all[i], room)) all[i].Turn();
			var pool = new bool[faces.Count];
			for (int i = 0; i < pool.Length; i++) pool[i] = own[all[i].Object] == null && all[i].Area > 1e-10;
			Grow(faces, pool, rays, set, charts);
			Place(map, faces, charts, own, spans, set);
			Cover(map);
			return map;
		}

		// ── faces ──
		private static void Read(SceneObject o, int at, List<Face> to) {
			var d = o.D; int stride = PrimLayout.Stride(o.Kind), corners = PrimLayout.Corners(o.Kind), step = PrimLayout.CornerStep(o.Kind);
			var vn = o.Kind == 2 && o.VnOn ? o.VN : null; var t = o.Transform;
			Vector3 fix = default;
			if (o.HasNormal) { double x = o.Nx, y = o.Ny, z = o.Nz; o.NormalToWorld(ref x, ref y, ref z); fix = Unit(x, y, z); }
			Vector3 Point(int k) => t == null ? new((float)d[k], (float)d[k + 1], (float)d[k + 2]) : new(
				(float)(t[0] * d[k] + t[1] * d[k + 1] + t[2] * d[k + 2] + t[3]), (float)(t[4] * d[k] + t[5] * d[k + 1] + t[6] * d[k + 2] + t[7]), (float)(t[8] * d[k] + t[9] * d[k + 1] + t[10] * d[k + 2] + t[11]));
			bool mirrored = t != null && t[0] * (t[5] * t[10] - t[6] * t[9]) - t[1] * (t[4] * t[10] - t[6] * t[8]) + t[2] * (t[4] * t[9] - t[5] * t[8]) < 0;
			for (int i = 0; i < o.N; i++) {
				int k = i * stride;
				var f = new Face { Object = at, Corners = corners, P0 = Point(k), P1 = Point(k + step), P2 = Point(k + 2 * step) };
				f.P3 = corners == 4 ? Point(k + 3 * step) : f.P2;
				Vector3 a = Vector3.Cross(f.P1 - f.P0, f.P2 - f.P0), b = corners == 4 ? Vector3.Cross(f.P2 - f.P0, f.P3 - f.P0) : default;
				f.Area = (a.Length() + b.Length()) / 2; f.Flat = Unit(a.X + (double)b.X, a.Y + (double)b.Y, a.Z + (double)b.Z);
				f.Mid = corners == 4 ? (f.P0 + f.P1 + f.P2 + f.P3) / 4 : (f.P0 + f.P1 + f.P2) / 3;
				if (!float.IsFinite(f.Mid.X + f.Mid.Y + f.Mid.Z)) { f.Area = 0; f.P0 = f.P1 = f.P2 = f.P3 = f.Mid = f.Flat = default; }
				if (mirrored) f.Flat = -f.Flat;   // lit on the side its normal has in the object
				if (o.HasNormal && Vector3.Dot(f.Flat, fix) < 0) f.Flat = -f.Flat;
				f.N0 = f.N1 = f.N2 = f.N3 = o.HasNormal && fix != default ? fix : f.Flat;
				if (vn != null && !o.HasNormal && vn.Length >= (i + 1) * 12) { f.N0 = Smooth(0); f.N1 = Smooth(1); f.N2 = f.N3 = Smooth(2); }
				Vector3 Smooth(int c) {
					int j = i * 12 + c * 4 + 1; double x = vn![j], y = vn[j + 1], z = vn[j + 2]; o.NormalToWorld(ref x, ref y, ref z);
					var n = Unit(x, y, z); float s = Vector3.Dot(n, f.Flat);
					return n == default ? f.Flat : s < 0 ? -n : n;
				}
				to.Add(f);
			}
		}
		private static Vector3 Unit(double x, double y, double z) {
			double l = Math.Sqrt(x * x + y * y + z * z);
			return l > 1e-30 && double.IsFinite(l) ? new((float)(x / l), (float)(y / l), (float)(z / l)) : default;
		}
		private static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

		// the second uv per corner; null: not all there
		private static Vector2[]? OwnUv(SceneObject o) {
			var mesh = o.Mesh!; var bytes = mesh.Bytes(); var uv = new Vector2[o.N * 3]; int at = 0;
			for (int i = 0; i < (o.MeshParts?.Length ?? mesh.Parts.Length); i++) {
				ref var part = ref mesh.Parts[o.MeshParts?[i] ?? i];
				for (int k = part.First; k < part.First + part.Count && at < uv.Length; k++) {
					int v = mesh.Index16 != null ? mesh.Index16[k] : mesh.Index32 != null ? (int)mesh.Index32[k] : k, a = VertexPack.AttrAt(mesh.Vertices, v);
					if (a + 8 > bytes.Length) return null;
					var (x, y) = VertexPack.Uv(part.Uv2, BitConverter.ToUInt64(bytes, a) >> 32);
					uv[at++] = new(x, y);
				}
			}
			return at == uv.Length ? uv : null;
		}
		private static bool Overlaps(Vector2[] uv) {
			const int n = 512; var used = new bool[n * n]; int twice = 0, once = 0;
			for (int i = 0; i + 2 < uv.Length; i += 3) Centres(uv[i] * n, uv[i + 1] * n, uv[i + 2] * n, n, n, 1e-3, (x, y) => { ref bool u = ref used[y * n + x]; if (u) twice++; else once++; u = true; return true; });
			return twice > 4 + once / 100;
		}

		// the back looks into the room and the front does not
		private static bool LooksOut(in Face f, double[] room) {
			const float gap = 0.02f; int turn = 0;
			bool In(Vector3 p) => p.X > room[0] - 0.01 && p.Y > room[1] - 0.01 && p.Z > room[2] - 0.01 && p.X < room[3] + 0.01 && p.Y < room[4] + 0.01 && p.Z < room[5] + 0.01;
			for (int i = 0; i <= f.Corners * 2; i++) {
				var p = i == 0 ? f.Mid : Vector3.Lerp(f.Mid, f.P((i - 1) / 2), i % 2 == 1 ? 0.5f : 0.95f);
				bool front = In(p + f.Flat * gap), back = In(p - f.Flat * gap);
				if (front != back) turn += back ? 1 : -1;
			}
			return turn > 0;
		}

		// ── charts ──
		private readonly record struct Next(int Face, int Edge);   // a neighbour across one of the own edges

		private static void Grow(List<Face> faces, bool[] pool, RtScene rays, BakeSettings set, List<Chart> charts) {
			int n = faces.Count;
			var near = new List<Next>?[n]; var cut = new List<int>?[n];
			Neighbours(faces, pool, rays, set.TexelsPerUnit, near, cut);
			var order = Enumerable.Range(0, n).Where(i => pool[i]).ToArray();
			Array.Sort(order, (a, b) => faces[a].Area != faces[b].Area ? faces[b].Area.CompareTo(faces[a].Area) : a.CompareTo(b));
			var chartOf = new int[n]; Array.Fill(chartOf, -1);
			var queue = new Queue<int>(); var again = new Queue<int>(order);
			int mark = 0;
			while (again.TryDequeue(out int seed)) {
				if (chartOf[seed] >= 0) continue;
				var c = new Chart(); int me = mark++;
				var first = faces[seed].Flat;
				queue.Enqueue(seed); chartOf[seed] = me;
				while (queue.TryDequeue(out int f)) {
					c.Faces.Add(f);
					if (near[f] == null) continue;
					foreach (var (g, _) in near[f]!) {
						if (chartOf[g] >= 0 || Vector3.Dot(faces[g].Flat, first) < BEND) continue;
						// a wall stands between it and a part of the chart
						if (cut[g] != null && cut[g]!.Exists(x => chartOf[x] == me)) continue;
						chartOf[g] = me; queue.Enqueue(g);
					}
				}
				foreach (int f in Flatten(c, faces, near, chartOf, me, set.TexelsPerUnit)) { chartOf[f] = -1; again.Enqueue(f); }
				charts.Add(c);
			}
		}

		// faces whose edges lie on one line
		private static void Neighbours(List<Face> faces, bool[] pool, RtScene rays, double density, List<Next>?[] near, List<int>?[] cut) {
			var lines = new Dictionary<(int, int, int, int, int, int), List<(double From, double To, int Face, int Edge)>>();
			for (int i = 0; i < faces.Count; i++) {
				if (!pool[i]) continue;
				var f = faces[i];
				for (int k = 0; k < f.Corners; k++) {
					var (d, foot, a, b) = Line(f.P(k), f.P((k + 1) % f.Corners));
					if (d == default) continue;
					static int Cell(float v, float step) => (int)MathF.Floor(v * step + 0.63f);
					var key = (Cell(d.X, 512), Cell(d.Y, 512), Cell(d.Z, 512), Cell(foot.X, 256), Cell(foot.Y, 256), Cell(foot.Z, 256));
					if (!lines.TryGetValue(key, out var list)) lines[key] = list = new();
					list.Add((a, b, i, k));
				}
			}
			var open = new List<(double From, double To, int Face, int Edge)>();
			foreach (var list in lines.Values) {
				if (list.Count < 2) continue;
				list.Sort((a, b) => a.From != b.From ? a.From.CompareTo(b.From) : a.Face != b.Face ? a.Face.CompareTo(b.Face) : a.Edge.CompareTo(b.Edge));
				open.Clear();
				foreach (var e in list) {
					open.RemoveAll(o => o.To <= e.From + 2e-3);
					foreach (var o in open) {
						double to = Math.Min(o.To, e.To);
						if (o.Face != e.Face && to > e.From + 2e-3) Join(o.Face, o.Edge, e.Face, e.Edge, e.From, to);
					}
					open.Add(e);
				}
			}

			void Join(int i, int ei, int j, int ej, double from, double to) {
				var f = faces[i]; var g = faces[j];
				float same = Vector3.Dot(f.Flat, g.Flat);
				if (same < BEND) return;
				bool plane = same > 0.99985f && Math.Abs(Vector3.Dot(g.Mid - f.Mid, f.Flat)) < 2e-3f;
				if (!plane && f.Object != g.Object) return;
				var (d, foot, _, _) = Line(f.P(ei), f.P((ei + 1) % f.Corners));
				if (plane) {
					var side = Vector3.Cross(f.Flat, d);
					if (Vector3.Dot(f.Mid - foot, side) * Vector3.Dot(g.Mid - foot, side) >= 0) return;   // one lies on the other
					if (RtBaker.Guards) {   // short rays across, half a texel up
						float up = (float)Math.Min(0.5 / density, 0.1), reach = (float)Math.Clamp(1.25 / density, 0.075, 0.25); int blocked = 0;
						for (int k = 0; k < 3; k++) {
							var o = foot + d * (float)(from + (to - from) * (1 + 2 * k) / 6) + f.Flat * up - side * reach;
							if (rays.AnyTri(o.X, o.Y, o.Z, side.X, side.Y, side.Z, 0, 2 * reach, false)) blocked++;
						}
						if (blocked >= 2) { (cut[i] ??= new()).Add(j); (cut[j] ??= new()).Add(i); return; }
					}
				}
				(near[i] ??= new()).Add(new(j, ei)); (near[j] ??= new()).Add(new(i, ej));
			}
		}
		// direction with a fixed sign, the point nearest to the origin, both ends along it
		private static (Vector3 D, Vector3 Foot, double From, double To) Line(Vector3 p, Vector3 q) {
			var e = q - p; float l = e.Length();
			if (!(l > 1e-5f)) return default;
			var d = e / l;
			if (MathF.Abs(d.X) > 1e-3f ? d.X < 0 : MathF.Abs(d.Y) > 1e-3f ? d.Y < 0 : d.Z < 0) d = -d;
			float a = Vector3.Dot(p, d), b = Vector3.Dot(q, d);
			return (d, p - d * a, Math.Min(a, b), Math.Max(a, b));
		}

		// lays the chart flat, longest outline horizontal. Gives back the faces that would cover another
		private static List<int> Flatten(Chart c, List<Face> faces, List<Next>?[] near, int[] chartOf, int me, double density) {
			var out_ = new List<int>();
			Vector3 n = default;
			foreach (int f in c.Faces) n += faces[f].Flat * (float)faces[f].Area;
			n = Unit(n.X, n.Y, n.Z); if (n == default) n = faces[c.Faces[0]].Flat;
			var a = Vector3.Normalize(Vector3.Cross(n, Math.Abs(n.X) > 0.7f ? Vector3.UnitY : Vector3.UnitX)); var b = Vector3.Cross(n, a);
			var length = new double[90]; var best = new (double L, double Angle)[90];
			foreach (int f in c.Faces) {
				var q = faces[f];
				for (int k = 0; k < q.Corners; k++) {
					bool inner = false;
					if (near[f] != null) foreach (var (g, e) in near[f]!) if (e == k && chartOf[g] == me) { inner = true; break; }
					if (inner) continue;
					var e2 = q.P((k + 1) % q.Corners) - q.P(k); double x = Vector3.Dot(e2, a), y = Vector3.Dot(e2, b), l = Math.Sqrt(x * x + y * y);
					if (l < 1e-6) continue;
					double angle = Math.Atan2(y, x) * 180 / Math.PI; int bin = (int)Math.Floor(((angle % 90) + 90.5) % 90);
					length[bin] += l;
					if (l > best[bin].L + 1e-6) best[bin] = (l, angle);
				}
			}
			int top = 0;
			for (int i = 1; i < 90; i++) if (length[i] > length[top] * (1 + 1e-6)) top = i;
			var (sin, cos) = Math.SinCos(best[top].Angle * Math.PI / 180);
			c.U = a * (float)cos + b * (float)sin; c.V = Vector3.Cross(n, c.U);

			Extent(c, faces);
			if (c.Faces.Count > 1) {
				double scale = Math.Min(density * 2, 4096 / Math.Max(Math.Max(c.Wide, c.High), 1e-6));   // four places per texel
				int w = Math.Max((int)Math.Ceiling(c.Wide * scale), 1), h = Math.Max((int)Math.Ceiling(c.High * scale), 1);
				var used = new System.Collections.BitArray(w * h); var mine = new List<int>();
				Vector2 At(Vector3 p) => new((float)((Vector3.Dot(p, c.U) - c.U0) * scale), (float)((Vector3.Dot(p, c.V) - c.V0) * scale));
				for (int i = 0; i < c.Faces.Count; i++) {
					var q = faces[c.Faces[i]]; mine.Clear();
					bool Free(int x, int y) { if (used[y * w + x]) return false; mine.Add(y * w + x); return true; }
					bool fits = Vector3.Dot(q.Flat, n) > 0.2f && Centres(At(q.P0), At(q.P1), At(q.P2), w, h, 2e-2, Free) && (q.Corners == 3 || Centres(At(q.P0), At(q.P2), At(q.P3), w, h, 2e-2, Free));
					if (fits || i == 0) foreach (int m in mine) used[m] = true;
					else out_.Add(c.Faces[i]);
				}
				if (out_.Count > 0) { var gone = new HashSet<int>(out_); c.Faces.RemoveAll(gone.Contains); Extent(c, faces); }
			}
			return out_;
		}
		private static void Extent(Chart c, List<Face> faces) {
			double u0 = double.MaxValue, v0 = double.MaxValue, u1 = double.MinValue, v1 = double.MinValue;
			foreach (int f in c.Faces) for (int k = 0; k < faces[f].Corners; k++) {
				double u = Vector3.Dot(faces[f].P(k), c.U), v = Vector3.Dot(faces[f].P(k), c.V);
				u0 = Math.Min(u0, u); v0 = Math.Min(v0, v); u1 = Math.Max(u1, u); v1 = Math.Max(v1, v);
			}
			(c.U0, c.V0, c.Wide, c.High) = (u0, v0, u1 - u0, v1 - v0);
		}

		// the texel centres in a triangle, except those within edge of its sides. visit says false to stop
		private static bool Centres(Vector2 a, Vector2 b, Vector2 c, int w, int h, double edge, Func<int, int, bool> visit) {
			double area = Cross(b - a, c - a); if (Math.Abs(area) < 1e-9) return true;
			if (area < 0) (b, c) = (c, b);
			double la = (c - b).Length(), lb = (a - c).Length(), lc = (b - a).Length();
			int y0 = Math.Max((int)MathF.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y))), 0), y1 = Math.Min((int)MathF.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y))), h);
			int x0 = Math.Max((int)MathF.Floor(Math.Min(a.X, Math.Min(b.X, c.X))), 0), x1 = Math.Min((int)MathF.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X))), w);
			for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) {
				var p = new Vector2(x + 0.5f, y + 0.5f);
				if (Cross(c - b, p - b) > edge * la && Cross(a - c, p - c) > edge * lb && Cross(b - a, p - a) > edge * lc && !visit(x, y)) return false;
			}
			return true;
		}

		// ── the page ──
		private static void Place(ChartMap map, List<Face> faces, List<Chart> charts, List<Vector2[]?> own, List<(int First, int Count)> spans, BakeSettings set) {
			int n = charts.Count, most = Math.Clamp(set.MaxSize, 256, 2048) / 4 * 4;
			int[] w = new int[n], h = new int[n], px = new int[n], py = new int[n]; int pw = 4, ph = 4;
			double density = set.TexelsPerUnit; bool square = charts.Exists(c => c.Own >= 0), fits = false;   // a mesh has one scale for u and v
			var alike = Alike(faces, charts, spans);
			for (int round = 0; round < 60 && !fits; round++, density *= fits ? 1 : 0.85) {
				double all = 0;
				for (int i = 0; i < n; i++) {
					var c = charts[i]; double k = density * (c.Own >= 0 ? c.PerUv : 1);
					c.W = (int)Math.Clamp(Math.Ceiling(c.Wide * k - 0.05), 1, 1 << 20); c.H = (int)Math.Clamp(Math.Ceiling(c.High * k - 0.05), 1, 1 << 20);
					w[i] = c.W + 2 * BORDER; h[i] = c.H + 2 * BORDER; all += (double)w[i] * h[i];
				}
				fits = all <= (double)most * most && Pack(w, h, alike, most, px, py, out pw, out ph);
				if (fits) break;
			}
			if (!fits) throw new InvalidOperationException($"{n} surfaces do not fit on a page of {most}");
			pw = Math.Min((pw + 3) / 4 * 4, most); ph = Math.Min((ph + 3) / 4 * 4, most);
			if (square) pw = ph = Math.Max(pw, ph);
			map.Width = Math.Max(pw, 4); map.Height = Math.Max(ph, 4); map.TexelsPerUnit = density;
			map.ChartOf = new int[map.Width * map.Height]; Array.Fill(map.ChartOf, -1);

			var triangles = new List<ChartMap.Triangle>(); var at = new Vector2[faces.Count * 4]; long inner = 0, outer = 0;
			for (int i = 0; i < n; i++) {
				var c = charts[i];
				map.Rects.Add((px[i], py[i], w[i], h[i]));
				for (int y = 0; y < h[i]; y++) Array.Fill(map.ChartOf, i, (py[i] + y) * map.Width + px[i], w[i]);
				inner += (long)c.W * c.H; outer += (long)w[i] * h[i];
				double ox = px[i] + BORDER, oy = py[i] + BORDER, su = c.W / Math.Max(c.Wide, 1e-9), sv = c.H / Math.Max(c.High, 1e-9);
				if (c.Own >= 0) su = sv = Math.Min(su, sv);
				for (int j = 0; j < c.Faces.Count; j++) {
					var f = faces[c.Faces[j]];
					for (int k = 0; k < f.Corners; k++) {
						var uv = c.Own >= 0 ? own[c.Own]![j * 3 + k] : new((float)(Vector3.Dot(f.P(k), c.U) - c.U0), (float)(Vector3.Dot(f.P(k), c.V) - c.V0));
						at[c.Faces[j] * 4 + k] = new((float)(ox + uv.X * su), (float)(oy + uv.Y * sv));
					}
					for (int k = 1; k < f.Corners - 1; k++) {
						var flat = Vector3.Cross(f.P(k) - f.P0, f.P(k + 1) - f.P0); flat = Unit(flat.X, flat.Y, flat.Z);
						if (flat == default) continue;
						int q = c.Faces[j] * 4;
						triangles.Add(new() { A = f.P0, B = f.P(k), C = f.P(k + 1), NA = f.N0, NB = f.N(k), NC = f.N(k + 1), Flat = Vector3.Dot(flat, f.Flat) < 0 ? -flat : flat, Pa = at[q], Pb = at[q + k], Pc = at[q + k + 1] });
					}
				}
				if (c.Own >= 0) map.Objects[c.Own].Place = new((float)(su / map.Width), (float)(ox / map.Width), (float)(oy / map.Height));
			}
			map.Triangles = triangles.ToArray();

			// each object's corners inside the box around them
			for (int o = 0; o < map.Objects.Count; o++) {
				if (own[o] != null) continue;
				var (first, count) = spans[o]; double u0 = 1e9, v0 = 1e9, u1 = -1e9, v1 = -1e9;
				for (int f = first; f < first + count; f++) for (int k = 0; k < faces[f].Corners; k++) {
					if (faces[f].Area <= 1e-10) continue;
					var p = at[f * 4 + k]; u0 = Math.Min(u0, p.X / map.Width); u1 = Math.Max(u1, p.X / map.Width); v0 = Math.Min(v0, p.Y / map.Height); v1 = Math.Max(v1, p.Y / map.Height);
				}
				if (u0 > u1) u0 = v0 = u1 = v1 = 0;
				double scale = Math.Max(Math.Max(u1 - u0, v1 - v0), 1e-6);
				var uv = new List<ushort>(count * 8);
				ushort Short(double v) => (ushort)Math.Clamp(Math.Round(v / scale * 65535), 0, 65535);
				for (int f = first; f < first + count; f++) for (int k = 0; k < faces[f].Corners; k++) {
					var p = at[f * 4 + k]; bool empty = faces[f].Area <= 1e-10;
					uv.Add(empty ? (ushort)0 : Short(p.X / map.Width - u0)); uv.Add(empty ? (ushort)0 : Short(p.Y / map.Height - v0));
				}
				map.Objects[o].Uv2 = uv.ToArray();
				map.Objects[o].Place = new((float)scale, (float)u0, (float)v0);
			}
			Trace.TraceInformation(string.Create(CultureInfo.InvariantCulture, $"bake: {n} charts on {map.Width} x {map.Height}, {density:0.##} texels per unit"));
			if (outer > 4096 && inner < 0.4 * outer) Trace.TraceWarning($"bake: {100 - 100 * inner / outer} % of the page are borders of small surfaces");
		}

		// tallest first, each where it lies lowest
		private static bool Pack(int[] w, int[] h, int most, int[] px, int[] py, out int pw, out int ph) {
			int n = w.Length; long area = 0; pw = 4; ph = 4;
			var order = new int[n];
			for (int i = 0; i < n; i++) { order[i] = i; area += (long)w[i] * h[i]; pw = Math.Max(pw, w[i]); }
			if (pw > most) return false;
			Array.Sort(order, (a, b) => h[a] != h[b] ? h[b].CompareTo(h[a]) : w[a] != w[b] ? w[b].CompareTo(w[a]) : a.CompareTo(b));
			int side = 4;
			while (side < pw || (long)side * side < area) side *= 2;
			for (side = Math.Min(side, most); ; side = Math.Min(side * 2, most)) {
				var top = new int[side]; ph = 4; bool fits = true;
				foreach (int i in order) {
					int best = most - h[i] + 1, at = -1;
					for (int x = 0; x + w[i] <= side;) {
						int high = 0, block = -1;
						for (int k = x + w[i] - 1; k >= x; k--) {
							if (top[k] >= best) { block = k; break; }
							high = Math.Max(high, top[k]);
						}
						if (block >= 0) { x = block + 1; continue; }
						best = high; at = x++;
					}
					if (at < 0) { fits = false; break; }
					px[i] = at; py[i] = best; Array.Fill(top, best + h[i], at, w[i]); ph = Math.Max(ph, best + h[i]);
				}
				pw = side;
				if (fits || side == most) return fits;
			}
		}

		// which triangles touch which texel
		private static void Cover(ChartMap map) {
			int n = map.Width * map.Height; map.First = new int[n + 1];
			for (int pass = 0; pass < 2; pass++) {
				for (int t = 0; t < map.Triangles.Length; t++) {
					var q = map.Triangles[t]; Vector2 a = q.Pa, b = q.Pb, c = q.Pc;
					if (Cross(b - a, c - a) < 0) (b, c) = (c, b);
					const float e = 1e-3f;
					int x0 = Math.Max((int)MathF.Floor(Math.Min(a.X, Math.Min(b.X, c.X)) + e), 0), x1 = Math.Min((int)MathF.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X)) - e), map.Width);
					int y0 = Math.Max((int)MathF.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y)) + e), 0), y1 = Math.Min((int)MathF.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y)) - e), map.Height);
					x1 = Math.Max(x1, Math.Min(x0 + 1, map.Width)); y1 = Math.Max(y1, Math.Min(y0 + 1, map.Height));   // thinner than e
					for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) {
						// the texel's corner that lies farthest in, for each side
						bool Out(Vector2 p, Vector2 r) { var d = r - p; return d.X * ((d.X > 0 ? y + 1 : y) - p.Y) - d.Y * ((d.Y > 0 ? x : x + 1) - p.X) < e * d.Length(); }
						if (Out(a, b) || Out(b, c) || Out(c, a)) continue;
						int i = y * map.Width + x;
						if (pass == 0) map.First[i + 1]++; else map.Touching[map.First[i]++] = t;
					}
				}
				if (pass == 0) { for (int i = 0; i < n; i++) map.First[i + 1] += map.First[i]; map.Touching = new int[map.First[n]]; }
				else { for (int i = n; i > 0; i--) map.First[i] = map.First[i - 1]; map.First[0] = 0; }
			}
			map.Kept = new Vector2[n]; map.Facing = new Vector3[n];
		}

		// ── points ──
		/// <summary>Up to four places on the surfaces of a texel, the rest of four repeats them. 0 = an empty one.</summary>
		internal static int Points(ChartMap map, int texel, Span<LightPoint> four) => Points(map, texel, four, stackalloc Vector2[4]);
		/// <summary>places: the same on the page.</summary>
		internal static int Points(ChartMap map, int texel, Span<LightPoint> four, Span<Vector2> places) {
			int n = Find(map, texel, four, places);
			for (int i = n; n > 0 && i < 4; i++) { four[i] = four[i - n]; places[i] = places[i - n]; }
			return n;
		}
		private static int Find(ChartMap map, int texel, Span<LightPoint> four, Span<Vector2> places) {
			int from = map.First[texel], to = map.First[texel + 1], n = 0;
			if (from == to) return 0;
			int tx = texel % map.Width, ty = texel / map.Width;
			for (int k = 0; k < 4; k++) {
				var p = new Vector2(tx + 0.25f + 0.5f * (k & 1), ty + 0.25f + 0.5f * (k >> 1));
				for (int i = from; i < to; i++) {
					ref var t = ref map.Triangles[map.Touching[i]];
					if (!Weights(t, p, out float u, out float v) || u < -1e-5f || v < -1e-5f || u + v > 1.00001f) continue;
					places[n] = p; four[n++] = Point(t, u, v);
					break;
				}
			}
			if (n > 0) return n;
			// only touched: the nearest place, a little inside
			var c = new Vector2(tx + 0.5f, ty + 0.5f); float best = float.MaxValue; Vector2 near = c; int which = map.Touching[from];
			for (int i = from; i < to; i++) {
				ref var t = ref map.Triangles[map.Touching[i]];
				for (int k = 0; k < 3; k++) {
					Vector2 a = k == 0 ? t.Pa : k == 1 ? t.Pb : t.Pc, b = k == 0 ? t.Pb : k == 1 ? t.Pc : t.Pa, e = b - a;
					var q = a + e * Math.Clamp(Vector2.Dot(c - a, e) / Math.Max(e.LengthSquared(), 1e-12f), 0, 1); float d = Vector2.DistanceSquared(q, c);
					if (d < best) { best = d; near = q; which = map.Touching[i]; }
				}
			}
			ref var on = ref map.Triangles[which];
			var mid = (on.Pa + on.Pb + on.Pc) / 3 - near; float l = mid.Length();
			if (l > 1e-6f) near += mid * Math.Min(0.25f / l, 0.5f);
			if (!Weights(on, near, out float x, out float y)) return 0;
			places[0] = near; four[0] = Point(on, Math.Clamp(x, 0, 1), Math.Clamp(y, 0, 1));
			return 1;
		}
		private static bool Weights(in ChartMap.Triangle t, Vector2 p, out float u, out float v) {
			Vector2 b = t.Pb - t.Pa, c = t.Pc - t.Pa, d = p - t.Pa; float area = Cross(b, c); u = v = 0;
			if (Math.Abs(area) < 1e-9f) return false;
			u = Cross(d, c) / area; v = Cross(b, d) / area;
			return true;
		}
		private static LightPoint Point(in ChartMap.Triangle t, float u, float v) {
			var n = t.NA + (t.NB - t.NA) * u + (t.NC - t.NA) * v; float l = n.Length();
			return new(t.A + (t.B - t.A) * u + (t.C - t.A) * v, t.Flat, l > 1e-6f ? n / l : t.Flat);
		}
	}
}
