using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// rays from the prepass: occlusion, sun and lamp shadows, reflections
	internal sealed partial class GpuRasterizer {
		/// <summary>Test switches: a fixed step of the ladder, reflections drawn into the normals.</summary>
		internal static int TestRung = -1;
		internal static bool TestRayShine;

		// ladder: pixels per texel, rays per texel, one of so many texels a frame
		private static readonly (int Step, int Rays, int Every)[] s_rungs = { (2, 2, 1), (2, 1, 1), (2, 1, 2), (2, 1, 4), (3, 1, 4), (4, 1, 4) };
		private const int BOUNCE_RUNGS = 4;   // each has half the probes of the one before
		private static int LastRung(int effect) => (effect == Lua3DScene.RAY_BOUNCE ? BOUNCE_RUNGS : s_rungs.Length) - 1;
		private static int BestRung(int effect, string quality) => effect == Lua3DScene.RAY_BOUNCE ? 0 : quality switch { "low" => 3, "high" => 1, "ultra" => 0, _ => 2 };
		private static double RungCost(int effect, int rung) => effect == Lua3DScene.RAY_BOUNCE ? 1.0 / (1 << rung) : (double)s_rungs[rung].Rays / (s_rungs[rung].Step * s_rungs[rung].Step * s_rungs[rung].Every);

		private sealed class RayWork {
			internal readonly uint[] Past = new uint[2];
			internal int Step, W, H, At, Frames, Last = int.MinValue, Turn;
			// budget
			internal int Rung = -1, Seen, Rests, RestUntil;
			internal double Ms = -1, Budget;
			internal float Shown;       // fades an effect in and out, 0 to 1
			internal bool Leaving;
			internal int Over, OverFrame;   // times in a row far over the budget
			internal readonly Queue<(uint Query, int Rung, int Frame)> Timed = new();
			internal long Bytes => Past[0] == 0 ? 0 : 16L * W * H;
		}
		// small picture of the prepass, one per size
		private sealed class RayGuide {
			internal int Step, W, H, FullW, FullH, At, Drawn = int.MinValue;
			internal int WasW, WasH; internal float ScaleX = 1, ScaleY = 1;   // the last frame's picture
			internal float ShiftX, ShiftY;
			internal readonly uint[] A = new uint[2], B = new uint[2], Fbo = new uint[2], Work = new uint[2];
			internal long Bytes => 64L * W * H;
		}
		private GpuRaytracer? _rayRt;
		private readonly RayWork?[] _rayWork = new RayWork?[5];
		private readonly List<RayGuide> _rayGuides = new();
		private readonly bool[] _rayReady = new bool[5], _rayOn = new bool[5];
		private bool _rayPasses, _rayFailed;
		private bool RayOn(int effect) => _rayOn[effect];
		private bool RayScreen => _rayOn[0] || _rayOn[1] || _rayOn[2] || _rayOn[3];

		// ── what the frame needs ──
		private void LatchRays(Lua3DScene s) {
			for (int i = 0; i < 5; i++) {
				bool on = _rayReady[i] && s._rays[i] is { } fx && fx.Strength > 0;
				if (i == Lua3DScene.RAY_SUN) on = on && s._useLights && s._sunR + s._sunG + s._sunB > 0;
				if (i == Lua3DScene.RAY_LAMP) on = on && s._useLights && _rayRt!.LiveLamps > 0;
				if (i == Lua3DScene.RAY_SHINE) on = on && (TestRayShine || WantsShine(s));   // needs the reflections of the screen
				_rayOn[i] = on;
			}
		}
		private Screen RayScreens(Lua3DScene s) {
			var w = RayScreen ? Screen.Motion | Screen.Ids : Screen.None;
			if (RayOn(Lua3DScene.RAY_AO)) w |= Screen.Ao | (s._rays[Lua3DScene.RAY_AO]!.Plain ? Screen.Plain : 0);
			if (RayOn(Lua3DScene.RAY_SUN)) w |= Screen.Contact | (s._rays[Lua3DScene.RAY_SUN]!.Plain ? Screen.Plain : 0);
			if (RayOn(Lua3DScene.RAY_LAMP)) w |= Screen.Contact;
			return w;
		}
		// the steps without rays have something to draw
		private bool Marches(Lua3DScene s) => s._ao != null && Stands(Lua3DScene.RAY_AO) > 0 || s._contact != null && Stands(Lua3DScene.RAY_SUN) > 0;
		// share of the step without rays
		private float Stands(int effect) => RayOn(effect) ? 1 - _rayWork[effect]!.Shown : 1;
		// whether old programs read the picture
		private bool PlainRay(int effect, bool? old) => (RayOn(effect) ? _scene!._rays[effect]!.Plain : old) == true;
		private void ClearLight(ScreenTargets t) {
			GlPass.Target(Gl, t.Layers?.Fbo[0] ?? t.Light!.Fbo, _size.W, _size.H);
			Gl.ClearColor(1f, 1f, 1f, 1f);
			Gl.Clear((uint)ClearBufferMask.ColorBufferBit);
		}

		// ── before the frame: scene on the card, programs, probes ──
		private void StepRays(Lua3DScene s) {
			if (s._rttPass) return;
			_rayDrawn = 0;
			if (!s.AnyRays || !GraphicsInfo.Compute || !HdrOk || _rayFailed) {
				if (_rayRt != null) FreeRays();
				s.DropLiveProbes();
				return;
			}
			_rayRt ??= new GpuRaytracer();
			var bounce = s._useLights ? s._rays[Lua3DScene.RAY_BOUNCE] : null;
			CloseQuery();
			KeepUnits();
			try {
				_rayRt.StepLive(s, bounce != null);
				_rayPasses = _rayPasses || PassBuilt("ray_guide") & PassBuilt("ray_up");
				bool tools = _rayRt.Tool("ray_join") != 0 & _rayRt.Tool("ray_smooth") != 0 & _rayRt.Tool("ray_resize") != 0 & _rayPasses;
				_rayBuilding = 0;
				for (int i = 0; i < 5; i++) {
					if (s._rays[i] is not { } fx) { if (_rayWork[i] is { } old) { FreeWork(old); _rayWork[i] = null; } _rayReady[i] = false; continue; }
					var w = _rayWork[i] ??= new();
					ReadCost(i, w, fx);
					bool ready = _rayRt.LiveProgram(i) != 0 && _rayRt.LiveSettled && (tools || i == Lua3DScene.RAY_BOUNCE);
					if (!ready) _rayBuilding++;
					if (_frame < w.RestUntil && TestRung < 0) ready = false;
					_rayReady[i] = ready;
					if (i != Lua3DScene.RAY_BOUNCE) Fade(w, ready);
				}
				if (bounce != null) {
					ReadProbes(s);   // also while the effect rests
					if (_rayReady[Lua3DScene.RAY_BOUNCE]) StepBounce(s, bounce, _rayWork[Lua3DScene.RAY_BOUNCE]!);
					if (_prBuf != 0 && s._liveProbes == null) _rayBuilding++;
				}
				if (bounce == null) {
					if (_prBuf != 0 || s._rays[Lua3DScene.RAY_SHINE] == null) FreeProbes();   // reflections keep the copy of the baked ones
					s.DropLiveProbes();
				}
				if (_rayRt.LiveError != "") LastShaderError = "ray effects: " + _rayRt.LiveError;
			} catch (Exception e) { FailRays(e); }
			finally { PutUnits(); if (_timing != null) Time(Timed.Prepare); }
			_scene = s;
		}
		private void FailRays(Exception e) {
			_rayFailed = true;
			Array.Clear(_rayReady);
			LastShaderError = "ray effects: " + e.Message;
			Trace.TraceError("Ray effects stay off.\n" + e);
		}
		private bool PassBuilt(string name) {
			string vs = Ascii(VSPOST), fs = ScreenSource(name), key = SourceKey(vs, fs);
			if (IsBuilt(key)) return true;
			if (!GraphicsInfo.ParallelCompile) { CachedProg(vs, fs); return true; }
			if (!SharedBuilds.TryGetValue(key, out var build)) SharedBuilds[key] = build = new(vs, fs);
			if (!build.Ready) build.Start();
			return build.Ready;
		}

		// ── the caller's units ──
		private const int RAY_UNITS = GpuRaytracer.LiveUnits + 1;   // the last: guide
		private readonly uint[] _unitTex = new uint[RAY_UNITS], _unitSampler = new uint[RAY_UNITS];
		private uint _unitArray;
		private void KeepUnits() {
			for (int i = RAY_UNITS - 1; i >= 0; i--) {
				Gl.ActiveTexture(TextureUnit.Texture0 + i);
				_unitTex[i] = (uint)Gl.GetInteger(GLEnum.TextureBinding2D); _unitSampler[i] = (uint)Gl.GetInteger(GLEnum.SamplerBinding);
				Gl.BindSampler((uint)i, 0);
			}
			_unitArray = (uint)Gl.GetInteger(GLEnum.TextureBinding2DArray);
		}
		private void PutUnits() {
			for (int i = RAY_UNITS - 1; i >= 0; i--) {
				Gl.ActiveTexture(TextureUnit.Texture0 + i);
				Gl.BindTexture(TextureTarget.Texture2D, _unitTex[i]); Gl.BindSampler((uint)i, _unitSampler[i]);
			}
			Gl.BindTexture(TextureTarget.Texture2DArray, _unitArray);
			for (uint i = 0; i < GpuRaytracer.LiveBuffers; i++) Gl.BindBufferBase(BufferTargetARB.ShaderStorageBuffer, i, 0);
			for (uint i = 0; i < 2; i++) Gl.BindImageTexture(i, 0, 0, false, 0, GLEnum.WriteOnly, GLEnum.Rgba16f);
			Gl.BindBuffer(BufferTargetARB.ShaderStorageBuffer, 0);
			Gl.UseProgram(0);
			_countedProgram = 0;
		}

		// ── time ──
		private bool _rayQuery;
		private long _rayStart;
		private void BeginCost(RayWork w) {
			_rayQuery = false; _rayStart = 0;
			if (GraphicsInfo.TimerQuery) {
				if (w.Timed.Count >= 6) return;
				uint query = _freeQueries.Count > 0 ? _freeQueries.Pop() : Gl.GenQuery();
				Gl.BeginQuery(TimeElapsed, query);
				w.Timed.Enqueue((query, w.Rung, _frame));
				_rayQuery = true;
			} else if (_frame % 40 == 0) {   // no timers: a frame that waits, now and then
				Gl.Finish();
				_rayStart = Stopwatch.GetTimestamp();
			}
		}
		private void EndCost(int effect, RayWork w, Lua3DScene.RayEffect fx) {
			if (_rayQuery) Gl.EndQuery(TimeElapsed);
			else if (_rayStart != 0) {
				Gl.Finish();
				double ms = Stopwatch.GetElapsedTime(_rayStart).TotalMilliseconds;
				for (int i = 0; i < 10; i++) Learn(effect, w, fx, ms);
			}
			_rayQuery = false;
		}
		private void ReadCost(int effect, RayWork w, Lua3DScene.RayEffect fx) {
			int best = BestRung(effect, fx.Level), last = LastRung(effect);
			if (w.Budget != fx.Ms) { w.Budget = fx.Ms; w.RestUntil = w.Rests = 0; w.Leaving = false; }
			if (w.Rung < 0) w.Rung = effect == Lua3DScene.RAY_BOUNCE ? 1 : Math.Max(best, 3);
			w.Rung = TestRung >= 0 ? Math.Min(TestRung, last) : Math.Max(w.Rung, best);
			while (w.Timed.TryPeek(out var t)) {
				if (_frame - t.Frame < 2) break;
				Gl.GetQueryObject(t.Query, QueryObjectParameterName.ResultAvailable, out uint done);
				if (done == 0) break;
				Gl.GetQueryObject(t.Query, QueryObjectParameterName.Result, out uint ns);
				w.Timed.Dequeue(); _freeQueries.Push(t.Query);
				if (Gl.GetInteger(Disjoint) == 0 && t.Rung == w.Rung) Learn(effect, w, fx, ns * 1e-6);
			}
		}
		private const float FADE_STEP = 1f / 30;   // a frame
		private const double REST_OVER = 2;       // budgets
		private void Fade(RayWork w, bool ready) {
			if (TestRung >= 0) { w.Shown = 1; w.Leaving = false; return; }
			if (!w.Leaving) { w.Shown = ready ? Math.Min(w.Shown + FADE_STEP, 1) : 0; return; }
			w.Shown -= FADE_STEP;
			if (w.Shown > 0) return;
			w.Shown = 0; w.Leaving = false; w.Ms = -1; w.Seen = w.Over = 0;
			w.RestUntil = Rest(w);
		}
		private int Rest(RayWork w) => _frame + (120 << Math.Min(w.Rests++, 5));
		// fewer rays, then a smaller picture. Far over the budget: a rest that gets longer
		private void Learn(int effect, RayWork w, Lua3DScene.RayEffect fx, double ms) {
			if (++w.Seen <= 2) return;
			w.Ms = w.Ms < 0 ? ms : w.Ms + (ms - w.Ms) * 0.15;
			if (ms <= fx.Ms * REST_OVER) w.Over = 0; else if (w.OverFrame != _frame) { w.Over++; w.OverFrame = _frame; }
			if (w.Seen >= 600) w.Rests = 0;
			if (TestRung >= 0 || w.Leaving) return;
			int rung = w.Rung, last = LastRung(effect);
			if (w.Ms > fx.Ms * 1.1 && w.Seen >= 8) {
				if (rung == last && effect != Lua3DScene.RAY_BOUNCE) { w.Leaving = w.Over >= 8 && w.Ms > fx.Ms * REST_OVER; return; }
				do rung++; while (rung < last && w.Ms * RungCost(effect, rung) / RungCost(effect, w.Rung) > fx.Ms);
				if (rung > last) { rung = last; w.RestUntil = Rest(w); }
			} else if (w.Seen >= 40 && rung > BestRung(effect, fx.Level) && w.Ms * RungCost(effect, rung - 1) / RungCost(effect, rung) < fx.Ms * 0.8) rung--;
			else return;
			w.Rung = rung; w.Ms = -1; w.Seen = w.Over = 0;
		}

		// ── guide ──
		private unsafe uint RayTexture(int w, int h, SizedInternalFormat format) {
			uint t = Gl.GenTexture();
			_counts.Targets++;
			Gl.BindTexture(TextureTarget.Texture2D, t);
			Gl.TexStorage2D(TextureTarget.Texture2D, 1, format, (uint)w, (uint)h);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
			Gl.BindTexture(TextureTarget.Texture2D, 0);
			return t;
		}
		// other: a guide of this frame, a new one takes its frame counts
		private unsafe RayGuide GuideOf(Lua3DScene s, ScreenTargets t, int step, RayGuide? other = null) {
			int W = (_size.W + step - 1) / step, H = (_size.H + step - 1) / step;
			var g = _rayGuides.Find(x => x.Step == step);
			RayGuide? gone = null;   // of another picture size
			if (g != null && (g.FullW != _size.W || g.FullH != _size.H)) { gone = g; _rayGuides.Remove(g); g = null; }
			if (g == null) {
				_rayGuides.Add(g = new() { Step = step, W = W, H = H, FullW = _size.W, FullH = _size.H });
				var both = stackalloc GLEnum[] { GLEnum.ColorAttachment0, GLEnum.ColorAttachment1 };
				for (int i = 0; i < 2; i++) {
					g.A[i] = RayTexture(W, H, SizedInternalFormat.Rgba32f); g.B[i] = RayTexture(W, H, SizedInternalFormat.Rgba16f); g.Work[i] = RayTexture(W, H, SizedInternalFormat.Rgba16f);
					g.Fbo[i] = Gl.GenFramebuffer();
					Gl.BindFramebuffer(FramebufferTarget.Framebuffer, g.Fbo[i]);
					Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, g.A[i], 0);
					Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment1, TextureTarget.Texture2D, g.B[i], 0);
					Gl.DrawBuffers(2, both);
				}
				if (Gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer) != GLEnum.FramebufferComplete) throw new InvalidOperationException("no 32 bit float targets");
			}
			if (g.Drawn == _frame) return g;
			var last = gone ?? g;
			bool was = _wasOk && last.Drawn == _frame - 1;
			int old = last.At; if (gone == null) g.At ^= 1;
			(g.WasW, g.WasH, g.ScaleX, g.ScaleY) = (last.W, last.H, (float)last.FullW / g.FullW, (float)last.FullH / g.FullH);
			GlPass.FullScreen(Gl);
			Gl.Disable(EnableCap.CullFace);
			GlPass.Target(Gl, g.Fbo[g.At], W, H);
			uint p = ScreenProgram("ray_guide");
			ScreenView(p, s); SendGuide(p, s, g, 1);
			SendWas(Location(p, "uWasView[0]"));
			Uniform3(Location(p, "uWas"), last.ShiftX, last.ShiftY, was ? 1f : 0f);
			Uniform4(Location(p, "uWasGrid"), last.W, last.H, last.FullW, last.FullH);
			ScreenInput(p, "uDepth", 0, _size.Depth, _dioramaSampler);
			ScreenInput(p, "uNormal", 1, t.Normal!.Texture, _dioramaSampler);
			ScreenInput(p, "uMotion", 2, t.Motion!.Texture, _dioramaSampler);
			ScreenInput(p, "uIds", 3, t.Ids!.Texture, _dioramaSampler);
			ScreenInput(p, "uLastA", 4, was ? last.A[old] : other?.A[other.At] ?? 0, _dioramaSampler);
			ScreenInput(p, "uLastB", 5, was ? last.B[old] : other?.B[other.At] ?? 0, _dioramaSampler);
			Gl.Uniform1(Location(p, "uOther"), other?.Step ?? 0);
			ScreenDraw(6);
			if (gone != null) FreeGuide(gone);
			g.Drawn = _frame; (g.ShiftX, g.ShiftY) = (_shiftX, _shiftY);
			return g;
		}
		private void SendGuide(uint p, Lua3DScene s, RayGuide g, int every) {
			Gl.Uniform4(Location(p, "uGrid"), g.W, g.H, g.Step, every);
			Uniform4(Location(p, "uLens"), (float)(s._w / (2.0 * s._scale)), (float)(-s._h / (2.0 * s._scale)), _shiftX, _shiftY);
			Uniform4(Location(p, "uFull"), s._w, s._h, s._orthoHeight > 0 ? 1f : 0f, 0f);
			Uniform3(Location(p, "uFrom"), (float)s._camX, (float)s._camY, (float)s._camZ);
			Uniform3(Location(p, "uAx"), (float)s._Rx, (float)s._Ry, (float)s._Rz);
			Uniform3(Location(p, "uAy"), (float)s._Ux, (float)s._Uy, (float)s._Uz);
			Uniform3(Location(p, "uAz"), (float)s._Fx, (float)s._Fy, (float)s._Fz);
		}

		// ── an effect: rays, earlier frames, blur ──
		private void Input(uint p, string name, int unit, uint texture) {
			Gl.Uniform1(Location(p, name), unit);
			Gl.ActiveTexture(TextureUnit.Texture0 + unit);
			Gl.BindTexture(TextureTarget.Texture2D, texture);
			Gl.ActiveTexture(TextureUnit.Texture0);
		}
		private void Run(uint image, int w, int h) {
			Gl.BindImageTexture(0, image, 0, false, 0, GLEnum.WriteOnly, GLEnum.Rgba16f);
			Gl.DispatchCompute((uint)(w + 7) / 8, (uint)(h + 7) / 8, 1);
			Gl.MemoryBarrier((uint)(MemoryBarrierMask.TextureFetchBarrierBit | MemoryBarrierMask.ShaderImageAccessBarrierBit));
		}
		// the picture of the rays, valid until the next effect
		private uint TraceRays(Lua3DScene s, ScreenTargets t, int effect, RayWork w, Lua3DScene.RayEffect fx, out RayGuide g) {
			var rt = _rayRt!;
			var (step, rays, every) = s_rungs[w.Rung];
			// a new size starts with the earlier frames of the old one, which draws this frame still
			bool move = w.Step != step && w.Past[0] != 0 && _wasOk && w.Last == _frame - 1;
			int to = step;
			if (move) step = w.Step;
			g = GuideOf(s, t, step);
			var next = move ? GuideOf(s, t, to, g) : null;
			uint past = 0;   // the last frame in another size
			if (w.Step != step || w.W != g.W || w.H != g.H || w.Past[0] == 0) {
				if (_wasOk && w.Last == _frame - 1 && w.Step == step && w.W == g.WasW && w.H == g.WasH) { past = w.Past[w.At]; w.Past[w.At] = 0; }
				FreePast(w);
				(w.Step, w.W, w.H) = (step, g.W, g.H);
				for (int i = 0; i < 2; i++) w.Past[i] = RayTexture(g.W, g.H, SizedInternalFormat.Rgba16f);
				if (past == 0) w.Last = int.MinValue;
			}
			int known = _wasOk && w.Last == _frame - 1 ? w.Frames : 0, turn = w.Turn++ & 0xFFFF;
			for (int i = 0; i < RAY_UNITS; i++) Gl.BindSampler((uint)i, 0);

			uint p = rt.LiveProgram(effect);
			Gl.UseProgram(p);
			rt.AimLive(p); SendGuide(p, s, g, every);
			Gl.Uniform2(Location(p, "uLive"), rays, turn);
			var (length, size) = effect switch {
				Lua3DScene.RAY_SUN => (fx.Length > 0 ? fx.Length : 1e7, Math.Tan(fx.Size * Math.PI / 360)), Lua3DScene.RAY_LAMP => (0, fx.Size), _ => (fx.Length, 0),
			};
			Uniform4(Location(p, "uHow"), (float)length, (float)size, (float)fx.Rough, rt.LiveLamps);
			if (effect == Lua3DScene.RAY_SHINE) BindProbes(p, s);
			Input(p, "uGuide", GpuRaytracer.LiveUnits, g.A[g.At]);
			Run(g.Work[0], every == 1 ? g.W : (g.W + 1) / 2, every == 4 ? (g.H + 1) / 2 : g.H);

			bool shine = effect == Lua3DScene.RAY_SHINE;
			int old = w.At; w.At ^= 1;
			p = rt.Tool("ray_join");
			Gl.UseProgram(p);
			SendGuide(p, s, g, every);
			Uniform4(Location(p, "uJoin"), effect == Lua3DScene.RAY_AO ? 24f : shine ? 12f : 16f, known, effect == Lua3DScene.RAY_AO ? 0.4f : 1f, shine ? 1f : 0f);
			Gl.Uniform1(Location(p, "uPhase"), turn); Gl.Uniform2(Location(p, "uScale"), g.ScaleX, g.ScaleY);
			Input(p, "uGuide", 0, g.A[g.At]); Input(p, "uBack", 1, g.B[g.At]); Input(p, "uNew", 2, g.Work[0]); Input(p, "uPast", 3, past != 0 ? past : w.Past[old]);
			Run(w.Past[w.At], g.W, g.H);
			if (past != 0) Gl.DeleteTexture(past);
			w.Last = _frame; w.Frames = Math.Min(known + 1, 64);

			p = rt.Tool("ray_smooth");
			Gl.UseProgram(p);
			SendGuide(p, s, g, 1);
			Input(p, "uGuide", 0, g.A[g.At]); Input(p, "uBack", 1, g.B[g.At]);
			uint from = w.Past[w.At];
			for (int i = 0; i < (effect == Lua3DScene.RAY_SUN ? 2 : 3); i++) {
				uint into = g.Work[i & 1];
				Uniform4(Location(p, "uBlur"), 1 << i, shine ? 1f : 0f, shine ? 32f : 8f, 0f);
				Input(p, "uTex", 2, from);
				Run(into, g.W, g.H);
				from = into;
			}
			if (next != null) MovePast(s, w, g, next);
			for (int i = 0; i < 4; i++) { Gl.ActiveTexture(TextureUnit.Texture0 + i); Gl.BindTexture(TextureTarget.Texture2D, 0); }
			Gl.BindImageTexture(0, 0, 0, false, 0, GLEnum.WriteOnly, GLEnum.Rgba16f);
			Gl.ActiveTexture(TextureUnit.Texture0);
			_countedProgram = 0;
			_rayDrawn |= 1 << effect;
			return from;
		}
		private void MovePast(Lua3DScene s, RayWork w, RayGuide g, RayGuide next) {
			uint past = w.Past[w.At];
			var into = new[] { RayTexture(next.W, next.H, SizedInternalFormat.Rgba16f), RayTexture(next.W, next.H, SizedInternalFormat.Rgba16f) };
			uint p = _rayRt!.Tool("ray_resize");
			Gl.UseProgram(p);
			SendGuide(p, s, next, 1);
			Gl.Uniform3(Location(p, "uOld"), g.W, g.H, g.Step);
			Input(p, "uGuide", 0, next.A[next.At]); Input(p, "uOldGuide", 1, g.A[g.At]); Input(p, "uPast", 2, past);
			Run(into[0], next.W, next.H);
			FreePast(w);
			(w.Past[0], w.Past[1], w.At, w.Step, w.W, w.H) = (into[0], into[1], 0, next.Step, next.W, next.H);
		}
		private int _rayDrawn, _rayBuilding;   // _rayBuilding: effects that wait for programs, the scene or their first light
		// into the bound target; pixels: of the picture per texel of the target
		private void RayUp(Lua3DScene s, ScreenTargets t, RayGuide g, uint texture, int effect, double strength, int pixels) {
			GlPass.FullScreen(Gl);
			Gl.Disable(EnableCap.CullFace);
			uint p = ScreenProgram("ray_up");
			ScreenView(p, s); SendGuide(p, s, g, 1);
			Uniform4(Location(p, "uUp"), (float)strength, effect, pixels, 0f);
			ScreenInput(p, "uDepth", 0, _size.Depth, _dioramaSampler);
			ScreenInput(p, "uNormal", 1, t.Normal!.Texture, _dioramaSampler);
			ScreenInput(p, "uGuide", 2, g.A[g.At], _dioramaSampler);
			ScreenInput(p, "uTex", 3, texture, _dioramaSampler);
			Gl.Enable(EnableCap.Blend);
			if (effect == Lua3DScene.RAY_SHINE) Gl.BlendFunc(BlendingFactor.OneMinusDstAlpha, BlendingFactor.One);
			else Gl.BlendFunc(BlendingFactor.Zero, BlendingFactor.SrcColor);
			ScreenDraw(4);
			Gl.Disable(EnableCap.Blend);
		}

		// after the steps without rays
		private void RunRays(Lua3DScene s, ScreenTargets t) {
			if (!RayScreen) return;
			var (fbo, w, h) = (t.Layers?.Fbo[0] ?? t.Light?.Fbo ?? 0, _size.W, _size.H);
			CloseQuery();
			KeepUnits();
			try {
				for (int i = 0; i < Lua3DScene.RAY_SHINE; i++) if (RayOn(i)) RunRay(s, t, i, fbo, w, h, 1);
				if (TestRayShine && RayOn(Lua3DScene.RAY_SHINE)) {
					GlPass.Target(Gl, t.Normal!.Fbo, w, h);
					Gl.DrawBuffers(1, stackalloc GLEnum[] { GLEnum.ColorAttachment0 });
					RunRay(s, t, Lua3DScene.RAY_SHINE, t.Normal.Fbo, w, h, 1, true);
					t.Attached = default;
				}
			} catch (Exception e) { FailRays(e); }
			finally { PutUnits(); if (_timing != null) Time(Timed.Screen); }
		}
		private void RunRay(Lua3DScene s, ScreenTargets t, int effect, uint fbo, int w, int h, int pixels, bool clear = false) {
			var fx = s._rays[effect]!; var work = _rayWork[effect]!;
			BeginCost(work);
			try {
				uint picture = TraceRays(s, t, effect, work, fx, out var g);
				GlPass.Target(Gl, fbo, w, h);
				if (clear) { Gl.ClearColor(0f, 0f, 0f, 0f); Gl.Clear((uint)ClearBufferMask.ColorBufferBit); }
				RayUp(s, t, g, picture, effect, fx.Strength * work.Shown, pixels);
			} finally { EndCost(effect, work, fx); }
		}
		/// <summary>Rays where the search on the screen found nothing. fbo: its picture, light times share and the share.</summary>
		private void AddRayShine(Lua3DScene s, ScreenTargets t, uint fbo, int w, int h) {
			if (!RayOn(Lua3DScene.RAY_SHINE)) return;
			CloseQuery();
			KeepUnits();
			try { RunRay(s, t, Lua3DScene.RAY_SHINE, fbo, w, h, (_size.W + w - 1) / w); }
			catch (Exception e) { FailRays(e); }
			finally { PutUnits(); if (_timing != null) Time(Timed.Screen); }
		}

		// ── end ──
		private void FreePast(RayWork w) {
			for (int i = 0; i < 2; i++) if (w.Past[i] != 0) { Gl.DeleteTexture(w.Past[i]); w.Past[i] = 0; }
		}
		private void FreeWork(RayWork w) {
			FreePast(w);
			while (w.Timed.TryDequeue(out var t)) Gl.DeleteQuery(t.Query);
		}
		private void FreeGuide(RayGuide g) {
			for (int i = 0; i < 2; i++) { Gl.DeleteFramebuffer(g.Fbo[i]); Gl.DeleteTexture(g.A[i]); Gl.DeleteTexture(g.B[i]); Gl.DeleteTexture(g.Work[i]); }
		}
		private void PruneRays() {
			for (int i = _rayGuides.Count - 1; i >= 0; i--) if (_frame - _rayGuides[i].Drawn > Lua3DScene.SpareFrames) { FreeGuide(_rayGuides[i]); _rayGuides.RemoveAt(i); }
			foreach (var w in _rayWork) if (w != null && w.Past[0] != 0 && _frame - w.Last > Lua3DScene.SpareFrames) { FreePast(w); w.Last = int.MinValue; }
		}
		private void FreeRays() {
			foreach (var g in _rayGuides) FreeGuide(g);
			_rayGuides.Clear();
			for (int i = 0; i < 5; i++) { if (_rayWork[i] is { } w) FreeWork(w); _rayWork[i] = null; }
			Array.Clear(_rayReady); Array.Clear(_rayOn);
			FreeProbes();
			_rayRt?.DropLive(); _rayRt = null;
			_rayPasses = false; _rayDrawn = 0;
		}
		private long RayBytes() {
			long n = _rayRt?.LiveBytes ?? 0;
			foreach (var g in _rayGuides) n += g.Bytes;
			foreach (var w in _rayWork) n += w?.Bytes ?? 0;
			return n + ProbeBytes();
		}
		// rays: effects of the last frame as bits
		private string RayCounters() {
			if (_rayRt == null) return "";
			var sb = new StringBuilder(96).Append("rays=").Append(_rayDrawn).Append(" rayBuilding=").Append(_rayBuilding).Append(" rayBytes=").Append(RayBytes()).Append(' ');
			for (int i = 0; i < 5; i++) if (_rayWork[i] is { } w) {
				string name = s_rayNames[i];
				sb.Append(name).Append("Step=").Append(_rayReady[i] ? w.Rung + 1 : 0).Append(' ').Append(name).Append("Us=").Append(w.Ms < 0 ? 0 : (int)(w.Ms * 1000)).Append(' ');
			}
			return sb.Append("raySweeps=").Append(_prSweeps).Append(' ').ToString();
		}
		private static readonly string[] s_rayNames = { "rayOcclusion", "rayShadow", "rayLampShadow", "rayReflection", "rayBounce" };
	}
}
