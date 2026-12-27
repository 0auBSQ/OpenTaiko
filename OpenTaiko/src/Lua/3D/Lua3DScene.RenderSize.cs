using System;
using System.Collections.Generic;

namespace OpenTaiko {
	// The 3D view's own render resolution, below the game's.
	public partial class Lua3DScene {
		private double _viewScale = 1.0;

		/// <summary>Render the 3D view at <paramref name="scale"/> (0.25 to 1) of its usual pixel size (the size the scene
		/// was made with, times the game's render scale) and present it at the same logical size, upscaled: fewer pixels to
		/// fill on a weak GPU. 2D the stage draws over the view stays sharp, and every coordinate Lua sees (WorldToScreen,
		/// the view rectangles) stays logical. Mirror and portal views follow the new size. 1 (the default) is the usual
		/// size; call it between frames. <paramref name="filter"/> "linear" stretches the picture, "sharp" sharpens its
		/// edges with <paramref name="sharpness"/> 0 to 4, "temporal" joins several frames into the full size (GPU
		/// rasterizer).</summary>
		public void SetRenderScale(double scale, string? filter = null, double sharpness = 2) {
			if (_disposedValue || _rttPass) return;
			bool sharp = filter switch { null or "linear" => false, "sharp" or "temporal" => true, _ => throw new ArgumentException($"SetRenderScale: unknown filter '{filter}'") };
			if (double.IsNaN(sharpness)) throw new ArgumentException("SetRenderScale: sharpness is not a number");
			_sharpness = Math.Clamp(sharpness, 0, 4);
			_temporal = filter == "temporal";
			scale = scale <= 0 || double.IsNaN(scale) ? 1.0 : Math.Clamp(scale, 0.25, 1.0);
			_viewScale = scale;
			double rs = FDK.Game.RenderScale * scale;
			int pw = Math.Max(1, (int)Math.Round(_logicalW * rs)), ph = Math.Max(1, (int)Math.Round(_logicalH * rs));
			EnsureShown(sharp && scale < 1);
			if (pw == _w && ph == _h) return;
			if (_gpuOwnsCanvas) _overlay2d?.End2D();   // 2D still open on the old canvas goes to it first
			_canvas.Renew();
			_spareSizes.Insert(0, new(_canvas, _depth, _sizeFrame));
			int at = _spareSizes.FindIndex(z => z.Canvas._w == pw && z.Canvas._h == ph);
			bool cpu = _depth.Length > 0;
			if (at >= 0) { (_canvas, _depth, _) = _spareSizes[at]; _spareSizes.RemoveAt(at); _canvas.Upload(); }
			else { _canvas = new LuaCanvas(pw, ph, _logicalW, _logicalH); _depth = Array.Empty<float>(); }
			TrimSizes(MaxSpareSizes);
			_w = _canvas._w; _h = _canvas._h;
			if (cpu && _depth.Length == 0) _depth = new float[_w * _h];
			_scale = ScaleNow;
			_gpuOwnsCanvas = false; _shownReady = false;
			_rtRevision += CAMERA_EDIT;
		}

		// full size picture of the "sharp" and "temporal" filters
		internal LuaCanvas? _shown;
		internal bool _shownReady;       // it holds the last frame
		internal double _sharpness = 2;
		internal LuaCanvas Shown => _shownReady ? _shown! : _canvas;
		private void EnsureShown(bool on) {
			double rs = FDK.Game.RenderScale;
			int w = Math.Max(1, (int)Math.Round(_logicalW * rs)), h = Math.Max(1, (int)Math.Round(_logicalH * rs));
			if (on ? _shown != null && _shown._w == w && _shown._h == h : _shown == null) return;
			if (_gpuOwnsCanvas) _overlay2d?.End2D();
			_gpuRasterizer?.DropShown();
			_shown?.Dispose();
			_shown = null; _shownReady = false;
			if (!on) return;
			_shown = new LuaCanvas(w, h, _logicalW, _logicalH);
			_shown.Renew();   // no CPU copy
			_shown.Upload();
			if (_canvas._texture is not { } from || _shown._texture is not { } to) return;
			to.tSetScale(from.vcScaleRatio.X, from.vcScaleRatio.Y);
			to.Opacity = from.Opacity; to.color4 = from.color4;
		}

		// the canvases of the last few sizes, last used first
		private readonly record struct SpareSize(LuaCanvas Canvas, float[] Depth, int Used);
		private readonly List<SpareSize> _spareSizes = new();
		private const int MaxSpareSizes = 2;
		internal const int SpareFrames = 600;   // rendered frames a spare target is kept
		private int _sizeFrame;
		private void TrimSizes(int keep) {
			while (_spareSizes.Count > keep) {
				var canvas = _spareSizes[^1].Canvas;
				_spareSizes.RemoveAt(_spareSizes.Count - 1);
				_gpuRasterizer?.DropCanvas(canvas);
				canvas.Dispose();
			}
		}

		/// <summary>The scale <see cref="SetRenderScale"/> last set (1 by default).</summary>
		public double GetRenderScale() => _viewScale;

		/// <summary>The 3D view's pixel size now: width, height.</summary>
		public (int, int) GetRenderSize() => (_w, _h);

		/// <summary>What the GPU rasterizer's last frame drew: opaque objects drawn one by one, transparent objects, merged
		/// static buckets, particles, and the objects and vertices re-uploaded because their geometry changed (posed
		/// models, rebuilt surfaces). All 0 with another renderer.</summary>
		public (int, int, int, int, int, int) GetFrameStats()
			=> _renderer is GpuRasterizer g ? g.FrameStats : (0, 0, 0, 0, 0, 0);

		// last gpu frame including preceding reflections, space-separated key=value pairs
		public string GetRenderCounters() => _renderer is GpuRasterizer g ? g.RenderCounters() : "";

		internal bool _gpuTimers;
		/// <summary>Measure the GPU time of each render pass, read some frames later without waiting. Off by default;
		/// needs a driver with timer queries.</summary>
		public void SetGpuTimers(bool on) { _gpuTimers = on; }
		/// <summary>The last measured frame in milliseconds: prepare, shadow, world, sprites, sky, transparent, post,
		/// reflections, total as key=value pairs. "" while there is no result.</summary>
		public string GetGpuTimings() => _gpuTimers && _renderer is GpuRasterizer g ? g.GpuTimings() : "";

		internal bool _profile;
		internal readonly double[] _prof = new double[5];
		/// <summary>Debug GPU timing: glFinish after each Render pass, durations for GetProfile. Off by default.</summary>
		public void SetProfile(bool on) { _profile = on; }
		/// <summary>Clock, then prepare, shadow, world, post, total of the last profiled Render (ms).</summary>
		public (double, double, double, double, double, double) GetProfile()
			=> (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency, _prof[0], _prof[1], _prof[2], _prof[3], _prof[4]);
	}
}
