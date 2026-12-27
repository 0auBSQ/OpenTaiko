using System;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// sun shadows in several maps
	internal sealed partial class GpuRasterizer {
		private const double CASTER_REACH = 150;   // casters farther toward the sun are pressed onto the near plane
		private const double FAR_ROOM = 1.15;      // a cached map covers more than it needs

		private sealed class Cascade {
			internal readonly float[] Vp = new float[16];
			internal double[]? Anchor;
			internal double X, Y, Z, Need;                      // what the view needs: centre, radius
			internal double Half, Dx, Dy, Dz, Texel, Depth;     // what the map holds
			internal double Sx, Sy, Sz;                         // its sun
			internal ulong Sig;
			internal bool Drawn;
			internal int At;
			internal uint Fbo;
		}
		private Cascade[] _cascades = Array.Empty<Cascade>();
		private uint _cascadeTex, _sunCopy, _sunCopyFbo;
		private int _cascadeSize, _sunRev, _sunCopyRev = -1;
		private bool _cascadeOk = true;
		private double[]? _reachAnchor;

		private uint CascadeTexture() {
			if (_cascadeTex == 0 && _scene != null) MakeCascades(_scene);
			return _cascadeTex;
		}
		private (int count, int size) CascadeLayout(Lua3DScene s) {
			var c = s._cascades!;
			int size = c.Size > 0 ? c.Size : _plan.Size;
			return (c.Count > 0 ? c.Count : _plan.Cascades, GraphicsInfo.MaxTextureSize > 0 ? Math.Min(size, GraphicsInfo.MaxTextureSize) : size);
		}
		private bool EnsureCascades(Lua3DScene s) {
			EnsureDepth();
			BendDepth(s);
			if (!WantsExt(s) || !_extOk) EnsurePlain(true);
			return _shadowOk && MakeCascades(s);
		}
		private bool MakeCascades(Lua3DScene s) {
			if (s._cascades == null || !_cascadeOk) return false;
			var (count, size) = CascadeLayout(s);
			if (_cascadeTex != 0 && _cascades.Length == count && _cascadeSize == size) return true;
			FreeCascades();
			FreeSunMap();
			// also called inside a mirror pass
			uint back = (uint)Gl.GetInteger(GLEnum.FramebufferBinding);
			bool writes = Gl.GetBoolean(GLEnum.DepthWritemask), cut = Gl.IsEnabled(EnableCap.ScissorTest);
			if (cut) Gl.Disable(EnableCap.ScissorTest);
			_cascadeSize = size;
			_cascadeTex = DepthTexture(TextureTarget.Texture2DArray, size, count);
			_cascades = new Cascade[count];
			for (int i = 0; i < count; i++) {
				var c = _cascades[i] = new();
				_cascadeOk &= DepthTarget(_cascadeTex, i, out c.Fbo);
				if (_cascadeOk) GlPass.ClearDepth(Gl);
			}
			Gl.DepthMask(writes);
			if (cut) Gl.Enable(EnableCap.ScissorTest);
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, back);
			if (!_cascadeOk) FreeCascades();   // the next frame goes on with the single map
			return _cascadeOk;
		}
		private void FreeSunMap() {
			if (_shadowFbo != 0) { Gl.DeleteFramebuffer(_shadowFbo); _shadowFbo = 0; }
			if (_shadowTex != 0) { Gl.DeleteTexture(_shadowTex); _shadowTex = 0; }
			if (_shadowStaticFbo != 0) { Gl.DeleteFramebuffer(_shadowStaticFbo); _shadowStaticFbo = 0; }
			if (_shadowStaticTex != 0) { Gl.DeleteTexture(_shadowStaticTex); _shadowStaticTex = 0; }
			_shadowValid = _shadowStaticValid = false;
		}
		private void FreeCascades() {
			foreach (var c in _cascades) if (c.Fbo != 0) Gl.DeleteFramebuffer(c.Fbo);
			_cascades = Array.Empty<Cascade>();
			if (_cascadeTex != 0) { Gl.DeleteTexture(_cascadeTex); _cascadeTex = 0; }
			if (_sunCopyFbo != 0) { Gl.DeleteFramebuffer(_sunCopyFbo); _sunCopyFbo = 0; }
			if (_sunCopy != 0) { Gl.DeleteTexture(_sunCopy); _sunCopy = 0; }
			_cascadeSize = 0; _sunCopyRev = -1; _reachAnchor = null;
		}

		/// <summary>The sun map a stage shader reads with uLightVP: the single one, or a copy of the last cascade.</summary>
		private uint SunMap() {
			if (!Cascaded || _cascades.Length == 0) return _shadowTex;
			uint back = 0;
			if (_sunCopy == 0) {
				back = (uint)Gl.GetInteger(GLEnum.FramebufferBinding);
				_sunCopy = DepthTexture(TextureTarget.Texture2D, _cascadeSize, 1);
				DepthTarget(_sunCopy, -1, out _sunCopyFbo);
				Gl.BindFramebuffer(FramebufferTarget.Framebuffer, back);
			}
			if (_sunCopyRev == _sunRev) return _sunCopy;
			_sunCopyRev = _sunRev;
			back = (uint)Gl.GetInteger(GLEnum.FramebufferBinding);
			Gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, _cascades[^1].Fbo);
			Gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer, _sunCopyFbo);
			Gl.BlitFramebuffer(0, 0, _cascadeSize, _cascadeSize, 0, 0, _cascadeSize, _cascadeSize, (uint)ClearBufferMask.DepthBufferBit, GLEnum.Nearest);
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, back);
			return _sunCopy;
		}

		/// <summary>Far ends of n slices between near and far. split 0 = even, 1 = by ratio.</summary>
		internal static double[] SplitDepths(double near, double far, int n, double split) {
			var ends = new double[n];
			double first = Math.Max(near, (far - near) * 0.01);
			for (int i = 1; i <= n; i++) {
				double k = i / (double)n;
				ends[i - 1] = i == n ? far : near + (far - near) * k + (first * Math.Pow(far / first, k) - near - (far - near) * k) * split;
			}
			return ends;
		}
		/// <summary>Smallest sphere on the view axis that holds the slice from near to far: depth of its centre and radius. ex, ey: half
		/// the picture at depth 1, or at every depth.</summary>
		internal static (double Depth, double Radius) SliceSphere(bool ortho, double ex, double ey, double near, double far) {
			double k = ex * ex + ey * ey;
			if (ortho) return ((near + far) / 2, Math.Sqrt(k + (far - near) * (far - near) / 4));
			double at = Math.Min((near + far) / 2 * (1 + k), far);
			return (at, Math.Sqrt((far - at) * (far - at) + k * far * far));
		}

		private struct SunAxes { public double Rx, Ry, Rz, Ux, Uy, Uz, Fx, Fy, Fz; }
		// as in BuildLightVP
		private static SunAxes AxesOf(double lx, double ly, double lz) {
			double l = Math.Sqrt(lx * lx + ly * ly + lz * lz);
			if (l < 1e-6) { lx = lz = 0; ly = 1; } else { lx /= l; ly /= l; lz /= l; }
			var a = new SunAxes { Fx = -lx, Fy = -ly, Fz = -lz };
			double ux = 0, uy = 1, uz = 0;
			if (Math.Abs(a.Fy) > 0.95) { uy = 0; uz = 1; }
			a.Rx = a.Fy * uz - a.Fz * uy; a.Ry = a.Fz * ux - a.Fx * uz; a.Rz = a.Fx * uy - a.Fy * ux;
			double r = Math.Sqrt(a.Rx * a.Rx + a.Ry * a.Ry + a.Rz * a.Rz); a.Rx /= r; a.Ry /= r; a.Rz /= r;
			a.Ux = a.Ry * a.Fz - a.Rz * a.Fy; a.Uy = a.Rz * a.Fx - a.Rx * a.Fz; a.Uz = a.Rx * a.Fy - a.Ry * a.Fx;
			return a;
		}
		// light matrix of a box around a point, in whole texels; returns its depth in world units
		private static double SunBox(float[] m, in SunAxes a, ref double[]? anchor, double x, double y, double z, double half, double texel) {
			anchor ??= new[] { x - (a.Rx + a.Ux) * texel * 0.5, y - (a.Ry + a.Uy) * texel * 0.5, z - (a.Rz + a.Uz) * texel * 0.5 };
			var (er, eu) = SnapLight(anchor, x, y, z, x, y, z, a.Rx, a.Ry, a.Rz, a.Ux, a.Uy, a.Uz, -a.Fx, -a.Fy, -a.Fz, texel);
			double step = half / 8, depth = 2 * half + CASTER_REACH + step;
			double ef = Math.Floor((x * a.Fx + y * a.Fy + z * a.Fz - half - CASTER_REACH) / step) * step;
			double sh = 1 / half, sd = 2 / depth;
			m[0] = (float)(a.Rx * sh); m[1] = (float)(a.Ux * sh); m[2] = (float)(a.Fx * sd); m[3] = 0;
			m[4] = (float)(a.Ry * sh); m[5] = (float)(a.Uy * sh); m[6] = (float)(a.Fy * sd); m[7] = 0;
			m[8] = (float)(a.Rz * sh); m[9] = (float)(a.Uz * sh); m[10] = (float)(a.Fz * sd); m[11] = 0;
			m[12] = (float)(-er * sh); m[13] = (float)(-eu * sh); m[14] = (float)(-ef * sd - 1); m[15] = 1;
			return depth;
		}

		// where the shadows of the picture begin: at the eye, or at the area around SetShadowFocus
		private static double ShadowStart(Lua3DScene s) {
			if (s._cascades!.Near >= 0) return Math.Max(s._cascades.Near, s._near);
			if (!s._shadowFocusSet) return s._near;
			double depth = (s._sfx - s._camX) * s._Fx + (s._sfy - s._camY) * s._Fy + (s._sfz - s._camZ) * s._Fz, step = s._shadowHalf / 4;
			return Math.Max(Math.Floor((depth - s._shadowHalf) / step) * step, s._near);
		}
		private void FitCascades(Lua3DScene s) {
			var c = s._cascades!;
			int n = _cascades.Length;
			double near = ShadowStart(s), ex = s._w / (2 * s._scale), ey = s._h / (2 * s._scale);
			var ends = SplitDepths(near, near + c.Distance, n, c.Split);
			for (int i = 0; i < n; i++) {
				// the last one holds all of it, for shaders that read one map
				var (at, radius) = SliceSphere(s._orthoHeight > 0, ex, ey, i == 0 || i == n - 1 ? near : ends[i - 1], ends[i]);
				var m = _cascades[i];
				m.X = s._camX + s._Fx * at; m.Y = s._camY + s._Fy * at; m.Z = s._camZ + s._Fz * at;
				m.Need = Math.Ceiling(radius * 16) / 16;
			}
		}

		private void UpdateCascades(Lua3DScene s) {
			FitCascades(s);
			int n = _cascades.Length, far = Math.Max(1, n - 2);
			var axes = AxesOf(s._sunX, s._sunY, s._sunZ);
			double room = 1 / (1 - Math.Clamp(s._cascades!.Blend, 0, 0.5));   // blending happens outside the slice
			// casters of every map, chosen with a coarse box that seldom changes
			var last = _cascades[n - 1];
			double reach = 0;
			foreach (var c in _cascades) reach = Math.Max(reach, Math.Sqrt((c.X - last.X) * (c.X - last.X) + (c.Y - last.Y) * (c.Y - last.Y) + (c.Z - last.Z) * (c.Z - last.Z)) + c.Need * room * FAR_ROOM * 1.3);
			double grid = Math.Pow(2, Math.Floor(Math.Log2(reach / 8)));
			SunBox(_lightVP, axes, ref _reachAnchor, last.X, last.Y, last.Z, Math.Ceiling(reach / grid + 1) * grid, grid);
			GatherCasters(s);
			TakeCasters();

			void Draw(int i, ulong sig) {
				var c = _cascades[i];
				c.Sig = sig; c.Drawn = true; c.At = _frame;
				GlPass.Target(Gl, c.Fbo, _cascadeSize, _cascadeSize);
				GlPass.ClearDepth(Gl);
				DrawSelected(s);
				_counts.CascadeDraws++;
				if (i == n - 1) _sunRev++;
			}
			void Place(Cascade c, bool wide) {
				c.Half = c.Need * room * (wide ? FAR_ROOM : 1);
				c.Texel = 2 * c.Half / _cascadeSize;
				(c.Dx, c.Dy, c.Dz, c.Sx, c.Sy, c.Sz) = (c.X, c.Y, c.Z, s._sunX, s._sunY, s._sunZ);
				c.Depth = SunBox(c.Vp, axes, ref c.Anchor, c.X, c.Y, c.Z, c.Half, c.Texel);
			}
			ulong Look(Cascade c) {
				c.Vp.CopyTo(_lightVP, 0);
				ulong h = 14695981039346656037UL;
				foreach (float f in _lightVP) h = Mix(h, (uint)BitConverter.SingleToInt32Bits(f));
				h = Mix(h, (ulong)BitConverter.DoubleToInt64Bits(s._sunX + 3 * s._sunY + 7 * s._sunZ));
				return Mix(h, Select(s));
			}
			int turn = -1;
			for (int i = 0; i < n; i++) {
				var c = _cascades[i];
				if (i < far) {
					Place(c, false);
					ulong sig = Look(c);
					if (!c.Drawn || sig != c.Sig) Draw(i, sig);
					continue;
				}
				double dx = c.X - c.Dx, dy = c.Y - c.Dy, dz = c.Z - c.Dz, moved = Math.Sqrt(dx * dx + dy * dy + dz * dz);
				bool lost = moved + c.Need * room > c.Half + 1e-6 || c.Half > c.Need * room * FAR_ROOM * 1.5, jumped = c.Sx * s._sunX + c.Sy * s._sunY + c.Sz * s._sunZ < 0.9998;
				if (!c.Drawn || lost || jumped) { Place(c, true); Draw(i, Look(c)); }
				else if (Look(c) != c.Sig && (turn < 0 || c.At < _cascades[turn].At)) turn = i;
			}
			if (turn >= 0) { Place(_cascades[turn], true); Draw(turn, Look(_cascades[turn])); }

			double softest = Math.Sqrt(_plan.Taps) * 1.1;
			for (int i = 0; i < n; i++) {
				var c = _cascades[i];
				c.Vp.CopyTo(_shadeData, i * 16);
				double radius = Math.Clamp(s._cascades.Softness * 0.5 / c.Texel, 0.8, softest);
				PutShade(AT_CASCADE + i * 4, c.Texel, radius, c.Depth, 1 - 4 * (softest + 2) / _cascadeSize);
			}
			last.Vp.CopyTo(_lightVP, 0);   // for shaders that read one map
		}
	}
}
