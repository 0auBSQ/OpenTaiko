using System;

namespace OpenTaiko {
	// blocks of the view, each with the lamps and decals that reach it
	internal sealed class LightBlocks {
		internal const int MOST = 1 << 19;          // entries of all lists
		private const double NEAREST = 1 / 128.0;   // first border, as a share of the last

		internal struct View {
			public double Ex, Ey, Ez, Rx, Ry, Rz, Ux, Uy, Uz, Fx, Fy, Fz;
			public double Sx, Sy;               // clip units per unit at depth 1
			public double Near, Far;
			public bool Ortho;
		}

		internal readonly int X, Y, Z;
		internal double Scale, Offset;          // block = depth * Scale + Offset; of log2(depth) in perspective
		internal readonly float[] Heads;        // per block: first entry, lamps, decals, 0
		internal float[] List = new float[1024];
		internal int Count, Used, Lost;

		private enum Shape : byte { Ball, Cone, Front, Box }
		private struct Item {
			internal Shape Shape; internal bool Decal; internal int Id;
			internal double X, Y, Z, R;         // place in the view, reach
			internal double Dx, Dy, Dz, Cos, Sin;
			internal double[]? Box;             // three unit axes, half sizes
		}
		private View _v;
		private Item[] _items = new Item[64];
		private int _n, _pairs;
		private int[] _blockOf = new int[1024], _idOf = new int[1024];
		private readonly int[] _next;
		private readonly double[] _z, _left, _right, _low, _high;

		internal LightBlocks(int x, int y, int z) {
			X = x; Y = y; Z = z;
			Heads = new float[4 * x * y * z]; _next = new int[x * y * z];
			_z = new double[2 * z]; _left = new double[x * z]; _right = new double[x * z]; _low = new double[y * z]; _high = new double[y * z];
		}

		internal void Begin(in View view) { _v = view; _n = 0; }

		// ── what goes in: lamps first, then decals, ids rising ──
		private ref Item Add(Shape shape, int id, double x, double y, double z, double r, bool decal = false) {
			if (_n == _items.Length) Array.Resize(ref _items, 2 * _n);
			ref var i = ref _items[_n++];
			x -= _v.Ex; y -= _v.Ey; z -= _v.Ez;
			i.Shape = shape; i.Id = id; i.R = r; i.Decal = decal;
			i.X = x * _v.Rx + y * _v.Ry + z * _v.Rz; i.Y = x * _v.Ux + y * _v.Uy + z * _v.Uz; i.Z = x * _v.Fx + y * _v.Fy + z * _v.Fz;
			return ref i;
		}
		private void Turn(ref Item i, double x, double y, double z) {
			i.Dx = x * _v.Rx + y * _v.Ry + z * _v.Rz; i.Dy = x * _v.Ux + y * _v.Uy + z * _v.Uz; i.Dz = x * _v.Fx + y * _v.Fy + z * _v.Fz;
		}
		internal void Ball(int id, double x, double y, double z, double r) => Add(Shape.Ball, id, x, y, z, r);
		internal void Cone(int id, double x, double y, double z, double r, double dx, double dy, double dz, double cos) {
			ref var i = ref Add(Shape.Cone, id, x, y, z, r);
			Turn(ref i, dx, dy, dz); i.Cos = cos; i.Sin = Math.Sqrt(Math.Max(1 - cos * cos, 0));
		}
		/// <summary>A ball, only the half in front of a plane through its centre.</summary>
		internal void Front(int id, double x, double y, double z, double r, double dx, double dy, double dz) => Turn(ref Add(Shape.Front, id, x, y, z, r), dx, dy, dz);
		/// <summary>axes: three unit axes in the world. h: half size along each.</summary>
		internal void Box(int id, double x, double y, double z, ReadOnlySpan<double> axes, double hx, double hy, double hz) {
			ref var i = ref Add(Shape.Box, id, x, y, z, Math.Sqrt(hx * hx + hy * hy + hz * hz), true);
			var box = i.Box ??= new double[12];
			for (int k = 0; k < 3; k++) {
				Turn(ref i, axes[k * 3], axes[k * 3 + 1], axes[k * 3 + 2]);
				box[k * 3] = i.Dx; box[k * 3 + 1] = i.Dy; box[k * 3 + 2] = i.Dz;
			}
			box[9] = hx; box[10] = hy; box[11] = hz;
		}

		// ── borders: depth fitted to what is there ──
		private void Fit() {
			double z0 = double.MaxValue, z1 = double.MinValue;
			for (int i = 0; i < _n; i++) { z0 = Math.Min(z0, _items[i].Z - _items[i].R); z1 = Math.Max(z1, _items[i].Z + _items[i].R); }
			z0 = Math.Max(z0, _v.Near); z1 = Math.Min(z1, _v.Far);
			if (_n == 0) z0 = _v.Near;
			if (!(z1 > z0 + 1e-3 * Math.Abs(z0) + 1e-4)) z1 = z0 + Math.Abs(z0) + 1;
			if (_v.Ortho) { Scale = Z / (z1 - z0); Offset = -z0 * Scale; }
			else { z0 = Math.Max(z0, z1 * NEAREST); Scale = Z / Math.Log2(z1 / z0); Offset = -Math.Log2(z0) * Scale; }
			for (int k = 0; k < Z; k++) {
				double Border(int b) => b == 0 ? Math.Min(_v.Near, z0) : _v.Ortho ? z0 + (z1 - z0) * b / Z : z0 * Math.Pow(z1 / z0, (double)b / Z);
				double a = Border(k), b = Border(k + 1), pad = 1e-3 * (b - a) + 1e-4 * Math.Abs(b);
				a -= pad; b += pad;
				if (!_v.Ortho) a = Math.Max(a, 0);
				_z[2 * k] = a; _z[2 * k + 1] = b;
				Sides(_left, _right, X, k, _v.Sx, a, b); Sides(_low, _high, Y, k, _v.Sy, a, b);
			}
		}
		private void Sides(double[] from, double[] to, int n, int k, double s, double a, double b) {
			for (int i = 0; i < n; i++) {
				double p = (-1 + 2.0 * i / n - (i == 0 ? .05 : 1e-4)) / s, q = (-1 + 2.0 * (i + 1) / n + (i == n - 1 ? .05 : 1e-4)) / s;
				if (p > q) (p, q) = (q, p);
				from[k * n + i] = _v.Ortho ? p : Math.Min(p * a, p * b);
				to[k * n + i] = _v.Ortho ? q : Math.Max(q * a, q * b);
			}
		}

		// ── lists ──
		internal void Build() {
			Fit();
			Array.Clear(Heads); _pairs = 0; Lost = 0; Used = 0;
			for (int i = 0; i < _n; i++) Spread(_items[i]);
			int at = 0;
			for (int b = 0; b < _next.Length; b++) {
				int n = (int)(Heads[b * 4 + 1] + Heads[b * 4 + 2]);
				Heads[b * 4] = _next[b] = at; at += n;
				if (n > 0) Used++;
			}
			Count = at;
			if (List.Length < at) List = new float[Math.Max(at, 2 * List.Length)];
			for (int i = 0; i < _pairs; i++) List[_next[_blockOf[i]]++] = _idOf[i];
		}

		private static double Gap(double x, double from, double to) => x < from ? from - x : x > to ? x - to : 0;
		private void Spread(in Item i) {
			double rr = i.R * i.R;
			for (int k = 0; k < Z; k++) {
				double za = _z[2 * k], zb = _z[2 * k + 1], gz = Gap(i.Z, za, zb);
				if (gz >= i.R) { if (za > i.Z) break; continue; }
				for (int y = 0; y < Y; y++) {
					double ya = _low[k * Y + y], yb = _high[k * Y + y], gy = Gap(i.Y, ya, yb), g = gz * gz + gy * gy;
					if (g >= rr) continue;
					for (int x = 0; x < X; x++) {
						double xa = _left[k * X + x], xb = _right[k * X + x], gx = Gap(i.X, xa, xb);
						if (g + gx * gx >= rr) continue;
						if (i.Shape != Shape.Ball && !Reaches(i, (xa + xb) / 2 - i.X, (ya + yb) / 2 - i.Y, (za + zb) / 2 - i.Z, (xb - xa) / 2, (yb - ya) / 2, (zb - za) / 2)) continue;
						if (_pairs == MOST) { Lost++; continue; }
						if (_pairs == _blockOf.Length) { Array.Resize(ref _blockOf, 2 * _pairs); Array.Resize(ref _idOf, 2 * _pairs); }
						int block = (k * Y + y) * X + x;
						_blockOf[_pairs] = block; _idOf[_pairs++] = i.Id;
						Heads[block * 4 + (i.Decal ? 2 : 1)]++;
					}
				}
			}
		}
		// c: centre of the block seen from the item, h: half size
		private static bool Reaches(in Item i, double cx, double cy, double cz, double hx, double hy, double hz) {
			if (i.Shape == Shape.Box) {
				var box = i.Box!;
				for (int k = 0; k < 3; k++) {
					double ax = box[k * 3], ay = box[k * 3 + 1], az = box[k * 3 + 2];
					if (Math.Abs(cx * ax + cy * ay + cz * az) > box[9 + k] + Math.Abs(ax) * hx + Math.Abs(ay) * hy + Math.Abs(az) * hz) return false;
				}
				return true;
			}
			double along = cx * i.Dx + cy * i.Dy + cz * i.Dz;
			if (i.Shape == Shape.Front) return along + Math.Abs(i.Dx) * hx + Math.Abs(i.Dy) * hy + Math.Abs(i.Dz) * hz > 0;
			// ball around the block against the cone
			double r = Math.Sqrt(hx * hx + hy * hy + hz * hz), aside = Math.Sqrt(Math.Max(cx * cx + cy * cy + cz * cz - along * along, 0));
			return i.Cos * aside - i.Sin * along <= r && along >= -r;
		}

		/// <summary>The block of a point, as clusters.glsl finds it. -1 outside of the picture.</summary>
		internal int At(double x, double y, double z) {
			x -= _v.Ex; y -= _v.Ey; z -= _v.Ez;
			double vx = x * _v.Rx + y * _v.Ry + z * _v.Rz, vy = x * _v.Ux + y * _v.Uy + z * _v.Uz, vz = x * _v.Fx + y * _v.Fy + z * _v.Fz, w = _v.Ortho ? 1 : vz;
			if (vz < _v.Near || vz > _v.Far) return -1;
			double px = vx * _v.Sx / w * .5 + .5, py = vy * _v.Sy / w * .5 + .5;
			if (px < 0 || px > 1 || py < 0 || py > 1) return -1;
			static int Block(double v, int n) => (int)Math.Clamp(Math.Floor(v), 0, n - 1);
			return (Block((_v.Ortho ? vz : Math.Log2(Math.Max(vz, 1e-4))) * Scale + Offset, Z) * Y + Block(py * Y, Y)) * X + Block(px * X, X);
		}
	}
}
