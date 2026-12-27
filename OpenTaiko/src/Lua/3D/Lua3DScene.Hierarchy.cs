using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using NLua;

namespace OpenTaiko {
	// parents, layers, many transforms at once
	public partial class Lua3DScene {
		internal uint _cameraLayers = uint.MaxValue;
		private readonly List<SceneObject> _children = new();   // parents before their children once sorted
		private bool _childrenSorted;

		private static bool IsNumber(object? v, out double n) {
			n = v switch { double d => d, long l => l, int i => i, _ => double.NaN };
			return !double.IsNaN(n);
		}

		/// <summary>Place an object relative to another one: its transform counts in the space of <paramref name="parent"/>,
		/// and it hides with it. nil, 0 or -1: no parent, the object stays where it is.</summary>
		// object: nil
		public void ObjSetParent(int id, object? parent = null) {
			double number = -1;
			if (parent != null && !IsNumber(parent, out number)) throw new ArgumentException("ObjSetParent: object id expected");
			var o = Obj(id); if (o == null) return;
			if (number is 0 or -1) { if (o.Parent >= 0) FreeChild(o); return; }
			if (number != Math.Floor(number) || Math.Abs(number) > int.MaxValue || !_objects.TryGetValue((int)number, out var above)) throw new ArgumentException($"ObjSetParent: no object {number}");
			int to = (int)number;
			for (int up = to; up >= 0; up = _objects[up].Parent)
				if (up == id) throw new ArgumentException($"ObjSetParent: object {to} is object {id} or below it");
			if (o.Parent < 0) { o.Local = (double[]?)o.Transform?.Clone(); o.OwnVisible = o.Visible; _children.Add(o); }
			o.Parent = to; _childrenSorted = false;
		}
		// stays where it is
		private void FreeChild(SceneObject o) {
			ResolveParents();
			bool was = o.MergeCandidate;
			o.Parent = -1; o.Local = null;
			if (o.Visible != o.OwnVisible) _rtRevision++;
			o.Visible = o.OwnVisible;
			_children.Remove(o);
			Touch(o); MergeFlip(o, was);
		}
		// before an object goes
		private void FreeChildren(int id) {
			if (_children.Count == 0) return;
			foreach (var child in _children.FindAll(c => c.Parent == id)) FreeChild(child);
			if (_objects.TryGetValue(id, out var o) && o.Parent >= 0) { o.Parent = -1; _children.Remove(o); }
		}
		private int DepthOf(SceneObject o) {
			int depth = 0;
			while (o.Parent >= 0 && _objects.TryGetValue(o.Parent, out var up)) { o = up; depth++; }
			return depth;
		}

		// the transform of an object with a parent; false without one
		private static bool PutLocal(SceneObject o, ReadOnlySpan<double> m) {
			if (o.Parent < 0) return false;
			m.CopyTo(o.Local ??= new double[16]);
			return true;
		}

		/// <summary>World transforms of the objects with a parent. Before every picture and view.</summary>
		internal void ResolveParents() {
			if (_children.Count == 0) return;
			if (!_childrenSorted) {
				var depth = new Dictionary<SceneObject, int>();
				foreach (var o in _children) depth[o] = DepthOf(o);
				_children.Sort((a, b) => depth[a].CompareTo(depth[b]));
				_childrenSorted = true;
			}
			Span<double> m = stackalloc double[16];
			foreach (var o in _children) {
				if (!_objects.TryGetValue(o.Parent, out var up)) continue;
				bool visible = o.OwnVisible && up.Visible, was = o.MergeCandidate, changed = false;
				if (up.Transform == null && o.Local == null) {
					if (o.Transform != null) { o.Transform = null; changed = true; }
				} else {
					Multiply(up.Transform, o.Local, m);
					if (o.Transform is not { Length: 16 } t) { o.Transform = m.ToArray(); changed = true; }
					else if (!m.SequenceEqual(t)) { m.CopyTo(t); changed = true; }
				}
				if (!changed && visible == o.Visible) continue;
				if (o.Placed != null) o.Placed.Matrix = null;
				o.Visible = visible;
				_rtRevision++; _index.Move(o); MergeFlip(o, was);
			}
		}
		// row-major a * b, null = identity
		private static void Multiply(double[]? a, double[]? b, Span<double> m) {
			if (a == null || b == null) { (a ?? b).AsSpan(0, 16).CopyTo(m); return; }
			for (int r = 0; r < 16; r += 4) for (int c = 0; c < 4; c++)
				m[r + c] = a[r] * b[c] + a[r + 1] * b[c + 4] + a[r + 2] * b[c + 8] + a[r + 3] * b[c + 12];
		}

		private static uint Mask(string call, double mask) =>
			mask >= 0 && mask <= uint.MaxValue && mask == Math.Floor(mask) ? (uint)mask : throw new ArgumentException($"{call}: expected a whole number from 0 to {uint.MaxValue}, got {mask}");
		/// <summary>The layers an object is in, one bit each. 1 at first.</summary>
		public void ObjSetLayers(int id, double mask) {
			uint bits = Mask("ObjSetLayers", mask);
			var o = Obj(id); if (o == null) return;
			bool was = o.MergeCandidate;
			o.Layers = bits; MergeFlip(o, was);
		}
		/// <summary>The layers the camera and the views show. All at first.</summary>
		public void SetCameraLayers(double mask) => _cameraLayers = Mask("SetCameraLayers", mask);

		private const int ROWS = 48;   // bytes of three rows of four floats
		/// <summary>Transforms of many objects: 12 floats each, little-endian, the first three rows of the matrix.
		/// ids: list of objects, or the first of objects made one after another.</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public void SetTransforms(object ids, byte[] bytes) {
			if (bytes == null) throw new ArgumentException("SetTransforms: bytes expected, got nil");
			var list = ids as LuaTable; double first = 0;
			if (list == null && !(IsNumber(ids, out first) && first == Math.Floor(first) && Math.Abs(first) < int.MaxValue)) throw new ArgumentException("SetTransforms: list of object ids or a first id expected");
			int count = bytes.Length / ROWS;
			if (list != null && (bytes.Length % ROWS != 0 || count > 0 && list[count] == null || list[count + 1] != null)) {
				count = 0;
				while (list[count + 1] != null) count++;
			}
			if (bytes.Length != (long)count * ROWS) throw new ArgumentException($"SetTransforms: expected {(list != null ? $"{(long)count * ROWS} bytes ({count} objects of {ROWS})" : $"a multiple of {ROWS} bytes")}, got {bytes.Length}");
			Span<double> m = stackalloc double[16];
			m[12] = m[13] = m[14] = 0; m[15] = 1;
			for (int i = 0; i < count; i++) {
				double id = first + i;
				if (list != null && !IsNumber(list[i + 1], out id)) throw new ArgumentException($"SetTransforms: entry {i + 1} is not an object id");
				if (_disposedValue || Peek((int)id) is not { } o) continue;
				for (int k = 0; k < 12; k++) m[k] = BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(i * ROWS + k * 4));
				if (PutLocal(o, m)) continue;
				var t = o.Transform;
				if (t is { Length: 16 } && m.SequenceEqual(t)) continue;
				bool was = o.MergeCandidate;
				if (t is not { Length: 16 }) o.Transform = t = new double[16];
				if (o.Placed != null) o.Placed.Matrix = null;
				m.CopyTo(t);
				_rtRevision++; _index.Move(o); MergeFlip(o, was);
			}
		}
	}
}
