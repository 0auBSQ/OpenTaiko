using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;

namespace OpenTaiko {
	// one pose of a model in an object: joint matrices and morph weights
	internal sealed class SkinPose {
		internal readonly SkinSet Set;
		internal readonly double[] Joints;      // 12 per joint, three rows
		internal readonly float[]?[] Morphs;    // weights per part, null: at rest
		internal int Version;
		internal SkinPose(SkinSet set) { Set = set; Joints = new double[set.Joints * 12]; Morphs = new float[]?[set.Parts.Length]; }
	}

	// what the vertex shader needs of the parts of one layout
	internal sealed class SkinSet {
		internal const int SHAPE_WIDTH = 2048, MORPHS = 16;
		internal struct Part {
			internal int Joint;                    // first joint of the part
			internal VertexPack.Grid Grid;         // of the file's positions
			internal int First, Triangles, Morph, PerTarget;   // first vertex, first triangle texel (-1: smooth), first morph texel, vertices per target
			internal bool Upright;                 // normals of a stretched node
			internal (int Joint, float X0, float Y0, float Z0, float X1, float Y1, float Z1)[] Reach;   // box of the vertices each joint moves
			internal bool Origin; internal double Pad; internal float[]? Swing;   // box: weights below 1, rounding, farthest move per target
		}
		internal static bool Made;                 // any model was posed with joints
		internal int Joints, Texels, Vertices;
		internal Part[] Parts = Array.Empty<Part>();
		internal bool Broken;                      // could not be read again
		internal Func<Data?> Read = () => null;
		internal Action<MeshGeometry, SkinPose> Write = (_, _) => { };
		// Shapes: RGBA32UI texels
		internal sealed record Data(byte[] Vertices, byte[] Skin, Array Indices, uint[] Shapes);
	}

	public sealed partial class GltfModel {
		private readonly Dictionary<PackLayout, SkinSet?> _skinSets = new();   // null: only the CPU can pose it

		// ---- morph weights ----
		private bool? _morphs;
		private bool HasMorphs => _morphs ??= _prims.Exists(p => p.Morphs != null);
		// weights of each part for a clip; those of the file where the clip has none
		private void MorphsAt(Anim? a, double time) {
			if (!HasMorphs) return;
			foreach (var pr in _prims) {
				if (pr.Morphs == null) continue;
				var w = new float[pr.Morphs.Length];
				MorphsAt(pr, a, time, w);
				pr.Now = Array.TrueForAll(w, v => v == 0) ? null : w;
			}
		}
		private static void MorphsAt(Prim pr, Anim? a, double time, Span<float> w) {
			w.Clear();
			if (pr.MorphWeights is { } rest) rest.AsSpan(0, Math.Min(rest.Length, w.Length)).CopyTo(w);
			if (a?.Morphs == null) return;
			foreach (var (node, keys) in a.Morphs) {
				if (node != pr.Node) continue;
				int s = keys.Stride, n = keys.Times.Length; var tm = keys.Times; var v = keys.Vals;
				double t = time >= tm[0] ? Math.Min(time, tm[n - 1]) : tm[0];
				int i = KeyAt(tm, t), j = Math.Min(i + 1, n - 1);
				double span = tm[j] - tm[i], f = span > 1e-9 ? (t - tm[i]) / span : 0;
				for (int k = 0; k < Math.Min(s, w.Length); k++) {
					if (keys.Interp == 2) {
						double p = v[(3 * i + 1) * s + k];
						if (j != i) {
							double q = v[(3 * j + 1) * s + k], f2 = f * f, f3 = f2 * f;
							p = (2 * f3 - 3 * f2 + 1) * p + (f3 - 2 * f2 + f) * span * v[(3 * i + 2) * s + k] + (3 * f2 - 2 * f3) * q + (f3 - f2) * span * v[3 * j * s + k];
						}
						w[k] = (float)p;
					} else w[k] = keys.Interp == 1 || j == i ? v[i * s + k] : (float)(v[i * s + k] + (v[j * s + k] - (double)v[i * s + k]) * f);
				}
			}
		}
		private float[] _shapePos = Array.Empty<float>(), _shapeNrm = Array.Empty<float>();
		private static float[] Shaped(float[] rest, Prim pr, Func<Morph, float[]?> of, ref float[] to) {
			if (pr.Now == null) return rest;
			if (to.Length != rest.Length) to = new float[rest.Length];
			rest.CopyTo(to, 0);
			for (int m = 0; m < pr.Now.Length; m++)
				if (pr.Now[m] is var w && w != 0 && of(pr.Morphs![m]) is { } d) for (int i = 0; i < to.Length; i++) to[i] += w * d[i];
			return to;
		}
		private float[] PosOf(Prim pr) => Shaped(pr.Pos, pr, m => m.Pos, ref _shapePos);
		private float[] NrmOf(Prim pr) => Shaped(pr.Nrm!, pr, m => m.Nrm, ref _shapeNrm);

		// ---- a pose for the shader ----
		private bool Placed(Prim pr) => BoneOf(pr) == null && pr.Node >= 0 && pr.Node < _global.Length;

		private SkinSet? SkinOf(PackLayout l) {
			if (_skinSets.TryGetValue(l, out var known)) return known;
			if (_skinSets.Count > 512) _skinSets.Clear();
			return _skinSets[l] = MakeSkin(l);
		}
		private SkinSet? MakeSkin(PackLayout l) {
			var set = new SkinSet { Parts = new SkinSet.Part[l.Parts.Length], Vertices = l.Vertices };
			var skinAt = new Dictionary<int, int>(); var nodeAt = new Dictionary<int, int>();
			var boxes = new Dictionary<int, float[]>();   // per first joint: parts that move together share a grid
			long texels = 0;
			for (int p = 0; p < l.Parts.Length; p++) {
				if (l.Parts[p].Count == 0) continue;
				var pr = _prims[p]; ref var part = ref set.Parts[p];
				var bones = BoneOf(pr); int nv = pr.Pos.Length / 3;
				if (bones != null) { if (!skinAt.TryGetValue(pr.Skin, out part.Joint)) { skinAt[pr.Skin] = part.Joint = set.Joints; set.Joints += bones.Length; } }
				else if (!nodeAt.TryGetValue(Placed(pr) ? pr.Node : -1, out part.Joint)) { nodeAt[Placed(pr) ? pr.Node : -1] = part.Joint = set.Joints; set.Joints++; }
				if (set.Joints > 65535) return null;
				part.First = l.From[p]; part.Triangles = part.Morph = -1; part.PerTarget = nv;
				part.Upright = Placed(pr) && l.Parts[p].Material >= 0 && !l.Parts[p].Flat;
				if (l.Parts[p].Flat) { part.Triangles = (int)Math.Min(texels, int.MaxValue); texels += l.Parts[p].Count / 3 + 2L * nv; }
				if (pr.Morphs != null) { part.Morph = (int)Math.Min(texels, int.MaxValue); texels += (long)nv * pr.Morphs.Length; }
				if (!boxes.TryGetValue(part.Joint, out var box)) boxes[part.Joint] = box = new[] { float.MaxValue, float.MaxValue, float.MaxValue, float.MinValue, float.MinValue, float.MinValue };
				if (!ReachOf(pr, bones?.Length ?? 0, ref part, box)) return null;
			}
			if (texels > SkinSet.SHAPE_WIDTH * SkinSet.SHAPE_WIDTH) return null;
			foreach (ref var part in set.Parts.AsSpan()) if (part.Reach != null) part.Grid = VertexPack.GridOf(boxes[part.Joint]);
			set.Texels = (int)texels;
			var weak = Weak; var (file, sizes, options, smooth, shown) = (_file, _sizes, _options, l.Smooth, l.Shown);
			(GltfModel, PackLayout) Now() {
				if (weak.TryGetTarget(out var alive)) return (alive, l);
				var model = Load(file, sizes, options);
				lock (model._reloadLock) return (model, model.LayoutOf(smooth, model.SameParts(shown)));
			}
			set.Read = () => { var (m, at) = Now(); lock (m._reloadLock) return m.SkinData(at, set); };
			set.Write = (g, pose) => { var (m, at) = Now(); lock (m._reloadLock) m.PoseOnCpu(g, pose, at); };
			SkinSet.Made = true;
			return set;
		}
		// the same array for the same parts
		private int[]? SameParts(int[]? shown) {
			if (shown == null) return null;
			foreach (var known in _partSets) if (shown.AsSpan().SequenceEqual(known)) return known;
			_partSets.Add(shown);
			return shown;
		}

		// false: weights the shader cannot take
		private static bool ReachOf(Prim pr, int joints, ref SkinSet.Part part, float[] box) {
			int nv = pr.Pos.Length / 3; double least = 1, most = 1, far = 0;
			var reach = new Dictionary<int, float[]>();
			void Grow(float[] b, float x, float y, float z) {
				b[0] = Math.Min(b[0], x); b[1] = Math.Min(b[1], y); b[2] = Math.Min(b[2], z); b[3] = Math.Max(b[3], x); b[4] = Math.Max(b[4], y); b[5] = Math.Max(b[5], z);
			}
			float[] Of(int j) { if (!reach.TryGetValue(j, out var b)) reach[j] = b = new[] { float.MaxValue, float.MaxValue, float.MaxValue, float.MinValue, float.MinValue, float.MinValue }; return b; }
			var used = new bool[nv];
			foreach (int v in pr.Idx) used[v] = true;
			for (int v = 0; v < nv; v++) {
				float x = pr.Pos[v * 3], y = pr.Pos[v * 3 + 1], z = pr.Pos[v * 3 + 2];
				if (!float.IsFinite(x + y + z)) return false;
				Grow(box, x, y, z);
				if (!used[v]) continue;
				far = Math.Max(far, Math.Max(Math.Abs(x), Math.Max(Math.Abs(y), Math.Abs(z))));
				if (joints == 0) { Grow(Of(0), x, y, z); continue; }
				double sum = 0;
				for (int k = 0; k < 4; k++) {
					float w = pr.Wt[v * 4 + k]; int j = pr.Jt[v * 4 + k];
					if (!(w >= 0 && w <= 1.001f)) return false;
					if (w == 0 || (uint)j >= (uint)joints) continue;
					sum += w; Grow(Of(j), x, y, z);
				}
				least = Math.Min(least, sum); most = Math.Max(most, sum);
			}
			if (most > 1.01) return false;
			part.Origin = least < .999;
			part.Pad = Math.Max(most - 1, part.Origin ? 0 : 1 - least) * far;
			part.Reach = reach.Select(r => (r.Key, r.Value[0], r.Value[1], r.Value[2], r.Value[3], r.Value[4], r.Value[5])).ToArray();
			if (pr.Morphs != null) part.Swing = Array.ConvertAll(pr.Morphs, m => m.Pos == null ? 0 : m.Pos.Max(Math.Abs));
			return true;
		}

		// the pose of ComputeGlobals or PoseJoints; the vertices follow when the CPU reads them
		private void PutPose(MeshGeometry g, PackLayout l) {
			if (SkinOf(l) is not { } set) { g.Skin = null; g.Behind = false; Pack(g, l); return; }
			var pose = g.Skin?.Set == set ? g.Skin : g.Skin = new SkinPose(set);
			for (int p = 0; p < set.Parts.Length; p++) {
				ref var part = ref set.Parts[p];
				if (part.Reach == null) continue;
				var pr = _prims[p]; var to = pose.Joints; int at = part.Joint * 12;
				void Row(double[] m, int j) { for (int r = 0; r < 3; r++) for (int c = 0; c < 4; c++) to[at + j * 12 + r * 4 + c] = m[c * 4 + r]; }
				if (BoneOf(pr) is { } bones) for (int j = 0; j < bones.Length; j++) Row(bones[j], j);
				else if (Placed(pr)) Row(_global[pr.Node], 0);
				else { Array.Clear(to, at, 12); to[at] = to[at + 5] = to[at + 10] = 1; }
				pose.Morphs[p] = pr.Now;
				if (pr.Now != null && pr.Now.Count(w => w != 0) > SkinSet.MORPHS) { g.Skin = null; g.Behind = false; Pack(g, l); return; }
				g.Parts[p].Turned = Placed(pr) && GpuRasterizer.Mirrors(_global[pr.Node]);
				Reach(ref g.Parts[p], part, to, pr.Now);
			}
			pose.Version++;
			g.Behind = true;
			g.Version++;
		}
		// a box that holds the posed part
		private static void Reach(ref MeshPart g, in SkinSet.Part part, double[] joints, float[]? morphs) {
			double swing = part.Pad;
			if (morphs != null) for (int m = 0; m < morphs.Length; m++) swing += Math.Abs(morphs[m]) * part.Swing![m];
			Span<double> lo = stackalloc double[3], hi = stackalloc double[3];
			lo.Fill(part.Origin ? 0 : double.MaxValue); hi.Fill(part.Origin ? 0 : double.MinValue);
			foreach (var (joint, x0, y0, z0, x1, y1, z1) in part.Reach) {
				int at = (part.Joint + joint) * 12;
				for (int r = 0; r < 3; r++, at += 4) {
					double a = joints[at], b = joints[at + 1], c = joints[at + 2];
					double mid = a * (x0 + (double)x1) / 2 + b * (y0 + (double)y1) / 2 + c * (z0 + (double)z1) / 2 + joints[at + 3];
					double half = Math.Abs(a) * ((double)x1 - x0) / 2 + Math.Abs(b) * ((double)y1 - y0) / 2 + Math.Abs(c) * ((double)z1 - z0) / 2 + (Math.Abs(a) + Math.Abs(b) + Math.Abs(c)) * swing;
					lo[r] = Math.Min(lo[r], mid - half); hi[r] = Math.Max(hi[r], mid + half);
				}
			}
			(g.MinX, g.MinY, g.MinZ) = (MathF.BitDecrement((float)lo[0]), MathF.BitDecrement((float)lo[1]), MathF.BitDecrement((float)lo[2]));
			(g.MaxX, g.MaxY, g.MaxZ) = (MathF.BitIncrement((float)hi[0]), MathF.BitIncrement((float)hi[1]), MathF.BitIncrement((float)hi[2]));
		}

		// vertices of a pose that only had its joints
		private void PoseOnCpu(MeshGeometry g, SkinPose pose, PackLayout l) {
			for (int p = 0; p < pose.Set.Parts.Length; p++) {
				ref var part = ref pose.Set.Parts[p];
				if (part.Reach == null) continue;
				var pr = _prims[p]; var from = pose.Joints; int at = part.Joint * 12;
				void Row(double[] m, int j) { for (int r = 0; r < 3; r++) for (int c = 0; c < 4; c++) m[c * 4 + r] = from[at + j * 12 + r * 4 + c]; }
				if (BoneOf(pr) is { } bones) for (int j = 0; j < bones.Length; j++) Row(bones[j], j);
				else if (Placed(pr)) Row(_global[pr.Node], 0);
				pr.Now = pose.Morphs[p];
			}
			int version = g.Version;
			Pack(g, l);
			g.Version = version;
		}

		// ---- static data for the card ----
		private SkinSet.Data SkinData(PackLayout l, SkinSet set) {
			int n = l.Vertices;
			var bytes = new byte[checked(n * VertexPack.Bytes)]; var skin = new byte[checked(n * 16)]; var shapes = new uint[(set.Texels + SkinSet.SHAPE_WIDTH - 1) / SkinSet.SHAPE_WIDTH * SkinSet.SHAPE_WIDTH * 4];
			if (_packNrm.Length < n) { _packPos = new float[n * 3]; _packNrm = new uint[n]; _packTan = new ushort[n]; }
			Span<ushort> q = stackalloc ushort[8];   // joints, weights
			for (int p = 0; p < set.Parts.Length; p++) {
				ref var part = ref set.Parts[p];
				if (part.Reach == null) continue;
				var pr = _prims[p]; bool flat = part.Triangles >= 0; int nv = pr.Pos.Length / 3, joints = BoneOf(pr)?.Length ?? 0;
				for (int k = 0, count = flat ? pr.Idx.Length : nv; k < count; k++) {
					int v = flat ? pr.Idx[k] : k, at = part.First + k;
					ushort tangent = 0; uint normal = _packNrm[at] = flat ? VertexPack.Normal(0, 1, 0) : VertexPack.Normal(pr.Nrm![v * 3], pr.Nrm[v * 3 + 1], pr.Nrm[v * 3 + 2]);
					if (!flat && l.Parts[p].Material >= 0 && pr.Tan is { } t) tangent = VertexPack.Tangent(normal, t[v * 4], t[v * 4 + 1], t[v * 4 + 2], t[v * 4 + 3]);
					VertexPack.WritePosition(bytes.AsSpan(at * VertexPack.PosBytes), part.Grid, pr.Pos[v * 3], pr.Pos[v * 3 + 1], pr.Pos[v * 3 + 2], tangent);
					Weights(pr, v, joints, q);
					for (int i = 0; i < 8; i++) BinaryPrimitives.WriteUInt16LittleEndian(skin.AsSpan(at * 16 + i * 2), q[i]);
				}
				if (flat) {
					int corners = part.Triangles + pr.Idx.Length / 3;
					for (int k = 0; k < pr.Idx.Length; k++) shapes[(part.Triangles + k / 3) * 4 + k % 3] = (uint)(corners + pr.Idx[k] * 2);
					for (int v = 0, at = corners * 4; v < nv; v++, at += 8) {
						for (int i = 0; i < 3; i++) shapes[at + i] = BitConverter.SingleToUInt32Bits(pr.Pos[v * 3 + i]);
						shapes[at + 3] = (uint)v;
						Weights(pr, v, joints, q);
						for (int i = 0; i < 4; i++) shapes[at + 4 + i] = q[i * 2] | (uint)q[i * 2 + 1] << 16;
					}
				}
				for (int m = 0; m < (pr.Morphs?.Length ?? 0); m++) {
					var (dp, dn) = (pr.Morphs![m].Pos, pr.Morphs[m].Nrm);
					static uint Half(float[]? a, int i, float[]? b, int j) => BitConverter.HalfToUInt16Bits((Half)(a?[i] ?? 0)) | (uint)BitConverter.HalfToUInt16Bits((Half)(b?[j] ?? 0)) << 16;
					for (int v = 0, at = (part.Morph + m * nv) * 4; v < nv; v++, at += 4) {
						shapes[at] = Half(dp, v * 3, dp, v * 3 + 1); shapes[at + 1] = Half(dp, v * 3 + 2, dn, v * 3); shapes[at + 2] = Half(dn, v * 3 + 1, dn, v * 3 + 2);
					}
				}
			}
			PackAttributes(bytes, l);
			Array indices = (Array?)l.Index16 ?? l.Index32 ?? (Array)(n <= 65535 ? Enumerable.Range(0, n).Select(i => (ushort)i).ToArray() : Enumerable.Range(0, n).Select(i => (uint)i).ToArray());
			return new(bytes, skin, indices, shapes);
		}
		// four joints, then their weights in 1/65535; the rounding goes into the largest
		private static void Weights(Prim pr, int v, int joints, Span<ushort> q) {
			q.Clear();
			if (joints == 0) { q[4] = 65535; return; }
			double sum = 0; int whole = 0, best = 4;
			for (int k = 0; k < 4; k++) {
				float w = pr.Wt[v * 4 + k]; int j = pr.Jt[v * 4 + k];
				if (w <= 0 || (uint)j >= (uint)joints) continue;
				q[k] = (ushort)j; q[4 + k] = (ushort)Math.Min(65535, Math.Round(w * 65535.0));
				sum += w; whole += q[4 + k];
				if (q[4 + k] > q[best]) best = 4 + k;
			}
			q[best] = (ushort)Math.Clamp(q[best] + (int)Math.Round(sum * 65535) - whole, 0, 65535);
		}

		// ---- the posed model in its objects ----
		// needs ComputeGlobals; model: what the stamp names
		private void PlacePose(Lua3DScene scene, int objId, double x, double y, double z, double yawDeg, double scale, object? stamp = null, double revision = 0) {
			bool mirror = scale < 0, packed = Packs(scale);
			double shadeYaw = _shadeYawStep > 0 ? Math.Round(yawDeg / _shadeYawStep) * _shadeYawStep : yawDeg;
			int[]? route = RouteTo(objId);
			if (packed) {
				GatherTargets(objId, route);
				foreach (int id in _tgt) {
					Show(scene, id, PartsOf(id, route), false, mirror);
					if (stamp != null) scene.StampPose(id, stamp, -2, revision, 0, mirror, route, smooth: _smooth, packed: true);
					scene.ShadeModel(id, shadeYaw);
					scene.PlaceModel(id, x, y, z, yawDeg, scale);
				}
				return;
			}
			_tgt.Clear(); _tgtHasFp.Clear(); _tgtKeep.Clear();
			AddTarget(objId);
			for (int pi = 0; pi < _prims.Count; pi++) AddTarget(route != null ? route[pi] : objId);
			foreach (int id in _tgt) scene.ObjBegin(id);
			ModelPlacement.Light(shadeYaw, out double lx, out double ly, out double lz);
			int tb = TexBase(scene);
			for (int pi = 0; pi < _prims.Count; pi++) {
				var pr = _prims[pi];
				TransformPrim(pr);
				WritePrim(scene, route != null ? route[pi] : objId, pr, TexId(scene, tb, pr.Mat >= 0 && pr.Mat < _matRgb.Length ? pr.Mat : 0), lx, ly, lz, mirror ? -1 : 1);
			}
			foreach (int id in _tgt) {
				if (stamp != null) scene.StampPose(id, stamp, -2, revision, shadeYaw, mirror, route, smooth: _smooth);
				scene.PlaceModel(id, x, y, z, yawDeg, scale);
			}
		}
	}
}
