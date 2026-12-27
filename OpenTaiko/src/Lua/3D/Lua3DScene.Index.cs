using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenTaiko {
	// one square of the grid
	internal sealed class IndexCell {
		internal long Key;
		internal readonly List<SceneObject> Objects = new();
		internal double X0, Y0, Z0, X1, Y1, Z1;   // box of the spheres
		internal bool Dirty;
	}

	// objects in the order of the scene's dictionary, and a grid over their bounds
	internal sealed class SceneIndex {
		internal const int FROM = 256;     // objects a scene needs for the grid
		private const double WIDE = 2;     // cells a radius may span
		internal static bool Check;        // tests: compare every search with a full scan

		private struct Ball { internal double X, Y, Z, R; }   // R NaN: ask the object
		private SceneObject?[] _at = new SceneObject?[64];
		private Ball[] _balls = new Ball[64];
		private ulong[] _always = new ulong[1], _sprites = new ulong[1], _splats = new ulong[1], _moving = new ulong[1], _found = new ulong[1];
		private int _top;
		private readonly Stack<int> _free = new();   // reused last first, as Dictionary does
		private readonly List<SceneObject> _touched = new();
		private readonly Dictionary<long, IndexCell> _cells = new();
		private readonly Stack<IndexCell> _spare = new();
		// objects that move every frame or every second one are in no square, their spheres are tested one by one
		private const int MOVES = 3, REST = 4, LOOK = 32;   // frames
		private readonly IndexCell _movers = new() { Key = long.MinValue };
		private double _size = 1;
		private int _built, _frame, _lookAt;

		internal int Count { get; private set; }
		internal bool On { get; private set; }
		internal int Cells => _cells.Count;
		internal int Movers => _movers.Objects.Count;

		internal void Add(SceneObject o) {
			int i = _free.Count > 0 ? _free.Pop() : _top++;
			if (i == _at.Length) {
				Array.Resize(ref _at, i * 2); Array.Resize(ref _balls, i * 2);
				Array.Resize(ref _always, i / 32); Array.Resize(ref _sprites, i / 32); Array.Resize(ref _splats, i / 32); Array.Resize(ref _moving, i / 32); Array.Resize(ref _found, i / 32);
			}
			_at[i] = o; o.Slot = i; Count++;
			if (On) Touch(o);
		}
		internal void Remove(SceneObject o) {
			int i = o.Slot;
			if (i < 0) return;
			Leave(o);
			Set(_always, i, false); Set(_sprites, i, false); Set(_splats, i, false);
			_at[i] = null; o.Slot = -1; _free.Push(i); Count--;
		}
		internal void Clear() {
			TurnOff();
			for (int i = 0; i < _top; i++) if (_at[i] is { } o) { o.Slot = -1; _at[i] = null; }
			_top = Count = 0; _free.Clear();
			Array.Clear(_always); Array.Clear(_sprites); Array.Clear(_splats);
		}
		/// <summary>The object's bounds, kind or place may be another one.</summary>
		internal void Touch(SceneObject o) {
			if (!On) return;
			o.OnlyMoved = false;
			if (o.Touched) return;
			o.Touched = true; _touched.Add(o);
		}
		/// <summary>Only its transform is another one. After the change.</summary>
		internal void Move(SceneObject o) {
			if (!On) return;
			if (o.Cell == _movers) { o.MovedAt = _frame; Renew(o); return; }
			if (o.Touched) return;
			o.Touched = o.OnlyMoved = true; _touched.Add(o);
		}

		private void TurnOff() {
			On = false;
			foreach (var o in _touched) o.Touched = false;
			_touched.Clear();
			foreach (var c in _cells.Values) foreach (var o in c.Objects) o.Cell = null;
			foreach (var o in _movers.Objects) o.Cell = null;
			_movers.Objects.Clear(); Array.Clear(_moving);
			_cells.Clear(); _spare.Clear();
		}

		/// <summary>Once per pass, before a search. False: too few objects, look at all of them.</summary>
		internal bool Update() => Update(_frame + 1);
		internal bool Update(int frame) {
			_frame = frame;
			if (Count < (On ? FROM / 2 : FROM)) { if (On) TurnOff(); return false; }
			if (!On || Count > 2 * _built || _cells.Count > Math.Max(1024, Count)) Build();
			else {
				foreach (var o in _touched) if (!(o.OnlyMoved && o.Cell != null && KeepsMoving(o))) Place(o);
				if (frame - _lookAt >= LOOK) {
					_lookAt = frame;
					for (int i = _movers.Objects.Count - 1; i >= 0; i--) if (_movers.Objects[i] is var o && frame - o.MovedAt > REST) Place(o);
				}
			}
			_touched.Clear();
			return true;
		}
		private bool KeepsMoving(SceneObject o) {
			if (o.MovedAt != _frame) { o.Moves = o.MovedAt >= _frame - 2 ? o.Moves + 1 : 1; o.MovedAt = _frame; }
			if (o.Moves < MOVES) return false;
			Leave(o);
			o.Moves = 0; o.Touched = false;
			o.Cell = _movers; o.CellAt = _movers.Objects.Count;
			_movers.Objects.Add(o); Set(_moving, o.Slot, true);
			Renew(o);
			return true;
		}
		private void Renew(SceneObject o) {
			ref var b = ref _balls[o.Slot];
			if (o.Look != null || o.PartLooks != null || o.Mesh?.Skin != null || !Sphere(o, out b)) b.R = double.NaN;
		}
		private void Build() {
			TurnOff();
			On = true; _built = Count;
			// by the mean distance from the middle: a few far objects change little
			double mx = 0, mz = 0, r = 0, away = 0; int n = 0;
			for (int i = 0; i < _top; i++) if (_at[i] is { } o && Sphere(o, out _balls[i])) { mx += _balls[i].X; mz += _balls[i].Z; r += _balls[i].R; n++; }
			if (n > 0) {
				mx /= n; mz /= n;
				for (int i = 0; i < _top; i++) if (_at[i] is { } o && Sphere(o, out _)) away += Math.Abs(_balls[i].X - mx) + Math.Abs(_balls[i].Z - mz);
				_size = Math.Clamp(Math.Max(away / n / 8, 4 * r / n), 1, 1e6);
				if (double.IsNaN(_size)) _size = 32;
			}
			for (int i = 0; i < _top; i++) if (_at[i] is { } o) Place(o);
		}
		private static bool Sphere(SceneObject o, out Ball b) {
			b = default;
			return o.N > 0 && o.Kind is 0 or 1 or 2 && !o.Overlay && o.WorldSphere(out b.X, out b.Y, out b.Z, out b.R) && double.IsFinite(b.X + b.Y + b.Z + b.R);
		}
		/// <summary>World sphere of an object in this pass. False: ask the object.</summary>
		internal bool SphereAt(SceneObject o, out double x, out double y, out double z, out double r) {
			if (o.Cell == null || o.Touched || o.Look != null || o.PartLooks != null || o.Mesh?.Skin != null) { x = y = z = r = 0; return false; }
			ref var b = ref _balls[o.Slot];
			x = b.X; y = b.Y; z = b.Z; r = b.R;
			if (double.IsNaN(r)) return false;
			if (Check && (!Sphere(o, out var now) || (now.X, now.Y, now.Z, now.R) != (x, y, z, r))) throw new InvalidOperationException("the grid holds an old sphere");
			return true;
		}
		private void Place(SceneObject o) {
			o.Touched = false;
			int i = o.Slot;
			if (i < 0) return;
			Set(_sprites, i, o.Kind is 3 or 4);
			Set(_splats, i, o.SplatSprite >= 0);
			bool cell = Sphere(o, out var b) && b.R <= _size * WIDE && Math.Abs(b.X) < _size * 1e9 && Math.Abs(b.Z) < _size * 1e9;
			Set(_always, i, !cell && o.N > 0 && o.Kind is 0 or 1 or 2);
			if (!cell) { Leave(o); return; }
			_balls[i] = b;
			long key = (long)(int)Math.Floor(b.X / _size) << 32 | (uint)(int)Math.Floor(b.Z / _size);
			if (o.Cell is { } now && now.Key == key) { now.Dirty = true; return; }
			Leave(o);
			if (!_cells.TryGetValue(key, out var c)) {
				_cells[key] = c = _spare.Count > 0 ? _spare.Pop() : new IndexCell();
				c.Key = key;
			}
			o.Cell = c; o.CellAt = c.Objects.Count;
			c.Objects.Add(o); c.Dirty = true;
		}
		private void Leave(SceneObject o) {
			if (o.Cell is not { } c) return;
			var last = c.Objects[^1];
			c.Objects[o.CellAt] = last; last.CellAt = o.CellAt;
			c.Objects.RemoveAt(c.Objects.Count - 1);
			o.Cell = null; c.Dirty = true;
			if (c == _movers) { Set(_moving, o.Slot, false); return; }
			if (c.Objects.Count == 0) { _cells.Remove(c.Key); _spare.Push(c); }
		}
		private void Fit(IndexCell c) {
			c.Dirty = false;
			c.X0 = c.Y0 = c.Z0 = double.MaxValue; c.X1 = c.Y1 = c.Z1 = double.MinValue;
			foreach (var o in c.Objects) {
				ref var b = ref _balls[o.Slot];
				double r = b.R + 1e-3;
				c.X0 = Math.Min(c.X0, b.X - r); c.X1 = Math.Max(c.X1, b.X + r);
				c.Y0 = Math.Min(c.Y0, b.Y - r); c.Y1 = Math.Max(c.Y1, b.Y + r);
				c.Z0 = Math.Min(c.Z0, b.Z - r); c.Z1 = Math.Max(c.Z1, b.Z + r);
			}
		}

		// ── searches, results in dictionary order ──
		/// <summary>Quads and triangles that may be in view, and all without usable bounds.</summary>
		internal void InView(in ViewFrustum view, List<SceneObject> into) {
			Array.Copy(_always, _found, _found.Length);
			for (int w = 0; w < _moving.Length; w++)
				for (ulong left = _moving[w]; left != 0; left &= left - 1) {
					int i = BitOperations.TrailingZeroCount(left);
					ref var b = ref _balls[w * 64 + i];
					if (double.IsNaN(b.R) || view.SphereInView(b.X, b.Y, b.Z, b.R)) _found[w] |= 1ul << i;
				}
			foreach (var c in _cells.Values) {
				if (c.Dirty) Fit(c);
				if (view.BoxInView((c.X0 + c.X1) * 0.5, (c.Y0 + c.Y1) * 0.5, (c.Z0 + c.Z1) * 0.5, (c.X1 - c.X0) * 0.5, (c.Y1 - c.Y0) * 0.5, (c.Z1 - c.Z0) * 0.5)) Take(c);
			}
			Fill(_found, into);
		}
		/// <summary>The same for a test of boxes, given as centre and half extents.</summary>
		internal void InBox(Func<double, double, double, double, double, double, bool> box, List<SceneObject> into) {
			Array.Copy(_always, _found, _found.Length);
			for (int w = 0; w < _moving.Length; w++)
				for (ulong left = _moving[w]; left != 0; left &= left - 1) {
					int i = BitOperations.TrailingZeroCount(left);
					ref var b = ref _balls[w * 64 + i];
					double r = b.R + 1e-3;
					if (double.IsNaN(r) || box(b.X, b.Y, b.Z, r, r, r)) _found[w] |= 1ul << i;
				}
			foreach (var c in _cells.Values) {
				if (c.Dirty) Fit(c);
				if (box((c.X0 + c.X1) * 0.5, (c.Y0 + c.Y1) * 0.5, (c.Z0 + c.Z1) * 0.5, (c.X1 - c.X0) * 0.5, (c.Y1 - c.Y0) * 0.5, (c.Z1 - c.Z0) * 0.5)) Take(c);
			}
			Fill(_found, into);
		}
		internal void Sprites(List<SceneObject> into) => Fill(_sprites, into);
		internal void Splats(List<SceneObject> into) => Fill(_splats, into);

		private void Take(IndexCell c) { foreach (var o in c.Objects) _found[o.Slot >> 6] |= 1ul << o.Slot; }
		private void Fill(ulong[] bits, List<SceneObject> into) {
			into.Clear();
			for (int w = 0; w < bits.Length; w++)
				for (ulong left = bits[w]; left != 0; left &= left - 1) into.Add(_at[w * 64 + BitOperations.TrailingZeroCount(left)]!);
		}
		private static void Set(ulong[] bits, int i, bool on) {
			if (on) bits[i >> 6] |= 1ul << i; else bits[i >> 6] &= ~(1ul << i);
		}
	}

	public partial class Lua3DScene {
		internal readonly SceneIndex _index = new();
		// a change that did not go through Obj
		internal void Touch(SceneObject o) => _index.Touch(o);
		// for settings that change neither bounds nor kind
		private SceneObject? Peek(int id) => _objects.GetValueOrDefault(id);
	}
}
