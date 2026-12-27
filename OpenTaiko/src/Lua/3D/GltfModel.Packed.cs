using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace OpenTaiko {
	// model parts as packed meshes: one for the bind pose, one per object for clips and joints
	public sealed partial class GltfModel {
		internal double PackLimit = 256;   // placed size in world units; above it the grid step passes 1/256, triangles stay floats
		private bool Packs(double scale) {
			var (x0, y0, z0, x1, y1, z1) = GetBounds();
			return Math.Max(x1 - x0, Math.Max(y1 - y0, z1 - z0)) * Math.Abs(scale) <= PackLimit;
		}

		// where the vertices of some parts go; parts are numbered as in the file
		private sealed class PackLayout {
			internal bool Smooth;
			internal int[]? Shown;             // null = all
			internal int Vertices;
			internal MatBits Has;              // of all parts
			internal ushort[]? Index16; internal uint[]? Index32;   // both null: each vertex once, in order
			internal MeshPart[] Parts = Array.Empty<MeshPart>();
			internal int[] From = Array.Empty<int>();   // first vertex of a part
			internal WeakReference<MeshGeometry>? Bind;
		}
		private readonly List<PackLayout> _layouts = new();
		private readonly List<int[]> _partSets = new();   // one array per set: objects are grouped by it
		private readonly List<int> _parts = new();
		private float[] _packPos = Array.Empty<float>(); private uint[] _packNrm = Array.Empty<uint>(); private ushort[] _packTan = Array.Empty<ushort>();

		// target object per part, null when all go to objId
		private int[]? RouteTo(int objId) {
			if (_partObj.Count == 0) return null;
			if (_route.Length != _prims.Count) _route = new int[_prims.Count];
			for (int p = 0; p < _route.Length; p++) _route[p] = _partObj.TryGetValue(p, out int mapped) ? mapped : objId;
			return _route;
		}
		// the parts one object gets, null = all
		private int[]? PartsOf(int id, int[]? route) {
			if (route == null) return null;
			_parts.Clear();
			for (int p = 0; p < route.Length; p++) if (route[p] == id) _parts.Add(p);
			if (_parts.Count == route.Length) return null;
			var parts = CollectionsMarshal.AsSpan(_parts);
			foreach (var known in _partSets) if (parts.SequenceEqual(known)) return known;
			if (_partSets.Count >= 256) { _partSets.Clear(); _layouts.RemoveAll(l => l.Shown != null); _skinSets.Clear(); }
			var set = _parts.ToArray();
			_partSets.Add(set);
			return set;
		}
		// texture id per material in a scene; the same array while the ids stay
		private int[] TexturesIn(Lua3DScene scene) {
			int tb = TexBase(scene), n = Math.Max(1, _matRgb.Length);
			if (scene._modelMeshTex.TryGetValue(_key, out var ids) && ids.Length == n) {
				int m = 0;
				while (m < n && ids[m] == TexId(scene, tb, m)) m++;
				if (m == n) return ids;
			}
			ids = new int[n];
			for (int m = 0; m < n; m++) ids[m] = TexId(scene, tb, m);
			return scene._modelMeshTex[_key] = ids;
		}

		private PackLayout LayoutOf(bool smooth, int[]? shown) {
			foreach (var known in _layouts) if (known.Smooth == smooth && ReferenceEquals(known.Shown, shown)) return known;
			var l = new PackLayout { Smooth = smooth, Shown = shown, Parts = new MeshPart[_prims.Count], From = new int[_prims.Count] };
			bool indexed = false; int count = 0;
			for (int p = 0; p < _prims.Count; p++) {
				var pr = _prims[p]; ref var part = ref l.Parts[p];
				int m = pr.Mat >= 0 && pr.Mat < _matRgb.Length ? pr.Mat : 0;
				bool maps = PartImport(p) != null;
				part.Texture = m; part.Material = maps ? m : -1;
				part.Solid = !maps && (_matPix == null || m >= _matPix.Length || _matPix[m] == null);
				part.Rgb = (m < _matRgb.Length ? _matRgb[m] : 0xB0A090) & 0xFFFFFF;
				part.Cull = _options.Cull && pr.Mat >= 0 && pr.Mat < _imported.Length && !_imported[pr.Mat].DoubleSided;
				part.Flat = FileNormals(p, smooth) == null;
				if (pr.Idx.Length == 0 || shown != null && Array.IndexOf(shown, p) < 0) continue;
				l.From[p] = l.Vertices;
				l.Vertices = checked(l.Vertices + (part.Flat ? pr.Idx.Length : pr.Pos.Length / 3));
				part.First = count; part.Count = pr.Idx.Length;
				count = checked(count + part.Count);
				indexed |= !part.Flat;
				if (part.Solid && !_options.Lightmap) continue;
				if (maps || _options.Lightmap) { var has = HasOf(p, part.Flat); part.Lacks = ATTRIBUTES & ~has; l.Has |= has; }
				var uv2 = SecondUv(p);
				if (!part.Solid) (part.Uo, part.Vo, part.UvStep, part.Wide) = VertexPack.UvGrid(pr.Uv, uv2 == null);
				if (uv2 != null) (part.U2o, part.V2o, part.Uv2Step, _) = VertexPack.UvGrid(uv2, false);
			}
			if (indexed) {
				if (l.Vertices <= 65535) l.Index16 = new ushort[count]; else l.Index32 = new uint[count];
				for (int p = 0; p < _prims.Count; p++) {
					ref var part = ref l.Parts[p]; var pr = _prims[p]; int vertices = pr.Pos.Length / 3;
					for (int k = 0; k < part.Count; k++) {
						int v = part.Flat ? k : pr.Idx[k];
						if (!part.Flat && (uint)v >= (uint)vertices) throw new IndexOutOfRangeException($"part {p} has no vertex {v}");
						if (l.Index16 != null) l.Index16[part.First + k] = (ushort)(l.From[p] + v); else l.Index32![part.First + k] = (uint)(l.From[p] + v);
					}
				}
			}
			_layouts.Add(l);
			return l;
		}

		private static MeshGeometry MeshOf(PackLayout l) =>
			new() { Vertices = l.Vertices, Index16 = l.Index16, Index32 = l.Index32, Parts = (MeshPart[])l.Parts.Clone(), Has = l.Has };

		// needs the node and joint matrices of the pose (ComputeGlobals, PoseJoints)
		private void Pack(MeshGeometry g, PackLayout l) {
			int n = l.Vertices;
			if (_packNrm.Length < n) { _packPos = new float[n * 3]; _packNrm = new uint[n]; _packTan = new ushort[n]; }
			var pos = _packPos;
			Span<float> all = stackalloc float[6] { float.MaxValue, float.MaxValue, float.MaxValue, float.MinValue, float.MinValue, float.MinValue };
			for (int p = 0; p < g.Parts.Length; p++) {
				ref var part = ref g.Parts[p];
				if (part.Count == 0) continue;
				var pr = _prims[p]; var idx = pr.Idx; int at = l.From[p];
				TransformPrim(pr);
				part.Turned = BoneOf(pr) == null && pr.Node >= 0 && pr.Node < _global.Length && GpuRasterizer.Mirrors(_global[pr.Node]);
				void Put(int to, int from) { pos[to * 3] = (float)_skx[from]; pos[to * 3 + 1] = (float)_sky[from]; pos[to * 3 + 2] = (float)_skz[from]; }
				if (part.Flat) {
					for (int t = 0; t < idx.Length; t += 3) {
						int a = idx[t], b = idx[t + 1], c = idx[t + 2];
						double ux = _skx[b] - _skx[a], uy = _sky[b] - _sky[a], uz = _skz[b] - _skz[a];
						double vx = _skx[c] - _skx[a], vy = _sky[c] - _sky[a], vz = _skz[c] - _skz[a];
						double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx, long1 = Math.Sqrt(nx * nx + ny * ny + nz * nz);
						Put(at + t, a); Put(at + t + 1, b); Put(at + t + 2, c);
						_packNrm[at + t] = _packNrm[at + t + 1] = _packNrm[at + t + 2] = long1 > 0 ? VertexPack.Normal((float)(nx / long1), (float)(ny / long1), (float)(nz / long1)) : VertexPack.Normal(0, 1, 0);
					}
					Array.Clear(_packTan, at, idx.Length);
				} else {
					int vertices = pr.Pos.Length / 3;
					TransformNormals(pr);
					if (part.Material >= 0) NodeNormals(pr);
					for (int v = 0; v < vertices; v++) { Put(at + v, v); _packNrm[at + v] = VertexPack.Normal((float)_snx[v], (float)_sny[v], (float)_snz[v]); }
					if (part.Material >= 0 && pr.Tan != null) {
						TransformNormals(pr, pr.Tan, 4);
						float side = MirroredNode(pr) ? -1 : 1;
						for (int v = 0; v < vertices; v++) _packTan[at + v] = VertexPack.Tangent(_packNrm[at + v], (float)_snx[v], (float)_sny[v], (float)_snz[v], side * pr.Tan[v * 4 + 3]);
					} else Array.Clear(_packTan, at, vertices);
				}
				// the box of the triangles, as ObjAddTriTex keeps it
				float x0 = float.MaxValue, y0 = x0, z0 = x0, x1 = float.MinValue, y1 = x1, z1 = x1;
				for (int k = 0; k < idx.Length; k++) {
					int v = (at + (part.Flat ? k : idx[k])) * 3;
					if (!float.IsFinite(pos[v] + pos[v + 1] + pos[v + 2])) continue;
					x0 = Math.Min(x0, pos[v]); y0 = Math.Min(y0, pos[v + 1]); z0 = Math.Min(z0, pos[v + 2]);
					x1 = Math.Max(x1, pos[v]); y1 = Math.Max(y1, pos[v + 1]); z1 = Math.Max(z1, pos[v + 2]);
				}
				(part.MinX, part.MinY, part.MinZ, part.MaxX, part.MaxY, part.MaxZ) = (x0, y0, z0, x1, y1, z1);
				all[0] = Math.Min(all[0], x0); all[1] = Math.Min(all[1], y0); all[2] = Math.Min(all[2], z0);
				all[3] = Math.Max(all[3], x1); all[4] = Math.Max(all[4], y1); all[5] = Math.Max(all[5], z1);
			}
			var grid = VertexPack.GridOf(all); g.Grid = grid;
			bool fresh = g.Packed == null;
			var bytes = g.Packed ??= new byte[checked(n * VertexPack.Bytes)];
			for (int v = 0; v < n; v++)
				VertexPack.WritePosition(bytes.AsSpan(v * VertexPack.PosBytes), grid, pos[v * 3], pos[v * 3 + 1], pos[v * 3 + 2], _packTan[v]);
			if (fresh) PackAttributes(bytes, l);
			else for (int v = 0; v < n; v++) MemoryMarshal.Write(bytes.AsSpan(VertexPack.AttrAt(n, v) + 8), in _packNrm[v]);
			g.Version++;
		}
		private void PackAttributes(byte[] bytes, PackLayout l) {
			for (int p = 0; p < l.Parts.Length; p++) {
				ref var part = ref l.Parts[p];
				if (part.Count == 0) continue;
				var pr = _prims[p]; var uv2 = SecondUv(p); var colors = part.Material >= 0 ? pr.Col : null;
				uint solid = (uint)(part.Rgb >> 16 | part.Rgb & 0xFF00 | (part.Rgb & 0xFF) << 16) | 0xFF000000;
				for (int k = 0, count = part.Flat ? part.Count : pr.Pos.Length / 3; k < count; k++) {
					int i = part.Flat ? pr.Idx[k] : k, v = l.From[p] + k;
					ulong uvs = part.Solid ? 0 : VertexPack.Uv(part.Uv, pr.Uv[i * 2], pr.Uv[i * 2 + 1]);
					if (uv2 != null) uvs |= VertexPack.Uv(part.Uv2, uv2[i * 2], uv2[i * 2 + 1]) << 32;
					VertexPack.WriteAttributes(bytes.AsSpan(VertexPack.AttrAt(l.Vertices, v)), uvs, _packNrm[v], part.Solid ? solid : colors?[i] ?? uint.MaxValue);
				}
			}
		}

		// the bind pose, shared by all objects; its bytes are made again when a renderer dropped them
		private MeshGeometry BindMesh(PackLayout l) {
			if (l.Bind != null && l.Bind.TryGetTarget(out var known)) return known;
			var g = MeshOf(l);
			ComputeGlobals(-1, 0);
			Pack(g, l);
			g.Restore = RestoreBind(Weak, _file, _sizes, _options, l.Smooth);
			l.Bind = new(g);
			return g;
		}
		private static Func<MeshGeometry, byte[]> RestoreBind(WeakReference<GltfModel> weak, string file, ModelImagePlan? sizes, ModelOptions options, bool smooth) => g => {
			int expected = g.Vertices * VertexPack.Bytes;
			try {
				var model = weak.TryGetTarget(out var alive) ? alive : Load(file, sizes, options);
				var bytes = model.BindBytes(smooth);
				if (bytes.Length == expected) return bytes;
				System.Diagnostics.Trace.TraceWarning($"Model changed on disk: {file}");
			} catch (Exception e) { System.Diagnostics.Trace.TraceWarning($"Model reload failed: {file} {e.Message}"); }
			return new byte[expected];
		};
		private byte[] BindBytes(bool smooth) {
			lock (_reloadLock) {
				var l = LayoutOf(smooth, null); var g = MeshOf(l);
				ComputeGlobals(-1, 0);
				Pack(g, l);
				return g.Packed!;
			}
		}

		private void EmitPacked(Lua3DScene scene, int objId, int[]? route, int anim, double time, bool mirror) {
			lock (_reloadLock) {
				ComputeGlobals(anim, time);
				GatherTargets(objId, route);
				for (int i = 0; i < _tgt.Count; i++) {
					int id = _tgt[i]; var mats = CollectionsMarshal.AsSpan(_tgtFp[i]);
					// none of its nodes moved: the mesh stays
					if (!_tgtHasFp[i] || !scene.PoseHolds(id, this, 0, mirror, route, mats, _smooth, true)) Show(scene, id, PartsOf(id, route), anim < 0, mirror);
					scene.StampPose(id, this, anim, time, 0, mirror, route, mats, _tgtHasFp[i], _smooth, true);
				}
			}
		}

		// put parts of the current pose into an object
		private void Show(Lua3DScene scene, int id, int[]? shown, bool bind, bool mirror) {
			if (!scene._objects.TryGetValue(id, out var o)) return;
			scene.Touch(o);
			var l = shown is { Length: 0 } ? null : LayoutOf(_smooth, bind ? null : shown);
			if (l == null || !(shown == null ? Array.Exists(l.Parts, p => p.Count > 0) : Array.Exists(shown, p => l.Parts[p].Count > 0))) { scene.ObjBegin(id); return; }
			var textures = TexturesIn(scene);
			if (!bind && o.Pose is { Own: { } own } pose && o.Mesh == own && ReferenceEquals(pose.Layout, l) && ReferenceEquals(o.MeshTex, textures)) {
				PutPose(own, l);
				o.MeshMirror = mirror;
				o.MeshChanged();
				scene.RtEdit();
				return;
			}
			MeshGeometry g;
			if (bind) g = BindMesh(l);
			else { g = MeshOf(l); g.Moves = true; PutPose(g, l); }
			scene.SetMesh(o, g, textures, bind ? shown : null, mirror, true);
			o.FileLooks = LooksIn(scene, shown, l);
			if (!bind) o.Pose = new PoseStamp { Own = g, Layout = l };
		}
	}
}
