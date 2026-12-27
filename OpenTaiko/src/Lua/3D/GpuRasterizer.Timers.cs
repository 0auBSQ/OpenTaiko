using System.Collections.Generic;
using System.Globalization;
using System.Text;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// GPU time per pass (SetGpuTimers).
	internal sealed partial class GpuRasterizer {
		private const QueryTarget TimeElapsed = (QueryTarget)0x88BF;   // EXT_disjoint_timer_query
		private const GLEnum Disjoint = (GLEnum)0x8FBB;
		private const int MaxTimedFrames = 8;

		private enum Timed { Prepare, Shadow, World, Sprites, Sky, Transparent, Post, Reflections, Screen }
		private static readonly string[] s_timedNames = { "prepare", "shadow", "world", "sprites", "sky", "transparent", "post", "reflections", "screen" };

		private sealed class TimedFrame {
			internal readonly List<(uint query, Timed pass)> Parts = new();
			internal int Frame;
		}
		private readonly Queue<TimedFrame> _timed = new();
		private readonly Stack<uint> _freeQueries = new();
		private TimedFrame? _timing;          // null: this frame is not measured
		private bool _timers, _frameOpen, _queryOpen, _timeHeld;
		private readonly double[] _times = new double[s_timedNames.Length];
		private bool _hasTimes;

		// a frame starts at its first reflection
		private void BeginTiming(Lua3DScene s) {
			if (!s._gpuTimers) {
				if (_timers) DropTimers();
				return;
			}
			if (_frameOpen || !GraphicsInfo.TimerQuery) return;
			if (!_timers) {
				_timers = true;
				Gl.GetInteger(Disjoint);   // clears an old flag
			}
			ReadTimers();
			_frameOpen = true;
			_timing = _timed.Count < MaxTimedFrames ? new() : null;
		}

		// queries cannot nest: each pass ends the one before
		private void Time(Timed pass) {
			if (_timing == null || _timeHeld) return;
			if (_queryOpen) Gl.EndQuery(TimeElapsed);
			uint query = _freeQueries.Count > 0 ? _freeQueries.Pop() : Gl.GenQuery();
			Gl.BeginQuery(TimeElapsed, query);
			_queryOpen = true;
			_timing.Parts.Add((query, pass));
		}

		// one query for a whole reflection view
		private void HoldTime(bool on) {
			if (_timing == null) return;
			if (!on) CloseQuery();
			else if (_timing.Parts.Count < 32) Time(Timed.Reflections);
			_timeHeld = on;
		}
		private void CloseQuery() {
			if (_queryOpen) Gl.EndQuery(TimeElapsed);
			_queryOpen = false;
		}
		private void EndTiming() {
			if (_timing != null) {
				CloseQuery();
				_timing.Frame = _frame;
				_timed.Enqueue(_timing);
				_timing = null;
			}
			_frameOpen = false;
		}

		// finished frames only, two or more frames later
		private void ReadTimers() {
			while (_timed.Count > 0) {
				var frame = _timed.Peek();
				if (_frame - frame.Frame < 2) return;
				foreach (var (query, _) in frame.Parts) {
					Gl.GetQueryObject(query, QueryObjectParameterName.ResultAvailable, out uint ready);
					if (ready == 0) return;
				}
				System.Span<double> sums = stackalloc double[s_timedNames.Length];
				sums.Clear();
				foreach (var (query, pass) in frame.Parts) {
					Gl.GetQueryObject(query, QueryObjectParameterName.Result, out uint ns);
					sums[(int)pass] += ns * 1e-6;
				}
				// the flag is current only after the results
				bool wrong = Gl.GetInteger(Disjoint) != 0;
				Recycle(_timed.Dequeue());
				if (wrong) {
					while (_timed.Count > 0) Recycle(_timed.Dequeue());
					return;
				}
				sums.CopyTo(_times);
				_hasTimes = true;
			}
		}
		private void Recycle(TimedFrame frame) {
			foreach (var (query, _) in frame.Parts) _freeQueries.Push(query);
		}

		private void DropTimers() {
			_timers = _hasTimes = false;
			CloseQuery();
			if (_timing != null) Recycle(_timing);
			_timing = null; _frameOpen = _timeHeld = false;
			while (_timed.Count > 0) Recycle(_timed.Dequeue());
			while (_freeQueries.Count > 0) Gl.DeleteQuery(_freeQueries.Pop());
		}

		internal string GpuTimings() {
			if (!_hasTimes) return "";
			var sb = new StringBuilder(128);
			double total = 0;
			for (int i = 0; i < _times.Length; i++) {
				sb.Append(s_timedNames[i]).Append('=').Append(_times[i].ToString("F3", CultureInfo.InvariantCulture)).Append(' ');
				total += _times[i];
			}
			return sb.Append("total=").Append(total.ToString("F3", CultureInfo.InvariantCulture)).ToString();
		}
	}
}
