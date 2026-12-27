using System;
using System.Diagnostics;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// steps that need the motion of every pixel: temporal upscale, motion blur
	internal sealed partial class GpuRasterizer {
		// the full size picture so far, in turns; one shown canvas per scene
		private sealed class UpTargets {
			internal readonly PassTarget[] Past = new PassTarget[2];
			internal int At, Frame, Joined;   // Joined: frames since the start
		}
		private UpTargets? _up;
		private LuaCanvas? _wasShown;
		private bool _still;           // the camera has not moved
		private double _blurTime;

		// positions of the shifted picture until they repeat
		private int ShiftSteps(Lua3DScene s) => !Screens(Screen.Up) || s._shown is not { } full ? 8 : Math.Clamp((int)(8.0 * full._w * full._h / (s._w * s._h)), 8, 64);

		private void KeepMoves(ScreenTargets t) {
			Keep(ref t.Move, Screens(Screen.Up | Screen.Blur), InternalFormat.Rgba16f);
			if (!Screens(Screen.Blur)) { Keep(ref t.Tiles, false, 0); Keep(ref t.TilesAround, false, 0); }
		}
		private bool HasMoves => Screens(Screen.Up | Screen.Blur) && _size.Screen is { } t && t.Move != null && t.MoveFrame == _frame;

		// after the world, before the viewmodels
		private void JoinWorld(Lua3DScene s) {
			if (s._rttPass || _screen == 0) return;
			if (Screens(Screen.Up | Screen.Blur)) WriteMoves(s);
			if (_taa && Screens(Screen.Taa)) JoinFrames(s);
			if (Screens(Screen.Blur)) BlurFrame(s);
		}

		private void WriteMoves(Lua3DScene s) {
			if (_size.Screen is not { Motion: { } motion, Move: { } move } t || t.Used != _frame) return;
			Time(Timed.Screen);
			double apart = 0;
			for (int i = 0; i < 16; i++) if (i != 3) apart += Math.Abs(_nowView[i] - _wasView[i]);
			_still = apart < 1e-5;
			GlPass.FullScreen(Gl);
			Gl.Disable(EnableCap.CullFace);
			GlPass.Target(Gl, move.Fbo, s._w, s._h);
			uint p = ScreenProgram("move");
			ScreenView(p, s);
			SendWas(Location(p, "uWasView[0]"));
			bool solid = Screens(Screen.Up) && _hasSolid && t.Solid != null;
			Uniform1(Location(p, "uKind"), 0);
			Uniform4(Location(p, "uMask"), (float)(1.37e-5 * s._w / (2 * s._scale) * Math.Sqrt((double)s._w * s._w + (double)s._h * s._h)), solid ? 1f : 0f, _hdr ? 1f : 0f, 0f);
			ScreenInput(p, "uDepth", 0, _size.Depth, _dioramaSampler);
			ScreenInput(p, "uMotion", 1, motion.Texture, _dioramaSampler);
			ScreenInput(p, "uTex", 2, solid ? SceneTexture(s) : 0, _dioramaSampler);
			ScreenInput(p, "uSolid", 3, solid ? t.Solid!.Texture : 0, _dioramaSampler);
			ScreenDraw(4);
			t.MoveFrame = _frame;
			BackToWorld(s);
		}
		private void BackToWorld(Lua3DScene s) {
			GlPass.Target(Gl, SceneFbo, s._w, s._h);
			GlPass.DepthTested(Gl); GlPass.Opaque(Gl);
			UseVao(_vao);
		}

		// viewmodels stand still in the picture
		private void MarkOverlay(Lua3DScene s) {
			if (!Screens(Screen.Up) || !HasMoves) return;
			GlPass.FullScreen(Gl);
			GlPass.Target(Gl, _size.Screen!.Move!.Fbo, s._w, s._h);
			uint p = ScreenProgram("move");
			ScreenView(p, s);
			Uniform1(Location(p, "uKind"), 1);
			for (int i = 1; i < 4; i++) ScreenInput(p, i == 1 ? "uMotion" : i == 2 ? "uTex" : "uSolid", i, 0, _dioramaSampler);
			ScreenInput(p, "uDepth", 0, _size.Depth, _dioramaSampler);
			ScreenDraw(4);
			BackToWorld(s);
		}
		// sprites on the finished picture: the picture before them, then where it changed
		private void KeepFinished(Lua3DScene s) {
			if (!Screens(Screen.Up) || !HasMoves) return;
			EnsureTemp();
			Gl.Disable(EnableCap.Blend);
			CopyColor(_size.Fbo, s._w, s._h, _size.TempFbo, s._w, s._h);
		}
		private void MarkFinished(Lua3DScene s) {
			if (!Screens(Screen.Up) || !HasMoves) return;
			GlPass.FullScreen(Gl);
			GlPass.Target(Gl, _size.Screen!.Move!.Fbo, s._w, s._h);
			Gl.ColorMask(false, false, false, true);
			uint p = ScreenProgram("move");
			ScreenView(p, s);
			Uniform1(Location(p, "uKind"), 2);
			Uniform4(Location(p, "uMask"), 0f, 1f, 0f, 0f);
			ScreenInput(p, "uDepth", 0, 0, _dioramaSampler); ScreenInput(p, "uMotion", 1, 0, _dioramaSampler);
			ScreenInput(p, "uTex", 2, s._canvas.Pointer, _dioramaSampler);
			ScreenInput(p, "uSolid", 3, _size.Temp, _dioramaSampler);
			ScreenDraw(4);
			Gl.ColorMask(true, true, true, true);
			GlPass.Target(Gl, _size.Fbo, s._w, s._h);
		}

		// ── temporal upscale of the finished canvas ──
		private UpTargets EnsureUp(LuaCanvas shown) {
			if (_up != null && _up.Past[0].Width == shown._w && _up.Past[0].Height == shown._h) return _up;
			FreeUp();
			Gl.ActiveTexture(TextureUnit.Texture0);
			_up = new() { Frame = int.MinValue / 2 };
			for (int i = 0; i < 2; i++) {
				_up.Past[i] = MakeComplete(shown._w, shown._h, InternalFormat.Rgba16f);
				SetSampling(_up.Past[i], (int)GLEnum.Linear, (int)GLEnum.Linear);
			}
			return _up;
		}
		private void FreeUp() {
			if (_up == null) return;
			foreach (var t in _up.Past) if (t != null) FreeTarget(t);
			_up = null;
		}
		private long UpBytes() => _up == null ? 0 : BytesOf(_up.Past[0]) + BytesOf(_up.Past[1]);

		// false: without motion, the "sharp" one runs
		private bool UpscaleJoined(Lua3DScene s) {
			var (sx, sy) = (_shiftX, _shiftY);
			_shiftX = _shiftY = 0;
			if (!Screens(Screen.Up) || !HasMoves) return false;
			Time(Timed.Screen);
			var shown = s._shown!;
			var up = EnsureUp(shown);
			up.Joined = _wasOk && up.Frame == _frame - 1 ? up.Joined + 1 : 0;
			var last = up.Past[up.At]; var next = up.Past[up.At ^= 1];
			GlPass.FullScreen(Gl);
			Gl.Disable(EnableCap.CullFace);
			GlPass.Target(Gl, next.Fbo, shown._w, shown._h);
			uint p = ScreenProgram("upscale_join");
			double wide = (double)shown._w / s._w, high = (double)shown._h / s._h;
			Uniform4(Location(p, "uSizes"), (float)s._w, (float)s._h, (float)shown._w, (float)shown._h);
			Uniform4(Location(p, "uJitter"), sx * s._w * 0.5f, sy * s._h * 0.5f, _still ? 0.3f : 0f, (float)Math.Min(up.Joined * 0.04, 1));
			Uniform2(Location(p, "uGrow"), (float)Math.Min(wide, 1.99), (float)Math.Min(20, Math.Pow(wide * high, 3)));
			ScreenInput(p, "uTex", 0, s._canvas.Pointer, _postLinSampler);
			ScreenInput(p, "uMove", 1, _size.Screen!.Move!.Texture, _dioramaSampler);
			ScreenInput(p, "uLast", 2, last.Texture, _postLinSampler);
			ScreenDraw(3);
			up.Frame = _frame;

			BindShown(shown);
			p = ScreenProgram("taa_out");
			Uniform1(Location(p, "uSharp"), (float)(s._sharpness * 0.2));
			ScreenInput(p, "uTex", 0, next.Texture, _dioramaSampler);
			ScreenDraw(1);
			_counts.Upscaled = 1;
			s._shownReady = true;
			return true;
		}

		// ── motion blur ──
		private static int BlurSteps(string quality) => quality switch { "low" => 6, "high" => 12, "ultra" => 16, _ => 8 };
		private void KeepTiles(ref PassTarget? t, int w, int h) {
			if (t != null && (t.Width != w || t.Height != h)) { FreeTarget(t); t = null; }
			if (t != null) return;
			Gl.ActiveTexture(TextureUnit.Texture0);
			t = MakeComplete(w, h, InternalFormat.RG16f);
			SetSampling(t, (int)GLEnum.Nearest, (int)GLEnum.Nearest);
		}
		private void BlurFrame(Lua3DScene s) {
			// the length belongs to 1/60 s, whatever the frame took
			double now = s._clocked ? s._shaderTime : Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency, passed = now - _blurTime;
			_blurTime = now;
			if (!_wasOk || !HasMoves || s._blur is not { } o || o.Amount <= 0) return;
			var t = _size.Screen!;
			Time(Timed.Screen);
			double rate = passed > 1e-4 ? Math.Clamp(1 / (60 * passed), 0.1, 4) : 1, half = 0.5 * o.Amount * rate;
			float longest = (float)Math.Clamp(o.Length * s._h * 0.5, 1, 64);
			int tile = Math.Clamp((int)Math.Ceiling(longest), 8, 64);
			void Send(uint p, int k) => Uniform4(Location(p, "uBlur"), (float)(s._w * half), (float)(s._h * half), longest, k);
			KeepTiles(ref t.Tiles, (s._w + tile - 1) / tile, (s._h + tile - 1) / tile);
			KeepTiles(ref t.TilesAround, t.Tiles!.Width, t.Tiles.Height);
			Keep(ref t.Solid, true, _hdr ? _size.Hdr!.Format : InternalFormat.Rgba8);
			GlPass.FullScreen(Gl);
			Gl.Disable(EnableCap.CullFace);
			CopyColor(SceneFbo, s._w, s._h, t.Solid!.Fbo, s._w, s._h);

			foreach (bool around in new[] { false, true }) {
				var to = around ? t.TilesAround! : t.Tiles;
				GlPass.Target(Gl, to.Fbo, to.Width, to.Height);
				uint q = ScreenProgram("blur_tile");
				Send(q, around ? 0 : tile);
				ScreenInput(q, "uTex", 0, around ? t.Tiles.Texture : t.Move!.Texture, _dioramaSampler);
				ScreenDraw(1);
			}
			GlPass.Target(Gl, SceneFbo, s._w, s._h);
			uint b = ScreenProgram("blur_move");
			ScreenView(b, s);
			Send(b, tile);
			Uniform2(Location(b, "uTake"), BlurSteps(o.Quality ?? Lua3DSceneFunc.Quality()), Screens(Screen.Up) ? _frame % 8 : 0f);
			ScreenInput(b, "uDepth", 0, _size.Depth, _dioramaSampler);
			ScreenInput(b, "uMove", 1, t.Move!.Texture, _dioramaSampler);
			ScreenInput(b, "uTiles", 2, t.TilesAround!.Texture, _dioramaSampler);
			ScreenInput(b, "uTex", 3, t.Solid.Texture, _dioramaSampler);
			ScreenDraw(4);
			_counts.Blurred = 1;
			BackToWorld(s);
		}
	}
}
