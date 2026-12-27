using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// draws emitters: one draw per emitter and place in the transparent queue, one more for its trails
	internal sealed partial class GpuRasterizer {
		private const int EM_STRIDE = 15, TRAIL_STRIDE = 9, UNIT_SOFT = 11;
		private static readonly int[] EmFormat = { 4, 4, 4, 3 }, TrailFormat = { 3, 2, 4 };
		private struct EmRec { public int E, I; public uint Far; public int Gap; public float Half, A; }
		private struct EmRun { public Emitter Of; public int Gap, At, N, TrailAt, TrailN; }
		private sealed class EmProgram {
			internal uint Id; internal FrameLoc Frame; internal int Serial = -1;   // Serial: pass its frame values are of
			internal int Tex, Textured, Add, Gain, Lit, Depth, Soft, Grid, SunCol, Amb, NumLights, LightPos, LightCol;
		}
		private readonly EmProgram?[] _emPrograms = new EmProgram?[2];    // particles, trails
		private uint _emVao, _emVbo, _emTrailVao, _emTrailVbo;
		private EmRec[] _emRec = Array.Empty<EmRec>();
		private ulong[] _emKeys = Array.Empty<ulong>(); private int[] _emOrder = Array.Empty<int>();
		private double[] _emFar = new double[8]; private int[] _emRank = new int[8], _emSorted = new int[8];
		private float[] _emData = Array.Empty<float>(), _emTrail = Array.Empty<float>();
		private int _emN, _emTrailN;
		private bool _emSent;
		private readonly List<EmRun> _emRuns = new();
		private readonly float[] _ribbon = new float[(EmitterSpec.MAX_POINTS + 1) * 3];

		private static bool AnyEmitted(Lua3DScene s) { foreach (var e in s._emitters) if (e.Count > 0 && e.Spec.Visible) return true; return false; }

		private string EmitterVertex(bool trail) {
			string src = ShaderSources.Get("emitter.vert");
			if (trail) src = src.Insert(src.IndexOf('\n') + 1, "#define TRAIL\n");
			return Ascii(LitLinear ? ShaderSources.LinearVertex(src) : src);
		}
		private string EmitterFragment => Colored(ShaderSources.Get("emitter.frag"));
		private void WantEmitters(Lua3DScene s) {
			int kinds = s.EmitterKinds;
			if ((kinds & 1) != 0) Want(EmitterVertex(false), EmitterFragment);
			if ((kinds & 2) != 0) Want(EmitterVertex(true), EmitterFragment);
		}
		private void DropEmitterPrograms() { _emPrograms[0] = _emPrograms[1] = null; }

		// the particles in view, sorted by place in the queue, then emitter, then depth
		private void BuildEmitters(Lua3DScene s) {
			_emN = _emTrailN = 0; _emRuns.Clear(); _emSent = false;
			var all = s._emitters;
			if (all.Count == 0) return;
			var planes = (ReadOnlySpan<TPlane>)CollectionsMarshal.AsSpan(_tqPlanes);
			int nq = _tq.Count, count = 0;
			if (_emFar.Length < all.Count) { int n = Math.Max(all.Count, _emFar.Length * 2); _emFar = new double[n]; _emRank = new int[n]; _emSorted = new int[n]; }
			for (int ei = 0; ei < all.Count; ei++) {
				var e = all[ei]; var spec = e.Spec;
				_emSorted[ei] = ei; _emFar[ei] = 0;
				if (!spec.Visible) continue;
				if (!s._rttPass) _counts.Live += e.Count;
				if (_emRec.Length < count + e.Count) Array.Resize(ref _emRec, Math.Max(count + e.Count, _emRec.Length * 2));
				double ox = spec.Local ? e.X : 0, oy = spec.Local ? e.Y : 0, oz = spec.Local ? e.Z : 0, sum = 0;
				int first = count;
				for (int i = 0; i < e.Count; i++) {
					ref var p = ref e.Parts[i];
					float t = p.Age / p.Life;
					float a = spec.Alpha * Emitter.At(spec.AlphaOver, t);
					if (spec.ColorOver != null) a *= Row(spec.ColorOver, t, 3);
					float half = p.Size * 0.5f * (spec.SizeOver != null ? Emitter.At(spec.SizeOver, t) : 1);
					if (!(a > 0) || !(half > 0)) continue;
					double x = p.X + ox, y = p.Y + oy, z = p.Z + oz, radius = half * 1.4142136;
					if (spec.Stretch > 0) radius += Math.Sqrt(p.VX * p.VX + p.VY * p.VY + p.VZ * p.VZ) * spec.Stretch * Most(spec.SpeedOver);
					double extent = radius;
					if (spec.TrailTime > 0) extent = Math.Max(extent, TrailReach(e, i) + half * spec.TrailWidth);
					if (!_view.SphereInView(x, y, z, extent)) continue;
					double depth = _view.Depth(x, y, z);
					Reach(depth + extent);
					int gap = 0;
					if (nq > 0) {
						double u = 0, v = 0, r = -1;
						if (planes.Length > 0 && OnCameraPlane(s, x, y, z, out u, out v)) r = radius / (_view.Ortho ? 1 : depth);
						gap = GapOf(_tqKeys, nq, planes, _view.DistSq(x, y, z), x, y, z, u, v, r);
					}
					sum += depth;
					_emRec[count++] = new EmRec { E = ei, I = i, Gap = gap, Far = ~OrderBits((float)depth), Half = half, A = Math.Min(a, 1) };
				}
				if (count > first) _emFar[ei] = -sum / (count - first);
			}
			if (count == 0) return;
			Array.Sort(_emFar, _emSorted, 0, all.Count);   // the farthest emitter first
			for (int k = 0; k < all.Count; k++) _emRank[_emSorted[k]] = Math.Min(k, 0xFFFF);
			if (_emKeys.Length < count) { int n = Math.Max(count, _emKeys.Length * 2); _emKeys = new ulong[n]; _emOrder = new int[n]; }
			for (int k = 0; k < count; k++) {
				ref var rec = ref _emRec[k];
				_emKeys[k] = (ulong)Math.Min(rec.Gap, 0xFFFF) << 48 | (ulong)_emRank[rec.E] << 32 | rec.Far;
				_emOrder[k] = k;
			}
			Array.Sort(_emKeys, _emOrder, 0, count);
			if (_emData.Length < count * EM_STRIDE) _emData = new float[Math.Max(count * EM_STRIDE, _emData.Length * 2)];
			int runE = -1, runGap = -1;
			for (int k = 0; k < count; k++) {
				ref var rec = ref _emRec[_emOrder[k]];
				var e = all[rec.E];
				if (rec.E != runE || rec.Gap != runGap) {
					runE = rec.E; runGap = rec.Gap;
					_emRuns.Add(new EmRun { Of = e, Gap = runGap, At = _emN, TrailAt = _emTrailN });
				}
				ref var run = ref CollectionsMarshal.AsSpan(_emRuns)[^1];
				WriteParticle(e, rec, _emN++);
				run.N++;
				if (e.Spec.TrailTime > 0) { WriteTrail(s, e, rec); run.TrailN = _emTrailN - run.TrailAt; }
			}
		}
		private static float Row(float[] table, float t, int column) {
			float x = t * EmitterSpec.STEPS; int i = Math.Min((int)x, EmitterSpec.STEPS - 1), at = i * 4 + column;
			return table[at] + (table[at + 4] - table[at]) * (x - i);
		}
		private static float Most(float[]? table) { if (table == null) return 1; float m = 0; foreach (float v in table) m = Math.Max(m, Math.Abs(v)); return m; }
		private static double TrailReach(Emitter e, int i) {
			ref var p = ref e.Parts[i];
			double far = 0;
			for (int k = 0, at = i * e.Spec.TrailPoints * 3; k < p.Points; k++, at += 3) {
				double dx = e.Trails[at] - p.X, dy = e.Trails[at + 1] - p.Y, dz = e.Trails[at + 2] - p.Z;
				far = Math.Max(far, dx * dx + dy * dy + dz * dz);
			}
			return Math.Sqrt(far);
		}

		private void WriteParticle(Emitter e, in EmRec rec, int slot) {
			var spec = e.Spec;
			ref var p = ref e.Parts[rec.I];
			float t = p.Age / p.Life;
			var d = _emData.AsSpan(slot * EM_STRIDE, EM_STRIDE);
			d[0] = p.X + (spec.Local ? (float)e.X : 0); d[1] = p.Y + (spec.Local ? (float)e.Y : 0); d[2] = p.Z + (spec.Local ? (float)e.Z : 0); d[3] = rec.Half;
			float along = spec.Stretch * (spec.Stretch > 0 && spec.SpeedOver != null ? Emitter.At(spec.SpeedOver, t) : 1);
			d[4] = p.VX * along; d[5] = p.VY * along; d[6] = p.VZ * along; d[7] = p.Turn + p.Spin * p.Age;
			Colour(spec, p, t, out d[8], out d[9], out d[10]); d[11] = rec.A;
			float frame = p.Frame, next = frame, share = 0;
			if (spec.Frames > 1 && (spec.FrameRate > 0 || !spec.RandomFrame)) {
				float at = spec.FrameRate > 0 ? frame + p.Age * spec.FrameRate : t * spec.Frames, whole = MathF.Floor(at);
				share = spec.FrameBlend ? at - whole : 0;
				if (spec.FrameRate > 0) { frame = whole % spec.Frames; next = (whole + 1) % spec.Frames; }
				else { frame = Math.Min(whole, spec.Frames - 1); next = Math.Min(whole + 1, spec.Frames - 1); }
			}
			d[12] = Math.Min(frame, spec.Frames - 1); d[13] = Math.Min(next, spec.Frames - 1); d[14] = share;
		}
		private static void Colour(EmitterSpec spec, in EmitterParticle p, float t, out float r, out float g, out float b) {
			r = p.R; g = p.G; b = p.B;
			if (spec.ColorOver == null) return;
			r *= Row(spec.ColorOver, t, 0); g *= Row(spec.ColorOver, t, 1); b *= Row(spec.ColorOver, t, 2);
		}

		// a ribbon that turns to the camera, thin and clear at its end
		private void WriteTrail(Lua3DScene s, Emitter e, in EmRec rec) {
			var spec = e.Spec;
			ref var p = ref e.Parts[rec.I];
			int n = p.Points, points = spec.TrailPoints;
			if (n == 0) return;
			float ox = spec.Local ? (float)e.X : 0, oy = spec.Local ? (float)e.Y : 0, oz = spec.Local ? (float)e.Z : 0;
			var line = _ribbon;
			line[0] = p.X + ox; line[1] = p.Y + oy; line[2] = p.Z + oz;
			for (int k = 0; k < n; k++) {
				int at = (rec.I * points + (p.Head - k + points) % points) * 3;
				line[k * 3 + 3] = e.Trails[at] + ox; line[k * 3 + 4] = e.Trails[at + 1] + oy; line[k * 3 + 5] = e.Trails[at + 2] + oz;
			}
			int need = (_emTrailN + n * 6) * TRAIL_STRIDE;
			if (_emTrail.Length < need) Array.Resize(ref _emTrail, Math.Max(need, _emTrail.Length * 2));
			Colour(spec, p, p.Age / p.Life, out float r, out float g, out float b);
			Span<float> a0 = stackalloc float[TRAIL_STRIDE], a1 = stackalloc float[TRAIL_STRIDE], b0 = stackalloc float[TRAIL_STRIDE], b1 = stackalloc float[TRAIL_STRIDE];
			float half = rec.Half * spec.TrailWidth, sx = 0, sy = 0, sz = 0;
			for (int k = 0; k <= n; k++) {
				int here = k * 3, from = Math.Max(k - 1, 0) * 3, to = Math.Min(k + 1, n) * 3;
				float tx = line[to] - line[from], ty = line[to + 1] - line[from + 1], tz = line[to + 2] - line[from + 2];
				float vx = (float)s._Fx, vy = (float)s._Fy, vz = (float)s._Fz;
				if (!_view.Ortho) { vx = line[here] - (float)s._camX; vy = line[here + 1] - (float)s._camY; vz = line[here + 2] - (float)s._camZ; }
				float cx = ty * vz - tz * vy, cy = tz * vx - tx * vz, cz = tx * vy - ty * vx, l = MathF.Sqrt(cx * cx + cy * cy + cz * cz);
				if (l > 1e-9f) { sx = cx / l; sy = cy / l; sz = cz / l; }   // else the side before it
				float left = 1 - k / (float)points, w = half * Math.Max(left, 0), alpha = rec.A * Math.Max(left, 0), v = k / (float)points;
				Vertex(b0, line, here, sx * w, sy * w, sz * w, 0, v, r, g, b, alpha);
				Vertex(b1, line, here, -sx * w, -sy * w, -sz * w, 1, v, r, g, b, alpha);
				if (k > 0) { Put(a0); Put(a1); Put(b0); Put(b0); Put(a1); Put(b1); }
				b0.CopyTo(a0); b1.CopyTo(a1);
			}
		}
		private static void Vertex(Span<float> to, float[] line, int at, float x, float y, float z, float u, float v, float r, float g, float b, float a) {
			to[0] = line[at] + x; to[1] = line[at + 1] + y; to[2] = line[at + 2] + z; to[3] = u; to[4] = v; to[5] = r; to[6] = g; to[7] = b; to[8] = a;
		}
		private void Put(ReadOnlySpan<float> vertex) => vertex.CopyTo(_emTrail.AsSpan(_emTrailN++ * TRAIL_STRIDE));

		// ── drawing ──
		private EmProgram EmitterProgram(bool trail) {
			if (_emPrograms[trail ? 1 : 0] is { } made) return made;
			uint id = CachedProg(EmitterVertex(trail), EmitterFragment);
			int g(string n) => Gl.GetUniformLocation(id, n);
			return _emPrograms[trail ? 1 : 0] = new EmProgram {
				Id = id, Frame = FrameLoc.Of(Gl, id), Tex = g("uTex"), Textured = g("uTextured"), Add = g("uAdd"), Gain = g("uGain"), Lit = g("uLit"), Depth = g("uSceneDepth"), Soft = g("uSoft"),
				Grid = g("uGrid"), SunCol = g("uSunCol"), Amb = g("uAmb"), NumLights = g("uNumLights"), LightPos = g("uLightPosR[0]"), LightCol = g("uLightCol[0]"),
			};
		}
		// binds it, with the values of the pass
		private void UseEmitters(Lua3DScene s, EmProgram p, EmitterSpec spec, int textured, uint depth) {
			UseProgram(p.Id);
			if (p.Serial != _passSerial) {
				p.Serial = _passSerial;
				SetCamera(p.Frame, s);
				SetFog(p.Frame, s, LitLinear);
				Uniform1(p.Tex, 0); Uniform1(p.Depth, UNIT_SOFT);
				Uniform3(p.SunCol, (float)s._sunR, (float)s._sunG, (float)s._sunB); Uniform3(p.Amb, (float)s._ambR, (float)s._ambG, (float)s._ambB);
				Uniform1(p.NumLights, _passLights);
				if (_passLights > 0) { Uniform4(p.LightPos, (uint)_passLights, new ReadOnlySpan<float>(_lpos, 0, _passLights * 4)); Uniform3(p.LightCol, (uint)_passLights, new ReadOnlySpan<float>(_lcol, 0, _passLights * 3)); }
			}
			Uniform1(p.Textured, textured);
			Uniform1(p.Add, spec.Add ? 1 : 0);
			Uniform1(p.Gain, spec.Glow);
			Uniform1(p.Lit, spec.Lit && s._useLights ? 1 : 0);
			DepthAB(s, out float A, out float B);
			Uniform4(p.Soft, depth != 0 ? 1 / spec.Soft : 0f, A, B, s._orthoHeight > 0 ? 1f : 0f);
			if (p.Grid >= 0) Uniform2(p.Grid, (float)spec.Columns, (float)spec.Rows);
		}

		// the runs of one place in the queue from run `at` on; returns the next one
		private int DrawEmitters(Lua3DScene s, int at, int gap) {
			if (!_emSent) {
				_emSent = true;
				if (_emVao == 0) { _emVao = MakeVao(EmFormat, 1); _emVbo = Gl.GenBuffer(); }
				Gl.BindBuffer(BufferTargetARB.ArrayBuffer, _emVbo);
				UploadBuffer<float>(BufferTargetARB.ArrayBuffer, new ReadOnlySpan<float>(_emData, 0, _emN * EM_STRIDE), BufferUsageARB.StreamDraw);
				if (_emTrailN > 0) {
					if (_emTrailVao == 0) { _emTrailVao = MakeVao(TrailFormat, 0); _emTrailVbo = Gl.GenBuffer(); }
					Gl.BindBuffer(BufferTargetARB.ArrayBuffer, _emTrailVbo);
					UploadBuffer<float>(BufferTargetARB.ArrayBuffer, new ReadOnlySpan<float>(_emTrail, 0, _emTrailN * TRAIL_STRIDE), BufferUsageARB.StreamDraw);
				}
			}
			bool softUnit = false;
			for (; at < _emRuns.Count && _emRuns[at].Gap == gap; at++) {
				var run = _emRuns[at]; var spec = run.Of.Spec;
				uint depth = spec.Soft > 0 ? SoftDepth(s) : 0;
				if (depth != 0 && !softUnit) { softUnit = true; Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_SOFT); BindTexture(depth); }
				Gl.ActiveTexture(TextureUnit.Texture0);
				if (spec.Add) GlPass.BlendAdd(Gl); else GlPass.BlendOver(Gl);
				uint tex = 0;
				if (run.TrailN > 0 && (spec.TrailSprite < 0 || (tex = SpriteFor(s, spec.TrailSprite)) != 0)) {
					UseEmitters(s, EmitterProgram(true), spec, spec.TrailSprite < 0 ? 2 : 1, depth);
					if (tex != 0) BindTexture(tex);
					UseVao(_emTrailVao); BindVertices(TrailFormat, _emTrailVbo, 0, TRAIL_STRIDE);
					Triangles(ref _counts.Particles, run.TrailAt, run.TrailN);
				}
				if (spec.Sprite >= 0 && (tex = SpriteFor(s, spec.Sprite)) == 0) continue;
				UseEmitters(s, EmitterProgram(false), spec, spec.Sprite >= 0 ? 1 : 0, depth);
				if (spec.Sprite >= 0) BindTexture(tex);
				UseVao(_emVao); BindVertices(EmFormat, _emVbo, run.At, EM_STRIDE);
				if (!s._rttPass) _counts.Submitted += run.N;
				CountDraw(ref _counts.Particles, run.N * 4, run.N * 2);
				Gl.DrawArraysInstanced(PrimitiveType.TriangleStrip, 0, 4, (uint)run.N);
			}
			if (softUnit) { Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_SOFT); BindTexture(0); Gl.ActiveTexture(TextureUnit.Texture0); }
			return at;
		}

		// ── depth of the opaque world, copied once a pass; 0 in mirrors ──
		private int _softSerial = -1;
		private static GL? s_noSoftGl;    // context that cannot copy it
		private uint SoftDepth(Lua3DScene s) {
			if (s._rttPass || _envFace || s_noSoftGl == Gl) return 0;
			var size = _size;
			if (_softSerial == _passSerial) return size.SoftDepth;
			uint target = (uint)Gl.GetInteger(GLEnum.DrawFramebufferBinding);
			bool fresh = size.SoftDepth == 0;
			if (fresh) MakeSoftDepth(size);
			Gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, target);
			Gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer, size.SoftFbo);
			if (fresh) while (Gl.GetError() != GLEnum.NoError) { }
			Gl.BlitFramebuffer(0, 0, size.W, size.H, 0, 0, size.W, size.H, (uint)ClearBufferMask.DepthBufferBit, BlitFramebufferFilter.Nearest);
			bool failed = fresh && Gl.GetError() != GLEnum.NoError;
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, target);
			if (failed) {
				Trace.TraceWarning("Depth cannot be copied: particles have hard edges");
				s_noSoftGl = Gl;
				FreeSoftDepth(size);
				return 0;
			}
			size.SoftUsed = _frame;
			_softSerial = _passSerial;
			return size.SoftDepth;
		}
		private unsafe void MakeSoftDepth(SizeTargets size) {
			_counts.Targets++;
			size.SoftDepth = Gl.GenTexture();
			Gl.ActiveTexture(TextureUnit.Texture0);
			BindTexture(size.SoftDepth);
			Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)InternalFormat.DepthComponent24, (uint)size.W, (uint)size.H, 0, PixelFormat.DepthComponent, PixelType.UnsignedInt, (void*)0);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
			BindTexture(0);
			size.SoftFbo = Gl.GenFramebuffer();
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, size.SoftFbo);
			Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, TextureTarget.Texture2D, size.SoftDepth, 0);
			var none = GLEnum.None;
			Gl.DrawBuffers(1, &none);
			Gl.ReadBuffer(ReadBufferMode.None);
		}
		private void FreeSoftDepth(SizeTargets size) {
			if (size.SoftFbo != 0) Gl.DeleteFramebuffer(size.SoftFbo);
			if (size.SoftDepth != 0) Gl.DeleteTexture(size.SoftDepth);
			size.SoftFbo = size.SoftDepth = 0;
			_softSerial = -1;
		}
		private void PruneSoftDepth() {
			foreach (var size in _sizes) if (size.SoftDepth != 0 && _frame - size.SoftUsed > Lua3DScene.SpareFrames) FreeSoftDepth(size);
		}

		private void FreeEmitters() {
			if (_emVao != 0) { Gl.DeleteVertexArray(_emVao); Gl.DeleteBuffer(_emVbo); }
			if (_emTrailVao != 0) { Gl.DeleteVertexArray(_emTrailVao); Gl.DeleteBuffer(_emTrailVbo); }
			_emVao = _emVbo = _emTrailVao = _emTrailVbo = 0;
			DropEmitterPrograms();
			_emRuns.Clear(); _emN = _emTrailN = 0;
		}
	}
}
