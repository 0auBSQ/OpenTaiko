using System;
using System.Threading.Tasks;

namespace OpenTaiko {
	// share of light a rough surface sends back, by view angle and roughness
	internal static class ReflectionTable {
		internal const int SIZE = 64;
		private const int SAMPLES = 256;
		private static readonly Lazy<Half[]> s_table = new(Build);

		/// <summary>SIZE x SIZE x 4. Column i: n.v = i / 63, row j: roughness j / 63.
		/// R scale of F0, G share of F90, B sheen, A 0. Made on first use, on any thread.</summary>
		internal static Half[] Get() => s_table.Value;

		internal static Half[] Build() {
			var table = new Half[SIZE * SIZE * 4];
			Parallel.For(0, SIZE, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount - 1, 1, 4) }, y => Row(table, y));
			return table;
		}

		// visible half vectors only (Dupuy and Benyoub 2023): even at grazing angles 256 are enough
		private static void Row(Half[] table, int y) {
			double r = y / (SIZE - 1.0), a = Math.Pow(Math.Max(r, 0.045), 2), a2 = a * a, sheen = Math.Max(r * r, 0.0049);
			for (int x = 0; x < SIZE; x++) {
				double nv = Math.Max(x / (SIZE - 1.0), 1e-3), vx = Math.Sqrt(1 - nv * nv), scale = 0, bias = 0;
				double l = 1 / Math.Sqrt(a2 * vx * vx + nv * nv), cx = a * vx * l, cz = nv * l, kv = Math.Sqrt(nv * nv * (1 - a2) + a2);
				for (int i = 0; i < SAMPLES; i++) {
					double z = (1 - (i + 0.5) / SAMPLES) * (1 + cz) - cz, s = Math.Sqrt(Math.Max(1 - z * z, 0));
					double hx = a * (s * s_cos[i] + cx), hy = a * s * s_sin[i], hz = z + cz;
					double k = 1 / Math.Sqrt(hx * hx + hy * hy + hz * hz), vh = (vx * hx + nv * hz) * k, nl = 2 * vh * hz * k - nv;
					if (nl <= 0) continue;
					double w = nl * (nv + kv) / (nl * kv + nv * Math.Sqrt(nl * nl * (1 - a2) + a2)), c = 1 - vh, f = c * c * c * c * c;
					scale += w * (1 - f); bias += w * f;
				}
				int at = (y * SIZE + x) * 4;
				table[at] = (Half)(scale / SAMPLES);
				table[at + 1] = (Half)(bias / SAMPLES);
				table[at + 2] = (Half)Sheen(nv, vx, sheen);
			}
		}

		// light directions even over the hemisphere
		private static double Sheen(double nv, double vx, double a) {
			double sum = 0;
			for (int i = 0; i < SAMPLES; i++) {
				double nl = (i + 0.5) / SAMPLES, nh = (nl + nv) / Math.Sqrt(2 + 2 * (Math.Sqrt(1 - nl * nl) * s_cos[i] * vx + nl * nv));
				sum += Charlie(nh, a) * SheenV(nl, nv) * nl * 2;
			}
			return sum / SAMPLES;
		}

		// half a turn, steps of the golden ratio
		private static readonly double[] s_cos = new double[SAMPLES], s_sin = new double[SAMPLES];
		static ReflectionTable() {
			for (int i = 0; i < SAMPLES; i++) (s_sin[i], s_cos[i]) = Math.SinCos(Math.PI * ((i * 0.6180339887498949 + 0.5) % 1));
		}

		// as in brdf.glsl: D and V carry the factor pi
		internal static double Ggx(double nh, double a2) { double d = (nh * a2 - nh) * nh + 1; return a2 / (d * d); }
		internal static double Smith(double nl, double nv, double a2) =>
			0.5 / Math.Max(nl * Math.Sqrt(nv * nv * (1 - a2) + a2) + nv * Math.Sqrt(nl * nl * (1 - a2) + a2), 1e-5);
		internal static double Charlie(double nh, double a) => (2 + 1 / a) * Math.Pow(Math.Max(1 - nh * nh, 0.0078125), 0.5 / a) * 0.5;
		internal static double SheenV(double nl, double nv) => 1 / (4 * Math.Max(nl + nv - nl * nv, 1e-4));
	}
}
