using System;
using System.Collections.Generic;

namespace OpenTaiko {
	// light that arrives at a point of a surface or in the air, for baking
	internal sealed partial class Raytracer {
		private const int LampSamples = 32;       // of a lamp with a size or a rectangle, per point
		private int _vertices = 4;                // of a path, the point is the first
		private int _late = int.MaxValue;         // lamps from this one on bring only their bounce
		private bool _sunLate;
		private double _sunRadius, _glow = 1;

		/// <summary>A tracer for a bake. s: a scene of its own in linear light, its lamps sorted: late and following only bounce.
		/// sunSize in degrees across.</summary>
		internal static Raytracer ForBake(Lua3DScene s, Dictionary<SceneObject, float>? dark, int bounces, double glow, int late = int.MaxValue, bool sunLate = false, double sunSize = 0) {
			var t = new Raytracer { _vertices = bounces + 1, _late = late, _sunLate = sunLate, _glow = glow, _sunRadius = Math.Tan(Math.Clamp(sunSize, 0, 90) * Math.PI / 360) };
			t._rt.Dark = dark; t._rt.Alone = true;
			t.Take(s, true);
			return t;
		}
		internal RtScene Rays => _rt;

		/// <summary>Adds samples first and following, of all, to sums. 16 floats: light rgb, squared brightness, then for each colour light
		/// times direction and a free number; the last one counts the samples. A normal of 0 is a point in the air.</summary>
		internal void Gather(ReadOnlySpan<LightPoint> four, uint key, int first, int samples, int all, Span<float> sums) {
			if (four.Length == 0 || samples <= 0) return;
			Span<double> u = stackalloc double[8], sum = stackalloc double[13];
			sum.Clear();
			uint pix = Hash(key);
			for (int k = 0; k < four.Length; k++) {
				// a block of numbers per point: every fourth one alone would look one way only
				int n = four.Length, from = Math.Max(first, (int)(((long)k * all + n - 1) / n)), to = Math.Min(first + samples, (int)(((k + 1L) * all + n - 1) / n));
				if (to > from) From(four[k], pix, from, to, u, sum);
			}
			for (int c = 0; c < 3; c++) {
				sums[c] += (float)sum[c];
				for (int a = 0; a < 3; a++) sums[4 + c * 4 + a] += (float)sum[4 + c * 3 + a];
			}
			sums[3] += (float)sum[3]; sums[15] += samples;
		}

		/// <summary>Share of lamp i that reaches the points, 0 to 1. 1 where it does not shine.</summary>
		internal double Reached(int i, ReadOnlySpan<LightPoint> four, uint key) {
			Span<double> u = stackalloc double[8]; double all = 0, seen = 0; uint pix = Hash(key ^ 0x7f4a7c15u);
			int each = _lights[i].Size > 0 || _lights[i].Kind == 2 ? LampSamples / 4 : 1;
			for (int k = 0; k < four.Length; k++) {
				var at = four[k]; V3 p = new(at.At.X, at.At.Y, at.At.Z), nf = new(at.Flat.X, at.Flat.Y, at.Flat.Z);
				var spot = new Spot { P = p, N = nf, Nf = nf, Wo = nf, Eps = RayEps(p), Kd = new(1, 1, 1), Lamps = true, Soft = true };
				for (int s = 0; s < each; s++) {
					if (each > 1) Draw(pix, (uint)(k * each + s), 0, u);
					if (!LightFrom(i, spot, false, true, u[0], u[4], false, out _, out V3 open)) continue;
					all += Brightness(open.X, open.Y, open.Z);
					if (LightFrom(i, spot, false, true, u[0], u[4], true, out _, out V3 left)) seen += Brightness(left.X, left.Y, left.Z);
				}
			}
			return all > 0 ? Math.Clamp(seen / all, 0, 1) : 1;
		}

		internal static double Brightness(double r, double g, double b) => 0.2126 * r + 0.7152 * g + 0.0722 * b;

		// rgb, sum of squares, 3 directions per colour
		private static void Add(Span<double> sum, V3 c, V3 way) {
			sum[0] += c.X; sum[1] += c.Y; sum[2] += c.Z;
			sum[4] += c.X * way.X; sum[5] += c.X * way.Y; sum[6] += c.X * way.Z;
			sum[7] += c.Y * way.X; sum[8] += c.Y * way.Y; sum[9] += c.Y * way.Z;
			sum[10] += c.Z * way.X; sum[11] += c.Z * way.Y; sum[12] += c.Z * way.Z;
		}

		private void From(in LightPoint at, uint pix, int from, int to, Span<double> u, Span<double> sum) {
			V3 p = new(at.At.X, at.At.Y, at.At.Z), nf = new(at.Flat.X, at.Flat.Y, at.Flat.Z), n = new(at.Normal.X, at.Normal.Y, at.Normal.Z), one = new(1, 1, 1);
			bool air = n.Dot(n) == 0;
			if (air) nf = n;
			var spot = new Spot { P = p, N = n, Nf = nf, Wo = n, Eps = RayEps(p), Kd = one, Lamps = true, Soft = true };
			int all = to - from, lamps = _lights.Length;
			bool last = _vertices <= 1;
			// lamps and the sun do not change with the path
			double steady = 0;
			for (int i = 0; i <= lamps; i++) {
				if (i < lamps ? i >= _late : _sunLate) continue;
				int m = (i < lamps ? _lights[i].Kind == 2 ? 1 : _lights[i].Size : _sunRadius) > 0 ? Math.Min(all, LampSamples) : 1;
				double share = (double)all / m;
				for (int s = 0; s < m; s++) {
					if (m > 1) Draw(pix, (uint)(from + s), 0, u);
					if (!LightFrom(i, spot, air, last, u[0], u[4], true, out V3 l, out V3 c)) continue;
					Add(sum, c * share, l);
					steady += Brightness(c.X, c.Y, c.Z) / m;
				}
			}
			int others = Lights();
			for (int s = from; s < to; s++) {
				double bright = steady;
				Draw(pix, (uint)s, 0, u);
				for (int i = lamps + 1; i < others; i++) {
					if (!LightFrom(i, spot, air, last, u[0], u[4], true, out V3 l, out V3 c)) continue;
					Add(sum, c, l);
					bright += Brightness(c.X, c.Y, c.Z);
				}
				V3 d, thr = one; var start = spot;
				if (air) {
					double z = 1 - 2 * u[2], r = Math.Sqrt(Math.Max(1 - z * z, 0)), a = 2 * Math.PI * u[6];
					d = new V3(r * Math.Cos(a), z, r * Math.Sin(a)); start.Dir = 1 / (4 * Math.PI);
				} else { d = default; Leave(ref start, u[2], u[6], ref d, ref thr); }
				V3 way = d, light = Path(ref start, p + nf * spot.Eps, d, thr, pix, (uint)s, u);
				if (!double.IsFinite(light.X + light.Y + light.Z)) light = default;
				Add(sum, light, way);
				bright += Brightness(light.X, light.Y, light.Z);
				sum[3] += bright * bright;
			}
		}

		// light that comes back along d. Every surface counts as matte, highlights would make white dots
		private V3 Path(ref Spot at, V3 o, V3 d, V3 thr, uint pix, uint num, Span<double> u) {
			V3 sum = default; double tmin = at.Eps; int passed = 0;
			if (_vertices <= 1) return Closest(o, d, tmin, out _) ? sum : _amb * (_env.On ? 1 - _env.Diffuse : 1);   // the picture came with the lights
			for (int b = 1; b < _vertices;) {
				if (!Closest(o, d, tmin, out Hit h)) { sum = sum + thr * Sky(d, at, true); break; }
				Draw(pix + (uint)passed * 0x9e3779b1u, num, b, u);
				Resolve(h, out Look m);
				bool dark = h.Inst >= 0 && _rt.Top[_rt.InstOff + h.Inst * RtScene.INST + 38] < 0;
				if (!dark) sum = sum + thr * m.Glow * (_glow * (at.Lamps ? BounceShare(at, h, o, d) : 1));
				if (m.Kind >= RtMaterial.Glow) break;
				V3 n = d.Dot(h.N) > 0 ? h.N * -1 : h.N, p = h.P; double e = RayEps(p); tmin = e;
				if (passed < 16 && u[1] < m.Through) {   // straight through, as lamps shine
					passed++; at.Lamps = false;
					if (!m.Clear) thr = thr * m.Base;
					o = p - n * e;
					continue;
				}
				u[1] = Math.Clamp((u[1] - m.Through) / Math.Max(1 - m.Through, 1e-6), 0, 1);
				at = new Spot { P = p, N = n, Nf = n, Wo = d * -1, Eps = e, Kd = m.Base, Lamps = true, Soft = true };
				bool last = b + 1 >= _vertices;
				sum = sum + thr * Lit(at, last, b > 1, u);
				if (last) break;
				Leave(ref at, u[2], u[6], ref d, ref thr);
				o = p + n * e;
				double q = Math.Max(thr.X, Math.Max(thr.Y, thr.Z));
				if (q < 1) { if (u[5] >= q) break; thr = thr * (1.0 / Math.Max(q, 1e-4)); }
				b++;
			}
			return sum;
		}

		private int Lights() => _lights.Length + 1 + _prims.Length + Math.Min(_rt.NumGlow, 1) + (_env.On ? 1 : 0);

		// direct light at a bounce. Of many lamps, or with one of all lights, one is asked, picked by its light
		private V3 Lit(in Spot at, bool last, bool one, ReadOnlySpan<double> u) {
			V3 sum = default, l, c; int all = Lights(), i = 0, some = one ? all : _lights.Length;
			if (one || some > 2) {
				double total = 0, mine = 0, x = u[1]; int pick = -1;
				for (; i < some; i++) {
					if (!LightFrom(i, at, false, last, u[0], u[4], false, out l, out c)) continue;
					double w = Brightness(c.X, c.Y, c.Z); if (!(w > 0)) continue;
					total += w; double share = w / total;
					if (x < share) { pick = i; mine = w; x /= share; } else x = (x - share) / (1 - share);
				}
				if (pick >= 0 && LightFrom(pick, at, false, last, u[0], u[4], true, out l, out c)) sum = c * (total / mine);
			}
			for (; i < all; i++) if (LightFrom(i, at, false, last, u[0], u[4], true, out l, out c)) sum = sum + c;
			return sum;
		}

		// light i at a point, numbered as in DirectLight. test: with its shadow
		private bool LightFrom(int i, in Spot at, bool air, bool last, double u, double v, bool test, out V3 l, out V3 c) {
			c = default; V3 k; double far, share = 1, dim = 1; int lamps = _lights.Length;
			if (i == Lights() - 1 && _env.On) {
				var (x, y, z) = _env.Pick(u, v); l = new V3(x, y, z); far = RtScene.NoHit;
				var (r, g, b) = _env.At(x, y, z, out double density);
				share = 1 / Math.Max(density, 1e-9); k = new V3(r, g, b) * share; dim = _env.Diffuse;
			} else {
				if (i > lamps && _glow <= 0) { l = default; return false; }
				if (!SampleLight(i, at, u, v, out l, out far, out k, out share)) return false;
				if (i > lamps) k = k * _glow;
				else {
					double size = i < lamps ? _lights[i].Size : _sunRadius;
					if (size > 0) {   // a place on a disc that faces the point
						V3 to = l;
						if (i < lamps) { var q = _lights[i]; to = new V3(q.X, q.Y, q.Z) - at.P; size = Math.Min(size, to.Len() * 0.999); }
						Frame(l, out V3 a, out V3 b); double r = size * Math.Sqrt(u), t = 2 * Math.PI * v, gap = i < lamps ? to.Len() - far : 0;
						to = to + a * (r * Math.Cos(t)) + b * (r * Math.Sin(t));
						if (i < lamps) far = to.Len() - gap;
						l = to.Norm();
					}
				}
			}
			double way = 1 / (4 * Math.PI);
			if (!air) {
				double n = at.N.Dot(l);
				if (n <= 0 || at.Nf.Dot(l) <= 0) return false;
				way = n / Math.PI;
			}
			double both = i > lamps && !last ? way * share : 0;   // a bounce can find it too
			c = k * at.Kd * (way * dim / (1 + both * both));
			if (!test) return true;
			Span<double> vis = stackalloc double[3]; vis.Fill(1);
			if (Occluded(at.P + at.Nf * at.Eps, l, at.Eps, far, i < lamps, i <= lamps ? vis : default)) return false;
			c = c * new V3(vis[0], vis[1], vis[2]);
			return true;
		}
	}
}
