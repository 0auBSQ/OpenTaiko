using System;
using System.Threading.Tasks;

namespace OpenTaiko {
	/// <summary>
	/// Progressive Monte-Carlo path tracer for <see cref="Lua3DScene"/>. Renders the same triangles and sprites
	/// the rasterizer draws (the shared <see cref="RtScene"/> snapshot, walked through its two-level BVH, with the
	/// alpha-tested holes of textures and sprites) plus raytracer-only analytic primitives (sphere / plane / box) and
	/// ray-marched SDF surfaces (torus + presets), with point lights, the sun, the ambient light, emissive global
	/// illumination (emissive spheres, boxes, tori and triangles sampled directly), an environment picture, and the materials of the
	/// scene (RtMaterial). The kernel of <see cref="GpuRaytracer"/> works the same way with the same random numbers.
	///
	/// Accumulates one sample per pixel each <see cref="Render"/> call into a float buffer; the
	/// image converges while the scene is still and resets (via the scene's _rtRevision) whenever the
	/// camera or any geometry / light / material changes — so it is grainy in motion and clean when
	/// stopped, and it stops tracing after <see cref="MaxSamples"/> samples. A camera move rebuilds only the camera-facing sprites.
	/// Rows are traced in 16-row tiles on every processor core (disjoint pixels ⇒ no races).
	/// </summary>
	internal sealed partial class Raytracer : IRenderer {
		// ── small double vector ─────────────────────────────────────────────────────────
		private readonly struct V3 {
			public readonly double X, Y, Z;
			public V3(double x, double y, double z) { X = x; Y = y; Z = z; }
			public static V3 operator +(V3 a, V3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
			public static V3 operator -(V3 a, V3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
			public static V3 operator *(V3 a, double s) => new(a.X * s, a.Y * s, a.Z * s);
			public static V3 operator *(V3 a, V3 b) => new(a.X * b.X, a.Y * b.Y, a.Z * b.Z);
			public double Dot(V3 b) => X * b.X + Y * b.Y + Z * b.Z;
			public V3 Cross(V3 b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
			public double Len() => Math.Sqrt(X * X + Y * Y + Z * Z);
			public V3 Norm() { double l = Math.Sqrt(X * X + Y * Y + Z * Z); return l > 1e-18 ? new(X / l, Y / l, Z / l) : this; }
		}

		// ── hit record ────────────────────────────────────────────────────────────────────
		private struct Hit {
			public double T; public V3 P, N, NS;   // NS: smooth normal
			public int Mat;
			public bool HasUV; public double U, V;
			public int Tex; public double Shade;   // texture slot of the triangle (untagged textured geometry), or -1
			public double FR, FG, FB;    // fallback albedo (linear) when Mat<0 && no texture
			public int Ti, Inst;         // triangle and instance hit (for tangent-space normal maps), or -1
			public int Prim;             // analytic primitive hit, or -1
		}

		private Lua3DScene _s = null!;
		private int _lastRevision = -1, _w, _h;
		private float[] _accum = Array.Empty<float>();   // length w*h*3, linear radiance sum
		private int _samples;
		private bool _linear;

		private readonly RtScene _rt = new();
		private ScenePrimitive[] _prims = Array.Empty<ScenePrimitive>();
		private bool _toldShapes;
		private double[] _primR = Array.Empty<double>();   // SDF bounding radius per primitive
		private readonly RtEnvironment _env = new();
		private double _shownExposure = 1;
		private bool _shownPlain;
		private SceneLight[] _lights = Array.Empty<SceneLight>();
		private V3 _sunDir, _sunCol, _amb;

		internal const int MaxDepth = 8;
		/// <summary>Metals from this roughness on show the lamps.</summary>
		internal const double LampRough = 0.1;
		// least GGX roughness of those after a diffuse point, first sample
		private const double SoftMetal = 0.5;
		// light samples nearer than 1 cm count as 1 cm away (the inverse square has no upper bound)
		private const double MinLightDist2 = 1e-4;
		/// <summary>Samples per pixel after which a still view stops tracing (the GPU tracer stops there too).</summary>
		internal const int MaxSamples = 4096;
		private const int Tile = 16;   // rows per parallel work item
		private readonly ParallelOptions _po = new() { MaxDegreeOfParallelism = Environment.ProcessorCount };
		// the canvas and its write count when this tracer last wrote it: a converged image is written again only
		// when something else drew over it
		private LuaCanvas? _shownCanvas; private int _shownWrites;

		/// <summary>How many samples per pixel have accumulated since the last reset (0 just after
		/// a camera/scene change). Lets the demo show convergence progress.</summary>
		public int SampleCount => _samples;

		public void Invalidate() { _lastRevision = -1; _samples = 0; _shownCanvas = null; }
		public void Dispose() { }
		public string Name => "CPU path tracer";
		public string Mode => "raytrace";
		public bool DrawsOrtho => true;
		public string TracerStatus(string fallbackNote) => fallbackNote.Length > 0 ? "CPU fallback: " + fallbackNote : "CPU path tracer";

		public void Render(Lua3DScene s) {
			_s = s;
			bool resize = _w != s._w || _h != s._h;
			if (resize) { _w = s._w; _h = s._h; _accum = new float[_w * _h * 3]; }
			bool linear = (GpuRaytracer.ColorOf(s) & 2) != 0;
			if (resize || s._rtRevision != _lastRevision || linear != _linear) {
				_lastRevision = s._rtRevision;
				Take(s, linear);
				Array.Clear(_accum, 0, _accum.Length);
				_samples = 0;
			}
			var cv = s._canvas;
			if (_samples < MaxSamples) { _samples++; Tiles(TraceRows); }
			else if (cv == _shownCanvas && cv._writes == _shownWrites && s._exposure == _shownExposure && s._forceHdr == _shownPlain) return;   // converged, and the canvas still shows it
			else Tiles(PresentRows);
			cv.MarkDirty(0, 0, _w - 1, _h - 1);
			_shownCanvas = cv; _shownWrites = cv._writes; _shownExposure = s._exposure; _shownPlain = s._forceHdr;
		}

		private void Take(Lua3DScene s, bool linear) {
			_s = s; _linear = linear;
			_rt.Update(s, linear); _rt.ClearChanges(); _env.Update(s);   // rebuilds only what changed: the camera-facing sprites for a camera move
			Snapshot();
		}

		/// <summary>The light that comes back along one ray: the mean of n paths. Needs no canvas.</summary>
		internal static (double R, double G, double B) Probe(Lua3DScene s, double ox, double oy, double oz, double dx, double dy, double dz, int n, bool linear) {
			var t = new Raytracer(); t.Take(s, linear);
			V3 o = new(ox, oy, oz), d = new V3(dx, dy, dz).Norm(), sum = new(0, 0, 0);
			Span<double> u = stackalloc double[8];
			for (int i = 0; i < n; i++) { Draw(0, (uint)i, 0, u); sum = sum + t.Trace(o, d, 0, (uint)i, u); }
			return (sum.X / n, sum.Y / n, sum.Z / n);
		}

		private void Tiles(Action<int, int, double> rows) {
			double inv = _s._exposure / _samples;
			int n = (_h + Tile - 1) / Tile;
			Parallel.For(0, n, _po, ti => rows(ti * Tile, Math.Min(_h, ti * Tile + Tile), inv));
		}

		// Snapshot the primitives, materials, lights, sun and ambient once per reset (the triangles live in _rt).
		private void Snapshot() {
			_prims = _s._primitives.ToArray();
			_primR = new double[_prims.Length];
			for (int i = 0; i < _prims.Length; i++) _primR[i] = RtScene.SdfBound(_prims[i]);
			if (!_toldShapes && Array.Exists(_prims, p => p.Shape != null)) { _toldShapes = true; System.Diagnostics.Trace.TraceWarning("path tracer: shapes of CreateShape need the GPU, the CPU leaves them out"); }
			_lights = _s.TracedLights().ToArray();
			var s = _s;
			_sunDir = new V3(s._sunX, s._sunY, s._sunZ); _sunCol = new V3(s._sunR, s._sunG, s._sunB); _amb = new V3(s._ambR, s._ambG, s._ambB);
		}

		// ── per-tile sampling ───────────────────────────────────────────────────────────
		private void TraceRows(int y0, int y1, double inv) {
			var s = _s;
			V3 eye = new(s._camX, s._camY, s._camZ);
			V3 R = new(s._Rx, s._Ry, s._Rz), U = new(s._Ux, s._Uy, s._Uz), F = new(s._Fx, s._Fy, s._Fz);
			double hw = _w * 0.5, hh = _h * 0.5, scale = s._scale; bool ortho = s._orthoHeight > 0;
			byte[] buf = s._canvas._buf;
			Span<double> u = stackalloc double[8];
			for (int py = y0; py < y1; py++) {
				int row = py * _w;
				for (int px = 0; px < _w; px++) {
					uint pix = Hash((uint)(row + px)), num = (uint)(_samples - 1);
					Draw(pix, num, 0, u);
					double sx = (px + u[3] - hw) / scale;
					double sy = -(py + u[7] - hh) / scale;
					V3 at = R * sx + U * sy;
					V3 col = ortho ? Trace(eye + at, F, pix, num, u) : Trace(eye, (at + F).Norm(), pix, num, u);
					if (!double.IsFinite(col.X + col.Y + col.Z)) col = new V3(0, 0, 0);   // a NaN would stay in the sum until the next reset

					int ai = (row + px) * 3;
					float ar = _accum[ai] + (float)col.X, ag = _accum[ai + 1] + (float)col.Y, ab = _accum[ai + 2] + (float)col.Z;
					_accum[ai] = ar; _accum[ai + 1] = ag; _accum[ai + 2] = ab;
					int o = (row + px) * 4;
					buf[o] = Out(ar * inv); buf[o + 1] = Out(ag * inv); buf[o + 2] = Out(ab * inv); buf[o + 3] = 255;
				}
			}
		}

		// the accumulated image into the canvas, without tracing
		private void PresentRows(int y0, int y1, double inv) {
			byte[] buf = _s._canvas._buf;
			for (int i = y0 * _w; i < y1 * _w; i++) {
				int ai = i * 3, o = i * 4;
				buf[o] = Out(_accum[ai] * inv); buf[o + 1] = Out(_accum[ai + 1] * inv); buf[o + 2] = Out(_accum[ai + 2] * inv); buf[o + 3] = 255;
			}
		}

		// ── path integrator ─────────────────────────────────────────────────────────────
		// The last point that tried the lights: its place, shading and surface normals, way back and ray offset
		private struct Spot {
			public V3 P, N, Nf, Wo; public double Eps;
			public V3 Kd, Fa, Fb;          // colour of the diffuse part; of the highlight seen straight on, and what a flat angle adds
			public double Al, PS, AC, PC, KC;   // GGX roughness and share of the bounces of highlight and coat, strength of the coat
			public bool Sharp, SharpC;     // too smooth to show lamps
			public double Dir;             // density of the bounce it sent out
			public bool Lamps, Soft;       // the lights shared that bounce's work; it was a diffuse one
		}
		// a material at a hit, with its maps and the object's colours
		private struct Look {
			public int Kind, Pattern, Norm, Turn;   // Norm: texture slot. Turn: 0 green along n x tangent, 1 down the image, -1 up
			public V3 Base, Glow, F0; public bool Clear;
			public double Rough, Ior, Through, F90, Metal, Coat, CoatRough, Scale, U, V;
		}

		// u: the bounce's numbers, see Draw
		private V3 Trace(V3 o, V3 d, uint pix, uint num, Span<double> u) {
			V3 L = new(0, 0, 0), thr = new(1, 1, 1);
			double tmin = RayEps(o);
			Spot at = default;
			bool lit = false;                                         // a diffuse vertex on the path: rays escaping after it bring the ambient light
			for (int bounce = 0; bounce < _s._rtBounces; bounce++) {
				if (bounce > 0) Draw(pix, num, bounce, u);
				if (!Closest(o, d, tmin, out Hit h)) { L = L + thr * Sky(d, at, lit); break; }
				Resolve(h, out Look m);

				// the surface normal on the ray's side (ray offsets and the side checks use it) + glass inside/outside flag
				V3 ng = h.N; double cosI = -d.Dot(ng); bool inside = cosI < 0;
				V3 nf = inside ? ng * -1 : ng;
				V3 n = inside ? h.NS * -1 : h.NS;                     // the shading normal

				// normal mapping: a tangent-space texture (needs UVs) wins, made on the triangle's front; else a procedural preset.
				if (m.Norm >= 0 && h.Ti >= 0) { n = TexNormal(h, h.NS, m); if (inside) n = n * -1; }
				else if (m.Pattern != 0) { if (m.Pattern == 1) m.Base = WoodAlbedo(h.P, m.Base); n = PerturbNormal(h.P, n, m.Pattern); }

				L = L + thr * m.Glow * (at.Lamps ? BounceShare(at, h, o, d) : 1.0);
				if (m.Kind >= RtMaterial.Glow) break;

				V3 p = h.P; double e = RayEps(p); tmin = e;
				at.Lamps = at.Soft = false; at.Wo = d * -1; at.N = n; at.Nf = nf; at.P = p; at.Eps = e;
				bool last = bounce + 1 >= _s._rtBounces;
				if (u[1] < m.Through) {
					if (m.Clear) o = p - nf * e;
					else if (!GlassWay(ref at, m, inside, cosI, u[1] / m.Through, u, ref o, ref d, ref thr)) break;
				} else {
					u[1] = (u[1] - m.Through) / Math.Max(1 - m.Through, 1e-6);
					if (m.Metal >= 1 && m.Rough <= 0 && m.Coat <= 0) {   // a mirror
						if (d.Dot(n) >= 0) n = nf;
						thr = thr * (m.Base + (new V3(1, 1, 1) - m.Base) * Pow5(1 - Math.Clamp(n.Dot(at.Wo), 0, 1)));
						d = Above(Reflect(d, n), nf); o = p + nf * e;
					} else {                                          // the lights, then a bounce
						Lobes(ref at, m, lit, num);
						if (at.Lamps) L = L + thr * DirectLight(at, last, u);
						if (!Leave(ref at, u[2], u[6], ref d, ref thr)) break;
						lit |= at.Soft;
						o = p + nf * e;
					}
				}

				if (bounce >= 3) {                                    // Russian roulette
					double q = Math.Max(thr.X, Math.Max(thr.Y, thr.Z));
					if (q < 1) { if (u[5] >= q) break; thr = thr * (1.0 / Math.Max(q, 1e-4)); }
				}
			}
			return L;
		}

		private static double Pow5(double x) { double y = x * x; return y * y * x; }
		private static double Sum(V3 v) => v.X + v.Y + v.Z;

		// scale and bias of ReflectionTable, filtered; a: GGX roughness
		private static (double X, double Y) Lut(double nv, double a) {
			const int n = ReflectionTable.SIZE; var t = ReflectionTable.Get();
			double x = nv * (n - 1), y = Math.Sqrt(a) * (n - 1); int x0 = Math.Clamp((int)x, 0, n - 2), y0 = Math.Clamp((int)y, 0, n - 2);
			double fx = Math.Min(x - x0, 1), fy = Math.Min(y - y0, 1); int q = (y0 * n + x0) * 4;
			double At(int c) => ((double)t[q + c] * (1 - fx) + (double)t[q + 4 + c] * fx) * (1 - fy) + ((double)t[q + n * 4 + c] * (1 - fx) + (double)t[q + n * 4 + 4 + c] * fx) * fy;
			return (At(0), At(1));
		}

		// the parts of a surface and their shares of the bounces
		private static void Lobes(ref Spot at, in Look m, bool lit, uint num) {
			at.Kd = m.Base * (1 - m.Metal); at.PS = at.PC = at.KC = 0; at.Sharp = at.SharpC = false; at.Lamps = true;
			if (m.F90 + m.Metal + m.Coat <= 0) return;
			if (at.Wo.Dot(at.N) <= 0) at.N = at.Nf;                   // a bent normal facing away from the ray: the surface's own
			double nv = Math.Max(at.N.Dot(at.Wo), 1e-3), soften = SoftMetal / Math.Sqrt(Math.Sqrt(num + 1.0)), f1 = m.F90 + (1 - m.F90) * m.Metal;
			at.Sharp = m.Rough < LampRough;
			at.Al = Math.Max(m.Rough * m.Rough, !at.Sharp && lit ? soften : 1e-4);
			var (x, y) = Lut(nv, at.Al); V3 one = new(1, 1, 1);
			V3 f0 = m.F0 * (1 - m.Metal) + m.Base * m.Metal, more = one + new V3(Math.Min(f0.X, 1), Math.Min(f0.Y, 1), Math.Min(f0.Z, 1)) * (1 / Math.Max(x + y, 1e-3) - 1);
			at.Fa = f0 * more; at.Fb = (one * f1 - f0) * more;
			V3 left = one * (1 - m.F90 * y) - m.F0 * x;
			at.Kd = at.Kd * new V3(Math.Max(left.X, 0), Math.Max(left.Y, 0), Math.Max(left.Z, 0));
			double s = Sum(f0) * x + 3 * f1 * y, t = Sum(at.Kd);
			at.PS = s <= 0 ? 0 : t <= 0 ? 1 : Math.Clamp(s / (s + t), 0.1, 0.9);
			if (m.Coat > 0) {
				at.KC = m.Coat; at.SharpC = m.CoatRough < LampRough;
				at.AC = Math.Max(m.CoatRough * m.CoatRough, !at.SharpC && lit ? soften : 1e-4);
				(x, y) = Lut(nv, at.AC);
				double f = at.KC * (0.04 * x + y), under = 1 - f;
				at.Kd = at.Kd * under; at.Fa = at.Fa * under; at.Fb = at.Fb * under;
				at.PC = Math.Clamp(3 * f / (3 * f + under * (s + t) + 1e-6), 0.1, 0.9); at.PS *= 1 - at.PC;
			}
			at.Lamps = !at.Sharp || at.PS < 0.999;
		}

		// through the surface, or off it by the Fresnel share. False: thrown away
		private static bool GlassWay(ref Spot at, in Look m, bool inside, double cosI, double pick, ReadOnlySpan<double> u, ref V3 o, ref V3 d, ref V3 thr) {
			V3 n = at.N; double eta = inside ? m.Ior : 1 / m.Ior, c = n.Dot(at.Wo), al = 0, back = 1;
			if (c <= 0) { n = at.N = at.Nf; c = Math.Abs(cosI); }     // a bent normal facing away from the ray: the surface's own
			V3 f = n;
			if (m.Rough > 0) {
				al = Math.Max(m.Rough * m.Rough, 1e-4); f = Facet(at, u[2], u[6], al); c = Math.Max(f.Dot(at.Wo), 0);
				back = 1 + SmithLambda(Math.Max(n.Dot(at.Wo), 1e-4), al);
			}
			double k = 1 - eta * eta * (1 - c * c), cosT = Math.Sqrt(Math.Max(k, 0)); bool off = k < 0;
			if (!off) {
				double r0 = (eta - 1) / (eta + 1); r0 *= r0;
				off = pick < r0 + (1 - r0) * Pow5(1 - (eta > 1 ? cosT : c));   // Schlick takes the cosine on the thinner side
			}
			V3 way = off ? Reflect(d, f) : (d * eta + f * (eta * c - cosT)).Norm();
			if (m.Rough > 0) {
				double nl = n.Dot(way) * (off ? 1 : -1); if (nl <= 0) return false;
				thr = thr * (off ? back / (back + SmithLambda(nl, al)) : 1 / (1 + SmithLambda(nl, al)));
			}
			if (off) { o = at.P + at.Nf * at.Eps; d = Above(way, at.Nf); }
			else { o = at.P - at.Nf * at.Eps; d = Above(way * -1, at.Nf) * -1; thr = thr * m.Base; }
			return true;
		}

		// Self-intersection offset at p: 1e-4 near the origin, growing with the coordinates as the float spacing does
		// (the geometry is stored in float). The GPU tracer's rayEps.
		private static double RayEps(V3 p) => Math.Max(1e-4, 1e-5 * Math.Max(Math.Abs(p.X), Math.Max(Math.Abs(p.Y), Math.Abs(p.Z))));

		// Next-event estimation at a point: the point lights, the sun, a direction toward each emissive sphere and a point on
		// one of the emissive triangles, boxes and tori, and the environment. Those three are weighted against the bounce that can reach them too
		// (power heuristic, see BounceShare); last: no bounce follows. Glass lets lamps and the sun through.
		private V3 DirectLight(in Spot at, bool last, ReadOnlySpan<double> u) {
			V3 sum = new(0, 0, 0), po = at.P + at.Nf * at.Eps;
			int total = _lights.Length + 1 + _prims.Length + Math.Min(_rt.NumGlow, 1) + (_env.On ? 1 : 0);
			Span<double> vis = stackalloc double[3];
			for (int i = 0; i < total; i++) {
				V3 l, k; double far, share, dim = 1;
				if (i == total - 1 && _env.On) {                      // a cell of the environment by its light, then a place in it
					var (x, y, z) = _env.Pick(u[0], u[4]); l = new V3(x, y, z); far = RtScene.NoHit;
					var (r, g, b) = _env.At(x, y, z, out double density);
					share = 1 / Math.Max(density, 1e-9); k = new V3(r, g, b) * share; dim = _env.Diffuse;
				} else if (!SampleLight(i, at, u[0], u[4], out l, out far, out k, out share)) continue;
				if (at.N.Dot(l) <= 0 || at.Nf.Dot(l) <= 0) continue;
				k = k * Lobe(at, l, i > _lights.Length && !last ? share : 0, dim);
				vis.Fill(1);
				if (!Occluded(po, l, at.Eps, far, i < _lights.Length, i <= _lights.Length ? vis : default)) sum = sum + k * new V3(vis[0], vis[1], vis[2]);
			}
			return sum;
		}

		// light i seen from the point: its direction, distance and light, and 1 / the density of the direction
		private bool SampleLight(int i, in Spot at, double u, double v, out V3 l, out double far, out V3 k, out double share) {
			l = k = default; far = RtScene.NoHit; share = 1;
			V3 p = at.P; double gap = 20 * at.Eps;
			if (i < _lights.Length) {
				var lt = _lights[i];
				V3 to = new V3(lt.X, lt.Y, lt.Z) - p; double dist = to.Len(), d2 = dist * dist;
				double range = _linear || _s._rtRanges ? lt.Range : 0;
				if (dist < 1e-6 || (range > 0 && dist >= range)) return false;
				double fade = 1 - (range > 0 ? d2 * d2 / (range * range * range * range) : 0);
				if (lt.Kind == 2) {                                    // a point of the rectangle
					double across = (2 * u - 1) * lt.HalfW, along = (2 * v - 1) * lt.HalfH;
					V3 n = new(lt.Dx, lt.Dy, lt.Dz), up = new(lt.Ux, lt.Uy, lt.Uz), side = new(n.Y * up.Z - n.Z * up.Y, n.Z * up.X - n.X * up.Z, n.X * up.Y - n.Y * up.X);
					to = to + side * across + up * along; dist = to.Len();
					double cos = dist < 1e-6 ? 0 : -n.Dot(to) / dist;
					if (cos <= 0) return false;
					l = to * (1 / dist); far = dist - gap;
					k = new V3(lt.R, lt.G, lt.B) * (fade * fade * cos * 4 * lt.HalfW * lt.HalfH / Math.Max(dist * dist, 1e-6));
					return true;
				}
				l = to * (1 / dist); far = dist - gap;
				double cone = 1;
				if (lt.Kind == 1) {
					var (scale, offset) = lt.Cone;
					cone = Math.Clamp(-(l.X * lt.Dx + l.Y * lt.Dy + l.Z * lt.Dz) * scale + offset, 0, 1);
					if (cone <= 0) return false;
				}
				k = new V3(lt.R, lt.G, lt.B) * (cone * cone) * (_linear ? Math.PI * LightFall(d2, range) : fade * fade / Math.Max(d2, MinLightDist2));
				return true;
			}
			if ((i -= _lights.Length) == 0) {                         // the sun: a direction, its shadow ray runs to infinity
				l = _sunDir; k = _sunCol * Math.PI;
				return _sunCol.X + _sunCol.Y + _sunCol.Z > 0;
			}
			if (--i < _prims.Length) {                                // a direction in the cone that an emissive sphere fills
				var pr = _prims[i];
				if (pr.Kind != 0 || !Emissive(pr.Material)) return false;
				V3 c = new(pr.X, pr.Y, pr.Z);
				double omc = ConeOmc(p, c, pr.A); if (omc <= 0) return false;
				V3 w = (c - p).Norm(); Frame(w, out V3 tu, out V3 tv);
				double om = u * omc, ph = 2 * Math.PI * v, st = Math.Sqrt(Math.Max(0, om * (2 - om)));
				l = (tu * (st * Math.Cos(ph)) + tv * (st * Math.Sin(ph)) + w * (1 - om)).Norm();
				V3 oc = p - c; double bq = oc.Dot(l);
				far = -bq - Math.Sqrt(Math.Max(bq * bq - (oc.Dot(oc) - pr.A * pr.A), 0)) - gap;
				var m = _rt.SurfaceOf(pr.Material);
				share = 2 * Math.PI * omc; k = new V3(m.ER, m.EG, m.EB) * share;
				return true;
			}
			// a point on an emissive triangle, by its share of all their light
			var f = _rt.Glow; int lo = 0, hi = _rt.NumGlow - 1;
			while (lo < hi) { int m = (lo + hi) >> 1; if (u < f[m * RtScene.TGLOW + 3]) hi = m; else lo = m + 1; }
			int b = lo * RtScene.TGLOW;
			u = Math.Clamp((u - f[b + 14]) / Math.Max(f[b + 3] - f[b + 14], 1e-9), 0, 1);
			V3 a = new(f[b], f[b + 1], f[b + 2]), way, gn; double density = f[b + 13];
			if (f[b + 15] == 1) {                                     // a torus: around the ring by u, around the tube by v
				double s1 = Math.Sin(2 * Math.PI * u), c1 = Math.Cos(2 * Math.PI * u), s2 = Math.Sin(2 * Math.PI * v), c2 = Math.Cos(2 * Math.PI * v);
				double r = f[b + 5], ring = f[b + 4] + r * c2; int axis = (int)f[b + 6];
				V3 Turn(double x, double y, double z) => axis == 0 ? new(z, x, y) : axis == 1 ? new(x, z, y) : new(x, y, z);
				gn = Turn(c1 * c2, s1 * c2, s2); way = Turn(c1 * ring, s1 * ring, r * s2) + a - p;
				density *= f[b + 4] / ring; gap += 3e-3 * (1 + way.Len());
				if (gn.Dot(way) >= 0) return false;
			} else {
				V3 e1 = new(f[b + 4], f[b + 5], f[b + 6]), e2 = new(f[b + 8], f[b + 9], f[b + 10]);
				double s = Math.Sqrt(u); way = a + e1 * (s * (1 - v)) + e2 * (s * v); gn = e1.Cross(e2).Norm();
				gap = 2 * Math.Max(at.Eps, RayEps(way)); way = way - p;
				if (f[b + 15] > 1 && gn.Dot(way) >= 0) {              // the far side of a box, seen only from inside
					var pr = _prims[(int)f[b + 15] - 2]; V3 o = p + at.Nf * at.Eps;
					if (o.X <= pr.MinX || o.X >= pr.MaxX || o.Y <= pr.MinY || o.Y >= pr.MaxY || o.Z <= pr.MinZ || o.Z >= pr.MaxZ) return false;
				}
			}
			double far2 = way.Dot(way), len = Math.Sqrt(far2);
			if (len < 1e-6) return false;
			l = way * (1 / len);
			double facing = gn.Dot(l); if (Math.Abs(facing) < 1e-6) return false;
			far = len - at.Eps * gn.Dot(at.Nf) / facing - gap;             // the shadow ray starts Eps above P
			share = Math.Abs(facing) / (far2 * density); k = new V3(f[b + 7], f[b + 11], f[b + 12]) * share;
			return true;
		}

		/// <summary>light.glsl: 1 at the light, 0 at range r (0 = no range).</summary>
		internal static double LightFall(double d2, double r) {
			if (r <= 0) return 1 / (d2 + 1);
			double x2 = d2 / (r * r), w = Math.Max(1 - x2 * x2, 0);
			return w * w / (1 + 32 * x2);
		}

		// The share of the hit's emission that the bounce from the last point brings, when DirectLight there sampled it too:
		// pb^2/(pb^2+pl^2). 1 for a light it cannot draw.
		private double BounceShare(in Spot at, in Hit h, V3 o, V3 d) {
			double share = 0, glow = 0;
			if (h.Inst >= 0) glow = _rt.Top[_rt.InstOff + h.Inst * RtScene.INST + 38];
			else if (h.Prim >= 0 && Emissive(h.Mat)) {
				var pr = _prims[h.Prim]; V3 c = new(pr.X, pr.Y, pr.Z);
				if (pr.Kind == 0) share = 2 * Math.PI * ConeOmc(at.P, c, pr.A);
				else glow = _rt.Top[h.Prim * RtScene.PRM + 10];
				if (pr.Kind == 3) { V3 q = h.P - c; int axis = (int)pr.C; glow *= pr.A / (axis == 0 ? new V3(0, q.Y, q.Z) : axis == 2 ? new V3(q.X, q.Y, 0) : new V3(q.X, 0, q.Z)).Len(); }
			}
			if (glow > 0) share = Math.Abs(h.N.Dot(d)) / (h.T * h.T * glow);
			if (share <= 0) return 1;
			double r = at.Dir * share;
			return r * r / (1 + r * r);
		}

		// light from l that the point sends back, times the cosine. share: 1 / density of l among the lights when a bounce
		// finds the light too, else 0. dim: for the diffuse part
		private static V3 Lobe(in Spot at, V3 l, double share, double dim) {
			V3 sum = new(0, 0, 0); double part = 1 - at.PS - at.PC, v = at.N.Dot(l) / Math.PI;
			if (at.PS + at.PC > 0) {
				V3 h = (at.Wo + l).Norm(); double x = Pow5(1 - Math.Clamp(at.Wo.Dot(h), 0, 1));
				if (at.PS > 0 && !at.Sharp) sum = (at.Fa + at.Fb * x) * Gloss(at, l, h, at.Al, at.PS, share);
				if (at.PC > 0 && !at.SharpC) { double c = at.KC * (0.04 + 0.96 * x) * Gloss(at, l, h, at.AC, at.PC, share); sum = sum + new V3(c, c, c); }
			}
			if (part < 1e-5) return sum;
			double q = part * v * share;
			return sum + at.Kd * (v * dim / (1 + q * q));
		}
		// a highlight of GGX roughness a, with the light's weight against the bounce
		private static double Gloss(in Spot at, V3 l, V3 h, double a, double part, double share) {
			double nv = Math.Max(at.N.Dot(at.Wo), 1e-4), nh = at.N.Dot(h), a2 = a * a, q = (nh * a2 - nh) * nh + 1, lv = SmithLambda(nv, a);
			double k = a2 / (4 * Math.PI * nv * q * q), w = part * share * k / (1 + lv);
			return k / ((1 + lv + SmithLambda(at.N.Dot(l), a)) * (1 + w * w));
		}

		// b plus a way from the cap of the unit sphere around b that n sees (Dupuy and Benyoub 2023)
		private static V3 Cap(V3 n, V3 b, double u, double v) {
			double bz = b.Dot(n), z = (1 - u) * (1 + bz) - bz, s = Math.Sqrt(Math.Max(1 - z * z, 0)), ph = 2 * Math.PI * v;
			Frame(n, out V3 t1, out V3 t2);
			return t1 * (s * Math.Cos(ph)) + t2 * (s * Math.Sin(ph)) + n * z + b;
		}
		// a microfacet of GGX roughness a that Wo sees
		private static V3 Facet(in Spot at, double u, double v, double a) {
			V3 n = at.N; double nv = Math.Max(n.Dot(at.Wo), 1e-4);
			V3 h = Cap(n, (n * nv + (at.Wo - n * nv) * a).Norm(), u, v), hz = n * n.Dot(h);
			return (hz + (h - hz) * a).Norm();
		}
		// the bounce off the point; false when it leaves below the surface
		private static bool Leave(ref Spot at, double u, double v, ref V3 d, ref V3 thr) {
			at.Lamps = at.Soft = true;
			V3 n = at.N, ca = at.Fa, cb = at.Fb; double a = at.Al, mine = 0; bool blunt = !at.Sharp;
			if (u < at.PC) { mine = at.PC; ca = new V3(1, 1, 1) * (0.04 * at.KC); cb = new V3(1, 1, 1) * (0.96 * at.KC); a = at.AC; blunt = !at.SharpC; }
			else { u -= at.PC; if (u < at.PS) mine = at.PS; else u -= at.PS; }
			if (mine > 0) {                                           // off a microfacet
				V3 m = Facet(at, u / mine, v, a), l = Reflect(at.Wo * -1, m);
				double nv = Math.Max(n.Dot(at.Wo), 1e-4), nl = n.Dot(l), nh = n.Dot(m), a2 = a * a, q = (nh * a2 - nh) * nh + 1, lv = SmithLambda(nv, a);
				if (nl <= 0) return false;
				at.Dir = mine * a2 / (4 * Math.PI * nv * (1 + lv) * q * q); at.Lamps = blunt; at.Soft = false;
				thr = thr * (ca + cb * Pow5(1 - Math.Clamp(at.Wo.Dot(m), 0, 1))) * ((1 + lv) / ((1 + lv + SmithLambda(nl, a)) * mine));
				d = Above(l, at.Nf);
				return true;
			}
			double part = Math.Max(1 - at.PC - at.PS, 1e-5);
			V3 way = Cap(n, n, Math.Min(u / part, 1), v).Norm();
			at.Dir = part * n.Dot(way) / Math.PI; thr = thr * at.Kd * (1 / part);
			d = Above(way, at.Nf);
			return true;
		}

		/// <summary>1 - cos of the half angle of the cone that the sphere (c, r) fills seen from p; 0 from inside it.</summary>
		private static double ConeOmc(V3 p, V3 c, double r) {
			V3 v = c - p; double d2 = v.Dot(v), r2 = r * r;
			if (d2 <= r2) return 0;
			double s2 = r2 / d2; return s2 / (1 + Math.Sqrt(1 - s2));
		}

		// an orthonormal pair perpendicular to the unit vector w
		private static void Frame(V3 w, out V3 u, out V3 v) {
			V3 a = Math.Abs(w.X) > 0.9 ? new V3(0, 1, 0) : new V3(1, 0, 0);
			u = a.Cross(w).Norm(); v = w.Cross(u);
		}

		// v turned to the side of nf: unchanged above the surface, mirrored across it below
		private static V3 Above(V3 v, V3 nf) { double k = v.Dot(nf); return k > 0 ? v : v - nf * (2 * k); }

		// Smith's Lambda for GGX roughness a and a direction at cosine c to the normal
		private static double SmithLambda(double c, double a) { double c2 = Math.Max(c * c, 1e-12); return 0.5 * (Math.Sqrt(1 + a * a * (1 - c2) / c2) - 1); }

		private const int Near = 64;   // shapes looked up for one ray, more: all of them
		// ── intersection ────────────────────────────────────────────────────────────────
		private bool Closest(V3 o, V3 d, double tmin, out Hit h) {
			h = default; h.T = RtScene.NoHit; h.Ti = -1; h.Inst = -1; h.Tex = -1; h.Prim = -1; bool hit = false;

			double tb = h.T;
			if (_rt.ClosestTri(o.X, o.Y, o.Z, d.X, d.Y, d.Z, tmin, ref tb, out int hi, out int ht, out double hu, out double hv)) {
				var top = _rt.Top; var geo = _rt.Geo;
				int ib = _rt.InstOff + hi * RtScene.INST, b = _rt.TriOff + ht * RtScene.TRI;
				h.T = tb; hit = true; h.P = o + d * tb;
				V3 n = new V3(geo[b + 3], geo[b + 4], geo[b + 5]).Cross(new V3(geo[b + 6], geo[b + 7], geo[b + 8]));
				// the object-space normal through the inverse transpose; the sign keeps the world winding of a mirroring transform
				h.N = ((new V3(top[ib], top[ib + 1], top[ib + 2]) * n.X + new V3(top[ib + 4], top[ib + 5], top[ib + 6]) * n.Y
					+ new V3(top[ib + 8], top[ib + 9], top[ib + 10]) * n.Z) * top[ib + 27]).Norm();
				h.NS = SmoothNormal(ib, ht, hu, hv, h.N);
				h.Mat = (int)top[ib + 23]; h.FR = top[ib + 24]; h.FG = top[ib + 25]; h.FB = top[ib + 26];
				h.Shade = geo[b + 11]; h.Tex = (int)geo[b + 10]; h.HasUV = _rt.SlotPixels(h.Tex, out _, out _) != null;
				double w = 1 - hu - hv;
				h.U = geo[b + 12] * w + geo[b + 14] * hu + geo[b + 16] * hv;
				h.V = geo[b + 13] * w + geo[b + 15] * hu + geo[b + 17] * hv;
				h.Ti = ht; h.Inst = hi;
			}

			Span<int> near = stackalloc int[Near]; int some = _rt.PrimsNear(o.X, o.Y, o.Z, d.X, d.Y, d.Z, tmin, h.T, near);
			for (int k = 0, n = some < 0 ? _prims.Length : some; k < n; k++) {
				int i = some < 0 ? k : near[k];
				var pr = _prims[i];
				if (pr.Kind == 0) {                                   // sphere
					V3 c = new(pr.X, pr.Y, pr.Z);
					V3 oc = o - c; double b = oc.Dot(d), cc = oc.Dot(oc) - pr.A * pr.A;
					double disc = b * b - cc; if (disc < 0) continue;
					double sq = Math.Sqrt(disc), tt = -b - sq;
					if (tt <= tmin) tt = -b + sq;
					if (tt <= tmin || tt >= h.T) continue;
					h.T = tt; hit = true; h.P = o + d * tt; h.N = h.NS = ((h.P - c) * (1.0 / pr.A)).Norm();
					h.Mat = pr.Material; h.HasUV = false; h.Tex = -1; h.Ti = -1; h.Inst = -1; h.Prim = i;
				} else if (pr.Kind == 1) {                            // plane
					V3 nrm = new(pr.A, pr.B, pr.C);
					double den = d.Dot(nrm); if (den > -1e-9 && den < 1e-9) continue;
					double tt = (new V3(pr.X, pr.Y, pr.Z) - o).Dot(nrm) / den;
					if (tt <= tmin || tt >= h.T) continue;
					h.T = tt; hit = true; h.P = o + d * tt; h.N = h.NS = nrm;
					h.Mat = pr.Material; h.HasUV = false; h.Tex = -1; h.Ti = -1; h.Inst = -1; h.Prim = i;
				} else if (pr.Kind == 2) {                            // AABB box (slab)
					if (BoxHit(o, d, pr, tmin, h.T, out double tt, out V3 bn)) {
						h.T = tt; hit = true; h.P = o + d * tt; h.N = h.NS = bn;
						h.Mat = pr.Material; h.HasUV = false; h.Tex = -1; h.Ti = -1; h.Inst = -1; h.Prim = i;
					}
				}
			}

			// ray-marched SDF surfaces (Kind 3 torus + Kind 4 presets), competing for closest t
			if (MarchHit(o, d, tmin, h.T, near, some, out double mt, out V3 mn, out int mp)) {
				h.T = mt; hit = true; h.P = o + d * mt; h.N = h.NS = mn; h.Mat = _prims[mp].Material; h.HasUV = false; h.Tex = -1; h.Ti = -1; h.Inst = -1; h.Prim = mp;
			}
			return hit;
		}

		// Shadow-ray test toward a light, t in (tmin, tmax). With passEmissive, emissive surfaces let it through: toward a
		// point light they stand for the light itself, so a lamp can sit inside its bulb. With vis, glass lets it through and
		// vis is multiplied by what each face leaves of it.
		private bool Occluded(V3 o, V3 d, double tmin, double tmax, bool passEmissive, Span<double> vis) {
			if (_rt.AnyTri(o.X, o.Y, o.Z, d.X, d.Y, d.Z, tmin, tmax, passEmissive, vis)) return true;
			Span<int> near = stackalloc int[Near]; int some = _rt.PrimsNear(o.X, o.Y, o.Z, d.X, d.Y, d.Z, tmin, tmax, near);
			for (int k = 0, all = some < 0 ? _prims.Length : some; k < all; k++) {
				int i = some < 0 ? k : near[k];
				var pr = _prims[i];
				if (pr.Kind > 2 || (passEmissive && Emissive(pr.Material))) continue;
				double t1, t2 = -1, c1, c2 = 0;                       // the faces the ray crosses and its cosines there
				if (pr.Kind == 0) {
					V3 c = new(pr.X, pr.Y, pr.Z); V3 oc = o - c;
					double b = oc.Dot(d), cc = oc.Dot(oc) - pr.A * pr.A; double disc = b * b - cc;
					if (disc < 0) continue; double sq = Math.Sqrt(disc);
					t1 = -b - sq; t2 = -b + sq; c1 = c2 = sq / pr.A;
				} else if (pr.Kind == 1) {
					V3 nrm = new(pr.A, pr.B, pr.C);
					c1 = d.Dot(nrm); if (c1 > -1e-9 && c1 < 1e-9) continue;
					t1 = (new V3(pr.X, pr.Y, pr.Z) - o).Dot(nrm) / c1;
				} else {
					if (!BoxHit(o, d, pr, tmin, tmax, out t1, out V3 n)) continue;
					c1 = d.Dot(n);
					if (BoxHit(o, d, pr, t1, tmax, out double tb, out n)) { t2 = tb; c2 = d.Dot(n); }
				}
				bool first = t1 > tmin && t1 < tmax, second = t2 > tmin && t2 < tmax;
				if (!first && !second) continue;
				if (vis.Length == 0 || !_rt.GlassMat(pr.Material)) return true;
				if (first) _rt.GlassFace(pr.Material, c1, vis);
				if (second) _rt.GlassFace(pr.Material, c2, vis);
			}
			return MarchAny(o, d, tmin, tmax, near, some, passEmissive, vis);
		}

		private bool Emissive(int mat) => _rt.SurfaceOf(mat).Kind == RtMaterial.Glow;

		private static bool BoxHit(V3 o, V3 d, ScenePrimitive pr, double tmin, double tmax, out double t, out V3 n) {
			t = 0; n = default;
			double tx1 = (pr.MinX - o.X) / d.X, tx2 = (pr.MaxX - o.X) / d.X;
			double tlo = Math.Min(tx1, tx2), thi = Math.Max(tx1, tx2); int axis = 0, exit = 0; double sgn = tx1 > tx2 ? 1 : -1, back = -sgn;
			double ty1 = (pr.MinY - o.Y) / d.Y, ty2 = (pr.MaxY - o.Y) / d.Y;
			double tylo = Math.Min(ty1, ty2), tyhi = Math.Max(ty1, ty2);
			if (tylo > tlo) { tlo = tylo; axis = 1; sgn = ty1 > ty2 ? 1 : -1; }
			if (tyhi < thi) { thi = tyhi; exit = 1; back = ty1 > ty2 ? -1 : 1; }
			double tz1 = (pr.MinZ - o.Z) / d.Z, tz2 = (pr.MaxZ - o.Z) / d.Z;
			double tzlo = Math.Min(tz1, tz2), tzhi = Math.Max(tz1, tz2);
			if (tzlo > tlo) { tlo = tzlo; axis = 2; sgn = tz1 > tz2 ? 1 : -1; }
			if (tzhi < thi) { thi = tzhi; exit = 2; back = tz1 > tz2 ? -1 : 1; }
			if (thi < tlo || thi < tmin) return false;
			double tt = tlo > tmin ? tlo : thi;   // tlo if outside, else exit face (inside)
			bool ent = tlo > tmin;
			if (tt <= tmin || tt >= tmax) return false;
			t = tt;
			double s = ent ? sgn : back; if (!ent) axis = exit;
			n = axis == 0 ? new V3(s, 0, 0) : axis == 1 ? new V3(0, s, 0) : new V3(0, 0, s);
			return true;
		}

		// ── SDF ray marching (Kind 3 / 4), each shape inside its own bounding sphere ──────
		// Sphere-trace primitive i between where the ray enters and leaves its bounding sphere, clipped to [tmin, tmax).
		// With vis the ray goes through its faces.
		private bool MarchPrim(int i, V3 o, V3 d, double tmin, double tmax, Span<double> vis, out double tHit) {
			tHit = 0;
			var pr = _prims[i]; double r = _primR[i];
			if (pr.SdfPreset >= ScenePrimitive.OwnShape) return false;   // shader code
			V3 oc = o - new V3(pr.X, pr.Y, pr.Z);
			double b = oc.Dot(d), disc = b * b - (oc.Dot(oc) - r * r);
			if (disc < 0) return false;
			double sq = Math.Sqrt(disc);
			double t = Math.Max(tmin, -b - sq), t1 = Math.Min(tmax, -b + sq);
			if (t >= t1) return false;
			// Sign of the field at the start: +1 outside the solid, -1 if we begin inside it (e.g. a refracted ray
			// travelling through the glass diamond). Stepping by sign*dist always advances toward the next boundary,
			// so refraction through SDF solids works too.
			double s0 = PrimSDF(pr, o + d * t) < 0 ? -1.0 : 1.0, was = 0;
			for (int k = 0; k < 160 && t < t1; k++) {
				double dist = PrimSDF(pr, o + d * t);
				if (Math.Abs(dist) < 1e-4 * (1 + t)) {
					if (vis.Length == 0) { tHit = t; return true; }
					_rt.GlassFace(pr.Material, k == 0 ? 1 : (was - dist) / was, vis);
					s0 = -s0; dist = s0 * 8e-4 * (1 + t);
				}
				was = dist; t += s0 * dist;
			}
			return false;
		}

		// the nearest SDF surface in [tmin, tmax), its normal and primitive
		private bool MarchHit(V3 o, V3 d, double tmin, double tmax, ReadOnlySpan<int> near, int some, out double tHit, out V3 n, out int prim) {
			tHit = 0; n = default; prim = -1;
			for (int k = 0, all = some < 0 ? _prims.Length : some; k < all; k++) {
				int i = some < 0 ? k : near[k];
				if (_prims[i].Kind < 3) continue;
				if (MarchPrim(i, o, d, tmin, tmax, default, out double t)) { tmax = t; tHit = t; prim = i; }
			}
			if (prim < 0) return false;
			n = PrimNormal(_prims[prim], o + d * tHit);
			return true;
		}

		// shadow rays: with passEmissive, SDF shapes with an emissive material let them through, with vis glass ones too
		private bool MarchAny(V3 o, V3 d, double tmin, double tmax, ReadOnlySpan<int> near, int some, bool passEmissive, Span<double> vis) {
			for (int k = 0, all = some < 0 ? _prims.Length : some; k < all; k++) {
				int i = some < 0 ? k : near[k];
				if (_prims[i].Kind < 3 || (passEmissive && Emissive(_prims[i].Material))) continue;
				if (MarchPrim(i, o, d, tmin, tmax, _rt.GlassMat(_prims[i].Material) ? vis : default, out _)) return true;
			}
			return false;
		}

		// tetrahedral gradient of the primitive's SDF: four samples
		private static V3 PrimNormal(ScenePrimitive pr, V3 p) {
			const double e = 5e-4;
			V3 k0 = new(1, -1, -1), k1 = new(-1, -1, 1), k2 = new(-1, 1, -1), k3 = new(1, 1, 1);
			return (k0 * PrimSDF(pr, p + k0 * e) + k1 * PrimSDF(pr, p + k1 * e) + k2 * PrimSDF(pr, p + k2 * e) + k3 * PrimSDF(pr, p + k3 * e)).Norm();
		}

		/// <summary>The signed distance from (x, y, z) to an SDF primitive's surface.</summary>
		internal static double Sdf(ScenePrimitive pr, double x, double y, double z) => PrimSDF(pr, new V3(x, y, z));

		private static double PrimSDF(ScenePrimitive pr, V3 p) {
			V3 q = new(p.X - pr.X, p.Y - pr.Y, p.Z - pr.Z);
			if (pr.Kind == 3) return TorusSDF(q, pr.A, pr.B, (int)pr.C);     // analytic torus → marched
			switch (pr.SdfPreset) {                                          // Kind 4 presets
				case 1: {                                                    // rounded box (half-extents A,B,C)
					double r = 0.15 * pr.A;
					double dx = Math.Abs(q.X) - (pr.A - r), dy = Math.Abs(q.Y) - (pr.B - r), dz = Math.Abs(q.Z) - (pr.C - r);
					double ox = Math.Max(dx, 0), oy = Math.Max(dy, 0), oz = Math.Max(dz, 0);
					return Math.Sqrt(ox * ox + oy * oy + oz * oz) + Math.Min(Math.Max(dx, Math.Max(dy, dz)), 0) - r;
				}
				case 2: return TorusSDF(q, pr.A, pr.B, 1);                    // torus
				case 3: {                                                    // capsule along Y, half-height A, radius B
					double yy = q.Y; if (yy > pr.A) yy -= pr.A; else if (yy < -pr.A) yy += pr.A; else yy = 0;
					return Math.Sqrt(q.X * q.X + yy * yy + q.Z * q.Z) - pr.B;
				}
				case 4: {                                                    // gyroid shell bounded by a sphere
					double f = 1.0 / Math.Max(pr.A, 1e-3);
					double g = Math.Sin(q.X * f) * Math.Cos(q.Y * f) + Math.Sin(q.Y * f) * Math.Cos(q.Z * f) + Math.Sin(q.Z * f) * Math.Cos(q.X * f);
					double shell = (Math.Abs(g) - 0.25) * pr.A * 0.5;
					double bound = q.Len() - pr.A * 2.2;
					return Math.Max(shell, bound);
				}
				case 5: {                                                    // octahedron, size A
					double m = Math.Abs(q.X) + Math.Abs(q.Y) + Math.Abs(q.Z) - pr.A;
					return m * 0.57735026;                                   // /sqrt(3) to keep it a metric SDF
				}
				case 6: return GemSDF(q, pr.A);                              // round brilliant-cut gem
				default: return q.Len() - pr.A;                              // sphere
			}
		}

		private static double TorusSDF(V3 q, double R, double r, int axis) {
			double a, b;
			if (axis == 0) { a = Math.Sqrt(q.Y * q.Y + q.Z * q.Z) - R; b = q.X; }
			else if (axis == 2) { a = Math.Sqrt(q.X * q.X + q.Y * q.Y) - R; b = q.Z; }
			else { a = Math.Sqrt(q.X * q.X + q.Z * q.Z) - R; b = q.Y; }
			return Math.Sqrt(a * a + b * b) - r;
		}

		// Round brilliant-cut gem (the "diamond") as a convex polytope: the intersection of a
		// table + 8 crown facets + 16 girdle facets + 8 pavilion facets meeting at a culet
		// (~33 facets, like the vista scene's gem). The SDF is the max of the half-space
		// distances - a valid, slightly-conservative distance for sphere tracing. Axis = +z.
		// Facet directions are precomputed (called millions of times; no per-eval trig).
		internal static readonly double[] GemFacets = BuildGemFacets();
		private static double[] BuildGemFacets() {
			// packed as (nx, ny, nz, d) per facet
			var list = new System.Collections.Generic.List<double>();
			list.AddRange(new[] { 0.0, 0.0, 1.0, 0.42 });                  // table
			for (int k = 0; k < 8; k++) {                                  // crown
				double az = k * (Math.PI / 4);
				list.AddRange(new[] { Math.Cos(az) * 0.545, Math.Sin(az) * 0.545, 0.838, 0.62 });
			}
			for (int k = 0; k < 16; k++) {                                 // girdle
				double az = k * (Math.PI / 8);
				list.AddRange(new[] { Math.Cos(az), Math.Sin(az), 0.0, 0.5 });
			}
			for (int k = 0; k < 8; k++) {                                  // pavilion -> culet
				double az = k * (Math.PI / 4) + (Math.PI / 8);
				list.AddRange(new[] { Math.Cos(az) * 0.643, Math.Sin(az) * 0.643, -0.766, 0.5 });
			}
			return list.ToArray();
		}
		private static double GemSDF(V3 q, double A) {
			double s = 1.0 / Math.Max(A, 1e-3);
			double x = q.X * s, y = q.Y * s, z = q.Z * s;
			double[] f = GemFacets;
			double d = -1e30;
			for (int i = 0; i < f.Length; i += 4)
				d = Math.Max(d, f[i] * x + f[i + 1] * y + f[i + 2] * z - f[i + 3]);
			return d * A;                                                  // unit-space distance -> world
		}

		// ── material resolve ────────────────────────────────────────────────────────────
		// the hit's material with its maps and the object's colours
		private void Resolve(in Hit h, out Look m) {
			ref var s = ref _rt.SurfaceOf(h.Mat); bool none = h.Mat < 0 || h.Mat >= _rt.NumMat, own = !s.Old, plain = true;
			m = new Look { Rough = 1, Ior = 1.5, Norm = -1, Scale = 1, U = h.U, V = h.V, Base = new V3(1, 1, 1) };
			double sh = 1; int tex = -1; V3 obj = new(1, 1, 1);
			if (!none) {
				m.Kind = s.Kind; m.Base = new V3(s.R, s.G, s.B); m.Rough = s.Rough; m.Ior = s.Ior; m.Through = s.Through; m.F90 = s.F90; m.Metal = s.Metal;
				m.Glow = new V3(s.ER, s.EG, s.EB); m.F0 = new V3(s.F0R, s.F0G, s.F0B); m.Coat = s.Coat; m.CoatRough = s.CoatRough; m.Clear = s.Clear; m.Pattern = s.Pattern;
				m.Norm = _rt.SlotIndex(s.NormalMap);
				if (own) {
					if (m.Norm >= 0) { m.Scale = s.NormalScale; m.Turn = s.GreenDown ? 1 : -1; }
					if (h.Ti >= 0) {
						tex = _rt.SlotIndex(s.Map);
						var (u, v) = _rt.MovedUv(h.Mat, h.U, h.V);
						if (tex >= 0) (m.U, m.V) = (u, v); else if (h.HasUV) tex = h.Tex;
						obj = new V3(h.FR, h.FG, h.FB);
						if (Texel(_rt.SlotIndex(s.RoughMap), u, v, out V3 orm)) { m.Rough *= orm.Y; m.Metal *= orm.Z; }
						if (SampleTex(_rt.SlotIndex(s.GlowMap), u, v, true, out V3 glow)) m.Glow = m.Glow * glow;
					}
				} else if (h.HasUV) tex = _rt.SlotIndex(s.Map);
			} else if (h.HasUV) { sh = h.Shade; tex = h.Tex; }
			else m.Base = new V3(h.FR, h.FG, h.FB);
			if (SampleTex(tex, m.U, m.V, own, out V3 seen)) { obj = seen * sh; plain = false; }
			else if (!own) obj = m.Base;
			if (h.Inst >= 0) {
				var top = _rt.Top; int ib = _rt.InstOff + h.Inst * RtScene.INST;
				if (top[ib + 31] >= 0) obj = new V3(top[ib + 31], top[ib + 32], top[ib + 33]) * sh;
				else if (!plain) obj = obj * new V3(top[ib + 28], top[ib + 29], top[ib + 30]);
				m.Base = own ? m.Base * obj : obj;
				m.Glow = m.Glow + m.Base * new V3(top[ib + 34], top[ib + 35], top[ib + 36]);
				// the normal map SetTextureNormalMap gave the triangle's texture, when the material has none
				if (!own && m.Norm < 0 && m.Pattern == 0 && h.HasUV) { int ns = _rt.SlotNormal(h.Tex); if (ns >= 0) { m.Norm = ns; m.Turn = 1; } }
				if (m.Norm >= 0 && own) (m.U, m.V) = _rt.MovedUv(h.Mat, h.U, h.V);
			}
			if (m.Kind == RtMaterial.Unlit) m.Glow = m.Glow + m.Base;
		}

		// ── helpers ──────────────────────────────────────────────────────────────────────
		// light of a ray that leaves the scene. The camera and its mirrors see the plain sky
		private V3 Sky(V3 d, in Spot at, bool lit) {
			V3 amb = lit ? _amb : new V3(0, 0, 0);
			if (_env.On) {
				var (r, g, b) = _env.At(d.X, d.Y, d.Z, out double density);
				double k = at.Soft ? _env.Diffuse : 1;
				if (at.Lamps) { double q = at.Dir / Math.Max(density, 1e-9); q *= q; k *= q / (1 + q); }
				return new V3(r, g, b) * k + amb * (1 - _env.Diffuse);
			}
			double t = 0.5 * (d.Y + 1.0); if (t < 0) t = 0; else if (t > 1) t = 1;
			var s = _s;
			return new V3(s._skyBR + (s._skyTR - s._skyBR) * t,
						  s._skyBG + (s._skyTG - s._skyBG) * t,
						  s._skyBB + (s._skyTB - s._skyBB) * t) * s._skyStrength + amb;
		}

		private static V3 Reflect(V3 d, V3 n) => d - n * (2 * d.Dot(n));

		// the corner normals of triangle k at the hit, on the side of its surface normal ng
		private V3 SmoothNormal(int ib, int k, double u, double v, V3 ng) {
			if (_rt.NormOff == 0) return ng;
			var geo = _rt.Geo; var top = _rt.Top; int b = _rt.NormOff + k * RtScene.NRM;
			if (geo[b] < 0) return ng;
			V3 m = new(0, 0, 0);
			for (int i = 0; i < 3; i++) { var (x, y, z) = RtScene.UnpackNormal(geo[b + i]); m = m + new V3(x, y, z) * (i == 0 ? 1 - u - v : i == 1 ? u : v); }
			m = (new V3(top[ib], top[ib + 1], top[ib + 2]) * m.X + new V3(top[ib + 4], top[ib + 5], top[ib + 6]) * m.Y + new V3(top[ib + 8], top[ib + 9], top[ib + 10]) * m.Z).Norm();
			return m.Dot(ng) < 0 ? m * -1 : m;
		}

		// Procedural wood: concentric rings perturb normal + darken latewood.
		private static V3 WoodAlbedo(V3 p, V3 baseAlb) {
			double rad = Math.Sqrt(p.X * p.X + p.Z * p.Z);
			double rings = Math.Sin(rad * 14.0 + Math.Sin(p.Y * 3.0) * 1.5);
			double f = 0.55 + 0.45 * (rings * 0.5 + 0.5);
			return baseAlb * f;
		}
		// ── procedural normal maps (world-space; work on any surface) ────────────────────
		// Perturb the normal by the tangential gradient of a scalar height field selected by
		// `kind` (1 wood, 2 perlin, 3 waves). Orientation-free: builds its own tangent frame.
		private static V3 PerturbNormal(V3 p, V3 n, int kind) {
			const double e = 0.04, amp = 0.6;
			double f0 = HeightField(p, kind);
			V3 g = new((HeightField(new V3(p.X + e, p.Y, p.Z), kind) - f0) / e,
					   (HeightField(new V3(p.X, p.Y + e, p.Z), kind) - f0) / e,
					   (HeightField(new V3(p.X, p.Y, p.Z + e), kind) - f0) / e);
			V3 gt = g - n * g.Dot(n);                  // tangential part of the gradient
			return (n - gt * amp).Norm();
		}
		private static double HeightField(V3 p, int kind) {
			if (kind == 1) {                            // wood: ring grain
				double rad = Math.Sqrt(p.X * p.X + p.Z * p.Z);
				return Math.Sin(rad * 14.0 + Math.Sin(p.Y * 3.0) * 1.5) * 0.05;
			}
			if (kind == 3) {                            // waves: crossed ripples
				return (Math.Sin(p.X * 5.0) + Math.Sin(p.Z * 5.0 + p.X * 1.3) + Math.Sin((p.X + p.Z) * 3.5)) * 0.05;
			}
			return Fbm(p * 2.2) * 0.5;                  // perlin-ish value-noise fBm
		}

		// value-noise fBm (cheap stand-in for Perlin; smooth enough for bump gradients)
		private static double Vhash(int x, int y, int z) {
			uint h = (uint)(x * 374761393 + y * 668265263 + z * 1274126177);
			h = (h ^ (h >> 13)) * 1274126177u;
			return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777216.0;
		}
		private static double Noise3(V3 p) {
			int xi = (int)Math.Floor(p.X), yi = (int)Math.Floor(p.Y), zi = (int)Math.Floor(p.Z);
			double fx = p.X - xi, fy = p.Y - yi, fz = p.Z - zi;
			double sx = fx * fx * (3 - 2 * fx), sy = fy * fy * (3 - 2 * fy), sz = fz * fz * (3 - 2 * fz);
			double c000 = Vhash(xi, yi, zi), c100 = Vhash(xi + 1, yi, zi);
			double c010 = Vhash(xi, yi + 1, zi), c110 = Vhash(xi + 1, yi + 1, zi);
			double c001 = Vhash(xi, yi, zi + 1), c101 = Vhash(xi + 1, yi, zi + 1);
			double c011 = Vhash(xi, yi + 1, zi + 1), c111 = Vhash(xi + 1, yi + 1, zi + 1);
			double x00 = c000 + (c100 - c000) * sx, x10 = c010 + (c110 - c010) * sx;
			double x01 = c001 + (c101 - c001) * sx, x11 = c011 + (c111 - c011) * sx;
			double y0 = x00 + (x10 - x00) * sy, y1 = x01 + (x11 - x01) * sy;
			return (y0 + (y1 - y0) * sz) * 2 - 1;
		}
		private static double Fbm(V3 p) => Noise3(p) * 0.5 + Noise3(p * 2.03) * 0.25 + Noise3(p * 4.01) * 0.125;

		// Tangent-space normal map from a texture, on the front of the hit triangle (n: its winding normal): build a
		// tangent frame from the triangle's position + UV gradients, decode the RGB normal, and rotate it into world space.
		private V3 TexNormal(in Hit h, V3 n, in Look m) {
			if (!Texel(m.Norm, m.U, m.V, out V3 px)) return n;
			var geo = _rt.Geo; var top = _rt.Top;
			int b = _rt.TriOff + h.Ti * RtScene.TRI, ib = _rt.InstOff + h.Inst * RtScene.INST;
			V3 e1 = new(geo[b + 3], geo[b + 4], geo[b + 5]), e2 = new(geo[b + 6], geo[b + 7], geo[b + 8]);
			double du1 = geo[b + 14] - geo[b + 12], dv1 = geo[b + 15] - geo[b + 13], du2 = geo[b + 16] - geo[b + 12], dv2 = geo[b + 17] - geo[b + 13];
			double det = du1 * dv2 - du2 * dv1; if (Math.Abs(det) < 1e-12) return n;
			double r = 1.0 / det;
			// the object-space tangent into the world through the object's transform
			V3 tan = InstToWorld(top, ib, ((e1 * dv2) - (e2 * dv1)) * r);
			tan = (tan - n * tan.Dot(n)).Norm();        // Gram-Schmidt against the normal
			V3 bit = n.Cross(tan);
			if (m.Turn != 0) { V3 bw = InstToWorld(top, ib, ((e2 * du1) - (e1 * du2)) * r); bit = (bw - n * bw.Dot(n) - tan * bw.Dot(tan)).Norm() * m.Turn; }
			double nx = px.X * 2 - 1, ny = px.Y * 2 - 1, nz = px.Z * 2 - 1;   // RGB → tangent-space normal (linear data)
			return (tan * (nx * m.Scale) + bit * (ny * m.Scale) + n * Math.Max(nz, 0.05)).Norm();
		}
		// the object-space vector v into the world through the transform of the instance at top[ib]
		private static V3 InstToWorld(float[] top, int ib, V3 v) =>
			new(top[ib + 12] * v.X + top[ib + 13] * v.Y + top[ib + 14] * v.Z,
				top[ib + 15] * v.X + top[ib + 16] * v.Y + top[ib + 17] * v.Z,
				top[ib + 18] * v.X + top[ib + 19] * v.Y + top[ib + 20] * v.Z);

		// colour of a slot, 0..1 per channel; false without pixels
		private bool Texel(int slot, double u, double v, out V3 c) {
			c = default;
			var tex = _rt.SlotPixels(slot, out int w, out int h);
			if (tex == null) return false;
			if (_rt.SlotFilter(slot) == 0) { c = Unpack(tex[WrapTexel(v, h) * w + WrapTexel(u, w)]); return true; }
			double x = (u - Math.Floor(u)) * w - 0.5, y = (v - Math.Floor(v)) * h - 0.5, fx = x - Math.Floor(x), fy = y - Math.Floor(y);
			int x0 = Math.Clamp((int)Math.Floor(x), -1, w - 1), y0 = Math.Clamp((int)Math.Floor(y), -1, h - 1), x1 = (x0 + 1) % w, y1 = (y0 + 1) % h;
			if (x0 < 0) x0 = w - 1;
			if (y0 < 0) y0 = h - 1;
			c = (Unpack(tex[y0 * w + x0]) * (1 - fx) + Unpack(tex[y0 * w + x1]) * fx) * (1 - fy) + (Unpack(tex[y1 * w + x0]) * (1 - fx) + Unpack(tex[y1 * w + x1]) * fx) * fy;
			return true;
		}
		private static V3 Unpack(int p) => new(((p >> 16) & 255) / 255.0, ((p >> 8) & 255) / 255.0, (p & 255) / 255.0);
		private bool SampleTex(int slot, double u, double v, bool exact, out V3 c) {
			if (!Texel(slot, u, v, out c)) return false;
			c = _linear || exact ? new V3(RtScene.SrgbExact(c.X), RtScene.SrgbExact(c.Y), RtScene.SrgbExact(c.Z)) : new V3(RtScene.Srgb(c.X), RtScene.Srgb(c.Y), RtScene.Srgb(c.Z));
			return true;
		}

		/// <summary>Texel column (or row) 0..n-1 for texture coordinate u with repeat wrap: the fractional part of u
		/// picks it, so u just below 0 lands on the last texel. The GPU tracer's wrapTexel does the same.</summary>
		internal static int WrapTexel(double u, int n) {
			int x = (int)((u - Math.Floor(u)) * n);
			return x < 0 ? 0 : (x >= n ? n - 1 : x);
		}

		private byte Out(double c) {
			if (_linear || _s._forceHdr) return RenderUtil.CB((c <= 0.0031308 ? c * 12.92 : 1.055 * Math.Pow(c, 1 / 2.4) - 0.055) * 255 + 0.5);
			c = c / (1.0 + c);                 // Reinhard tonemap
			c = Math.Pow(c < 0 ? 0 : c, 1.0 / 2.2);
			return RenderUtil.CB(c * 255.0);
		}

		// ── random numbers, as in the kernel ─────────────────────────────────────────────
		private static uint Hash(uint x) { x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; x ^= x >> 16; return x; }
		private static uint Flip(uint x) {   // the bits in reverse order
			x = (x >> 1 & 0x55555555u) | (x & 0x55555555u) << 1; x = (x >> 2 & 0x33333333u) | (x & 0x33333333u) << 2; x = (x >> 4 & 0x0f0f0f0fu) | (x & 0x0f0f0f0fu) << 4;
			return System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(x);
		}
		// Owen scramble of a number with its bits in reverse order
		private static uint Owen(uint x, uint s) { x ^= x * 0x3d20adeau; x += s; x *= (s >> 16) | 1u; x ^= x * 0x05526c56u; x ^= x * 0x53a22864u; return x; }
		/// <summary>Four scrambled Sobol points for bounce b of sample num in the pixel with this key: u[i] and u[i + 4] are point i.
		/// 0: point on a light, 1: pick and roulette, 2: way out, 3: place in the pixel.</summary>
		internal static void Draw(uint pix, uint num, int b, Span<double> u) {
			for (uint i = 0; i < 4; i++) {
				uint s = Hash((i + (uint)b * 4) * 0x9e3779b9u + pix), x = Flip(Owen(Flip(num), s)), y = x;
				y ^= y >> 1 & 0x55555555u; y ^= y >> 2 & 0x33333333u; y ^= y >> 4 & 0x0f0f0f0fu; y ^= y >> 8 & 0x00ff00ffu; y ^= y >> 16 & 0x0000ffffu;
				u[(int)i] = (Flip(Owen(x, s * 0x2c1b3c6du)) >> 8) / 16777216.0; u[(int)i + 4] = (Flip(Owen(y, s * 0x297a2d39u)) >> 8) / 16777216.0;
			}
		}
	}
}
