using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace OpDk {
	/// <summary>Clips of one glTF character: layers, crossfades, root motion, events. Lua decides what plays.</summary>
	public sealed class ModelAnimator {
		private const int LAYERS = 8, NODE = GltfModel.NODE, EVENTS = 256;

		private sealed class Voice {
			internal int Clip;
			internal double Time, Speed = 1, Weight = 1, In = 1, Fade;   // In: 0 to 1 over Fade seconds, on top of the older ones
			internal bool Loop = true, Ended;
			internal double[] Pose = Array.Empty<double>();
			internal double[]? From;                                     // additive: the pose the clip starts from
			internal double Dx, Dy, Dz, Turn;                            // root motion of the last Update
		}
		private sealed class Layer {
			internal readonly List<Voice> Voices = new();
			internal double Weight = 1, WeightTo = 1, WeightRate, On, OnTo, OnRate;   // On: 0 to 1 after Play, back after Stop
			internal bool Additive;
			internal float[]? Mask;      // per node, null: all
			internal double[] Pose = Array.Empty<double>();
		}

		private readonly GltfModel _m;
		private readonly Layer?[] _layers = new Layer?[LAYERS];
		private readonly double[] _rest, _pose;
		private readonly double[][] _globals;
		private readonly float[] _morphs;
		private readonly Dictionary<int, double[]> _set = new();         // SetJointMatrix, column-major
		private readonly Dictionary<string, float> _morphSet = new();
		private double _speed = 1, _revision;
		private bool _dirty = true;

		internal ModelAnimator(GltfModel m) {
			_m = m;
			_rest = new double[m.PoseSize]; _pose = new double[m.PoseSize];
			_globals = new double[m.NodeCount][];
			for (int i = 0; i < _globals.Length; i++) _globals[i] = new double[16];
			_morphs = new float[m.MorphSlots.Length];
			m.SamplePose(-1, 0, _rest);
		}

		// ---- arguments ----
		private static ArgumentException Wrong(string text) => new("animator:" + text);
		private Layer At(int layer) => layer >= 1 && layer <= LAYERS ? _layers[layer - 1] ??= new() : throw Wrong($"layer {layer}: 1 to {LAYERS}");
		private Voice? Newest(int layer) => layer >= 1 && layer <= LAYERS && _layers[layer - 1] is { Voices.Count: > 0 } l ? l.Voices[^1] : null;
		private static double Number(object? v, string key) => v switch {
			double d when double.IsFinite(d) => d, long l => l, int i => i, _ => throw Wrong($"{key} needs a number"),
		};
		private static Dictionary<string, object> ReadOptions(object? options, string call, string keys) {
			if (options != null && Table.Of(options) == null) throw Wrong($"{call}: a table expected");
			var values = new Dictionary<string, object>();
			if (Table.Of(options) is Table table) foreach (KeyValuePair<object, object> row in table) {
				string key = Convert.ToString(row.Key, CultureInfo.InvariantCulture) ?? "";
				if (!keys.Split(' ').Contains(key)) throw Wrong($"{call}: unknown '{key}', known: {keys.Replace(" ", ", ")}");
				values[key] = row.Value;
			}
			return values;
		}
		private int Joint(object? joint, string call) => _m.NodeOf(joint) is >= 0 and var node ? node : throw Wrong($"{call}: no joint '{joint}'");

		// ---- clips ----
		public bool Play(object clip) => Play(clip, null);
		/// <summary>options: fade (seconds), speed, weight, loop, layer, time, restart, additive, from (time an additive clip starts from).
		/// False when the model has no such clip. The clip that plays already goes on, with the new options.</summary>
		public bool Play(object clip, object? options) {
			var o = ReadOptions(options, "Play", "fade speed weight loop layer time restart additive from");
			double Num(string key, double other) => o.TryGetValue(key, out var v) ? Number(v, "Play: " + key) : other;
			bool Flag(string key, bool other) => !o.TryGetValue(key, out var v) ? other : v is bool b ? b : throw Wrong($"Play: {key} needs true or false");
			double fade = Math.Max(0, Num("fade", 0)), speed = Num("speed", 1), weight = Math.Clamp(Num("weight", 1), 0, 1), time = Num("time", 0), from = Num("from", 0);
			bool loop = Flag("loop", true), restart = Flag("restart", o.ContainsKey("time"));
			int number = (int)Num("layer", 1);
			var layer = At(number);
			int index = _m.ClipOf(clip);
			if (index < 0) return false;
			bool additive = Flag("additive", layer.Additive);
			if (additive != layer.Additive) { layer.Additive = additive; layer.Voices.Clear(); layer.On = 0; }
			_dirty = true;
			if (layer.On <= 0) layer.Voices.Clear();
			if (layer.Voices.Count == 0) layer.On = fade > 0 && number > 1 ? 0 : 1;
			(layer.OnTo, layer.OnRate) = (1, fade > 0 ? 1 / fade : double.PositiveInfinity);
			if (layer.Voices.Count > 0 && layer.Voices[^1] is { Ended: false } same && same.Clip == index && !restart) {
				(same.Speed, same.Weight, same.Loop) = (speed, weight, loop);
				return true;
			}
			var voice = new Voice { Clip = index, Speed = speed, Weight = weight, Loop = loop, Fade = fade, Pose = new double[_pose.Length] };
			voice.Time = Within(voice, time);
			if (additive) { voice.From = new double[_pose.Length]; _m.SamplePose(index, from, voice.From); }
			if (fade > 0 && layer.Voices.Count > 0) voice.In = 0; else layer.Voices.Clear();
			layer.Voices.Add(voice);
			return true;
		}
		private double Within(Voice v, double time) {
			double length = _m.Duration(v.Clip);
			if (length <= 0) return 0;
			return v.Loop ? time - Math.Floor(time / length) * length : Math.Clamp(time, 0, length);
		}
		public void Stop() => Stop(1, 0);
		public void Stop(int layer) => Stop(layer, 0);
		/// <summary>Fade a layer out; layer 1 goes to the pose at rest.</summary>
		public void Stop(int layer, double fade) {
			var l = At(layer);
			_dirty = true;
			(l.OnTo, l.OnRate) = (0, fade > 0 ? 1 / fade : 0);
			if (fade > 0) return;
			l.On = 0; l.Voices.Clear();
		}
		/// <summary>options: weight, additive, mask and without: lists of joints, each with all below it.</summary>
		public void SetLayer(int layer, object? options) {
			var o = ReadOptions(options, "SetLayer", "weight additive mask without");
			var l = At(layer);
			_dirty = true;
			if (o.TryGetValue("weight", out var w)) l.Weight = l.WeightTo = Math.Clamp(Number(w, "SetLayer: weight"), 0, 1);
			if (o.TryGetValue("additive", out var a)) {
				bool on = a is bool b ? b : throw Wrong("SetLayer: additive needs true or false");
				if (on != l.Additive) { l.Additive = on; l.Voices.Clear(); l.On = 0; }
			}
			if (!o.ContainsKey("mask") && !o.ContainsKey("without")) return;
			var mask = new float[_m.NodeCount];
			if (!o.ContainsKey("mask")) Array.Fill(mask, 1);
			foreach (var (key, value) in new[] { ("mask", 1f), ("without", 0f) }) {
				if (!o.TryGetValue(key, out var list)) continue;
				foreach (object joint in Table.Of(list) is Table t ? t.Values.Cast<object>().ToList() : new List<object> { list }) {
					int top = Joint(joint, "SetLayer: " + key);
					for (int i = 0; i < mask.Length; i++) for (int n = i; n >= 0; n = _m.ParentOf(n)) if (n == top) { mask[i] = value; break; }
				}
			}
			l.Mask = mask;
		}
		public void SetWeight(int layer, double weight) => SetWeight(layer, weight, 0);
		/// <summary>Weight of a layer, 0 to 1, reached after fade seconds.</summary>
		public void SetWeight(int layer, double weight, double fade) {
			var l = At(layer);
			l.WeightTo = Math.Clamp(double.IsFinite(weight) ? weight : 0, 0, 1);
			l.WeightRate = fade > 0 ? 1 / fade : 0;
			if (!(fade > 0)) l.Weight = l.WeightTo;
			_dirty = true;
		}
		/// <summary>Speed of all layers, on top of the speed of each clip.</summary>
		public void SetSpeed(double speed) { if (double.IsFinite(speed)) _speed = speed; }
		public void SetTime(double time) => SetTime(1, time);
		/// <summary>Move the newest clip of a layer to a time, without events and root motion.</summary>
		public void SetTime(int layer, double time) {
			if (Newest(layer) is not { } v || !double.IsFinite(time)) return;
			v.Time = Within(v, time); v.Ended = false;
			_dirty = true;
		}
		public double Time() => Time(1);
		public double Time(int layer) => Newest(layer)?.Time ?? 0;
		public string Clip() => Clip(1);
		/// <summary>Name of the newest clip of a layer, "" when nothing plays.</summary>
		public string Clip(int layer) => Newest(layer) is { } v ? _m.AnimName(v.Clip) : "";
		public bool Done() => Done(1);
		/// <summary>Whether nothing plays on a layer, or its clip without loop reached the end.</summary>
		public bool Done(int layer) => Newest(layer)?.Ended ?? true;

		// ---- time ----
		/// <summary>Move everything on by dt seconds. Matrices of SetJointMatrix are gone after it.</summary>
		public void Update(double dt) {
			if (_set.Count > 0) { _set.Clear(); _dirty = true; }
			if (!(dt > 0) || !double.IsFinite(dt)) return;
			for (int i = 0; i < LAYERS; i++) {
				if (_layers[i] is not { } l) continue;
				_dirty |= Toward(ref l.Weight, l.WeightTo, l.WeightRate * dt) | Toward(ref l.On, l.OnTo, l.OnRate * dt);
				if (l.On <= 0 && l.OnTo <= 0) l.Voices.Clear();
				for (int k = 0; k < l.Voices.Count; k++) {
					var v = l.Voices[k];
					if (v.In < 1) { v.In = v.Fade > 0 ? Math.Min(1, v.In + dt / v.Fade) : 1; _dirty = true; }
					_dirty |= Advance(v, dt * v.Speed * _speed, i, k == l.Voices.Count - 1 && l.Weight > 0);
				}
				int whole = l.Voices.FindLastIndex(v => v.In >= 1);
				if (i == 0 && _root >= 0) AddMotion(l);
				if (whole > 0) l.Voices.RemoveRange(0, whole);
			}
		}
		private static bool Toward(ref double value, double to, double by) {
			if (value == to) return false;
			value = Math.Abs(to - value) <= by ? to : value + Math.Sign(to - value) * by;
			return true;
		}
		private bool Advance(Voice v, double step, int layer, bool events) {
			v.Dx = v.Dy = v.Dz = v.Turn = 0;
			double length = _m.Duration(v.Clip);
			if (length <= 0) { v.Ended = !v.Loop; return false; }
			if (step == 0 || v.Ended) return false;
			for (int turns = 0; ; turns++) {
				double room = step > 0 ? length - v.Time : v.Time;
				if (Math.Abs(step) < room) { Pass(v, v.Time, v.Time + step, false, layer, events); v.Time += step; return true; }
				double end = step > 0 ? length : 0;
				Pass(v, v.Time, end, true, layer, events);
				step -= Math.Sign(step) * room;
				if (!v.Loop) { v.Time = end; v.Ended = true; return true; }
				v.Time = length - end;
				if (turns >= 16) { v.Time = Within(v, v.Time + step); return true; }
				if (step == 0) return true;
			}
		}
		// a stretch of a clip without a jump
		private void Pass(Voice v, double a, double b, bool end, int layer, bool events) {
			if (events && _events.TryGetValue(v.Clip, out var list)) {
				for (int i = 0; i < list.Count; i++) {
					var (time, name) = list[b >= a ? i : list.Count - 1 - i];
					bool hit = b >= a ? time >= a && (time < b || end && time <= b) : time <= a && (time > b || end && time >= b);
					if (!hit) continue;
					if (_due.Count >= EVENTS) _due.Dequeue();
					_due.Enqueue((name, _m.AnimName(v.Clip), layer + 1));
				}
			}
			if (layer != 0 || _root < 0) return;
			Span<double> p0 = stackalloc double[3], p1 = stackalloc double[3], q0 = stackalloc double[4], q1 = stackalloc double[4], start = stackalloc double[4], none = stackalloc double[3];
			_m.NodeAt(v.Clip, a, _root, p0, q0); _m.NodeAt(v.Clip, b, _root, p1, q1); _m.NodeAt(v.Clip, 0, _root, none, start);
			double heading = _rootTurn ? v.Turn - Yaw(q0, start) : 0;   // the clip faces another way than the object
			double c = Math.Cos(heading), s = Math.Sin(heading), dx = p1[0] - p0[0], dz = p1[2] - p0[2];
			v.Dx += c * dx + s * dz; v.Dz += c * dz - s * dx; v.Dy += p1[1] - p0[1];
			if (_rootTurn) v.Turn += Yaw(q1, q0);
		}
		// turn about y from b to a
		private static double Yaw(ReadOnlySpan<double> a, ReadOnlySpan<double> b) {
			double y = a[1] * b[3] - a[3] * b[1] + a[0] * b[2] - a[2] * b[0], w = a[3] * b[3] + a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
			double turn = 2 * Math.Atan2(y, w);
			return turn > Math.PI ? turn - Math.Tau : turn <= -Math.PI ? turn + Math.Tau : turn;
		}

		// ---- events ----
		private readonly Dictionary<int, List<(double Time, string Name)>> _events = new();
		private readonly Queue<(string, string, int)> _due = new();
		/// <summary>Name a time of a clip. False when the model has no such clip.</summary>
		public bool AddEvent(object clip, double time, string name) {
			int index = _m.ClipOf(clip);
			if (index < 0 || !double.IsFinite(time)) return false;
			if (!_events.TryGetValue(index, out var list)) _events[index] = list = new();
			int at = list.FindIndex(e => e.Time > time);
			list.Insert(at < 0 ? list.Count : at, (Math.Clamp(time, 0, Math.Max(0, _m.Duration(index))), name ?? ""));
			return true;
		}
		/// <summary>The oldest event the Updates passed: name, clip and layer; nil when none is left.</summary>
		public (string name, string clip, int layer)? NextEvent() => _due.Count > 0 ? _due.Dequeue() : null;

		// ---- root motion ----
		private int _root = -1; private bool _rootTurn = true, _rootY;
		private double _dx, _dy, _dz, _turn;
		public void SetRootMotion(object? joint) => SetRootMotion(joint, null);
		/// <summary>Keep this joint in place and give its way to RootMotion; nil: off. options: turn (true), y (false).</summary>
		public void SetRootMotion(object? joint, object? options) {
			var o = ReadOptions(options, "SetRootMotion", "turn y");
			_root = joint == null ? -1 : Joint(joint, "SetRootMotion");
			_rootTurn = o.GetValueOrDefault("turn") is not false; _rootY = o.GetValueOrDefault("y") is true;
			_dx = _dy = _dz = _turn = 0; _dirty = true;
		}
		private void AddMotion(Layer l) {
			double x = 0, y = 0, z = 0, turn = 0;
			for (int k = 0; k < l.Voices.Count; k++) {
				var v = l.Voices[k]; double f = k == 0 ? 1 : Ease(v.In);
				x += (v.Dx - x) * f; y += (v.Dy - y) * f; z += (v.Dz - z) * f; turn += (v.Turn - turn) * f;
			}
			double on = l.On * l.Weight, c = Math.Cos(_turn), s = Math.Sin(_turn);
			_dx += on * (c * x + s * z); _dz += on * (c * z - s * x); _dy += _rootY ? on * y : 0; _turn += on * turn;
		}
		public (double dx, double dy, double dz, double dyaw) RootMotion() => RootMotion(0, 1);
		/// <summary>The way of the root joint since the last call, for a model placed with this yaw (degrees) and scale; dyaw in degrees.</summary>
		public (double dx, double dy, double dz, double dyaw) RootMotion(double yawDeg, double scale) {
			double yr = yawDeg * Math.PI / 180, c = Math.Cos(yr), s = Math.Sin(yr);
			var way = (scale * (c * _dx + s * _dz), scale * _dy, scale * (c * _dz - s * _dx), _turn * 180 / Math.PI);
			_dx = _dy = _dz = _turn = 0;
			return way;
		}

		// ---- pose ----
		private static double Ease(double f) => f * f * (3 - 2 * f);
		private static void Turn(double[] a, int i, double[] b, int j, double f) {
			double d = a[i] * b[j] + a[i + 1] * b[j + 1] + a[i + 2] * b[j + 2] + a[i + 3] * b[j + 3], g = 1 - f;
			if (Math.Abs(d) < .9995) { double th = Math.Acos(Math.Abs(d)), st = Math.Sin(th); g = Math.Sin((1 - f) * th) / st; f = Math.Sin(f * th) / st; }
			if (d < 0) f = -f;
			double x = a[i] * g + b[j] * f, y = a[i + 1] * g + b[j + 1] * f, z = a[i + 2] * g + b[j + 2] * f, w = a[i + 3] * g + b[j + 3] * f, l = Math.Sqrt(x * x + y * y + z * z + w * w);
			if (l > 1e-9) (a[i], a[i + 1], a[i + 2], a[i + 3]) = (x / l, y / l, z / l, w / l);
		}
		// a * b into a
		private static void Then(double[] a, int i, double bx, double by, double bz, double bw) {
			double x = a[i], y = a[i + 1], z = a[i + 2], w = a[i + 3];
			a[i] = w * bx + x * bw + y * bz - z * by; a[i + 1] = w * by - x * bz + y * bw + z * bx;
			a[i + 2] = w * bz + x * by - y * bx + z * bw; a[i + 3] = w * bw - x * bx - y * by - z * bz;
		}
		private double Share(double f, float[]? mask, int slot) => mask != null && _m.PartNode(_m.MorphSlots[slot].Part) is >= 0 and var node ? f * mask[node] : f;
		private void Mix(double[] a, double[] b, double f, float[]? mask) {
			int nodes = _m.NodeCount;
			for (int i = 0, n = 0; i < nodes; i++, n += NODE) {
				double k = mask == null ? f : f * mask[i];
				if (k <= 0) continue;
				if (k >= 1) { Array.Copy(b, n, a, n, NODE); continue; }
				for (int c = 0; c < NODE; c++) if (c is < 3 or > 6) a[n + c] += (b[n + c] - a[n + c]) * k;
				Turn(a, n + 3, b, n + 3, k);
			}
			for (int i = nodes * NODE, s = 0; i < a.Length; i++, s++) a[i] += (b[i] - a[i]) * Share(f, mask, s);
		}
		private readonly double[] _step = new double[4];
		private void Add(double[] a, double[] d, double f, float[]? mask) {
			int nodes = _m.NodeCount;
			for (int i = 0, n = 0; i < nodes; i++, n += NODE) {
				double k = mask == null ? f : f * mask[i];
				if (k <= 0) continue;
				for (int c = 0; c < 3; c++) { a[n + c] += k * d[n + c]; a[n + 7 + c] *= 1 + k * (d[n + 7 + c] - 1); }
				(_step[0], _step[1], _step[2], _step[3]) = (0, 0, 0, 1);
				Turn(_step, 0, d, n + 3, k);
				Then(a, n + 3, _step[0], _step[1], _step[2], _step[3]);
			}
			for (int i = nodes * NODE, s = 0; i < a.Length; i++, s++) a[i] += d[i] * Share(f, mask, s);
		}
		// what a pose adds to the one it starts from
		private void Difference(double[] p, double[] from) {
			int nodes = _m.NodeCount;
			for (int i = 0, n = 0; i < nodes; i++, n += NODE) {
				for (int c = 0; c < 3; c++) { p[n + c] -= from[n + c]; p[n + 7 + c] = from[n + 7 + c] != 0 ? p[n + 7 + c] / from[n + 7 + c] : 1; }
				(_step[0], _step[1], _step[2], _step[3]) = (-from[n + 3], -from[n + 4], -from[n + 5], from[n + 6]);
				Then(_step, 0, p[n + 3], p[n + 4], p[n + 5], p[n + 6]);
				_step.CopyTo(p, n + 3);
			}
			for (int i = nodes * NODE; i < p.Length; i++) p[i] -= from[i];
		}

		private void Solve() {
			if (!_dirty) return;
			_dirty = false; _revision++;
			_rest.CopyTo(_pose, 0);
			var place = new double[3]; var turn = new double[4];   // of the root at the start of its clips
			if (_root >= 0) _m.NodeAt(-1, 0, _root, place, turn);
			for (int i = 0; i < LAYERS; i++) {
				if (_layers[i] is not { Voices.Count: > 0 } l) continue;
				double weight = 0;
				double on = l.On * l.Weight;
				if (on <= 0) continue;
				if (l.Pose.Length == 0) l.Pose = new double[_pose.Length];
				var root = new double[3]; var facing = new double[4]; var one = new double[3]; var way = new double[4];
				for (int k = 0; k < l.Voices.Count; k++) {
					var v = l.Voices[k]; double f = k == 0 ? 1 : Ease(v.In);
					weight += (v.Weight - weight) * f;
					_m.SamplePose(v.Clip, v.Time, v.Pose);
					if (l.Additive) Difference(v.Pose, v.From ??= Start(v));
					if (k == 0) v.Pose.CopyTo(l.Pose, 0); else Mix(l.Pose, v.Pose, f, null);
					if (i != 0 || _root < 0) continue;
					_m.NodeAt(v.Clip, 0, _root, one, way);
					if (k == 0) { one.CopyTo(root, 0); way.CopyTo(facing, 0); continue; }
					for (int c = 0; c < 3; c++) root[c] += (one[c] - root[c]) * f;
					Turn(facing, 0, way, 0, f);
				}
				on = Ease(Math.Min(1, l.On)) * l.Weight * weight;
				if (l.Additive) Add(_pose, l.Pose, on, l.Mask); else Mix(_pose, l.Pose, on, l.Mask);
				if (i != 0 || _root < 0) continue;
				for (int c = 0; c < 3; c++) place[c] += (root[c] - place[c]) * on;
				Turn(turn, 0, facing, 0, on);
			}
			foreach (int i in _m.NodesInOrder) {
				if (_set.TryGetValue(i, out var set)) { set.CopyTo(_globals[i], 0); continue; }
				int p = _m.ParentOf(i);
				_m.Under(p < 0 ? null : _globals[p], _pose, i, _globals[i]);
				if (i == _root) InPlace(_globals[i], place, turn);
			}
			var slots = _m.MorphSlots; int at = _m.NodeCount * NODE;
			for (int i = 0; i < slots.Length; i++) _morphs[i] = _morphSet.TryGetValue(slots[i].Name, out float w) ? w : (float)_pose[at + i];
		}
		private double[] Start(Voice v) { var from = new double[_pose.Length]; _m.SamplePose(v.Clip, 0, from); return from; }
		private void InPlace(double[] g, double[] place, double[] turn) {
			Span<double> at = stackalloc double[3], q = stackalloc double[4];
			GltfModel.PlaceOf(g, at, q);
			double yaw = _rootTurn ? -Yaw(q, turn) : 0, c = Math.Cos(yaw), s = Math.Sin(yaw);
			for (int k = 0; k < 12; k += 4) (g[k], g[k + 2]) = (c * g[k] + s * g[k + 2], c * g[k + 2] - s * g[k]);
			g[12] = place[0]; g[14] = place[2];
			if (_rootY) g[13] = place[1];
		}

		/// <summary>Put the pose into an object and place it, as MODEL's Pose does.</summary>
		public void Pose(Scene3D scene, int objId, double x, double y, double z, double yawDeg, double scale) {
			Solve();
			_m.PoseFrom(this, _revision, _globals, _morphs, scene, objId, x, y, z, yawDeg, scale);
			foreach (var (sc, id, node, offset) in _held) if (ReferenceEquals(sc, scene)) Hold(scene, id, _globals[node], offset, x, y, z, yawDeg, scale);
		}

		// ---- joints ----
		/// <summary>Matrix of a joint (name or number) in model space, 16 numbers row by row as for ObjSetTransform16.</summary>
		public (double, double, double, double, double, double, double, double, double, double, double, double, double, double, double, double) JointMatrix(object joint) {
			int node = Joint(joint, "JointMatrix");
			Solve();
			return GltfModel.Rows(_globals[node]);
		}
		private static double[] Matrix(Table m, string call) {
			var to = new double[16];
			for (int i = 0; i < 16; i++) to[i % 4 * 4 + i / 4] = Number(m[i + 1], call);
			return to;
		}
		/// <summary>Give a joint a matrix in model space until the next Update; the joints below follow. nil: as the clips have it.</summary>
		public void SetJointMatrix(object joint, object? m) {
			var t = Table.Expect(m, "SetJointMatrix");
			int node = Joint(joint, "SetJointMatrix");
			if (t == null) { if (_set.Remove(node)) _dirty = true; return; }
			_set[node] = Matrix(t, "SetJointMatrix"); _dirty = true;
		}
		public void SetJointMatrix(object joint, double m0, double m1, double m2, double m3, double m4, double m5, double m6, double m7,
			double m8, double m9, double m10, double m11, double m12, double m13, double m14, double m15) {
			_set[Joint(joint, "SetJointMatrix")] = new[] { m0, m4, m8, m12, m1, m5, m9, m13, m2, m6, m10, m14, m3, m7, m11, m15 };
			_dirty = true;
		}

		private readonly List<(Scene3D Scene, int Id, int Node, double[]? Offset)> _held = new();
		public void Attach(Scene3D scene, int objId, object joint) => Attach(scene, objId, joint, null);
		/// <summary>Place an object at a joint with every Pose into this scene. offset: 16 numbers row by row, in the joint's space.
		/// The object keeps its size, times the scale of the model.</summary>
		public void Attach(Scene3D scene, int objId, object joint, object? offset) {
			var t = Table.Expect(offset, "Attach");
			int node = Joint(joint, "Attach");
			Detach(scene, objId);
			_held.Add((scene, objId, node, t == null ? null : Matrix(t, "Attach")));
		}
		public void Detach(Scene3D scene, int objId) => _held.RemoveAll(h => ReferenceEquals(h.Scene, scene) && h.Id == objId);
		private static void Hold(Scene3D scene, int id, double[] joint, double[]? offset, double x, double y, double z, double yawDeg, double scale) {
			Span<double> place = stackalloc double[16], m = stackalloc double[16];
			ModelPlacement.Matrix(x, y, z, yawDeg, scale, place);
			double side = scale < 0 ? -1 : 1;   // the model is mirrored through its origin
			var held = new double[16];
			for (int c = 0; c < 4; c++) {
				double l = c == 3 ? 1 : Math.Sqrt(joint[c * 4] * joint[c * 4] + joint[c * 4 + 1] * joint[c * 4 + 1] + joint[c * 4 + 2] * joint[c * 4 + 2]);
				for (int r = 0; r < 3; r++) held[c * 4 + r] = side * joint[c * 4 + r] / (l > 1e-12 ? l : 1);
			}
			held[15] = 1;
			for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) {
				double sum = 0;
				for (int k = 0; k < 4; k++) {
					double at = 0;   // joint, then offset
					if (offset == null) at = held[c * 4 + k]; else for (int j = 0; j < 4; j++) at += held[j * 4 + k] * offset[c * 4 + j];
					sum += place[r * 4 + k] * at;
				}
				m[r * 4 + c] = sum;
			}
			scene.ObjSetTransform16(id, m[0], m[1], m[2], m[3], m[4], m[5], m[6], m[7], m[8], m[9], m[10], m[11], m[12], m[13], m[14], m[15]);
		}

		// ---- morph targets ----
		/// <summary>Weight of a morph target (name, or number from 0), over what the clips say; nil: the clips again.</summary>
		public bool SetMorph(object morph, object? weight) {
			string? name = morph is string text ? text : morph is long or int or double ? _m.MorphName(Convert.ToInt32(morph)) : null;
			if (name == null || !_m.AllMorphs.Contains(name)) return false;
			if (weight != null) {
				float w = (float)Number(weight, "SetMorph");
				if (_morphSet.TryGetValue(name, out float old) && old == w) return true;
				_morphSet[name] = w;
			} else if (!_morphSet.Remove(name)) return true;
			_dirty = true;
			return true;
		}
	}
}
