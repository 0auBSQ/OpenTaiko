using System;
using System.Collections.Generic;
using System.Diagnostics;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// Named targets of post passes, and the automatic exposure.
	internal sealed partial class GpuRasterizer {
		private sealed class NamedTarget(SceneTarget spec) {
			internal readonly SceneTarget Spec = spec;
			internal InternalFormat Wanted;
			internal int W, H;
			internal readonly PassTarget?[] Pictures = new PassTarget?[2];   // the second one only with history
			internal readonly bool[] Filled = new bool[2];
			internal int At, Written = -1;   // newest picture, last frame it was written in
			internal bool Linear;            // it holds what a linear pass wrote
			internal uint Texture => Pictures[At]!.Texture;
			internal bool Ready => Filled[At];
		}
		// freed by Dispose, a new size or a new format only
		private readonly List<NamedTarget> _named = new();
		private int _historyRev;

		private NamedTarget? NamedOf(string? name) {
			foreach (var n in _named) if (n.Spec.name == name) return n;
			return null;
		}
		private NamedTarget? NamedOf(int texture) {
			foreach (var n in _named) if (n.Spec.texture == texture) return n;
			return null;
		}

		// before the first pass of a frame
		private void EnsureNamed(Lua3DScene s) {
			bool reset = _historyRev != s._historyRev;
			_historyRev = s._historyRev;
			if (reset) _adapted = false;
			if (s._targets.Count == 0 && _named.Count == 0) return;
			Gl.ActiveTexture(TextureUnit.Texture0);
			for (int i = _named.Count - 1; i >= 0; i--) {
				var n = _named[i];
				bool kept = s._targets.TryGetValue(n.Spec.name, out var spec) && spec == n.Spec && n.Wanted == FormatOf(spec) && spec.Size(s._w, s._h) == (n.W, n.H);
				if (!kept) { FreeNamed(n); _named.RemoveAt(i); } else if (reset) Clear(n);
			}
			if (_named.Count == s._targets.Count) return;
			foreach (var spec in s._targets.Values) {
				if (NamedOf(spec.name) != null) continue;
				var n = new NamedTarget(spec) { Wanted = FormatOf(spec) };
				(n.W, n.H) = spec.Size(s._w, s._h);
				for (int i = 0; i < (spec.History ? 2 : 1); i++) {
					var t = n.Pictures[i] = MakeComplete(n.W, n.H, n.Wanted);
					int filter = (int)(spec.Smooth ? GLEnum.Linear : GLEnum.Nearest);
					SetSampling(t, filter, filter);
				}
				Clear(n);
				_named.Add(n);
			}
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, _size.Fbo);
		}
		private InternalFormat FormatOf(SceneTarget spec) => spec.Format switch {
			InternalFormat.Rgba8 or InternalFormat.R8 => spec.Format,
			_ when !HdrOk => InternalFormat.Rgba8,
			InternalFormat.R11fG11fB10f when !s_packed => InternalFormat.Rgba16f,
			_ => spec.Format,
		};
		// the format, or the next one the driver can draw to
		private PassTarget MakeComplete(int w, int h, InternalFormat format) {
			var asked = format;
			while (true) {
				var t = MakeTarget(w, h, format);
				t.Asked = asked;
				if (format == InternalFormat.Rgba8 || Gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer) == GLEnum.FramebufferComplete) return t;
				Trace.TraceWarning($"{format} target of {w} x {h} is not complete");
				FreeTarget(t); _counts.Targets--;
				format = format is InternalFormat.Rgba16f or InternalFormat.R8 ? InternalFormat.Rgba8 : InternalFormat.Rgba16f;
			}
		}
		private void SetSampling(PassTarget t, int min, int mag) {
			BindTexture(t.Texture);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, min);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, mag);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
			BindTexture(0);
		}
		private void Clear(NamedTarget n) {
			foreach (var t in n.Pictures) if (t != null) ClearTarget(t);
			n.Filled[0] = n.Filled[1] = false;
			n.Written = -1;
		}
		private void ClearTarget(PassTarget t) {
			GlPass.Target(Gl, t.Fbo, t.Width, t.Height);
			Gl.ClearColor(0f, 0f, 0f, 0f);
			Gl.Clear((uint)ClearBufferMask.ColorBufferBit);
		}
		private void FreeNamed(NamedTarget n) { foreach (var t in n.Pictures) if (t != null) FreeTarget(t); }
		private void ClearNamed() {
			foreach (var n in _named) FreeNamed(n);
			_named.Clear();
			FreeMeter();
		}
		internal void DropTarget(SceneTarget spec) {
			int at = _named.FindIndex(n => n.Spec == spec);
			if (at < 0) return;
			FreeNamed(_named[at]);
			_named.RemoveAt(at);
		}

		// the framebuffer to write; with history the first write of a frame turns the pictures over
		private uint WriteTo(NamedTarget n, bool blended, bool linear) {
			if (n.Written != _frame && n.Pictures[1] != null) {
				uint last = n.Pictures[n.At]!.Fbo;
				n.At ^= 1;
				if (blended) CopyColor(last, n.W, n.H, n.Pictures[n.At]!.Fbo, n.W, n.H);
			}
			n.Written = _frame; n.Filled[n.At] = true; n.Linear = linear;
			return n.Pictures[n.At]!.Fbo;
		}
		// inputs from unit 4 on; false when a last frame is missing
		private bool BindReads(uint program, List<PassRead> reads, uint scene) {
			bool history = true;
			for (int i = 0; i < reads.Count; i++) {
				var (name, from, last) = reads[i];
				uint texture = 0, sampler = _dioramaSampler;
				switch (from) {
					case "color": texture = scene; break;
					case "depth": texture = _size.Depth; break;
					case "normal": texture = _size.Screen?.Normal?.Texture ?? 0; break;
					case "motion": texture = _size.Screen?.Motion?.Texture ?? 0; break;
					case "objectId": texture = _size.Screen?.Ids?.Texture ?? 0; break;
					case "sunShadow": texture = _postShadows ? SunMap() : 0; break;
					default:
						var n = NamedOf(from);
						int at = n == null ? 0 : last && n.Written == _frame ? n.At ^ 1 : n.At;
						if (last && (n == null || n.Pictures[1] == null || !n.Filled[at])) history = false;
						if (n == null || last && n.Pictures[1] == null) break;
						texture = n.Pictures[at]!.Texture;
						if (n.Spec.Smooth) sampler = _postLinSampler;
						break;
				}
				int loc = Location(program, name);
				if (loc < 0) continue;
				Uniform1(loc, 4 + i);
				BindOn(4 + i, texture, sampler);
			}
			return history;
		}

		// ── automatic exposure: a log average of the picture, then a value that follows it ──
		private const int METER = 64;
		private PassTarget? _meter;
		private readonly PassTarget?[] _exposures = new PassTarget?[2];   // 1x1, in turns
		private int _exposureAt, _meterUsed = -1, _meterW, _meterH;
		private bool _adapted;
		private double _meterTime;
		private uint _progMeter, _progAdapt;
		private int _adLast, _adAuto;
		private static string MeterSource => ShaderSources.Full("meter.frag");
		private static string AdaptSource => ShaderSources.Full("adapt.frag");

		private void Meter(Lua3DScene s) {
			if (_progMeter == 0) {
				_progMeter = CachedProg(Ascii(VSPOST), Ascii(MeterSource));
				_progAdapt = CachedProg(Ascii(VSPOST), Ascii(AdaptSource));
				_adLast = Gl.GetUniformLocation(_progAdapt, "uLast"); _adAuto = Gl.GetUniformLocation(_progAdapt, "uAuto");
			}
			Gl.ActiveTexture(TextureUnit.Texture0);
			if (_meter == null) {
				_meter = MakeComplete(METER, METER, InternalFormat.RG16f);
				SetSampling(_meter, (int)GLEnum.NearestMipmapNearest, (int)GLEnum.Nearest);
				for (int i = 0; i < 2; i++) ClearTarget(_exposures[i] = MakeComplete(1, 1, InternalFormat.RG16f));
				_adapted = false;
			}
			bool jump = !_adapted || _meterUsed != _frame - 1 || _meterW != s._w || _meterH != s._h;
			_adapted = true; _meterUsed = _frame; _meterW = s._w; _meterH = s._h;
			double now = s._clocked ? s._shaderTime : Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
			double passed = Math.Clamp(now - _meterTime, 0, 0.1);
			_meterTime = now;

			GlPass.FullScreen(Gl);
			UseVao(_vaoPost);
			GlPass.Target(Gl, _meter.Fbo, METER, METER);
			UseProgram(_progMeter);   // uTex is unit 0 by default
			BindOn(0, _size.Hdr!.Texture, _postLinSampler);
			Triangles(ref _counts.Post, 0, 3);

			uint last = _exposures[_exposureAt]!.Texture;
			_exposureAt ^= 1;
			GlPass.Target(Gl, _exposures[_exposureAt]!.Fbo, 1, 1);
			UseProgram(_progAdapt);
			Uniform1(_adLast, 1);
			Uniform4(_adAuto, (float)s._autoMin, (float)s._autoMax, (float)(s._autoKey * Math.Pow(2, s._autoBias)), jump ? 1f : (float)(1 - Math.Exp(-passed * s._autoSpeed)));
			BindOn(1, last, _dioramaSampler);
			BindOn(0, _meter.Texture, 0);
			Gl.GenerateMipmap(TextureTarget.Texture2D);
			Triangles(ref _counts.Post, 0, 3);
			BindOn(1, 0, 0);
			BindOn(0, 0, 0);
		}
		private void FreeMeter() {
			foreach (var t in new[] { _meter, _exposures[0], _exposures[1] }) if (t != null) FreeTarget(t);
			_meter = _exposures[0] = _exposures[1] = null;
			_progMeter = _progAdapt = 0;   // shared, they stay in s_progCache
		}

		private long NamedBytes() {
			long bytes = BytesOf(_meter) * 4 / 3 + BytesOf(_exposures[0]) + BytesOf(_exposures[1]);
			foreach (var n in _named) bytes += BytesOf(n.Pictures[0]) + BytesOf(n.Pictures[1]);
			return bytes;
		}
	}
}
