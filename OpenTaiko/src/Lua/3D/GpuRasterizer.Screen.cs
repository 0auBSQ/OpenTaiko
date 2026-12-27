using System;
using System.Collections.Generic;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// full-screen steps on the prepass: ambient occlusion, contact shadows, temporal antialiasing
	internal sealed partial class GpuRasterizer {
		private const int UNIT_SCREEN = 11;
		private static string ScreenSource(string name) => Ascii(ShaderSources.Full(name + ".frag"));
		private uint ScreenProgram(string name) {
			uint p = CachedProg(Ascii(VSPOST), ScreenSource(name));
			UseProgram(p);
			return p;
		}
		private void ScreenView(uint p, Lua3DScene s) {
			DepthAB(s, out float a, out float b);
			Uniform4(Location(p, "uProj"), (float)(2.0 * s._scale / s._w), (float)(-2.0 * s._scale / s._h), a, b);
			Uniform4(Location(p, "uView"), (float)s._w, (float)s._h, s._orthoHeight > 0 ? 1f : 0f, (float)_far);
			Uniform3(Location(p, "uCam"), (float)s._camX, (float)s._camY, (float)s._camZ);
			Uniform3(Location(p, "uR"), (float)s._Rx, (float)s._Ry, (float)s._Rz);
			Uniform3(Location(p, "uU"), (float)s._Ux, (float)s._Uy, (float)s._Uz);
			Uniform3(Location(p, "uF"), (float)s._Fx, (float)s._Fy, (float)s._Fz);
		}
		private void ScreenInput(uint p, string name, int unit, uint texture, uint sampler) {
			Uniform1(Location(p, name), unit);
			BindOn(unit, texture, sampler);
		}
		private void ScreenDraw(int units) {
			UseVao(_vaoPost);
			Triangles(ref _counts.Post, 0, 3);
			for (int i = units - 1; i >= 0; i--) BindOn(i, 0, 0);
		}

		// into the bound prepass targets, in place of a clear
		private void SkyMotion(Lua3DScene s) {
			GlPass.FullScreen(Gl);
			uint p = ScreenProgram("motion_sky");
			ScreenView(p, s);
			SendWas(Location(p, "uWasView[0]"));
			ScreenDraw(0);
		}

		// directions, steps, steps of the contact shadow
		private static (int Slices, int Steps, int Touch) ScreenEffort(string quality) => quality switch {
			"low" => (1, 3, 6), "high" => (2, 4, 12), "ultra" => (3, 5, 16), _ => (2, 3, 8),
		};
		private void DrawScreenLight(Lua3DScene s, ScreenTargets t) {
			GlPass.FullScreen(Gl);
			Gl.Disable(EnableCap.CullFace);
			float aoPart = Stands(Lua3DScene.RAY_AO), touchPart = Stands(Lua3DScene.RAY_SUN);
			var ao = Screens(Screen.Ao) && aoPart > 0 ? s._ao : null; var touch = Screens(Screen.Contact) && touchPart > 0 ? s._contact : null;
			if (ao == null && touch == null) { ClearLight(t); return; }
			var (slices, steps, _) = ScreenEffort(ao?.Quality ?? Lua3DSceneFunc.Quality());
			int marks = touch == null ? 0 : ScreenEffort(touch.Quality ?? Lua3DSceneFunc.Quality()).Touch;

			var half = t.Half!; var smooth = t.Smooth!;
			GlPass.Target(Gl, half.Fbo, half.Width, half.Height);
			uint p = ScreenProgram("gtao");
			ScreenView(p, s);
			Uniform4(Location(p, "uAo"), (float)(ao?.Radius ?? 1), slices, steps, ao != null ? 1f : 0f);
			Uniform4(Location(p, "uTouch"), (float)(touch?.Length ?? 1), Math.Max(marks, 1), (float)(touch?.Thickness ?? 1), touch != null ? 1f : 0f);
			Uniform4(Location(p, "uTurn"), _shiftX, _shiftY, _taa ? _frame % 8 : 0f, 0f);
			double sun = Math.Max(Math.Sqrt(s._sunX * s._sunX + s._sunY * s._sunY + s._sunZ * s._sunZ), 1e-6);
			Uniform3(Location(p, "uToSun"), (float)(s._sunX / sun), (float)(s._sunY / sun), (float)(s._sunZ / sun));
			ScreenInput(p, "uDepth", 0, _size.Depth, _dioramaSampler);
			ScreenInput(p, "uNormal", 1, t.Normal!.Texture, _dioramaSampler);
			ScreenDraw(2);

			GlPass.Target(Gl, smooth.Fbo, smooth.Width, smooth.Height);
			p = ScreenProgram("gtao_blur");
			ScreenInput(p, "uTex", 0, half.Texture, _dioramaSampler);
			ScreenDraw(1);

			GlPass.Target(Gl, t.Layers?.Fbo[0] ?? t.Light!.Fbo, s._w, s._h);
			p = ScreenProgram("gtao_up");
			ScreenView(p, s);
			Uniform2(Location(p, "uPower"), (float)(ao?.Strength ?? 1) * aoPart, (float)(touch?.Strength ?? 1) * touchPart);
			ScreenInput(p, "uDepth", 0, _size.Depth, _dioramaSampler);
			ScreenInput(p, "uTex", 1, smooth.Texture, _dioramaSampler);
			ScreenDraw(2);
		}

		// the picture for an old program that is bound
		private void SendScreen(uint program) {
			if (!_plainAo) return;
			Uniform1(Location(program, "uScreen"), UNIT_SCREEN);
			var s = _scene!;
			Uniform2(Location(program, "uScreenUse"), _screenOn && Screens(Screen.Ao) && PlainRay(Lua3DScene.RAY_AO, s._ao?.Plain) ? 1f : 0f, _screenOn && Screens(Screen.Contact) && PlainRay(Lua3DScene.RAY_SUN, s._contact?.Plain) ? 1f : 0f);
			if (_screenOn) BindScreen();
		}
		// what is drawn from here on is not in the prepass
		private void EndScreen() {
			if (!_screenOn) return;
			_screenOn = false;
			if (_prepass || !_plainAo) return;
			SendScreen(WorldProg);
			if (GraphicsInfo.Backend == "gl") DrawNothing();
		}

		// ── temporal antialiasing ──
		private uint SceneTexture(Lua3DScene s) => _hdr ? _size.Hdr!.Texture : _frameInTemp ? _size.Temp : s._canvas.Pointer;
		private uint SceneFbo => _hdr ? _size.Hdr!.Fbo : _frameInTemp ? _size.TempFbo : _size.Fbo;
		private bool _hasSolid;
		// before the see-through draws, to find their pixels
		private void KeepSolid(Lua3DScene s) {
			_hasSolid = false;
			bool any = _tq.Count > 0 || _pN > 0 || _emN > 0;
			foreach (var o in _screenTex) any |= o.Pass == 1;
			foreach (var bt in _sprBatches) any |= (bt.Pass == 1 || bt.Obj.XrayAlpha > 0) && !bt.Obj.AfterPost;
			if (!any || _size.Screen is not { } t) return;
			Keep(ref t.Solid, true, _hdr ? _size.Hdr!.Format : InternalFormat.Rgba8);
			Gl.Disable(EnableCap.Blend);
			CopyColor(SceneFbo, s._w, s._h, t.Solid!.Fbo, s._w, s._h);
			GlPass.Target(Gl, SceneFbo, s._w, s._h);
			_hasSolid = true;
		}
		private void JoinFrames(Lua3DScene s) {
			_taa = false;
			_shiftX = _shiftY = 0;
			if (_size.Screen is not { } t) return;
			Time(Timed.Screen);
			for (int i = 0; i < 2; i++) {
				bool made = t.Past[i] != null;
				Keep(ref t.Past[i], true, InternalFormat.Rgba16f, smooth: true);
				if (!made) t.PastFrame = int.MinValue;
			}
			GlPass.FullScreen(Gl);
			Gl.Disable(EnableCap.CullFace);
			var last = t.Past[t.At]!; var next = t.Past[t.At ^= 1]!;
			GlPass.Target(Gl, next.Fbo, s._w, s._h);
			uint p = ScreenProgram("taa");
			ScreenView(p, s);
			SendWas(Location(p, "uWasView[0]"));
			Uniform4(Location(p, "uJoin"), 0.1f, _hasSolid ? 1f : 0f, _wasOk && t.PastFrame == _frame - 1 ? 1f : 0f, _hdr ? 1f : 0f);
			ScreenInput(p, "uTex", 0, SceneTexture(s), _dioramaSampler);
			ScreenInput(p, "uDepth", 1, _size.Depth, _dioramaSampler);
			ScreenInput(p, "uMotion", 2, t.Motion!.Texture, _dioramaSampler);
			ScreenInput(p, "uLast", 3, last.Texture, _postLinSampler);
			ScreenInput(p, "uSolid", 4, _hasSolid ? t.Solid!.Texture : 0, _dioramaSampler);
			ScreenDraw(5);
			t.PastFrame = _frame;

			GlPass.Target(Gl, SceneFbo, s._w, s._h);
			p = ScreenProgram("taa_out");
			Uniform1(Location(p, "uSharp"), (float)s._taaSharp);
			ScreenInput(p, "uTex", 0, next.Texture, _dioramaSampler);
			ScreenDraw(1);
			_counts.Taa = 1;
			GlPass.DepthTested(Gl); GlPass.Opaque(Gl);
			UseVao(_vao);
		}
	}
}
