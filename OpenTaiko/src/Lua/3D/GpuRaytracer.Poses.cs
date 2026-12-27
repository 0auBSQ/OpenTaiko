using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// models with joints: posed by a kernel, the boxes of their trees fitted again
	internal sealed partial class GpuRaytracer {
		private const int PosesAFrame = 8;
		private const int VertWords = 8, TriWords = 5, NodeWords = 4;   // as in ray_pose.comp

		// vertices at rest, shared by the poses of a model
		private sealed class PoseSet { internal Task<(uint[] Verts, int[] Index)?>? Read; internal int[]? Index; internal uint Buf; internal long Bytes; internal int Seen; }
		private sealed class PoseTree {
			internal uint Buf; internal long Bytes;
			internal int Triangles, Nodes, Seen, Version = -1; internal SkinPose? Pose;
			internal (int First, int Count)[] Levels = Array.Empty<(int, int)>();
		}
		private readonly Dictionary<SkinSet, PoseSet> _poseSets = new();
		private readonly Dictionary<RtScene.Tree, PoseTree> _poseTrees = new();
		private readonly Dictionary<SkinSet, bool> _poseAble = new();
		private readonly List<RtScene.PosedBlock> _poseBlocks = new();
		private readonly List<(double Far, RtScene.PosedBlock Block, PoseTree Tree, PoseSet Set)> _poseDue = new();
		private uint _poseJoints, _poseBoxes;
		private int _poseRoom, _poseStep;   // floats in _poseBoxes
		private float[] _poseData = Array.Empty<float>();
		private Func<SceneObject, bool> _poseOk;
		public GpuRaytracer() => _poseOk = CanPose;

		// flat parts and large morphs stay with the CPU
		private bool CanPose(SceneObject o) {
			if (o.Mesh?.Skin?.Set is not { Broken: false } set) return false;
			if (_poseAble.TryGetValue(set, out bool ok)) return ok;
			ok = true;
			foreach (var part in set.Parts) {
				if (part.Reach == null) continue;
				ok &= part.Triangles < 0;
				if (part.Swing != null) foreach (float far in part.Swing) ok &= far < part.Grid.Step * 65534 * 0.1;
			}
			return _poseAble[set] = ok;
		}

		// before an upload: these triangles go up as the CPU has them
		private void ForgetPoses() {
			void Forget(RtScene.Tree tree) { if (_poseTrees.Remove(tree, out var t)) Drop(ref t.Buf); }
			if (_poseTrees.Count == 0) return;
			if (_rt.GeoFull) foreach (var tree in new List<RtScene.Tree>(_poseTrees.Keys)) Forget(tree);
			else foreach (var tree in _rt.Touched) Forget(tree);
		}
		private void StepPoses(Lua3DScene s) {
			if (!SkinSet.Made) return;
			_rt.PosedBlocks(_poseBlocks);
			_poseStep++;
			_poseDue.Clear();
			foreach (var block in _poseBlocks) {
				var pose = block.Obj.Mesh!.Skin!; var set = SetOf(pose.Set);
				set.Seen = _poseStep;
				if (set.Index == null || block.Tree.TriBase + (long)block.Tree.TriCount > _rt.TriLimit) continue;
				if (!_poseTrees.TryGetValue(block.Tree, out var t)) {
					if (MakePose(block, set.Index) is not { } made) continue;
					_poseTrees[block.Tree] = t = made;
				}
				if (t.Seen == _poseStep) continue;   // shared by objects
				t.Seen = _poseStep;
				if (t.Version == pose.Version && t.Pose == pose) continue;
				block.Obj.WorldSphere(out double x, out double y, out double z, out double r);
				double dx = x - s._camX, dy = y - s._camY, dz = z - s._camZ;
				_poseDue.Add((Math.Sqrt(dx * dx + dy * dy + dz * dz) - r, block, t, set));
			}
			if (_poseDue.Count > 0) {
				uint pose = Tool("ray_pose"), refit = Tool("ray_refit");
				if (pose != 0 && refit != 0) {
					_poseDue.Sort((a, b) => a.Far.CompareTo(b.Far));
					for (int i = 0; i < _poseDue.Count && i < PosesAFrame; i++) RunPose(_poseDue[i].Block, _poseDue[i].Tree, _poseDue[i].Set, pose, refit);
					Gl.MemoryBarrier((uint)MemoryBarrierMask.TextureFetchBarrierBit);
					for (uint i = 0; i < LiveBuffers; i++) Gl.BindBufferBase(BufferTargetARB.ShaderStorageBuffer, i, 0);
					for (uint i = 0; i < 2; i++) Gl.BindImageTexture(i, 0, 0, false, 0, GLEnum.WriteOnly, GLEnum.Rgba32f);
				}
			}
			if (_poseStep % 120 == 0) PrunePoses();
		}

		private PoseSet SetOf(SkinSet from) {
			if (!_poseSets.TryGetValue(from, out var set)) {
				_poseSets[from] = set = new PoseSet();
				set.Read = Task.Run(() => ReadSet(from));
			}
			if (set.Read is { IsCompleted: true } done) {
				set.Read = null;
				if (done.IsCompletedSuccessfully && done.Result is { } data) {
					set.Buf = StaticBuffer(data.Verts); set.Bytes = 4L * data.Verts.Length; set.Index = data.Index;
				} else Trace.TraceWarning("The rays see a model as it stood first: its vertices could not be read.");
			}
			return set;
		}
		private static (uint[], int[])? ReadSet(SkinSet set) {
			if (set.Read() is not { } data || data.Vertices.Length != set.Vertices * VertexPack.Bytes) return null;
			var to = new uint[set.Vertices * VertWords];
			for (int p = 0; p < set.Parts.Length; p++) {
				ref var part = ref set.Parts[p];
				if (part.Reach == null) continue;
				int last = Math.Min(part.First + part.PerTarget, set.Vertices);
				for (int v = part.First; v < last; v++) {
					var at = VertexPack.ReadPosition(data.Vertices.AsSpan(v * VertexPack.PosBytes), part.Grid);
					int b = v * VertWords;
					to[b] = BitConverter.SingleToUInt32Bits((float)at.X); to[b + 1] = BitConverter.SingleToUInt32Bits((float)at.Y); to[b + 2] = BitConverter.SingleToUInt32Bits((float)at.Z);
					to[b + 3] = BitConverter.ToUInt32(data.Vertices, VertexPack.AttrAt(set.Vertices, v) + 8);
					uint first = (uint)part.Joint; ushort Short(int k) => BitConverter.ToUInt16(data.Skin, v * 16 + k * 2);
					to[b + 4] = Short(0) + first | Short(1) + first << 16; to[b + 5] = Short(2) + first | Short(3) + first << 16;
					to[b + 6] = Short(4) | (uint)Short(5) << 16; to[b + 7] = Short(6) | (uint)Short(7) << 16;
				}
			}
			return (to, data.Indices is ushort[] small ? Array.ConvertAll(small, i => (int)i) : Array.ConvertAll((uint[])data.Indices, i => (int)i));
		}
		private uint StaticBuffer(uint[] data) {
			uint b = Gl.GenBuffer();
			Gl.BindBuffer(BufferTargetARB.ShaderStorageBuffer, b);
			Gl.BufferData<uint>(BufferTargetARB.ShaderStorageBuffer, data, BufferUsageARB.StaticDraw);
			return b;
		}

		// triangles in the order of the card, then the nodes, then their numbers level by level
		private PoseTree? MakePose(RtScene.PosedBlock block, int[] index) {
			var tree = block.Tree; int nt = tree.TriCount, nn = tree.WideCount;
			var starts = block.Starts();
			if (starts.Length < nt || nn == 0) return null;
			var to = new uint[nt * TriWords + nn * (NodeWords + 1)];
			for (int j = 0; j < nt; j++) {
				int from = tree.WideOrder[j], at = starts[tree.Order[from]], b = j * TriWords;
				if (at + 2 >= index.Length) return null;
				for (int c = 0; c < 3; c++) to[b + c] = (uint)index[at + c];
				to[b + 3] = BitConverter.SingleToUInt32Bits(tree.Tris[from * RtScene.TRI + 10]); to[b + 4] = BitConverter.SingleToUInt32Bits(tree.Tris[from * RtScene.TRI + 11]);
			}
			var level = new int[nn]; int deep = 0;
			for (int i = 0; i < nn; i++) {   // children come after their node
				var w = tree.Wide.AsSpan(i * WideTree.NODE, WideTree.NODE);
				uint kinds = w[10] >> 24 | w[11] >> 24 << 8; int child = (int)(w[10] & 0xFFFFFF), b = nt * TriWords + i * NodeWords;
				to[b] = kinds; to[b + 1] = (uint)child; to[b + 2] = w[11] & 0xFFFFFF; to[b + 3] = w[3] >> 24;
				for (int k = 0; k < 4; k++) if ((kinds >> k * 3 & 7) == 1) { level[child + k] = level[i] + 1; deep = Math.Max(deep, level[i] + 1); }
			}
			var levels = new (int First, int Count)[deep + 1]; int next = 0, list = nt * TriWords + nn * NodeWords;
			for (int d = deep; d >= 0; d--) {
				int first = next;
				for (int i = 0; i < nn; i++) if (level[i] == d) to[list + next++] = (uint)i;
				levels[deep - d] = (first, next - first);
			}
			return new() { Buf = StaticBuffer(to), Bytes = 4L * to.Length, Triangles = nt, Nodes = nn, Levels = levels };
		}

		private unsafe void RunPose(in RtScene.PosedBlock block, PoseTree t, PoseSet set, uint pose, uint refit) {
			var from = block.Obj.Mesh!.Skin!; var tree = block.Tree;
			(t.Pose, t.Version) = (from, from.Version);
			if (_poseData.Length < from.Joints.Length) _poseData = new float[from.Joints.Length];
			for (int i = 0; i < from.Joints.Length; i++) _poseData[i] = (float)from.Joints[i];
			if (_poseJoints == 0) _poseJoints = Gl.GenBuffer();
			Gl.BindBuffer(BufferTargetARB.ShaderStorageBuffer, _poseJoints);
			Gl.BufferData<float>(BufferTargetARB.ShaderStorageBuffer, _poseData.AsSpan(0, from.Joints.Length), BufferUsageARB.StreamDraw);
			int room = (t.Triangles + t.Nodes) * 6;
			if (_poseBoxes == 0 || _poseRoom < room) {
				if (_poseBoxes == 0) _poseBoxes = Gl.GenBuffer();
				_poseRoom = room + room / 4;
				Gl.BindBuffer(BufferTargetARB.ShaderStorageBuffer, _poseBoxes);
				Gl.BufferData(BufferTargetARB.ShaderStorageBuffer, (nuint)(_poseRoom * 4L), null, BufferUsageARB.DynamicCopy);
			}
			void Bind(uint at, uint buffer) => Gl.BindBufferBase(BufferTargetARB.ShaderStorageBuffer, at, buffer);
			Bind(0, set.Buf); Bind(1, t.Buf); Bind(2, _poseJoints); Bind(3, _poseBoxes);
			Gl.UseProgram(pose);
			Gl.Uniform4(U(pose, "uAt"), tree.TriBase, t.Triangles, _rt.NormOff > 0 && tree.Norms != null ? NormAt : -1, block.Obj.MeshMirror ? 1 : 0);
			Gl.BindImageTexture(0, _triSheet.Tex, 0, false, 0, GLEnum.WriteOnly, GLEnum.Rgba32f);
			Gl.BindImageTexture(1, _uvSheet.Tex, 0, false, 0, GLEnum.WriteOnly, GLEnum.Rgba32f);
			Gl.DispatchCompute((uint)((t.Triangles + 63) / 64), 1, 1);
			Gl.UseProgram(refit);
			Gl.Uniform4(U(refit, "uAt"), tree.WideBase, tree.TriBase, t.Triangles, t.Nodes);
			Gl.BindImageTexture(0, _nodeSheet.Tex, 0, false, 0, GLEnum.WriteOnly, GLEnum.Rgba32ui);
			foreach (var (first, count) in t.Levels) {
				Gl.MemoryBarrier((uint)MemoryBarrierMask.ShaderStorageBarrierBit);
				Gl.Uniform2(U(refit, "uPart"), first, count);
				Gl.DispatchCompute((uint)((count + 63) / 64), 1, 1);
			}
			Gl.MemoryBarrier((uint)MemoryBarrierMask.ShaderStorageBarrierBit);
		}

		private long PoseBytes() {
			long n = _poseRoom * 4L;
			foreach (var t in _poseTrees.Values) n += t.Bytes;
			foreach (var p in _poseSets.Values) n += p.Bytes;
			return n;
		}
		private void PrunePoses() {
			foreach (var (key, t) in new List<KeyValuePair<RtScene.Tree, PoseTree>>(_poseTrees)) if (_poseStep - t.Seen > 120) { Drop(ref t.Buf); _poseTrees.Remove(key); }
			foreach (var (key, set) in new List<KeyValuePair<SkinSet, PoseSet>>(_poseSets)) if (_poseStep - set.Seen > 600 && set.Read == null) { Drop(ref set.Buf); _poseSets.Remove(key); _poseAble.Remove(key); }
		}
		private void FreePoses() {
			foreach (var t in _poseTrees.Values) Drop(ref t.Buf);
			foreach (var p in _poseSets.Values) Drop(ref p.Buf);
			_poseTrees.Clear(); _poseSets.Clear(); _poseAble.Clear(); _poseBlocks.Clear(); _poseDue.Clear();
			Drop(ref _poseJoints); Drop(ref _poseBoxes);
			_poseRoom = 0;
		}
	}
}
