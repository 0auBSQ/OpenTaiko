using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace OpenTaiko {
	// poses as numbers, for ModelAnimator: per node T xyz, R xyzw, S xyz, then the morph weights of every part
	public sealed partial class GltfModel {
		internal const int NODE = 10;

		private static string[]? MorphNames(JsonElement mesh, int count) {
			if (!GltfWarnings.Has(mesh, "extras", JsonValueKind.Object, out var extras)) return null;
			var names = GltfWarnings.List(extras, "targetNames");
			return Enumerable.Range(0, count).Select(i => i < names.Length && names[i].ValueKind == JsonValueKind.String ? names[i].GetString()! : "").ToArray();
		}
		private List<string>? _morphNames;
		private (int Part, int Target, string Name)[]? _morphSlots;
		internal (int Part, int Target, string Name)[] MorphSlots => _morphSlots ??= _prims.SelectMany((pr, p) => Enumerable.Range(0, pr.Morphs?.Length ?? 0)
			.Select(m => (p, m, pr.MorphNames?[m] is { Length: > 0 } name ? name : "morph" + m))).ToArray();
		internal List<string> AllMorphs => _morphNames ??= MorphSlots.Select(s => s.Name).Distinct().ToList();
		/// <summary>Number of morph targets with different names.</summary>
		public int MorphCount() => AllMorphs.Count;
		/// <summary>Name of a morph target, "morph" and its number when the file has none.</summary>
		public string MorphName(int i) => i >= 0 && i < AllMorphs.Count ? AllMorphs[i] : "";

		internal int NodeCount => _nodes.Length;
		internal int[] NodesInOrder => _order;
		internal int ParentOf(int node) => _parent[node];
		internal int PartNode(int part) => _prims[part].Node;
		internal int PoseSize => _nodes.Length * NODE + MorphSlots.Length;
		/// <summary>node of a joint number or of a node name, -1 none.</summary>
		internal int NodeOf(object? joint) => joint switch {
			string name => Array.IndexOf(_nodeNames, name),
			long or int or double => Convert.ToInt32(joint) is var j && j >= 0 && j < _jointNodes.Length ? _jointNodes[j] : -1,
			_ => -1,
		};
		internal int ClipOf(object? clip) => clip switch {
			string name => _anims.FindIndex(a => a.Name == name),
			long or int or double => Convert.ToInt32(clip) is var i && i >= 0 && i < _anims.Count ? i : -1,
			_ => -1,
		};

		// scratch: _tT, _tR, _tS
		private void SampleTrs(Anim? a, int node, double time) {
			var n = _nodes[node];
			n.T.CopyTo(_tT, 0); n.R.CopyTo(_tR, 0); n.S.CopyTo(_tS, 0);
			if (a != null) SampleNode(a, node, time);
		}
		/// <summary>the pose of a clip, -1: at rest.</summary>
		internal void SamplePose(int anim, double time, double[] to) {
			var a = anim >= 0 ? _anims[anim] : null;
			for (int i = 0; i < _nodes.Length; i++) {
				SampleTrs(a, i, time);
				_tT.CopyTo(to, i * NODE); _tR.CopyTo(to, i * NODE + 3); _tS.CopyTo(to, i * NODE + 7);
			}
			var slots = MorphSlots; int at = _nodes.Length * NODE;
			for (int s = 0; s < slots.Length;) {
				var pr = _prims[slots[s].Part];
				var w = new float[pr.Morphs!.Length];
				MorphsAt(pr, a, time, w);
				foreach (float v in w) to[at + s++] = v;
			}
		}
		/// <summary>place and turn (xyzw) of a node in model space.</summary>
		internal void NodeAt(int anim, double time, int node, Span<double> place, Span<double> turn) {
			var a = anim >= 0 ? _anims[anim] : null;
			var m = new double[16]; var t = new double[16]; var up = new double[16];
			SampleTrs(a, node, time); TRS(_tT, _tR, _tS, m);
			for (int p = _parent[node]; p >= 0; p = _parent[p]) { SampleTrs(a, p, time); TRS(_tT, _tR, _tS, up); Mul(up, m, t); (m, t) = (t, m); }
			PlaceOf(m, place, turn);
		}
		internal static void PlaceOf(double[] m, Span<double> place, Span<double> turn) {
			var t = new double[3]; var r = new double[4]; var s = new double[3];
			Decompose(m, t, r, s);
			t.CopyTo(place); r.CopyTo(turn);
		}
		/// <summary>column-major matrix of a node of a pose under its parent's, null: a root.</summary>
		internal void Under(double[]? parent, double[] pose, int node, double[] to) {
			Array.Copy(pose, node * NODE, _tT, 0, 3); Array.Copy(pose, node * NODE + 3, _tR, 0, 4); Array.Copy(pose, node * NODE + 7, _tS, 0, 3);
			if (parent == null) { TRS(_tT, _tR, _tS, to); return; }
			TRS(_tT, _tR, _tS, _jt);
			Mul(parent, _jt, to);
		}

		/// <summary>Put an animator's pose into an object and place it as Pose does.</summary>
		internal void PoseFrom(ModelAnimator from, double revision, double[][] globals, float[] morphs, Lua3DScene scene, int objId, double x, double y, double z, double yawDeg, double scale) {
			bool mirror = scale < 0, packed = Packs(scale);
			double shadeYaw = _shadeYawStep > 0 ? Math.Round(yawDeg / _shadeYawStep) * _shadeYawStep : yawDeg;
			int[]? route = RouteTo(objId);
			bool Current(int id) => scene.PoseIsCurrent(id, from, -2, revision, packed ? 0 : shadeYaw, mirror, route, _smooth, packed);
			if (Current(objId) && (route == null || _partObj.Values.All(Current))) {
				void Place(int id) {
					if (packed) scene.ShadeModel(id, shadeYaw);
					scene.PlaceModel(id, x, y, z, yawDeg, scale);
				}
				Place(objId);
				if (route != null) foreach (int id in _partObj.Values) if (id != objId) Place(id);
				return;
			}
			lock (_reloadLock) {
				for (int i = 0; i < _nodes.Length; i++) Array.Copy(globals[i], _global[i], 16);
				foreach (var sk in _skins)
					for (int j = 0; j < sk.Joints.Length; j++) Mul(_global[sk.Joints[j]], sk.Ibm[j], sk.Bone[j]);
				int at = 0;
				foreach (var pr in _prims) {
					if (pr.Morphs == null) continue;
					var w = morphs[at..(at += pr.Morphs.Length)];
					pr.Now = Array.TrueForAll(w, v => v == 0) ? null : w;
				}
				PlacePose(scene, objId, x, y, z, yawDeg, scale, from, revision);
			}
		}

		/// <summary>Matrix of joint <paramref name="j"/> in model space at a clip and time (-1: at rest), 16 numbers row by row as for
		/// ObjSetTransform16.</summary>
		public (double, double, double, double, double, double, double, double, double, double, double, double, double, double, double, double) JointMatrix(int anim, double time, int j) {
			if (anim < 0 || anim >= _anims.Count) { anim = -1; time = 0; }
			ComputeGlobals(anim, time);
			return Rows(j >= 0 && j < _jointNodes.Length ? _global[_jointNodes[j]] : null);
		}
		internal static (double, double, double, double, double, double, double, double, double, double, double, double, double, double, double, double) Rows(double[]? m) =>
			m == null ? (1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1)
			: (m[0], m[4], m[8], m[12], m[1], m[5], m[9], m[13], m[2], m[6], m[10], m[14], m[3], m[7], m[11], m[15]);
	}
}
