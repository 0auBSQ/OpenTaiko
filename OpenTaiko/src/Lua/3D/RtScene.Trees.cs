using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace OpenTaiko {
	// triangles and trees, shared by the objects that show the same mesh
	internal sealed partial class RtScene {
		internal sealed class Tree {
			public float[] Nodes = Array.Empty<float>(); public int NodeCount;
			public float[] Tris = Array.Empty<float>(); public int TriCount;
			public float[]? Norms;        // corner normals, smooth objects only
			public int[] Order = Array.Empty<int>();
			public double Cost0;          // node area sum of the last full build (a refit that grows it too much rebuilds)
			public long[] TexIds = Array.Empty<long>();   // slot keys
			public int NodeBase, TriBase;
			public bool Dirty;            // rebuilt in place since it was copied
			internal bool Kept;           // Nodes and Order belong to the mesh too
			internal int Users, Listed;
			internal MeshKey? Key;
			internal Job? Work;
			// for the GPU, see RtScene.Wide.cs
			public uint[] Wide = Array.Empty<uint>(); public int[] WideOrder = Array.Empty<int>();
			public int WideCount, WideDepth, WideBase, WideRoom;
			public bool Packed;
		}
		internal readonly record struct MeshKey(MeshGeometry Mesh, int Version, string Parts, string Textures, bool Mirror, bool Smooth, double Yaw);
		private readonly Dictionary<MeshKey, Tree> _shared = new();
		private readonly List<Tree> _trees = new();
		private int _listing;
		/// <summary>Trees of the shown objects, in the order of their triangles.</summary>
		internal List<Tree> Trees => _trees;
		/// <summary>Trees changed in place since ClearChanges.</summary>
		internal readonly List<Tree> Touched = new();
		/// <summary>The GPU tracer reads Trees: Geo stays empty.</summary>
		internal bool NoGeo;

		private static string Names(int[]? list) => list == null ? "" : string.Join(' ', list);
		private MeshKey KeyOf(SceneObject o, int[]? parts) => new(o.Mesh!, Posed(o) ? -1 : o.Mesh!.Version, Names(o.MeshParts) + (parts == null ? "" : "/" + Names(parts)), Names(o.MeshTex), o.MeshMirror, o.VnOn, o.MeshShade ? o.ShadeYaw : double.MinValue);

		// the tree of the object's mesh when another object has it, else a tree of its own to fill. True: nothing left to do
		private bool Share(Entry e, SceneObject o, bool baked) {
			MeshKey? key = o.Mesh != null && o.Kind == 2 && !baked && !Alone ? KeyOf(o, e.Parts) : null;
			if (key is { } k && _shared.TryGetValue(k, out var there)) {
				if (there != e.B) { Leave(e); e.B = there; there.Users++; }
				return true;
			}
			// moved vertices: the other objects of the mesh follow
			bool moved = e.B.Key is { } old && key is { } now && old with { Version = now.Version } == now;
			if (e.B.Users > 1 && !moved) { Leave(e); e.B = new Tree { Users = 1 }; }
			if (e.B.Key is { } was) _shared.Remove(was);
			e.B.Key = key;
			if (key is { } to) _shared[to] = e.B;
			return false;
		}
		private void Leave(Entry e) {
			var t = e.B;
			if (--t.Users > 0) return;
			if (t.Key is { } k) _shared.Remove(k);
			t.Key = null; t.Work = null;
		}

		private void Stamp(Entry e, SceneObject o, bool baked) {
			e.Kind = o.Kind; e.N = o.N; e.GeomVersion = o.GeomVersion; e.ShadeYaw = o.ShadeYaw; e.Baked = baked;
			e.XfNull = o.Transform == null;
			if (baked && !e.XfNull) Array.Copy(o.Transform!, e.Xf, 12);
		}

		// ── trees that stay with their mesh ──
		private sealed class KeptTree { public int Version, Count; public float[] Nodes = null!; public int[] Order = null!; public double Cost; }
		private static readonly ConditionalWeakTable<MeshGeometry, Dictionary<string, KeptTree>> s_kept = new();
		private static string KeptName(MeshKey k) => k.Mirror ? k.Parts + "-" : k.Parts;

		private static bool TakeKept(Tree t, int n) {
			if (t.Key is not { Version: >= 0 } k || !s_kept.TryGetValue(k.Mesh, out var all)) return false;
			lock (all) {
				if (!all.TryGetValue(KeptName(k), out var kept) || kept.Version != k.Version || kept.Order.Length < n) return false;
				t.Nodes = kept.Nodes; t.NodeCount = kept.Count; t.Order = kept.Order; t.Cost0 = kept.Cost; t.Kept = true;
				return true;
			}
		}
		private static void Keep(Tree t) {
			if (t.Key is not { Version: >= 0 } k || k.Mesh.Moves) return;
			var all = s_kept.GetOrCreateValue(k.Mesh);
			lock (all) all[KeptName(k)] = new KeptTree { Version = k.Version, Count = t.NodeCount, Nodes = t.Nodes, Order = t.Order, Cost = t.Cost0 };
			t.Kept = true;
		}

		// ── builds beside the frame ──
		/// <summary>From this many triangles on a tree is built by a worker.</summary>
		internal const int WorkerTris = 4096;
		/// <summary>Build every tree before Update returns.</summary>
		internal bool Wait = true;
		/// <summary>Every object has its own tree: Flatten and MarkSolids number triangles by object.</summary>
		internal bool Alone;
		internal sealed class Job {
			public Task Run = null!;
			public float[] Boxes = null!, Nodes = Array.Empty<float>(); public int[] Order = null!;
			public int Count, NodeCount; public double Cost;
			public float[]? Src, Norms; public long[] TexIds = null!;   // Src null: the tree has its triangles already
		}
		private readonly List<Tree> _building = new();
		internal bool Building => _building.Count > 0;
		/// <summary>A worker is done: Update puts its tree in.</summary>
		internal bool TreesReady { get { foreach (var t in _building) if (t.Work == null || t.Work.Run.IsCompleted) return true; return false; } }

		private void Begin(Tree t, int n, float[]? src, float[]? norms, long[] texIds) {
			var job = new Job { Boxes = _boxes.AsSpan(0, n * 6).ToArray(), Order = new int[n], Count = n, Src = src, Norms = norms, TexIds = texIds };
			job.Run = Task.Run(() => {
				job.NodeCount = Build(job.Boxes, n, job.Order, ref job.Nodes, BlasDepth);
				job.Cost = NodeAreaSum(job.Nodes, job.NodeCount);
			});
			t.Work = job;
			if (!_building.Contains(t)) _building.Add(t);
		}

		// true when a tree changed its size
		private bool TakeBuilt() {
			bool layout = false;
			for (int i = _building.Count - 1; i >= 0; i--) {
				var t = _building[i]; var job = t.Work;
				if (job != null && !job.Run.IsCompleted) continue;
				_building.RemoveAt(i); t.Work = null;
				if (job == null) continue;
				job.Run.GetAwaiter().GetResult();
				Builds++; layout = true;
				if (job.Src == null) { Reorder(t, job); continue; }
				t.Nodes = job.Nodes; t.NodeCount = job.NodeCount; t.Order = job.Order; t.Cost0 = job.Cost; t.Kept = false;
				t.TexIds = job.TexIds;
				Fill(t, job.Src, job.Norms, job.Count);
				Keep(t);
			}
			return layout;
		}

		// source triangles into leaf order
		private static void Fill(Tree t, float[] src, float[]? norms, int n) {
			if (t.Tris.Length < n * TRI) t.Tris = new float[n * TRI];
			for (int j = 0; j < n; j++) Array.Copy(src, t.Order[j] * TRI, t.Tris, j * TRI, TRI);
			if (norms != null) {
				if (t.Norms == null || t.Norms.Length < n * NRM) t.Norms = new float[n * NRM];
				for (int j = 0; j < n; j++) Array.Copy(norms, t.Order[j] * NRM, t.Norms, j * NRM, NRM);
			} else t.Norms = null;
			t.TriCount = n; t.Packed = false;
		}

		// a better tree for the triangles there are, which may have moved since
		private void Reorder(Tree t, Job job) {
			int n = job.Count;
			if (t.TriCount != n || t.NodeCount == 0) return;
			var at = new int[n];
			for (int j = 0; j < n; j++) at[t.Order[j]] = j;
			var tris = new float[n * TRI]; var norms = t.Norms == null ? null : new float[n * NRM];
			if (_boxes.Length < n * 6) _boxes = new float[n * 6];
			for (int j = 0; j < n; j++) {
				int s = job.Order[j];
				Array.Copy(t.Tris, at[s] * TRI, tris, j * TRI, TRI);
				if (norms != null) Array.Copy(t.Norms!, at[s] * NRM, norms, j * NRM, NRM);
				TriBox(tris, j, _boxes.AsSpan(s * 6, 6));
			}
			t.Tris = tris; t.Norms = norms; t.Order = job.Order; t.Nodes = job.Nodes; t.NodeCount = job.NodeCount; t.Kept = false; t.Packed = false;
			Refit(t.Nodes, t.NodeCount, _boxes, t.Order);
			t.Cost0 = NodeAreaSum(t.Nodes, t.NodeCount);
		}

		private static void TriBox(float[] f, int j, Span<float> box) {
			int b = j * TRI;
			for (int a = 0; a < 3; a++) {
				double s = f[b + a], p = s + f[b + 3 + a], q = s + f[b + 6 + a];
				box[a] = Down(Math.Min(s, Math.Min(p, q))); box[a + 3] = Up(Math.Max(s, Math.Max(p, q)));
			}
		}

		// new numbers for the texture slots in use
		private void ResetSlots() {
			var old = _slotIds.ToArray();
			var index = new Dictionary<long, int>(_slotOf);
			_slotIds.Clear(); _slotOf.Clear();
			Array.Clear(_slotPix); Array.Clear(_slotUsed);      // every slot is seen afresh
			var to = new float[old.Length];
			void Move(float[] tris, int n, long[] keys) {
				foreach (long key in keys) to[index[key]] = SlotOfKey(key);
				for (int j = 0; j < n; j++) { ref float s = ref tris[j * TRI + 10]; if (s >= 0) s = to[(int)s]; }
			}
			var seen = new HashSet<Tree>();
			foreach (var e in _objs.Values) {
				if (!seen.Add(e.B)) continue;
				if (e.NodeCount > 0) Move(e.Tris, e.TriCount, e.TexIds);
				if (e.B.Work?.Src is { } src) Move(src, e.B.Work.Count, e.B.Work.TexIds);
			}
			_relayout = true;
			TexLayoutChanged = true;
		}
		private bool _relayout;
	}
}
