using System;
using System.Collections.Generic;

namespace OpenTaiko {
	// Reflection and portal views rendered into textures.
	public partial class Lua3DScene {
		// ── Render-to-texture cameras ───────────────────────────────────────────────────
		// Render the scene from an arbitrary camera into texture `texId` (same resolution as the
		// scene), so a quad can display that view (mirrors, portals, security monitors, …). Mirror
		// and overlay objects are skipped inside the render so reflections don't recurse on themselves.
		internal bool _rttPass;
		internal (double left, double top, double right, double bottom)? _reflectionWindow;
		/// <summary>Bound a GPU mirror to a normalized top-left rectangle. Full screen disables it.</summary>
		public void SetReflectionWindow(double left, double top, double right, double bottom) {
			_reflectionWindow = left >= 0 && left < right && right <= 1 && top >= 0 && top < bottom && bottom <= 1 &&
				(left > 0 || top > 0 || right < 1 || bottom < 1) ? (left, top, right, bottom) : null;
		}
		private readonly Dictionary<int, LuaCanvas> _rttCanvases = new();   // per-texId (two live portals share nothing)
		private readonly Dictionary<int, float[]> _rttDepths = new();
		private LuaCanvas? _rttCanvas; private float[]? _rttDepth;
		private readonly Dictionary<int, int[]> _rttBufs = new();
		// Reflection/portal views (RenderView) are re-renders of the whole scene; they only show on a
		// small surface, so rendering them at a fraction of the main resolution is a big win for little
		// visual loss. _rttShift = 0 full, 1 half (¼ the pixels), 2 quarter (1/16). Screen-tex sampling
		// maps the main pixel (px,py) → reduced texel (px>>shift, py>>shift).
		internal int _rttShift = 1;
		/// <summary>Resolution of reflection/portal re-renders relative to the main view: 0=full,
		/// 1=half (default, ¼ the work), 2=quarter (1/16). Higher = faster, blockier reflections.</summary>
		public void SetReflectionScale(int shift) { _rttShift = shift < 0 ? 0 : (shift > 3 ? 3 : shift); }

		public void RenderView(int texId, double cx, double cy, double cz, double yawDeg, double pitchDeg,
			double fovDeg, int clr, int clg, int clb, int flipX) {
			if (_disposedValue) return;
			ResolveParents();
			_reflectTrue.Remove(texId);                       // legacy path reclaims this id's flip convention
			int rw = _w >> _rttShift, rh = _h >> _rttShift;   // reduced render size
			if (rw < 1) rw = 1; if (rh < 1) rh = 1;
			var cam = SaveCamera();
			int rtRev = _rtRevision;                          // the camera round trip leaves the raytraced view as it was

			_w = rw; _h = rh;                                 // projection aspect/scale matches the RTT viewport
			_rttPass = true;
			SetCameraPosition(cx, cy, cz); SetCameraFov(fovDeg);
			if (flipX != 0) _roll = -_roll;                   // the flip below turns it back
			SetCameraAngles(yawDeg, pitchDeg);
			// a planar mirror is a reflected (left-handed) camera: flip the right axis so the image is
			// mirrored. Without this the reflection pans the wrong way as the player turns.
			if (flipX != 0) { _Rx = -_Rx; _Ry = -_Ry; _Rz = -_Rz; _Lx = -_Lx; _Ly = -_Ly; _Lz = -_Lz; }

			// GPU path (opt-in, SetReflectionGpu): render into a dedicated FBO/texture that the mirror
			// surface samples directly — no CPU rasterise, no pixel upload. Falls through to the CPU
			// capture when the GPU renderer isn't active.
			if (GpuViews && _renderer is IRenderTargets gpu) {
				try { gpu.RenderToTexture(this, texId, rw, rh, clr, clg, clb); }
				catch (Exception e) { ReflectGpuFailed(e); }   // the CPU capture takes over from the next frame
			} else {
				// Reflections/portals always render with the CPU rasterizer into a small canvas, then upload as
				// texId. The GPU off-screen path (GpuRasterizer.RenderToTexture) had persistent driver issues with
				// >1 live reflection on this hardware (the main view lost geometry + portals failed to capture), so
				// the reliable CPU capture is used regardless of the main renderer — the main view still runs on
				// the GPU; only these small reduced-res reflection re-renders are CPU. Keep them cheap via
				// SetReflectionScale (the FPS stage uses 1/4-res reflections).
				CaptureCpuRtt(texId, rw, rh, clr, clg, clb);
				rtRev++;                                      // texId has new pixels: that change stays
			}
			_rttPass = false;
			RestoreCamera(cam);
			_rtRevision = rtRev;
		}

		// a view render's screen rectangle, in render-target pixels (inclusive); the CPU rasterizer draws nothing outside it
		internal bool _scOn; internal int _scX0, _scY0, _scX1, _scY1;

		/// <summary>Render the scene from any camera into texture <paramref name="texId"/> (reduced res per
		/// SetReflectionScale), for portals, mirrors and monitors. (ex,ey,ez) is the eye; (fx,fy,fz) the forward and
		/// (ux,uy,uz) the up direction (normalised here, up made square to forward), so the view may roll; fovDeg is
		/// the vertical field of view (pass the main camera's so the surface's screen-pixel sampling lines up).
		/// mirrored = 1 negates the right axis: a planar mirror's left-handed camera. A non-zero (cnx,cny,cnz) cuts
		/// away geometry and particles behind the plane through (cpx,cpy,cpz), keeping the side the normal points to.
		/// (sx0,sy0)-(sx1,sy1) limits the render to that rectangle of the main view, in the screen coordinates
		/// WorldToScreen returns (all 0 = the whole view); outside it the texture keeps the clear colour. The CPU
		/// capture applies it; the GPU pass renders the whole view. Sampling follows RenderView's convention.</summary>
		public void RenderViewEx(int texId, double ex, double ey, double ez, double fx, double fy, double fz,
			double ux, double uy, double uz, double fovDeg, int mirrored,
			double cpx, double cpy, double cpz, double cnx, double cny, double cnz,
			double sx0, double sy0, double sx1, double sy1, int clr, int clg, int clb) {
			if (_disposedValue) return;
			ResolveParents();
			double fl = Math.Sqrt(fx * fx + fy * fy + fz * fz);
			if (fl < 1e-9) return;
			fx /= fl; fy /= fl; fz /= fl;
			double d = ux * fx + uy * fy + uz * fz;
			ux -= d * fx; uy -= d * fy; uz -= d * fz;
			double ul = Math.Sqrt(ux * ux + uy * uy + uz * uz);
			if (ul < 1e-9) {   // up along forward: any square direction does
				if (Math.Abs(fy) < 0.9) { ux = -fx * fy; uy = 1 - fy * fy; uz = -fz * fy; }
				else { ux = 1 - fx * fx; uy = -fy * fx; uz = -fz * fx; }
				ul = Math.Sqrt(ux * ux + uy * uy + uz * uz);
			}
			ux /= ul; uy /= ul; uz /= ul;
			double rx = uy * fz - uz * fy, ry = uz * fx - ux * fz, rz = ux * fy - uy * fx;   // right = up x forward, as SetCameraAngles
			if (mirrored != 0) { rx = -rx; ry = -ry; rz = -rz; }

			_reflectTrue.Remove(texId);
			int rw = _w >> _rttShift, rh = _h >> _rttShift;
			if (rw < 1) rw = 1; if (rh < 1) rh = 1;
			double kx = (double)rw / _logicalW, ky = (double)rh / _logicalH;   // screen coordinates -> view texels (render scale and shift)
			var cam = SaveCamera();
			int rtRev = _rtRevision;

			_w = rw; _h = rh;
			_rttPass = true;
			SetCameraPosition(ex, ey, ez); SetCameraFov(fovDeg);
			_yaw = Math.Atan2(fx, fz) * 180.0 / Math.PI; _pitch = Math.Asin(Math.Clamp(fy, -1, 1)) * 180.0 / Math.PI;
			_Fx = fx; _Fy = fy; _Fz = fz; _Ux = ux; _Uy = uy; _Uz = uz; _Rx = rx; _Ry = ry; _Rz = rz;
			_Lx = rx; _Ly = ry; _Lz = rz;
			double cl = Math.Sqrt(cnx * cnx + cny * cny + cnz * cnz);
			if (cl > 1e-9) {
				_clipOn = true; _clipNx = cnx / cl; _clipNy = cny / cl; _clipNz = cnz / cl;
				_clipD = -(cpx * _clipNx + cpy * _clipNy + cpz * _clipNz);
			}
			if (sx1 > sx0 && sy1 > sy0) {
				_scOn = true;
				_scX0 = Math.Clamp((int)Math.Floor(sx0 * kx) - 1, 0, rw - 1); _scY0 = Math.Clamp((int)Math.Floor(sy0 * ky) - 1, 0, rh - 1);
				_scX1 = Math.Clamp((int)Math.Ceiling(sx1 * kx) + 1, 0, rw - 1); _scY1 = Math.Clamp((int)Math.Ceiling(sy1 * ky) + 1, 0, rh - 1);
			}

			try {
				if (GpuViews && _renderer is IRenderTargets gpu) {
					try { gpu.RenderToTexture(this, texId, rw, rh, clr, clg, clb); }
					catch (Exception e) { ReflectGpuFailed(e); }
				} else {
					CaptureCpuRtt(texId, rw, rh, clr, clg, clb);
					rtRev++;
				}
			} finally {
				_clipOn = false; _scOn = false;
				_rttPass = false;
				RestoreCamera(cam);
				_rtRevision = rtRev;
			}
		}

		// The CPU capture of a reflection pass: the CPU rasterizer renders the current camera into texture id texId's
		// own canvas of rw x rh pixels, cleared to (clr, clg, clb), and its pixels become the id's texture.
		private void CaptureCpuRtt(int texId, int rw, int rh, int clr, int clg, int clb) {
			foreach (var r in _made) if (r is IRenderTargets t) t.DropRenderTarget(texId);   // a GPU target for this id would hide the CPU capture
			var sc = _canvas; var sd = _depth;
			if (!_rttCanvases.TryGetValue(texId, out _rttCanvas) || _rttCanvas._w != rw || _rttCanvas._h != rh) {
				_rttCanvas?.Dispose();   // stale-size canvas for this texId (render-scale change) — free, don't orphan
				_rttCanvas = new LuaCanvas(rw, rh); _rttCanvases[texId] = _rttCanvas;
				_rttDepth = new float[rw * rh]; _rttDepths[texId] = _rttDepth;
			} else {
				_rttDepth = _rttDepths[texId];
			}
			_canvas = _rttCanvas; _depth = _rttDepth;
			if (!_rttBufs.TryGetValue(texId, out var px) || px.Length != rw * rh) { px = new int[rw * rh]; _rttBufs[texId] = px; }
			// Outside the view's screen rectangle the texture keeps the clear colour, so only the rectangle drawn last
			// time and the one drawn now need clearing and copying; the result is the same as a whole clear and copy.
			int col = (clr << 16) | (clg << 8) | clb;
			int x0 = 0, y0 = 0, x1 = rw - 1, y1 = rh - 1;
			if (_scOn) { x0 = _scX0; y0 = _scY0; x1 = _scX1; y1 = _scY1; }
			if (!_rttLast.TryGetValue(texId, out var last)) { last = new RttRect(); _rttLast[texId] = last; }
			int ux0 = x0, uy0 = y0, ux1 = x1, uy1 = y1;
			if (ReferenceEquals(last.Canvas, _rttCanvas) && ReferenceEquals(last.Px, px) && last.Col == col) {
				ux0 = Math.Min(ux0, last.X0); uy0 = Math.Min(uy0, last.Y0); ux1 = Math.Max(ux1, last.X1); uy1 = Math.Max(uy1, last.Y1);
			} else { ux0 = 0; uy0 = 0; ux1 = rw - 1; uy1 = rh - 1; }
			_rttCanvas.FillRect(ux0, uy0, ux1 - ux0 + 1, uy1 - uy0 + 1, clr, clg, clb, 255);
			_rasterizer.Render(this);
			var buf = _rttCanvas._buf;
			for (int y = uy0; y <= uy1; y++)
				for (int i = y * rw + ux0, end = y * rw + ux1; i <= end; i++) { int o = i * 4; px[i] = (buf[o] << 16) | (buf[o + 1] << 8) | buf[o + 2]; }
			last.Canvas = _rttCanvas; last.Px = px; last.Col = col; last.X0 = x0; last.Y0 = y0; last.X1 = x1; last.Y1 = y1;
			RegisterTexturePixels(texId, px, rw, rh);
			if (_tex.TryGetValue(texId, out var te)) { te.SubRev = te.Rev; te.SubX0 = ux0; te.SubY0 = uy0; te.SubX1 = ux1; te.SubY1 = uy1; }
			_canvas = sc; _depth = sd;
		}
		// per view texture: the rectangle its last capture drew, on which canvas and pixel buffer, with which clear colour
		private sealed class RttRect { public LuaCanvas? Canvas; public int[]? Px; public int Col, X0, Y0, X1, Y1; }
		private readonly Dictionary<int, RttRect> _rttLast = new();

		// ── TRUE planar reflection (correct-by-construction) ─────────────────────────────────────────
		// The legacy RenderView(flipX) only negates the camera RIGHT axis — that is a mirror composed
		// with a 180° roll, which uRttFlip then half-compensates; horizontal planes (water) pan the
		// wrong way. Here the eye AND all three basis vectors are reflected about the plane (det −1),
		// which guarantees pixel-project(reflected cam, mirror(P)) == pixel-project(main cam, P) — the
		// mode-3 same-pixel sampling is then exact. A fragment clip plane discards geometry below the
		// mirror so it can't occlude the reflection. egg's mirrors/portals keep the old RenderView.
		internal bool _clipOn; internal double _clipNx, _clipNy, _clipNz, _clipD;
		internal readonly HashSet<int> _reflectTrue = new();   // texIds captured with the TRUE reflected basis

		/// <summary>Reflect a direction vector about the (unit) plane normal, in place.</summary>
		public static void ReflectVec(double nx, double ny, double nz, ref double x, ref double y, ref double z) {
			double d = 2 * (x * nx + y * ny + z * nz);
			x -= d * nx; y -= d * ny; z -= d * nz;
		}

		/// <summary>Render the scene's TRUE planar reflection about the plane through (px,py,pz) with
		/// normal (nx,ny,nz) into texture <paramref name="texId"/> (reduced res per SetReflectionScale).
		/// GPU off-screen pass when SetReflectionGpu is on; CPU capture fallback otherwise (both clip
		/// geometry below the plane). clr/g/b clears the backdrop (pass the sky horizon).</summary>
		public void RenderViewReflect(int texId, double px, double py, double pz,
			double nx, double ny, double nz, int clr, int clg, int clb) {
			if (_disposedValue) return;
			ResolveParents();
			double nl = Math.Sqrt(nx * nx + ny * ny + nz * nz);
			if (nl < 1e-9) return;
			nx /= nl; ny /= nl; nz /= nl;
			int rw = _w >> _rttShift, rh = _h >> _rttShift;
			if (rw < 1) rw = 1; if (rh < 1) rh = 1;
			var cam = SaveCamera();

			_w = rw; _h = rh;
			_scale = ScaleNow;
			_rttPass = true;
			double dist = (_camX - px) * nx + (_camY - py) * ny + (_camZ - pz) * nz;
			_camX -= 2 * dist * nx; _camY -= 2 * dist * ny; _camZ -= 2 * dist * nz;
			ReflectVec(nx, ny, nz, ref _Rx, ref _Ry, ref _Rz);
			ReflectVec(nx, ny, nz, ref _Lx, ref _Ly, ref _Lz);
			ReflectVec(nx, ny, nz, ref _Ux, ref _Uy, ref _Uz);
			ReflectVec(nx, ny, nz, ref _Fx, ref _Fy, ref _Fz);
			_clipOn = true; _clipNx = nx; _clipNy = ny; _clipNz = nz;
			_clipD = -(px * nx + py * ny + pz * nz) + 0.02;   // 2 cm skirt below the plane avoids waterline cracks
			_reflectTrue.Add(texId);

			bool gpuDone = false;
			if (GpuViews && _renderer is IRenderTargets gpu) {
				try { gpu.RenderToTexture(this, texId, rw, rh, clr, clg, clb); gpuDone = true; }
				catch (Exception e) { ReflectGpuFailed(e); }
			}
			if (!gpuDone) CaptureCpuRtt(texId, rw, rh, clr, clg, clb);   // the CPU rasterizer cuts the geometry at the clip plane

			_clipOn = false;
			_rttPass = false;
			RestoreCamera(cam);
		}

		/// <summary>Per-pixel Schlick fresnel reflectivity for a screen-tex mirror surface (water):
		/// grazing views mirror fully, top-down shows the water colour. <paramref name="f0"/> ≈ 0.04
		/// for water. Negative disables (legacy per-vertex shade reflectivity).</summary>
		public void ObjSetFresnel(int id, double f0) {
			var o = Obj(id); if (o != null) { o.FresnelF0 = f0; }
		}

		/// <summary>Depth tint for a screen-tex water surface: the per-vertex shade slot (0..1) lerps
		/// the under-mirror colour from the object's base colour (shallow) to this deep colour.</summary>
		public void ObjSetWaterColors(int id, double dr, double dg, double db) {
			var o = Obj(id); if (o != null) { o.DeepR = dr; o.DeepG = dg; o.DeepB = db; }
		}

		/// <summary>Animated distortion of a screen-tex (mirror) surface's sampling — water reflection
		/// ripple. <paramref name="amp"/> = max offset in RTT pixels (0 = off), <paramref name="freq"/> =
		/// world-space wave frequency, <paramref name="speed"/> = animation rate (uses SetTime's clock).</summary>
		public void ObjSetScreenTexRipple(int id, double amp, double freq, double speed) {
			var o = Obj(id); if (o != null) { o.RippleAmp = amp < 0 ? 0 : amp; o.RippleFreq = freq; o.RippleSpeed = speed; }
		}

		// ── reflections on the GPU ───────────────────────────────────────────────────────────────
		internal bool _reflectGpu;
		private bool _reflectGpuFailed;
		/// <summary>Route <see cref="RenderView"/> re-renders through the GPU off-screen pass instead of
		/// the CPU rasterizer (much faster; each texId gets its own FBO). Off by default — existing
		/// stages keep the proven CPU path; the OWM3d water opts in.</summary>
		public void SetReflectionGpu(bool on) {
			if (_reflectGpu == on) return;
			_reflectGpu = on;
			if (!on) RestoreGeometry();
		}
		/// <summary>Whether view renders go through the GPU off-screen pass now: SetReflectionGpu is on and the active
		/// renderer has that pass. False again after a failed GPU pass, which turns SetReflectionGpu off.</summary>
		public bool GetReflectionGpu() => GpuViews && _renderer is IRenderTargets;
		internal void ReflectGpuFailed(Exception e) {
			SetReflectionGpu(false);
			if (!_reflectGpuFailed) {
				_reflectGpuFailed = true;
				_gpuOnlyMin = 0;
				RestorePixels(_tex, "texture");
				RestorePixels(_sprites, "sprite");
			}
			System.Diagnostics.Trace.TraceError("Lua3DScene: GPU reflection pass failed, reflections use the CPU capture from now on.\n" + e);
		}
	}
}
