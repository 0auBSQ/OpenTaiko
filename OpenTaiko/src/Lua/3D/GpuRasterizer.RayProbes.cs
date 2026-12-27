using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// light probes filled by rays while the scene runs
	internal sealed partial class GpuRasterizer {
		private const int MOST_PROBES = 4096, PROBE_FLOATS = 16;
		private const int LATE_FRAMES = 16;              // more than a window lets the card lag
		private const ulong LATE_WAIT = 100_000_000;     // ns
		private readonly List<ProbeBox> _prBoxes = new();   // without light
		private object? _prFor;                 // the list the boxes were made from
		private uint _prBuf, _prCopy, _prOther;
		private nint _prFence;
		private int _prCount, _prNext, _prDone, _prSweeps, _prSent, _prEdits, _prQuick, _prWait;
		private ProbeAsk _prScene;
		private object? _prOtherFor;
		private long _prOtherBytes;
		private readonly float[] _prAt = new float[48];

		private static ProbeBox BoxOf(Vector3 min, Vector3 max, double spacing) {
			int N(float a, float b) => Math.Max((int)Math.Round((b - a) / spacing) + 1, 2);
			var box = new ProbeBox { Min = min, Nx = N(min.X, max.X), Ny = N(min.Y, max.Y), Nz = N(min.Z, max.Z) };
			box.Step = (max - min) / new Vector3(box.Nx - 1, box.Ny - 1, box.Nz - 1);
			return box;
		}
		private static int CountOf(ProbeBox b) => b.Nx * b.Ny * b.Nz;

		// boxes of the call, of the shown bake, or one around the solid objects
		private bool PlaceProbes(Lua3DScene s, Lua3DScene.RayEffect fx) {
			object? from = fx.Boxes.Length > 0 ? fx.Boxes : s._bakeShown is { Data.Probes.Count: > 0 } bake ? bake : null;
			if (from != null) {
				if (_prFor == from) return true;
				_prBoxes.Clear();
				if (from is ProbeAsk[] asks) foreach (var a in asks) _prBoxes.Add(BoxOf(a.Min, a.Max, a.Spacing));
				else foreach (var b in s._bakeShown!.Data.Probes) if (_prBoxes.Count < 4) _prBoxes.Add(new() { Min = b.Min, Step = b.Step, Nx = b.Nx, Ny = b.Ny, Nz = b.Nz });
				_prFor = from;
			} else {
				if (_prFor == (object)_prBoxes && _prEdits == _rayRt!.LiveEdits) return true;
				var (lo, hi) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
				foreach (var o in s._objects.Values) {
					if (!o.Visible || o.N <= 0 || o.Pass != 0 || o.Overlay || o.Kind is < 0 or > 2 || !o.WorldSphere(out double x, out double y, out double z, out double r) || !double.IsFinite(x + y + z + r)) continue;
					var (at, half) = (new Vector3((float)x, (float)y, (float)z), new Vector3((float)r));
					lo = Vector3.Min(lo, at - half); hi = Vector3.Max(hi, at + half);
				}
				if (lo.X > hi.X) return false;
				// the old one while it fits
				if (_prFor == (object)_prBoxes && Vector3.Min(lo, _prScene.Min) == _prScene.Min && Vector3.Max(hi, _prScene.Max) == _prScene.Max && (hi - lo).Length() * 3 > (_prScene.Max - _prScene.Min).Length()) return true;
				var grow = (hi - lo) * 0.1f + new Vector3(0.1f);
				lo -= grow; hi += grow;
				double spacing = Math.Max(Math.Cbrt((double)(hi.X - lo.X) * (hi.Y - lo.Y) * (hi.Z - lo.Z) / 2000), 0.5);
				ProbeBox box;
				while (CountOf(box = BoxOf(lo, hi, spacing)) > MOST_PROBES) spacing *= 1.15;
				_prBoxes.Clear(); _prBoxes.Add(box);
				_prScene = new(lo, hi, spacing); _prFor = _prBoxes;
			}
			_prCount = 0;
			foreach (var b in _prBoxes) _prCount += CountOf(b);
			DropFence();
			if (_prBuf == 0) { _prBuf = Gl.GenBuffer(); _prCopy = Gl.GenBuffer(); }
			Gl.BindBuffer(BufferTargetARB.ShaderStorageBuffer, _prBuf);
			Gl.BufferData<float>(BufferTargetARB.ShaderStorageBuffer, new float[_prCount * PROBE_FLOATS], BufferUsageARB.DynamicCopy);
			_prNext = _prDone = _prSweeps = _prQuick = _prSent = 0;
			return true;
		}

		private void StepBounce(Lua3DScene s, Lua3DScene.RayEffect fx, RayWork w) {
			if (!PlaceProbes(s, fx)) return;
			if (_prEdits != _rayRt!.LiveEdits) { _prEdits = _rayRt.LiveEdits; _prQuick = _prCount * 2; }
			int most = fx.Level switch { "low" => 32, "high" => 128, "ultra" => 256, _ => 64 } >> w.Rung, count = Math.Min(most, _prCount);
			BeginCost(w);
			try {
				uint p = _rayRt.LiveProgram(Lua3DScene.RAY_BOUNCE);
				Gl.UseProgram(p);
				_rayRt.AimLive(p); BindProbes(p, s);
				Gl.Uniform2(Location(p, "uLive"), 1, w.Turn++ & 0xFFFF);
				Uniform4(Location(p, "uHow"), (float)fx.Length, 0f, 0f, _rayRt.LiveLamps);
				Gl.Uniform2(Location(p, "uTurn"), _prNext, _prCount);
				Uniform1(Location(p, "uQuick"), _prQuick > 0 ? 0.3f : 0.06f);
				Gl.DispatchCompute((uint)count, 1, 1);
				Gl.MemoryBarrier((uint)(MemoryBarrierMask.ShaderStorageBarrierBit | MemoryBarrierMask.BufferUpdateBarrierBit));
			} finally { EndCost(Lua3DScene.RAY_BOUNCE, w, fx); }
			_prNext = (_prNext + count) % _prCount; _prDone += count; _prQuick = Math.Max(_prQuick - count, 0);
			if (_prDone < _prCount) return;
			_prSweeps++; _prDone -= _prCount;
			if (_prFence != 0 || _frame - _prSent < 10 && _prSent != 0) return;
			nuint bytes = (nuint)(_prCount * PROBE_FLOATS * sizeof(float));
			unsafe {
				Gl.BindBuffer(BufferTargetARB.CopyWriteBuffer, _prCopy);
				Gl.BufferData(BufferTargetARB.CopyWriteBuffer, bytes, null, BufferUsageARB.StreamRead);
			}
			Gl.BindBuffer(BufferTargetARB.CopyReadBuffer, _prBuf);
			Gl.CopyBufferSubData(CopyBufferSubDataTarget.CopyReadBuffer, CopyBufferSubDataTarget.CopyWriteBuffer, 0, 0, bytes);
			Gl.BindBuffer(BufferTargetARB.CopyReadBuffer, 0); Gl.BindBuffer(BufferTargetARB.CopyWriteBuffer, 0);
			_prFence = Gl.FenceSync(GLEnum.SyncGpuCommandsComplete, 0u);
			_prSent = _frame;
		}

		// to the objects, when the card is done and the light changed
		private unsafe void ReadProbes(Lua3DScene s) {
			if (_prFence == 0 || s._liveProbes == null && BuildsLooks() && ++_prWait < 240) return;
			bool late = _frame - _prSent >= LATE_FRAMES;   // without a window nothing holds the frames back
			var state = Gl.ClientWaitSync(_prFence, late ? (uint)GLEnum.SyncFlushCommandsBit : 0u, late ? LATE_WAIT : 0ul);
			if (state == GLEnum.TimeoutExpired) return;
			DropFence();
			if (state is not (GLEnum.AlreadySignaled or GLEnum.ConditionSatisfied)) return;   // the next sweep sends again
			Gl.BindBuffer(BufferTargetARB.CopyReadBuffer, _prCopy);
			int all = _prCount * PROBE_FLOATS;
			var at = (float*)Gl.MapBufferRange(BufferTargetARB.CopyReadBuffer, 0, (nuint)(all * sizeof(float)), MapBufferAccessMask.ReadBit);
			if (at != null) {
				var from = new ReadOnlySpan<float>(at, all);
				var made = new List<ProbeBox>(_prBoxes.Count);
				foreach (var b in _prBoxes) {
					int n = CountOf(b);
					var box = new ProbeBox { Min = b.Min, Step = b.Step, Nx = b.Nx, Ny = b.Ny, Nz = b.Nz, Sh = new Half[n * 12], Valid = new byte[n] };
					for (int i = 0; i < n; i++, from = from[PROBE_FLOATS..]) {
						for (int k = 0; k < 12; k++) box.Sh[i * 12 + k] = (Half)from[k];
						box.Valid[i] = (byte)(from[12] > 0.5f && from[13] > 0 ? 1 : 0);
					}
					made.Add(box);
				}
				if (!SameLight(s._liveProbes, made)) { s._liveProbes = made; s._liveRev++; }
			}
			Gl.UnmapBuffer(BufferTargetARB.CopyReadBuffer);
			Gl.BindBuffer(BufferTargetARB.CopyReadBuffer, 0);
		}
		private static bool SameLight(List<ProbeBox>? a, List<ProbeBox> b) {
			if (a == null || a.Count != b.Count) return false;
			for (int i = 0; i < a.Count; i++) {
				if (a[i].Min != b[i].Min || a[i].Step != b[i].Step || !a[i].Valid.AsSpan().SequenceEqual(b[i].Valid)) return false;
				for (int k = 0; k < a[i].Sh.Length; k++) {
					float x = (float)a[i].Sh[k], y = (float)b[i].Sh[k];
					if (!(MathF.Abs(x - y) <= 0.002f + 0.01f * MathF.Abs(x))) return false;
				}
			}
			return true;
		}

		// the probes hits are lit by: live ones, those of a bake, or none
		private void BindProbes(uint p, Lua3DScene s) {
			var boxes = _prBoxes; uint buffer = _prBuf; bool held = false;
			if (buffer == 0) {
				var baked = s._bakeShown?.Data.Probes;
				held = baked is { Count: > 0 };
				object key = baked is { Count: > 0 } ? baked : this;
				if (_prOther == 0 || _prOtherFor != key) FillOther(key as List<ProbeBox>, key);
				boxes = baked is { Count: > 0 } ? baked : _prBoxes; buffer = _prOther;
			}
			int n = Math.Min(boxes.Count, 4), first = 0;
			Array.Clear(_prAt);
			for (int i = 0; i < n; i++) {
				var b = boxes[i];
				void Put(int at, Vector3 v, float last) { _prAt[at] = v.X; _prAt[at + 1] = v.Y; _prAt[at + 2] = v.Z; _prAt[at + 3] = last; }
				Put(i * 4, b.Min, 0); Put(16 + i * 4, b.Step, 0); Put(32 + i * 4, new(b.Nx, b.Ny, b.Nz), first);
				first += CountOf(b);
			}
			Uniform1(Location(p, "uBoxes"), n);
			Uniform2(Location(p, "uHeld"), held ? _rayRt!.LiveLamps : 1e6f, held ? (float)s.SunShare : 1f);   // baked probes have the direct light of baked lamps
			Uniform4(Location(p, "uBoxMin[0]"), 4u, _prAt.AsSpan(0, 16)); Uniform4(Location(p, "uBoxStep[0]"), 4u, _prAt.AsSpan(16, 16)); Uniform4(Location(p, "uBoxSize[0]"), 4u, _prAt.AsSpan(32, 16));
			Gl.BindBufferBase(BufferTargetARB.ShaderStorageBuffer, 2, buffer);
		}
		private void FillOther(List<ProbeBox>? boxes, object key) {
			int n = 0;
			for (int i = 0; boxes != null && i < boxes.Count && i < 4; i++) n += CountOf(boxes[i]);
			var data = new float[Math.Max(n, 1) * PROBE_FLOATS];
			int to = 0;
			for (int b = 0; boxes != null && b < boxes.Count && b < 4; b++)
				for (int i = 0; i < CountOf(boxes[b]); i++, to += PROBE_FLOATS) {
					for (int k = 0; k < 12; k++) data[to + k] = (float)boxes[b].Sh[i * 12 + k];
					data[to + 12] = boxes[b].Valid[i] != 0 ? 1 : 0;
				}
			if (_prOther == 0) _prOther = Gl.GenBuffer();
			Gl.BindBuffer(BufferTargetARB.ShaderStorageBuffer, _prOther);
			Gl.BufferData<float>(BufferTargetARB.ShaderStorageBuffer, data, BufferUsageARB.StaticDraw);
			_prOtherFor = key; _prOtherBytes = 4L * data.Length;
		}

		private void DropFence() { if (_prFence != 0) { Gl.DeleteSync(_prFence); _prFence = 0; } }
		private void FreeProbes() {
			DropFence();
			void Drop(ref uint buffer) { if (buffer != 0) { Gl.DeleteBuffer(buffer); buffer = 0; } }
			Drop(ref _prBuf); Drop(ref _prCopy); Drop(ref _prOther);
			_prBoxes.Clear(); _prFor = _prOtherFor = null;
			_prCount = _prNext = _prDone = _prSweeps = _prSent = _prWait = 0; _prOtherBytes = 0;
		}
		private long ProbeBytes() => (_prBuf == 0 ? 0 : 128L * _prCount) + _prOtherBytes;
	}
}
