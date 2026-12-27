using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace OpenTaiko {
	// environment light of the path tracers: the picture and a table to pick directions by their light
	internal sealed class RtEnvironment {
		internal const int CellsX = 128, CellsY = 64;
		private const int MostWidth = 1024;
		private const float Brightest = 64;   // of a texel

		/// <summary>Off: the sky of SetSky.</summary>
		internal bool On;
		internal int Width, Height;
		internal float[] Pixels = Array.Empty<float>();   // linear rgba, top row first
		/// <summary>CellsX x (CellsY + 1) x 4: end and start of the cell's part of its row, density per solid angle, 0.
		/// The last row holds the same for the rows.</summary>
		internal readonly float[] Cells = new float[CellsX * (CellsY + 1) * 4];
		internal double Strength, Diffuse, Cos = 1, Sin;
		/// <summary>Grows with every new picture.</summary>
		internal int Rev;

		private EnvSource? _source;
		private (TexEntry?, int) _stamp;
		private bool _told;

		internal void Update(Lua3DScene s) {
			var e = s._environment;
			On = e != null && e.Strength > 0 && e.Source.From is EnvFrom.Image or EnvFrom.Gradient;
			if (e == null || e.Strength <= 0) return;
			if (!On) {
				if (!_told) { _told = true; Trace.TraceInformation("path tracer: SetEnvironment from 'sky' and 'scene' shows the sky of SetSky"); }
				return;
			}
			Strength = e.Strength; Diffuse = e.Diffuse;
			(Sin, Cos) = Math.SinCos(e.Rotation * Math.PI / 180);
			TexEntry? tex = null;
			if (e.Source.From == EnvFrom.Image && !s._tex.TryGetValue(e.Source.Texture, out tex)) { On = false; _source = null; return; }
			var stamp = (tex, tex?.Rev ?? 0);
			if (_source == e.Source && _stamp == stamp) return;
			_source = e.Source; _stamp = stamp;
			if (tex != null) {
				bool read = tex.Pix == null, made = Image(tex);
				if (read && tex.OnDemand && !s.NeedsPixels) tex.EvictPixels();
				if (!made) { On = false; _source = null; return; }
			}
			else Gradient(e.Source);
			Weigh();
			Rev++;
		}

		private bool Image(TexEntry t) {
			int w = t.W, h = t.H, step = 1;
			if (w <= 0 || h <= 0) return false;
			while (w / step > MostWidth || h / step > MostWidth / 2) step *= 2;
			ushort[]? half = t.Fmt == 2 ? t.Half ?? t.ReadHalf?.Invoke() : null;
			if (half == null && !t.ReadPix()) return false;
			int[]? pix = half == null ? t.Pix : null;
			if ((half?.Length ?? 0) < w * h * 4 && (pix?.Length ?? 0) < w * h) return false;
			var curve = new float[256];
			for (int i = 0; i < 256; i++) curve[i] = (float)(t.Data ? i / 255.0 : LightConvert.ToLinear(i / 255.0));
			int W = Math.Max(w / step, 1), H = Math.Max(h / step, 1);
			var to = new float[W * H * 4];
			Parallel.For(0, H, y => {
				for (int x = 0; x < W; x++) {
					float r = 0, g = 0, b = 0;
					for (int j = 0; j < step; j++) for (int i = 0; i < step; i++) {
						int at = Math.Min(y * step + j, h - 1) * w + Math.Min(x * step + i, w - 1);
						if (half != null) {
							r += Limit((float)BitConverter.UInt16BitsToHalf(half[at * 4])); g += Limit((float)BitConverter.UInt16BitsToHalf(half[at * 4 + 1])); b += Limit((float)BitConverter.UInt16BitsToHalf(half[at * 4 + 2]));
						} else { int p = pix![at]; r += curve[p >> 16 & 255]; g += curve[p >> 8 & 255]; b += curve[p & 255]; }
					}
					float k = 1f / (step * step); int q = (y * W + x) * 4;
					to[q] = r * k; to[q + 1] = g * k; to[q + 2] = b * k; to[q + 3] = 1;
				}
			});
			Width = W; Height = H; Pixels = to;
			return true;
		}
		private static float Limit(float v) => v > 0 ? Math.Min(v, Brightest) : 0;   // NaN: 0

		private void Gradient(EnvSource s) {
			Width = 4; Height = 256; Pixels = new float[Width * Height * 4];
			for (int y = 0; y < Height; y++) {
				double up = Math.Cos((y + 0.5) / Height * Math.PI);
				var end = up > 0 ? s.Top : s.Bottom;
				for (int c = 0; c < 4; c++) {
					double from = c == 3 ? 1 : LightConvert.ToLinear(s.Horizon[c]), to = c == 3 ? 1 : LightConvert.ToLinear(end[c]);
					for (int x = 0; x < Width; x++) Pixels[(y * Width + x) * 4 + c] = c == 3 ? 1 : Limit((float)(from + (to - from) * Math.Abs(up)));
				}
			}
		}

		// light per cell from its corners and places between, as the filtered picture shows it
		private void Weigh() {
			const int n = 4;
			var row = new double[CellsY]; double all = 0;
			var light = new double[CellsX * CellsY];
			Parallel.For(0, CellsY, y => {
				double sum = 0, angle = Angle(y);
				for (int x = 0; x < CellsX; x++) {
					double v = 0;
					for (int j = 0; j <= n; j++) for (int i = 0; i <= n; i++) {
						var (r, g, b) = Texel((x + i / (double)n) / CellsX, (y + j / (double)n) / CellsY);
						v += r + g + b;
					}
					sum += light[y * CellsX + x] = v * angle;
				}
				row[y] = sum;
			});
			foreach (double v in row) all += v;
			// a dark picture: every direction alike
			if (!(all > 0)) { all = 0; for (int y = 0; y < CellsY; y++) { row[y] = CellsX * Angle(y); all += row[y]; for (int x = 0; x < CellsX; x++) light[y * CellsX + x] = Angle(y); } }
			double down = 0;
			Array.Clear(Cells);
			for (int y = 0; y < CellsY; y++) {
				double from = 0;
				for (int x = 0; x < CellsX; x++) {
					double v = light[y * CellsX + x], to = from + (row[y] > 0 ? v / row[y] : 1.0 / CellsX);
					Put(y, x, from, x == CellsX - 1 ? 1 : to, v / (all * Angle(y))); from = to;
				}
				double end = down + row[y] / all;
				Put(CellsY, y, down, y == CellsY - 1 ? 1 : end, 0); down = end;
			}
			void Put(int y, int x, double from, double to, double density) { int at = (y * CellsX + x) * 4; Cells[at] = (float)to; Cells[at + 1] = (float)from; Cells[at + 2] = (float)density; }
		}
		// solid angle of a cell of row y
		internal static double Angle(int y) => 2 * Math.PI / CellsX * (Math.Cos(y * Math.PI / CellsY) - Math.Cos((y + 1) * Math.PI / CellsY));

		// ── for the CPU tracer, as in the kernel ──
		// filtered, u repeats
		private (double R, double G, double B) Texel(double u, double v) {
			double x = u * Width - 0.5, y = v * Height - 0.5; int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
			double fx = x - x0, fy = y - y0, r = 0, g = 0, b = 0;
			for (int j = 0; j < 2; j++) for (int i = 0; i < 2; i++) {
				int at = (Math.Clamp(y0 + j, 0, Height - 1) * Width + ((x0 + i) % Width + Width) % Width) * 4;
				double k = (i == 0 ? 1 - fx : fx) * (j == 0 ? 1 - fy : fy);
				r += k * Pixels[at]; g += k * Pixels[at + 1]; b += k * Pixels[at + 2];
			}
			return (r, g, b);
		}
		/// <summary>Light from a direction, and the density Pick gives it.</summary>
		internal (double R, double G, double B) At(double x, double y, double z, out double density) {
			double ex = Cos * x - Sin * z, ez = Sin * x + Cos * z;
			if (Math.Abs(ex) + Math.Abs(ez) < 1e-6) ex = 1;
			double u = Math.Atan2(ez, ex) / (2 * Math.PI) + 0.5, v = Math.Acos(Math.Clamp(y, -1, 1)) / Math.PI;
			density = Cells[(Math.Min((int)(v * CellsY), CellsY - 1) * CellsX + Math.Min((int)(u * CellsX), CellsX - 1)) * 4 + 2];
			var (r, g, b) = Texel(u, v);
			return (r * Strength, g * Strength, b * Strength);
		}
		/// <summary>A direction by two numbers of 0..1.</summary>
		internal (double X, double Y, double Z) Pick(double u, double v) {
			int y = Find(CellsY, CellsY, ref v), x = Find(y, CellsX, ref u);
			double c0 = Math.Cos(y * Math.PI / CellsY), c1 = Math.Cos((y + 1) * Math.PI / CellsY), c = c0 + (c1 - c0) * v;
			double a = ((x + u) * 2 / CellsX - 1) * Math.PI, s = Math.Sqrt(Math.Max(1 - c * c, 0)), ex = s * Math.Cos(a), ez = s * Math.Sin(a);
			return (Cos * ex + Sin * ez, c, Cos * ez - Sin * ex);
		}
		private int Find(int y, int n, ref double u) {
			int lo = 0, hi = n - 1;
			while (lo < hi) { int m = (lo + hi) >> 1; if (u < Cells[(y * CellsX + m) * 4]) hi = m; else lo = m + 1; }
			int at = (y * CellsX + lo) * 4;
			u = Math.Clamp((u - Cells[at + 1]) / Math.Max(Cells[at] - Cells[at + 1], 1e-9), 0, 1);
			return lo;
		}
	}
}
