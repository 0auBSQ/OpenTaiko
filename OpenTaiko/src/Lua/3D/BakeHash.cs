using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;

namespace OpenTaiko {
	// what a bake was made from: shapes of objects, sums of the inputs
	internal static class BakeHash {
		private const double NEAR = 1 / 512.0;

		// ── shapes ──
		private struct Corners { internal double X0, Y0, Z0, X1, Y1, Z1, X2, Y2, Z2, X3, Y3, Z3; }

		// each primitive in the world, in order. A triangle has its third corner twice
		private struct FaceReader {
			private readonly SceneObject _o; private readonly double[]? _t; private readonly double[] _d; private readonly int _corners, _step, _stride;
			private MeshReader _mesh; private int _i;
			internal readonly double[] Row => _d; internal int At; internal int Index; internal readonly int Texture => _mesh.Texture; internal readonly int Start => _mesh.Start;
			internal FaceReader(SceneObject o) {
				_o = o; _t = o.Transform; _i = 0; At = 0; Index = -1; _mesh = o.Mesh != null ? new(o) : default;
				_d = o.Mesh != null ? new double[PrimLayout.TexTriStride] : o.D;
				_corners = PrimLayout.Corners(o.Kind); _step = PrimLayout.CornerStep(o.Kind); _stride = PrimLayout.Stride(o.Kind);
			}
			internal bool Next(out Corners c) {
				c = default;
				if (_i >= _o.N || _o.Mesh != null && !_mesh.Next(_d)) return false;
				At = _o.Mesh != null ? 0 : _i * _stride; Index = _i++;
				Move(At, out c.X0, out c.Y0, out c.Z0); Move(At + _step, out c.X1, out c.Y1, out c.Z1); Move(At + 2 * _step, out c.X2, out c.Y2, out c.Z2);
				if (_corners == 4) Move(At + 3 * _step, out c.X3, out c.Y3, out c.Z3); else (c.X3, c.Y3, c.Z3) = (c.X2, c.Y2, c.Z2);
				return true;
			}
			private readonly void Move(int k, out double x, out double y, out double z) {
				double a = _d[k], b = _d[k + 1], c = _d[k + 2]; var t = _t;
				if (t == null) { x = a; y = b; z = c; return; }
				x = t[0] * a + t[1] * b + t[2] * c + t[3]; y = t[4] * a + t[5] * b + t[6] * c + t[7]; z = t[8] * a + t[9] * b + t[10] * c + t[11];
			}
		}
		private static bool HasShape(SceneObject o) => o.N > 0 && o.Kind is >= 0 and <= 2;
		private static int Triangles(SceneObject o) => o.Kind == 2 ? o.N : o.N * 2;

		/// <summary>The world shape of an object. Reads each of its triangles.</summary>
		internal static BakeTag Tag(SceneObject o) {
			var tag = new BakeTag { Triangles = Triangles(o) };
			for (int i = 0; i < 12; i++) tag.Place[i] = Fit(o.Transform?[i] ?? (i % 5 == 0 ? 1 : 0));
			if (!HasShape(o)) return tag;
			var hold = o.Mesh?.Bytes();
			double x0 = double.MaxValue, y0 = x0, z0 = x0, x1 = double.MinValue, y1 = x1, z1 = x1;
			var faces = new FaceReader(o);
			while (faces.Next(out var c)) {
				x0 = Math.Min(x0, Math.Min(Math.Min(c.X0, c.X1), Math.Min(c.X2, c.X3))); x1 = Math.Max(x1, Math.Max(Math.Max(c.X0, c.X1), Math.Max(c.X2, c.X3)));
				y0 = Math.Min(y0, Math.Min(Math.Min(c.Y0, c.Y1), Math.Min(c.Y2, c.Y3))); y1 = Math.Max(y1, Math.Max(Math.Max(c.Y0, c.Y1), Math.Max(c.Y2, c.Y3)));
				z0 = Math.Min(z0, Math.Min(Math.Min(c.Z0, c.Z1), Math.Min(c.Z2, c.Z3))); z1 = Math.Max(z1, Math.Max(Math.Max(c.Z0, c.Z1), Math.Max(c.Z2, c.Z3)));
			}
			double ax = 0, ay = 0, az = 0, ox = 0, oy = 0, oz = 0;
			faces = new FaceReader(o);
			while (faces.Next(out var c)) {
				// twice the area times the normal
				double ux = c.X2 - c.X0, uy = c.Y2 - c.Y0, uz = c.Z2 - c.Z0, ex = c.X1 - c.X0, ey = c.Y1 - c.Y0, ez = c.Z1 - c.Z0, fx = c.X3 - c.X0, fy = c.Y3 - c.Y0, fz = c.Z3 - c.Z0;
				double nx = ey * uz - ez * uy + (uy * fz - uz * fy), ny = ez * ux - ex * uz + (uz * fx - ux * fz), nz = ex * uy - ey * ux + (ux * fy - uy * fx);
				double l = Math.Sqrt(nx * nx + ny * ny + nz * nz);
				ax += nx / 2; ay += ny / 2; az += nz / 2;
				if (l > 1e-12) { nx /= l; ny /= l; nz /= l; } else nx = ny = nz = 0;
				// place in the row, first corner and side of each primitive
				double w = (faces.Index + 1) * 0.6180339887498949; w -= Math.Floor(w) + 0.5;
				ox += w * ((c.X0 * 5 + c.X1 + c.X2 + c.X3) / 8 - x0 + nx); oy += w * ((c.Y0 * 5 + c.Y1 + c.Y2 + c.Y3) / 8 - y0 + ny); oz += w * ((c.Z0 * 5 + c.Z1 + c.Z2 + c.Z3) / 8 - z0 + nz);
			}
			GC.KeepAlive(hold);
			tag.Min = At(x0, y0, z0); tag.Max = At(x1, y1, z1); tag.AreaNormal = At(ax, ay, az); tag.Order = At(ox, oy, oz);
			return tag;
		}
		// the file takes finite numbers only
		private static float Fit(double v) => float.IsFinite((float)v) ? (float)v : float.MaxValue;
		private static Vector3 At(double x, double y, double z) => new(Fit(x), Fit(y), Fit(z));

		/// <summary>Whether both are the same surfaces in the same place and order.</summary>
		internal static bool Near(BakeTag a, BakeTag b) {
			if (a.Triangles != b.Triangles || !Close(a.Min, b.Min) || !Close(a.Max, b.Max) || !Close(a.Order, b.Order)) return false;
			for (int i = 0; i < 12; i++) if (!(Math.Abs(a.Place[i] - b.Place[i]) <= (i % 4 == 3 ? Allowed(a.Place[i]) : 1e-3f))) return false;
			var size = Vector3.Max(a.Max - a.Min, b.Max - b.Min);
			return Far(a.AreaNormal - b.AreaNormal) <= Math.Max(1e-6, 1e-3 * size.LengthSquared());
		}
		// more where a float has no finer steps
		private static double Allowed(double v) => Math.Max(NEAR, Math.Abs(v) * 1e-6);
		private static bool Close(Vector3 a, Vector3 b) => Far(a - b) <= Allowed(Far(a));
		private static double Far(Vector3 v) => Math.Max(Math.Abs(v.X), Math.Max(Math.Abs(v.Y), Math.Abs(v.Z)));

		/// <summary>Object id to row of the file. Alike objects take a row each, more of them share one.</summary>
		internal static Dictionary<int, int> Match(IEnumerable<KeyValuePair<int, SceneObject>> objects, List<BakedObject> rows) {
			var found = new Dictionary<int, int>();
			if (rows.Count == 0) return found;
			var order = Enumerable.Range(0, rows.Count).OrderBy(i => rows[i].Tag.Min.X).ToArray();
			var left = Array.ConvertAll(order, i => rows[i].Tag.Min.X);
			var counts = rows.Select(r => r.Tag.Triangles).ToHashSet();
			var used = new bool[rows.Count]; var hold = new HashSet<byte[]>();
			foreach (var (id, o) in objects.OrderBy(p => p.Key)) {
				if (!HasShape(o) || !counts.Contains(Triangles(o))) continue;
				if (o.Mesh != null) hold.Add(o.Mesh.Bytes());   // parts of one model read their file once
				var tag = Tag(o); float allowed = (float)Allowed(tag.Min.X);
				int k = Array.BinarySearch(left, tag.Min.X - allowed), same = -1;
				for (k = k < 0 ? ~k : k; k > 0 && left[k - 1] >= tag.Min.X - allowed;) k--;
				for (; k < order.Length && left[k] <= tag.Min.X + allowed; k++) {
					int row = order[k];
					if (!FitsUv(o, rows[row].Uv2) || !Near(rows[row].Tag, tag)) continue;
					if (!used[row]) { same = row; break; }
					if (same < 0) same = row;
				}
				if (same < 0) continue;
				used[same] = true; found[id] = same;
			}
			return found;
		}
		// null: the mesh has its own
		private static bool FitsUv(SceneObject o, ushort[]? uv) => uv is not { Length: > 0 }
			? o.UsesMesh && (o.Mesh!.Has & MatBits.Uv2) != 0 : !o.UsesMesh && uv.Length == o.N * PrimLayout.Corners(o.Kind) * 2;

		// ── inputs ──
		private static readonly string[] Groups = { "settings", "objects", "materials", "textures", "lights", "engine" };
		// kept apart to tell what a change belongs to
		private const string LINKS = "links", RECEIVERS = "receivers";

		private sealed class Sum : IDisposable {
			private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
			private readonly byte[] _buffer = new byte[8192]; private int _n;
			internal Sum Raw(ReadOnlySpan<byte> b) { Flush(); _hash.AppendData(b); return this; }
			internal Sum Whole(long v) {
				if (_n + 8 > _buffer.Length) Flush();
				BitConverter.TryWriteBytes(_buffer.AsSpan(_n), v); _n += 8;
				return this;
			}
			// steps of 1/4096. The offset keeps round numbers away from an edge
			internal Sum Add(double v) => Whole(double.IsFinite(v) ? (long)Math.Floor(Math.Clamp(v, -1e14, 1e14) * 4096 + 0.2137) : long.MinValue);
			internal Sum Add(double a, double b, double c) => Add(a).Add(b).Add(c);
			internal Sum Add(bool v) => Whole(v ? 1 : 0);
			internal Sum Text(string s) { var b = System.Text.Encoding.UTF8.GetBytes(s); return Whole(b.Length).Raw(b); }
			private void Flush() { if (_n > 0) _hash.AppendData(_buffer, 0, _n); _n = 0; }
			internal byte[] Take() { Flush(); return _hash.GetHashAndReset()[..BakeFile.SUM]; }
			public void Dispose() => _hash.Dispose();
		}
		// in any order, equal ones once
		private static byte[] Join(Sum sum, IEnumerable<byte[]> items, bool once) {
			var names = items.Select(Convert.ToHexString).ToList();
			foreach (string name in (once ? names.Distinct() : names).Order(StringComparer.Ordinal)) sum.Text(name);
			return sum.Take();
		}

		/// <summary>Sums of what the baker reads of a scene, one per group. Reads geometry and picture files.</summary>
		internal static BakeKey[] Inputs(Lua3DScene s, BakeSettings set) {
			using var sum = new Sum(); using var inner = new Sum(); using var pictures = new Textures(s);
			var shapes = new List<byte[]>(); var looks = new List<byte[]>(); var links = new List<byte[]>(); var receivers = new List<byte[]>();
			var used = new HashSet<int>(); var pick = set.Objects?.ToHashSet();
			foreach (var (id, o) in s._objects) {
				if (!Traced(o)) continue;
				var own = new HashSet<int>();
				byte[] shape = Shape(sum, o, own), look = Look(sum, s, o, own);
				own.RemoveWhere(t => t < 0);
				shapes.Add(shape); looks.Add(look); used.UnionWith(own);
				links.Add(sum.Raw(shape).Raw(look).Raw(Join(inner, own.Select(pictures.Of), true)).Take());
				if (pick?.Contains(id) == true) receivers.Add(shape);
			}
			var now = new Dictionary<string, byte[]> {
				["settings"] = Settings(sum, set), ["objects"] = Join(sum, shapes, false), ["materials"] = Join(sum, looks, true),
				["textures"] = Join(sum, used.Select(pictures.Of), true), ["lights"] = Lights(sum, s, pictures), ["engine"] = sum.Whole(RtBaker.BAKER).Take(),
				[LINKS] = Join(sum, links, false), [RECEIVERS] = sum.Add(pick != null).Raw(Join(inner, receivers, false)).Take(),
			};
			return now.Select(p => new BakeKey(p.Key, p.Value)).ToArray();
		}

		/// <summary>Names of the groups that differ, "" when none does. settings: whether those count.</summary>
		internal static string Changed(BakeKey[] old, BakeKey[] now, bool settings = true) {
			bool Differs(string group) {
				var a = Array.Find(old, k => k.Group == group).Sum; var b = Array.Find(now, k => k.Group == group).Sum;
				return a == null || b == null || !a.AsSpan().SequenceEqual(b);
			}
			var names = Groups.Where(g => (settings || g != "settings") && Differs(g)).ToList();
			// the same surfaces and looks, given to other objects
			if (Differs(LINKS) && !names.Exists(n => n is "objects" or "materials" or "textures")) names.Insert(names.FindLastIndex(n => n == "settings") + 1, "materials");
			if (settings && Differs(RECEIVERS) && !names.Contains("objects") && !names.Contains("settings")) names.Insert(0, "settings");
			return string.Join(", ", names);
		}

		// as in RtBaker
		private static bool Traced(SceneObject o) => o.Visible && HasShape(o) && !o.Overlay && !o.ScreenTex && o.SurfaceSrc == null && (o.Pass == 0 || o.A >= 128);

		private static byte[] Shape(Sum sum, SceneObject o, HashSet<int> textures) {
			sum.Whole(o.Kind).Whole(o.N).Add(o.HasNormal).Add(o.VnOn);
			if (o.HasNormal) sum.Add(o.Nx, o.Ny, o.Nz);
			var mesh = o.Mesh; var bytes = mesh?.Bytes(); int tex = PrimLayout.TexAt(o.Kind);
			if (mesh != null) {
				for (int i = 0; i < (o.MeshParts?.Length ?? mesh.Parts.Length); i++) {
					var p = mesh.Parts[o.MeshParts?[i] ?? i];
					sum.Whole(p.Count).Add(p.Flat).Add(p.Wide).Whole((long)(p.Lacks & MatBits.Uv2)).Add(p.Uo, p.Vo, p.UvStep * 65536.0).Add(p.U2o, p.V2o, p.Uv2Step * 65536.0);
					if (p.Count > 0 && !p.Solid && o.MeshTex != null && (uint)p.Texture < (uint)o.MeshTex.Length) textures.Add(o.MeshTex[p.Texture]);
				}
				sum.Whole((long)(mesh.Has & MatBits.Uv2));
			}
			var faces = new FaceReader(o); var vn = mesh == null && o.VnOn ? o.VN : null;
			while (faces.Next(out var c)) {
				sum.Add(c.X0, c.Y0, c.Z0).Add(c.X1, c.Y1, c.Z1).Add(c.X2, c.Y2, c.Z2);
				if (o.Kind != 2) sum.Add(c.X3, c.Y3, c.Z3);
				var d = faces.Row; int k = faces.At;
				if (mesh != null) {
					for (int j = 0; j < 3; j++) {
						int a = VertexPack.AttrAt(mesh.Vertices, mesh.VertexAt(faces.Start + j));
						sum.Whole(BitConverter.ToInt64(bytes!, a)).Whole(BitConverter.ToUInt32(bytes!, a + 8));
					}
					continue;
				}
				if (o.Kind == 0) sum.Add(d[k + PrimLayout.TexQuadUMax]).Add(d[k + PrimLayout.TexQuadVMax]);
				else if (o.Kind == 2) for (int j = 0; j < 3; j++) sum.Add(d[k + j * 5 + 3]).Add(d[k + j * 5 + 4]);
				if (tex >= 0) textures.Add((int)d[k + tex]);
				if (vn != null) for (int j = faces.Index * 12; j < faces.Index * 12 + 12 && j + 3 < vn.Length; j += 4) sum.Add(vn[j + 1], vn[j + 2], vn[j + 3]);
			}
			return sum.Take();
		}

		private static byte[] Look(Sum sum, Lua3DScene s, SceneObject o, HashSet<int> textures) {
			sum.Add(o.R, o.G, o.B).Whole(o.A).Add(o.TintR, o.TintG, o.TintB).Add(o.FlatR < 0);
			if (o.FlatR >= 0) sum.Add(o.FlatR, o.FlatG, o.FlatB);
			sum.Add(o.EmR, o.EmG, o.EmB).Add(o.Lit).Whole(o.Pass).Add(o.AfterOpaque).Add(LightCharted(o));
			void One(Material? m) {
				if (m == null) { sum.Whole(-1); return; }
				var r = RtMaterial.From(m);
				sum.Whole(r.Kind).Add(r.R, r.G, r.B).Add(r.ER, r.EG, r.EB).Add(r.Through).Add(r.Clear).Add(r.Old).Add(r.Solid).Whole(r.Pattern).Add(r.Moves).Whole(m.Alpha).Add(m.Cutoff)
					.Add(r.Map >= 0).Add(r.NormalMap >= 0).Add(r.GlowMap >= 0).Add((m.Want & MatBits.Detail) != 0);
				if (r.Moves) sum.Add(r.U.X, r.U.Y, r.U.Z).Add(r.V.X, r.V.Y, r.V.Z);
				if (r.Kind == RtMaterial.Glass) sum.Add(r.Ior).Add(r.Rough);
				textures.Add(r.Map); textures.Add(r.GlowMap);
			}
			One(o.Look ?? ((uint)o.Material < (uint)s._materials.Count ? s._materials[o.Material] : null));
			if (o.Mesh is not { } mesh) return sum.Take();
			for (int i = 0; i < (o.MeshParts?.Length ?? mesh.Parts.Length); i++) {
				int part = o.MeshParts?[i] ?? i; var p = mesh.Parts[part];
				if (p.Solid) sum.Whole(p.Rgb);
				if (o.PartLooks is { } parts) One((uint)part < (uint)parts.Length ? parts[part] : null);
				// only a normal map of the file changes the light of a surface
				if (o.FileLooks is { } files && (uint)part < (uint)files.Length && files[part] is { } file) sum.Add(file.Maps[1].Tex >= 0).Add(file.Unlit).Add(file.Blends);
			}
			return sum.Take();
		}
		// drawn in a way that takes no page
		private static bool LightCharted(SceneObject o) => o.SplatSprite < 0 && !o.LookBlends;

		private static byte[] Settings(Sum sum, BakeSettings set) {
			sum.Add(set.Lightmap).Add(set.Probes);
			if (set.Lightmap) sum.Add(set.TexelsPerUnit).Whole(set.MaxSize);
			sum.Whole(set.Samples).Whole(set.Bounces).Add(set.Glow).Add(set.Room != null);
			if (set.Room != null) foreach (double v in set.Room) sum.Add(v);
			if (set.Probes) foreach (var b in set.Boxes) sum.Add(b.Min.X, b.Min.Y, b.Min.Z).Add(b.Max.X, b.Max.Y, b.Max.Z).Add(b.Spacing);
			return sum.Take();
		}

		private static byte[] Lights(Sum sum, Lua3DScene s, Textures pictures) {
			var lamps = new List<byte[]>();
			foreach (var l in s._lights) {
				if (l.Mode == LightMode.Live || !l.Reaches(1)) continue;   // as the baker
				sum.Whole((int)l.Mode).Add(l.X, l.Y, l.Z).Add(l.R, l.G, l.B).Add(l.Range).Add(l.Size).Add(l.Linear).Whole(l.Kind);
				if (l.Kind != 0) sum.Add(l.Dx, l.Dy, l.Dz).Add(l.CosIn).Add(l.CosOut);
				if (l.Kind == 2) sum.Add(l.Ux, l.Uy, l.Uz).Add(l.HalfW).Add(l.HalfH);
				lamps.Add(sum.Take());
			}
			var list = Join(sum, lamps, false);
			sum.Raw(list).Add(s._linearLight).Add(s._ambR, s._ambG, s._ambB).Whole((int)s._sunMode);
			if (s._sunMode != LightMode.Live) {
				sum.Add(s._sunR, s._sunG, s._sunB);
				if (s._sunR != 0 || s._sunG != 0 || s._sunB != 0) sum.Add(s._sunX, s._sunY, s._sunZ).Add(s._sunSize);
			}
			// other kinds are not read by the baker
			if (s._environment is { Strength: > 0 } env && env.Source is { From: EnvFrom.Image or EnvFrom.Gradient } from) {
				sum.Whole((int)from.From).Add(env.Strength).Add(env.Diffuse).Add(env.Rotation);
				if (from.From == EnvFrom.Image) sum.Raw(pictures.Of(from.Texture));
				else sum.Add(from.Top.X, from.Top.Y, from.Top.Z).Add(from.Horizon.X, from.Horizon.Y, from.Horizon.Z).Add(from.Bottom.X, from.Bottom.Y, from.Bottom.Z);
			}
			return sum.Take();
		}

		// one sum per texture and per file
		private sealed class Textures(Lua3DScene scene) : IDisposable {
			private readonly Sum _sum = new(); private readonly Dictionary<int, byte[]> _known = new(); private readonly Dictionary<string, byte[]?> _files = new();
			private readonly GltfModel.MaterialBatch _models = new();
			public void Dispose() => _sum.Dispose();

			internal byte[] Of(int id) {
				if (_known.TryGetValue(id, out var sum)) return sum;
				return _known[id] = scene._tex.TryGetValue(id, out var e) ? _sum.Raw(Read(id, e)).Whole(e.Normal >= 0 ? 1 : 0).Take() : _sum.Text("none").Take();
			}
			private byte[] Read(int id, TexEntry e) {
				if (e.Material is { } m) {
					string file = m.Key.StartsWith("map:", StringComparison.Ordinal) ? "" : ModelOptions.Split(m.Key).File;
					if (File(file) is { } model) return _sum.Raw(model).Whole(m.Index).Take();
				}
				if (File(e.Source) is { } picture) return _sum.Raw(picture).Whole(e.W).Whole(e.H).Whole(e.Data ? 1 : 0).Take();
				var pixels = Pixels(e);
				if (pixels == null) return _sum.Text("card").Whole(id).Whole(e.W).Whole(e.H).Take();
				return _sum.Whole(e.W).Whole(e.H).Raw(System.Runtime.InteropServices.MemoryMarshal.AsBytes(pixels.AsSpan())).Take();
			}
			private int[]? Pixels(TexEntry e) {
				if (e.Pix != null) return e.Pix;
				try {
					if (e.Pending is { } p) return p.Pixels(e.W * e.H);
					return e.Material is { } m ? _models.Read(m.Key, m.Index, e.Sizes) : e.Reload?.Invoke();
				} catch (Exception x) when (x is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException) { return null; }
			}
			private byte[]? File(string? path) {
				if (string.IsNullOrEmpty(path)) return null;
				if (_files.TryGetValue(path, out var known)) return known;
				byte[]? sum = null;
				try {
					if (System.IO.File.Exists(path)) { using var f = System.IO.File.OpenRead(path); sum = SHA256.HashData(f); }
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
				return _files[path] = sum;
			}
		}
	}
}
