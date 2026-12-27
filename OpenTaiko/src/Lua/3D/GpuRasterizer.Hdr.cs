using System;
using System.Collections.Generic;
using System.Diagnostics;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// The linear float target of a frame, its background and the resolve into the canvas.
	internal sealed partial class GpuRasterizer {
		/// <summary>Test switch: as if the driver had no float targets.</summary>
		internal static bool NoFloat;

		private bool _hdr;   // this frame is drawn into _size.Hdr

		// ── float formats, tried once per context ──
		private static GL? s_floatGl;
		private static bool s_half, s_packed;
		private bool HdrOk {
			get {
				if (NoFloat) return false;
				if (s_floatGl != Gl) TryFloats();
				return s_half;
			}
		}
		private unsafe void TryFloats() {
			s_floatGl = Gl;
			uint fbo = (uint)Gl.GetInteger(GLEnum.DrawFramebufferBinding), tex = (uint)Gl.GetInteger(GLEnum.TextureBinding2D);
			bool Works(InternalFormat format) {
				var t = MakeTarget(4, 4, format);
				bool ok = Gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer) == GLEnum.FramebufferComplete;
				FreeTarget(t);
				_counts.Targets--;
				return ok;
			}
			s_half = GraphicsInfo.HalfFloatTargets && Works(InternalFormat.Rgba16f);
			s_packed = GraphicsInfo.PackedFloatTargets && Works(InternalFormat.R11fG11fB10f);
			while (Gl.GetError() != GLEnum.NoError) { }
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
			Gl.BindTexture(TextureTarget.Texture2D, tex);
			Trace.TraceInformation($"Float targets: RGBA16F {(s_half ? "yes" : "no")}, R11F {(s_packed ? "yes" : "no")}");
		}

		// the scene's linear picture is float; its mirrors then keep values above 1
		private bool SceneHdr(Lua3DScene s) => s.AsksHdr && HdrOk;
		private bool WantsHdr(Lua3DScene s) => !s._rttPass && SceneHdr(s);
		private bool ToneInShaders => _color >> 2 != 0;

		// ── colour state of the scene's programs ──
		// bit 0 COLOR_OUT, 1 LINEAR_LIGHT, 2-4 tone curve + 1 (exposure and curve in the shaders, without float targets)
		private int _color, _colorToneRev;
		internal static int TestColor;
		private bool LitLinear => (_color & 2) != 0;
		private int ColorOf(Lua3DScene s) {
			int light = s._linearLight ? TestColor | 3 : TestColor;
			if (!s.AsksHdr) return light;
			if (HdrOk) return light | 1;
			if (s._tone == Lua3DScene.CustomCurve) ResolveFor(s);   // compiles it alone first
			int tone = CurveOf(s);
			return tone == 0 && s._exposure == 1 ? light : light | 1 | tone + 1 << 2;
		}
		// before any program of the scene is asked for
		private void UseColor(Lua3DScene s) {
			int color = ColorOf(s), rev = color >> 2 == Lua3DScene.CustomCurve + 1 ? s._toneRev : 0;
			bool air = s.HasAir, volume = WantsVolume(s);
			if (color == _color && rev == _colorToneRev && air == _airOn && volume == _volOn) return;
			_color = color; _colorToneRev = rev; _airOn = air; _volOn = volume;
			_toneText = rev == 0 ? "" : ToneText(s._toneSrc);
			if (s.AsksHdr && !HdrOk) Trace.TraceInformation("No float targets: exposure and tone curve run in the shaders, without colour table and bloom");
			// all but the shared ones are built again
			_prog = _progShadow = _progP = _progAirSky = 0;
			DropEmitterPrograms();
			_styleRevision = -1;
			ClearLooks(); ResetCopyPrograms();
			ClearSurfaces();
			ClearSky();
		}

		// ── the frame's target ──
		private bool NeedsAlpha(Lua3DScene s, bool covered) => s._keepAlpha || s._outlineTh > 0 || HasOpaque
			|| (covered ? !s._blackSky && !s._skyOpaque : !s._canvas.Opaque);

		// covered: the sky fills the background. False: draw into the canvas
		private bool EnsureHdr(Lua3DScene s, bool covered) {
			_size.Alpha |= NeedsAlpha(s, covered);
			_size.HdrUsed = _frame;
			while (s_half) {
				var format = _size.Alpha || !s_packed ? InternalFormat.Rgba16f : InternalFormat.R11fG11fB10f;
				if (_size.Hdr?.Format == format) { _counts.Hdr = format == InternalFormat.Rgba16f ? 2 : 1; return true; }
				if (_size.Hdr != null) FreeTarget(_size.Hdr);
				_size.Hdr = MakeTarget(_size.W, _size.H, format);
				AttachDepth();
				if (Gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer) == GLEnum.FramebufferComplete) continue;
				Trace.TraceWarning($"{format} target of {_size.W} x {_size.H} is not complete");
				FreeTarget(_size.Hdr);
				_size.Hdr = null;
				if (format == InternalFormat.Rgba16f) s_half = false; else s_packed = false;
			}
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, _size.Fbo);
			return false;
		}

		// float targets not drawn into for a while
		private void PruneHdr() {
			void Free(ref PassTarget? t) { if (t != null) FreeTarget(t); t = null; }
			foreach (var size in _sizes) {
				if (_frame - size.DispUsed > Lua3DScene.SpareFrames) { Free(ref size.DispA); Free(ref size.DispB); }
				if (_frame - size.TempUsed > Lua3DScene.SpareFrames) Free(ref size.HdrTemp);
				if (_frame - size.HdrUsed > Lua3DScene.SpareFrames) { Free(ref size.Hdr); size.Alpha = false; }
			}
			if (_meter != null && _frame - _meterUsed > Lua3DScene.SpareFrames) FreeMeter();
		}

		internal static double ToLinear(double c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);

		private void HdrBackground(Lua3DScene s, bool covered) {
			uint fbo = _samples > 0 ? _size.Ms!.Fbo : _size.Hdr!.Fbo;
			if (covered) {
				GlPass.Target(Gl, fbo, s._w, s._h);
				GlPass.ClearColorDepth(Gl, 0, 0, 0);
			} else if (s._canvas.Flat is { } c) {
				GlPass.Target(Gl, fbo, s._w, s._h);
				float Channel(int shift) => (float)ToLinear((c >> shift & 255) / 255.0);
				Gl.ClearColor(Channel(0), Channel(8), Channel(16), (c >> 24) / 255f);
				Gl.DepthMask(true);
				Gl.Clear((uint)(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit));
			} else {
				GlPass.FullScreen(Gl);
				Convert(s, 0, s._canvas.Pointer, fbo);
				GlPass.ClearDepth(Gl);
			}
		}

		// the canvas is opaque after this frame, as far as is known
		private bool KeepsOpaque(Lua3DScene s) => _hdr && !_size.Alpha && !_userPostOk && !Chains(_finalPasses);

		// ── opaque passes inside a linear frame: neighbours of one space run together ──
		private void HdrGroups(Lua3DScene s, List<Pass> passes) {
			for (int i = 0, n; i < passes.Count; i += n) {
				bool linear = passes[i].Effect.Linear;
				for (n = 1; i + n < passes.Count && passes[i + n].Effect.Linear == linear;) n++;
				var group = n == passes.Count ? passes : passes.GetRange(i, n);
				if (linear) LinearGroup(s, group); else DisplayGroup(s, group);
			}
		}
		private void LinearGroup(Lua3DScene s, List<Pass> passes) {
			var hdr = _size.Hdr!;
			PassTarget? temp = null;
			if (Chains(passes)) {
				if (_size.HdrTemp is { } old && old.Format != hdr.Format) { FreeTarget(old); _size.HdrTemp = null; }
				if (_size.HdrTemp == null) { _size.HdrTemp = MakeTarget(_size.W, _size.H, hdr.Format); AttachDepth(); }
				_size.TempUsed = _frame;
				temp = _size.HdrTemp;
			}
			if (RunEffects(s, passes, new(hdr.Texture, hdr.Fbo, temp?.Texture ?? 0, temp?.Fbo ?? 0, hdr.Format, true))) (_size.Hdr, _size.HdrTemp) = (temp, hdr);
		}
		private void DisplayGroup(Lua3DScene s, List<Pass> passes) {
			var hdr = _size.Hdr!;
			PassTarget Copy(ref PassTarget? t) => t ??= MakeTarget(_size.W, _size.H, InternalFormat.Rgba16f);
			_size.DispUsed = _frame;
			var a = Copy(ref _size.DispA); var b = Chains(passes) ? Copy(ref _size.DispB) : null;
			GlPass.FullScreen(Gl);
			Convert(s, 1, hdr.Texture, a.Fbo);
			if (RunEffects(s, passes, new(a.Texture, a.Fbo, b?.Texture ?? 0, b?.Fbo ?? 0, InternalFormat.Rgba16f, false))) Convert(s, 0, b!.Texture, hdr.Fbo);
			else GlPass.Target(Gl, hdr.Fbo, s._w, s._h);
		}

		private uint _progConvert;
		private int _cvTex, _cvWay, _cvMax;
		private static string ConvertSource => ShaderSources.Full("convert.frag");
		// way 0: display to linear, 1: linear to display. Full-screen state set by the caller
		private void Convert(Lua3DScene s, int way, uint texture, uint fbo) {
			if (_progConvert == 0) {
				_progConvert = CachedProg(Ascii(VSPOST), ConvertSource);
				_cvTex = Gl.GetUniformLocation(_progConvert, "uTex"); _cvWay = Gl.GetUniformLocation(_progConvert, "uWay"); _cvMax = Gl.GetUniformLocation(_progConvert, "uHdrMax");
			}
			GlPass.Target(Gl, fbo, s._w, s._h);
			UseProgram(_progConvert);
			Uniform1(_cvTex, 0); Uniform1(_cvWay, way); Uniform1(_cvMax, HdrMax);
			UseVao(_vaoPost);
			BindOn(0, texture, _dioramaSampler);
			Triangles(ref _counts.Post, 0, 3);
			BindOn(0, 0, 0);
		}
		private void BindOn(int unit, uint texture, uint sampler) {
			Gl.ActiveTexture(TextureUnit.Texture0 + unit);
			Gl.BindSampler((uint)unit, sampler);
			BindTexture(texture);
			Gl.ActiveTexture(TextureUnit.Texture0);
		}

		// ── resolve: exposure, curve, table, encode, dither ──
		private sealed class ResolveProgram { internal uint Id; internal bool Own; internal int Tex, Bloom, Meter, Table, Res, Tone, User, Time; }
		private readonly Dictionary<int, ResolveProgram> _resolves = new();   // by ResolveKey
		private int _ownToneRev;          // custom curve revision of the own ones
		private int _badToneRev = -1;     // custom curve that does not compile
		private string _toneText = "";    // custom curve in the scene's programs

		private int CurveOf(Lua3DScene s) => s._tone == Lua3DScene.CustomCurve && s._toneRev == _badToneRev ? 0 : s._tone;
		private const int BLOOMED = 16, METERED = 32;
		private int ResolveKey(Lua3DScene s) => CurveOf(s) | (s._table >= 0 ? 8 : 0) | (s._bloomFrom != null && s._targets.ContainsKey(s._bloomFrom) ? BLOOMED : 0) | (s._autoExposure ? METERED : 0);

		internal static string ToneText(string source) => "uniform vec4 uToneUser[4]; uniform float uToneTime;\n#define uTime uToneTime\n#line 1\n" + source + "\n#undef uTime\n";
		private const string ToneMark = "// tone user";
		internal static string ResolveSource(int tone, bool table, bool bloom, bool meter, string toneText) {
			string src = ShaderSources.Full("resolve.frag");
			string defines = $"#define TONE {tone}\n" + (table ? "#define TABLE\n" : "") + (bloom ? "#define BLOOM\n" : "") + (meter ? "#define METER\n" : "");
			return Ascii(src.Insert(src.IndexOf('\n') + 1, defines).Replace(ToneMark, toneText));
		}
		private static string ResolveSource(Lua3DScene s, int key) =>
			ResolveSource(key & 7, (key & 8) != 0, (key & BLOOMED) != 0, (key & METERED) != 0, (key & 7) == Lua3DScene.CustomCurve ? ToneText(s._toneSrc) : "");

		private ResolveProgram ResolveFor(Lua3DScene s) {
			if (s._tone == Lua3DScene.CustomCurve && _ownToneRev != s._toneRev) { ClearResolves(false); _ownToneRev = s._toneRev; }
			while (true) {
				int key = ResolveKey(s);
				if (_resolves.TryGetValue(key, out var have)) return have;
				bool own = (key & 7) == Lua3DScene.CustomCurve;
				string vs = Ascii(VSPOST), fs = ResolveSource(s, key);
				uint p;
				try { p = own ? OwnProgram(vs, fs) : CachedProg(vs, fs); }
				catch (Exception e) when (own) {
					_badToneRev = s._toneRev;
					LastShaderError = "tone curve: " + e.Message;
					Trace.TraceError("SetToneMap: the custom curve failed to compile, using none.\n" + e);
					continue;
				}
				int g(string n) => Gl.GetUniformLocation(p, n);
				return _resolves[key] = new() { Id = p, Own = own, Tex = g("uTex"), Bloom = g("uBloom"), Meter = g("uMeter"), Table = g("uTable"), Res = g("uRes"), Tone = g("uTone"), User = g("uToneUser[0]"), Time = g("uToneTime") };
			}
		}
		// the shared programs stay in s_progCache
		private void ClearResolves(bool all) {
			foreach (var (key, p) in _resolves) {
				if (p.Own) Gl.DeleteProgram(p.Id);
				if (p.Own || all) _resolves.Remove(key);
			}
			if (all) _progConvert = 0;
		}

		private const int UNIT_BLOOM = 1, UNIT_METER = 2, UNIT_TABLE = 3;
		// into the canvas, or the temp target (_frameInTemp)
		private void Resolve(Lua3DScene s) {
			var p = ResolveFor(s);
			GlPass.FullScreen(Gl);
			GlPass.Target(Gl, _frameInTemp ? _size.TempFbo : _size.Fbo, s._w, s._h);
			var made = NamedOf(s._table);   // a target counts once a pass has filled it
			uint table = s._table < 0 || made?.Ready == false ? 0 : TexFor(s, s._table);
			int blocks = s._tableSize > 0 ? s._tableSize : made != null ? made.H : s._tex.TryGetValue(s._table, out var image) ? image.H : 0;
			UseProgram(p.Id);
			UseVao(_vaoPost);
			Uniform1(p.Tex, 0); Uniform1(p.Table, UNIT_TABLE); Uniform1(p.Bloom, UNIT_BLOOM); Uniform1(p.Meter, UNIT_METER);
			Uniform2(p.Res, (float)s._w, (float)s._h);
			Uniform4(p.Tone, (float)s._exposure, (float)s._bloomAmount, Math.Max(blocks, 2), table != 0 && blocks > 1 ? (float)s._tableAmount : 0f);
			Uniform4(p.User, 4u, (ReadOnlySpan<float>)s._toneUser);
			Uniform1(p.Time, (float)s._shaderTime);
			if (p.Table >= 0) BindOn(UNIT_TABLE, table, _postLinSampler);
			if (p.Bloom >= 0) BindOn(UNIT_BLOOM, NamedOf(s._bloomFrom)?.Texture ?? 0, _postLinSampler);
			if (p.Meter >= 0) BindOn(UNIT_METER, _exposures[_exposureAt]!.Texture, _dioramaSampler);
			BindOn(0, _size.Hdr!.Texture, _dioramaSampler);
			Triangles(ref _counts.Post, 0, 3);
			BindOn(0, 0, 0);
			if (p.Table >= 0) BindOn(UNIT_TABLE, 0, 0);
			if (p.Bloom >= 0) BindOn(UNIT_BLOOM, 0, 0);
			if (p.Meter >= 0) BindOn(UNIT_METER, 0, 0);
		}
	}
}
