using System;
using System.Collections.Generic;
using System.Diagnostics;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// GPU cost and paths per frame
	internal sealed partial class GpuRaytracer {
		private const int MaxSpp = 256;
		private const int GuessPaths = 1 << 17;       // per frame, until something was measured
		private const double DispatchMs = 40.0;       // estimated GPU time of one dispatch, far below a driver watchdog's limit
		private const GLEnum TimeElapsed = (GLEnum)0x88BF;
		private const int RecalFrames = 60;           // frames between two measurements without timer queries

		// one timed frame, read back later
		private sealed class Timed { public uint Query, Counters; public long Paths, Frame; public double Ms; public bool Busy, Counted; }
		private readonly Timed[] _timed = { new(), new(), new(), new() };
		private Timed? _timing;
		private readonly Stopwatch _clock = new();
		private int _sinceCal = RecalFrames, _cals;   // frames since the last measurement, measurements

		private double _target = GuessPaths;   // paths per frame that fill the budget
		private double _perPath = -1;          // ms
		private long _frame, _countedFrame = -1;
		private long _fresh, _measured;   // first frame of the view, last frame measured
		private bool Known => _measured >= _fresh;
		private bool _counting;   // GetRaytraceCounters was called
		private readonly uint[] _rays = new uint[4], _raysSeen = new uint[4];
		private double _raysMs;

		private void ForgetCost() { _target = GuessPaths; _perPath = -1; _sinceCal = RecalFrames; _cals = 0; }

		private void BeginTiming() {
			_frame++;
			_timing = null;
			if (GraphicsInfo.TimerQuery) {
				foreach (var t in _timed) if (!t.Busy) { _timing = t; break; }
				if (_timing == null) return;
				if (_timing.Query == 0) _timing.Query = Gl.GenQuery();
				Gl.BeginQuery(TimeElapsed, _timing.Query);
			} else if (++_sinceCal >= (_cals < 4 ? 4 : RecalFrames) || (!Known && !_reset)) {   // no timer queries: wait for the GPU
				_timing = _timed[0]; _cals++;
				if ((_features & CountRays) != 0) {   // count this frame alone
					Gl.BindBuffer(BufferTargetARB.ShaderStorageBuffer, _raysSsbo);
					Gl.BufferSubData<uint>(BufferTargetARB.ShaderStorageBuffer, 0, stackalloc uint[4] { 0, 0, 0, 0 });
					Array.Clear(_raysSeen); _countedFrame = _frame - 1;
				}
				Gl.Finish(); _clock.Restart();
			}
		}

		private unsafe void EndTiming(long paths) {
			if (_timing == null) return;
			var t = _timing; _timing = null;
			t.Paths = paths; t.Frame = _frame; t.Counted = (_features & CountRays) != 0;
			if (t.Counted) {
				if (t.Counters == 0) {
					t.Counters = Gl.GenBuffer();
					Gl.BindBuffer(BufferTargetARB.CopyWriteBuffer, t.Counters);
					Gl.BufferData(BufferTargetARB.CopyWriteBuffer, 16, null, BufferUsageARB.StreamRead);
				}
				Gl.MemoryBarrier((uint)MemoryBarrierMask.BufferUpdateBarrierBit);
				Gl.BindBuffer(BufferTargetARB.CopyReadBuffer, _raysSsbo);
				Gl.BindBuffer(BufferTargetARB.CopyWriteBuffer, t.Counters);
				Gl.CopyBufferSubData(CopyBufferSubDataTarget.CopyReadBuffer, CopyBufferSubDataTarget.CopyWriteBuffer, 0, 0, 16);
				Gl.BindBuffer(BufferTargetARB.CopyReadBuffer, 0); Gl.BindBuffer(BufferTargetARB.CopyWriteBuffer, 0);
			}
			if (GraphicsInfo.TimerQuery) { Gl.EndQuery(TimeElapsed); t.Busy = true; }
			else { Gl.Finish(); _sinceCal = 0; t.Ms = _clock.Elapsed.TotalMilliseconds; Measured(t.Ms, paths); _measured = _frame; ReadCounters(t); }
		}

		// finished results, no waiting
		private void PollTimers() {
			if (!GraphicsInfo.TimerQuery) return;
			bool any = false;
			foreach (var t in _timed) any |= t.Busy;
			if (!any) return;
			Array.Sort(_timed, (a, b) => a.Frame.CompareTo(b.Frame));
			Span<uint> times = stackalloc uint[_timed.Length];
			int read = 0;
			for (; read < _timed.Length; read++) {
				if (!_timed[read].Busy) continue;
				Gl.GetQueryObject(_timed[read].Query, QueryObjectParameterName.ResultAvailable, out uint done);
				if (done == 0) break;
				Gl.GetQueryObject(_timed[read].Query, QueryObjectParameterName.Result, out times[read]);
			}
			bool broken = Gl.GetInteger((GLEnum)0x8FBB) != 0;   // GPU_DISJOINT_EXT, after the results
			for (int i = 0; i < read; i++) {
				var t = _timed[i];
				if (!t.Busy) continue;
				t.Busy = false; t.Ms = broken ? 0 : times[i] / 1e6;
				if (t.Ms > 0) { Measured(t.Ms, t.Paths); _measured = t.Frame; }
				ReadCounters(t);
			}
		}

		private unsafe void ReadCounters(Timed t) {
			if (!t.Counted) return;   // the query ended after the copy: both are done
			Gl.BindBuffer(BufferTargetARB.CopyReadBuffer, t.Counters);
			var p = (uint*)Gl.MapBufferRange(BufferTargetARB.CopyReadBuffer, 0, 16, MapBufferAccessMask.ReadBit);
			if (p != null) {
				bool next = _countedFrame == t.Frame - 1;
				for (int i = 0; i < 4; i++) { uint v = p[i]; if (next) _rays[i] = v - _raysSeen[i]; _raysSeen[i] = v; }
				if (next) _raysMs = t.Ms;
				_countedFrame = t.Frame;
				Gl.UnmapBuffer(BufferTargetARB.CopyReadBuffer);
			}
			Gl.BindBuffer(BufferTargetARB.CopyReadBuffer, 0);
		}

		/// <summary>Rays of the last frame read back, by type, its GPU time and ms per million rays; "" until then.</summary>
		internal string Counters() {
			_counting = true;
			ulong all = 0; foreach (uint r in _rays) all += r;
			return all == 0 ? "" : FormattableString.Invariant($"camera={_rays[0]} bounce={_rays[1]} mirror={_rays[2]} shadow={_rays[3]} ms={_raysMs:F2} msPerMillion={_raysMs * 1e6 / all:F2}");
		}

		// new path target from a measured frame
		private void Measured(double ms, long paths) {
			if (paths <= 0) return;
			double each = ms / paths, fit = paths * _budget / Math.Max(ms, 1e-3), target = Math.Min(fit, paths * 4.0);
			bool first = _perPath < 0 || (!Known && fit < _target * 0.5);   // a new, much heavier view: no smoothing
			_perPath = first ? each : _perPath + (each - _perPath) * 0.3;
			_target = Math.Max(first ? target : _target + (target - _target) * 0.4, 64);
		}

		private void FreeTimers() {
			foreach (var t in _timed) {
				if (t.Query != 0) Gl.DeleteQuery(t.Query);
				if (t.Counters != 0) Gl.DeleteBuffer(t.Counters);
				t.Query = t.Counters = 0; t.Busy = false;
			}
			_countedFrame = -1;
		}
	}
}
