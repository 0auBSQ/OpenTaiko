using System;
using System.Numerics;

namespace OpenTaiko {
	// noise and empty texels of a baked page. sums: 16 floats per texel, see Raytracer.Gather
	internal static class LightFilter {
		private const int ROUNDS = 6;
		private const float FALL = 4;              // squared difference against the squared noise of both texels

		/// <summary>Mixes a texel with its neighbours in the chart where the difference is no more than noise.</summary>
		internal static void Denoise(float[] sums, ChartMap map) {
			foreach (var (x0, y0, w, h) in map.Rects) {
				int n = w * h, off = 0;
				var at = new int[n]; float[] noise = new float[n], bright = new float[n], next = new float[n], a = new float[n * 12], b = new float[n * 12];
				for (int i = 0; i < n; i++) {
					int t = at[i] = (y0 + i / w) * map.Width + x0 + i % w, s = t * 16; float count = sums[s + 15];
					if (!(count > 0)) { at[i] = -1; off++; continue; }
					for (int c = 0; c < 12; c++) a[i * 12 + c] = sums[s + From(c)] / count;
					bright[i] = Bright(a, i * 12);
					noise[i] = Math.Max(sums[s + 3] / count - bright[i] * bright[i], 0) / count;
				}
				if (n - off < 2) continue;
				Lone(at, w, h, bright, noise, a);
				for (int round = 0; round < ROUNDS; round++) {
					for (int i = 0; i < n; i++) {
						if (at[i] < 0) continue;
						int x = i % w, y = i / w, me = i * 12; float all = 1, var = noise[i];
						for (int c = 0; c < 12; c++) b[me + c] = a[me + c];
						if (x > 0) Mix(i - 1);
						if (x < w - 1) Mix(i + 1);
						if (y > 0) Mix(i - w);
						if (y < h - 1) Mix(i + w);
						void Mix(int j) {
							if (at[j] < 0) return;
							float turn = Vector3.Dot(map.Facing[at[i]], map.Facing[at[j]]); if (turn <= 0) return;
							for (int k = 0; k < 6; k++) turn *= turn;   // power 64
							float d = bright[i] - bright[j], k2 = turn * MathF.Exp(-d * d / (FALL * (noise[i] + noise[j]) + 1e-12f));
							if (!(k2 > 1e-4f)) return;
							all += k2; var += k2 * k2 * noise[j];
							for (int c = 0; c < 12; c++) b[me + c] += a[j * 12 + c] * k2;
						}
						for (int c = 0; c < 12; c++) b[me + c] /= all;
						next[i] = var / (all * all);
					}
					(a, b) = (b, a); (noise, next) = (next, noise);
					for (int i = 0; i < n; i++) if (at[i] >= 0) bright[i] = Bright(a, i * 12);
				}
				for (int i = 0; i < n; i++) {
					if (at[i] < 0) continue;
					int s = at[i] * 16; float count = sums[s + 15];
					for (int c = 0; c < 12; c++) sums[s + From(c)] = a[i * 12 + c] * count;
				}
			}
		}
		// a texel over all its neighbours by no more than noise comes down to the brightest of them
		private static void Lone(int[] at, int w, int h, float[] bright, float[] noise, float[] a) {
			var old = (float[])bright.Clone();
			for (int i = 0; i < at.Length; i++) {
				if (at[i] < 0 || !(noise[i] > 0)) continue;
				int x = i % w, y = i / w, n = 0; float most = 0;
				for (int ny = Math.Max(y - 1, 0); ny <= Math.Min(y + 1, h - 1); ny++) for (int nx = Math.Max(x - 1, 0); nx <= Math.Min(x + 1, w - 1); nx++) {
					int j = ny * w + nx; if (j == i || at[j] < 0) continue;
					n++; most = Math.Max(most, old[j]);
				}
				float over = old[i] - most;
				if (n < 3 || over <= 0 || over * over > 16 * noise[i]) continue;
				float k = most / old[i]; bright[i] = most; noise[i] *= k * k;
				for (int c = 0; c < 12; c++) a[i * 12 + c] *= k;
			}
		}

		// 3 of light, then 3 directions per colour
		private static int From(int c) => c < 3 ? c : 4 + (c - 3) / 3 * 4 + (c - 3) % 3;
		private static float Bright(float[] f, int i) => 0.2126f * f[i] + 0.7152f * f[i + 1] + 0.0722f * f[i + 2];

		/// <summary>An empty texel takes the texel of its chart whose points lie nearest.</summary>
		internal static void Fill(float[] sums, ChartMap map) {
			if (!RtBaker.Guards) { Spread(sums, map); return; }
			foreach (var (x0, y0, w, h) in map.Rects) {
				int n = w * h, lit = 0; var from = new int[n];
				int Texel(int i) => (y0 + i / w) * map.Width + x0 + i % w;
				for (int i = 0; i < n; i++) { from[i] = sums[Texel(i) * 16 + 15] > 0 ? i : -1; if (from[i] >= 0) lit++; }
				if (lit == 0 || lit == n) continue;
				bool again = true;
				while (again) {
					again = false;
					for (int i = 0; i < n; i++) Look(i, -1);
					for (int i = n - 1; i >= 0; i--) Look(i, 1);
				}
				void Look(int i, int way) {
					if (from[i] == i) return;
					int x = i % w, y = i / w; var mid = new Vector2(x0 + x + 0.5f, y0 + y + 0.5f);
					float best = from[i] < 0 ? float.MaxValue : Vector2.DistanceSquared(mid, map.Kept[Texel(from[i])]);
					Try(x + way, y); Try(x - 1, y + way); Try(x, y + way); Try(x + 1, y + way);
					void Try(int nx, int ny) {
						if (nx < 0 || ny < 0 || nx >= w || ny >= h || from[ny * w + nx] is not (>= 0 and var s)) return;
						float d = Vector2.DistanceSquared(mid, map.Kept[Texel(s)]);
						if (d < best) { best = d; from[i] = s; again = true; }
					}
				}
				for (int i = 0; i < n; i++) if (from[i] >= 0 && from[i] != i) Array.Copy(sums, Texel(from[i]) * 16, sums, Texel(i) * 16, 16);
			}
		}
		// mean of the neighbours, ring by ring
		private static void Spread(float[] sums, ChartMap map) {
			foreach (var (x0, y0, w, h) in map.Rects) {
				for (bool again = true; again;) {
					again = false;
					var old = new float[w * h * 16];
					for (int y = 0; y < h; y++) Array.Copy(sums, ((y0 + y) * map.Width + x0) * 16, old, y * w * 16, w * 16);
					for (int i = 0; i < w * h; i++) {
						if (old[i * 16 + 15] > 0) continue;
						int x = i % w, y = i / w, to = ((y0 + y) * map.Width + x0 + x) * 16;
						for (int ny = Math.Max(y - 1, 0); ny <= Math.Min(y + 1, h - 1); ny++) for (int nx = Math.Max(x - 1, 0); nx <= Math.Min(x + 1, w - 1); nx++) {
							int s = (ny * w + nx) * 16; if (!(old[s + 15] > 0)) continue;
							for (int c = 0; c < 16; c++) sums[to + c] += old[s + c];
							again = true;
						}
					}
				}
			}
		}

		/// <summary>A colour as RGB9_E5.</summary>
		internal static uint Pack(float r, float g, float b) {
			const float most = 65408;
			r = r > 0 ? Math.Min(r, most) : 0; g = g > 0 ? Math.Min(g, most) : 0; b = b > 0 ? Math.Min(b, most) : 0;   // NaN: 0
			float top = Math.Max(r, Math.Max(g, b));
			if (top <= 0) return 0;
			int e = Math.Max(-16, (int)MathF.Floor(MathF.Log2(top))) + 16;
			double k = Math.Pow(2, 24 - e);
			if (Math.Floor(top * k + 0.5) >= 512) { e++; k /= 2; }
			return (uint)Math.Floor(r * k + 0.5) | (uint)Math.Floor(g * k + 0.5) << 9 | (uint)Math.Floor(b * k + 0.5) << 18 | (uint)e << 27;
		}
		internal static Vector3 Unpack(uint v) {
			float k = MathF.Pow(2, (int)(v >> 27) - 24);
			return new Vector3(v & 511, v >> 9 & 511, v >> 18 & 511) * k;
		}
	}
}
