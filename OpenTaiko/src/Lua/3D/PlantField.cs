using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;

namespace OpenTaiko {
	// one plant on the card: place, size, turn, square root of the linear colour, rank in its block
	[StructLayout(LayoutKind.Sequential, Pack = 1)]
	internal struct Plant {
		internal const int Bytes = 28;
		internal float X, Y, Z, Size;
		internal short Qx, Qy, Qz, Qw;
		internal byte R, G, B, Rank;
	}

	// plants drawn or left out together, the box holds their roots
	internal struct PlantBlock {
		internal int First, Count;
		internal double X, Y, Z, Hx, Hy, Hz, Size;

		/// <summary>Distance of a point to the nearest and the farthest place a plant can stand.</summary>
		internal readonly (double Near, double Far) Distance(double x, double y, double z) {
			double dx = Math.Abs(x - X), dy = Math.Abs(y - Y), dz = Math.Abs(z - Z);
			double ax = Math.Max(dx - Hx, 0), ay = Math.Max(dy - Hy, 0), az = Math.Max(dz - Hz, 0);
			dx += Hx; dy += Hy; dz += Hz;
			return (Math.Sqrt(ax * ax + ay * ay + az * az), Math.Sqrt(dx * dx + dy * dy + dz * dz));
		}
		/// <summary>Plants that still show from a distance on. thin: share of them that ends before the last one.</summary>
		internal readonly int Shown(double distance, double end, double thin) {
			if (distance >= end) return 0;
			if (thin <= 0) return Count;
			double most = (1 - distance / end) / thin;   // the highest rank
			return most >= 1 ? Count : Math.Min(Count, (int)(most * Count) + 2);
		}
	}

	// how the plants stand
	internal sealed class PlantRules {
		internal const int MOST = 1000000;
		internal double X0, Z0, X1, Z1, Y, Density;
		internal ulong Seed = 1;
		internal LuaHeightfield? Map; internal double MapX, MapZ, Cell = 1, High = 1;
		internal LuaHeightfield? Mask; internal LuaSplatmap? Splat; internal int SplatLayer;
		internal double[] Slope = { 0, 90 }, Altitude = { -1e9, 1e9 }, Scale = { 1, 1 }, Turn = { 0, 360 };
		internal double Align, Lean;
		internal double[] TintA = { 1, 1, 1 }, TintB = { 1, 1, 1 };

		internal double HeightAt(double x, double z) => Map == null ? Y : Y + Map.Sample((x - MapX) / Cell, (z - MapZ) / Cell) * High;
		private double Chance(double x, double z) {
			double u = (x - X0) / (X1 - X0), v = (z - Z0) / (Z1 - Z0);
			if (Splat != null) return Splat.Weight(SplatLayer, u * (Splat.W() - 1), v * (Splat.H() - 1));
			return Mask == null ? 1 : Mask.Sample(u * (Mask.W() - 1), v * (Mask.H() - 1));
		}

		internal static ulong Stir(ulong h) {
			h += 0x9E3779B97F4A7C15UL;
			h = (h ^ h >> 30) * 0xBF58476D1CE4E5B9UL; h = (h ^ h >> 27) * 0x94D049BB133111EBUL;
			return h ^ h >> 31;
		}
		private static double Unit(ulong h, uint use) => (Stir(h + use * 0x632BE59BD9B4E019UL) >> 11) * (1.0 / (1UL << 53));
		private static double Between(double[] range, double k) => range[0] + (range[1] - range[0]) * k;

		/// <summary>One plant per cell of a grid, anywhere in it.</summary>
		internal PlantField Area() {
			double w = X1 - X0, d = Z1 - Z0, cell = 1 / Math.Sqrt(Density);
			double nx = Math.Max(1, Math.Round(w / cell)), nz = Math.Max(1, Math.Round(d / cell));
			if (nx * nz > MOST) throw new MaterialError("density", $"{nx * nz:0} plants, at most {MOST} in one scatter");
			var plants = new List<Plant>();
			for (int iz = 0; iz < (int)nz; iz++) for (int ix = 0; ix < (int)nx; ix++) {
				ulong h = Stir(Seed ^ Stir((ulong)iz << 32 | (uint)ix));
				double x = X0 + (ix + Unit(h, 0)) * w / nx, z = Z0 + (iz + Unit(h, 1)) * d / nz;
				double chance = Chance(x, z);
				if (chance <= 0 || Unit(h, 2) >= chance) continue;
				if (Stand(h, x, null, z, double.NaN, double.NaN) is { } plant) plants.Add(plant);
			}
			return new PlantField(plants);
		}
		/// <summary>Rows of 5: place, turn, size. The last two may be NaN.</summary>
		internal PlantField Points(float[] rows) {
			if (rows.Length / 5 > MOST) throw new MaterialError("points", $"{rows.Length / 5} plants, at most {MOST} in one scatter");
			var plants = new List<Plant>(rows.Length / 5);
			for (int i = 0; i + 4 < rows.Length; i += 5) {
				if (!float.IsFinite(rows[i]) || !float.IsFinite(rows[i + 1]) || !float.IsFinite(rows[i + 2])) throw new MaterialError("points", $"point {i / 5 + 1} is not a place");
				if (Stand(Stir(Seed ^ Stir((ulong)i)), rows[i], rows[i + 1], rows[i + 2], rows[i + 3], rows[i + 4]) is { } plant) plants.Add(plant);
			}
			return new PlantField(plants);
		}

		private Plant? Stand(ulong h, double x, double? height, double z, double turn, double size) {
			double y = height ?? HeightAt(x, z), nx = 0, ny = 1, nz = 0;
			if (height == null && (y < Altitude[0] || y > Altitude[1])) return null;
			if (Map != null && (Align > 0 || height == null)) {
				double e = Cell * 0.5;
				nx = (HeightAt(x - e, z) - HeightAt(x + e, z)) / Cell; nz = (HeightAt(x, z - e) - HeightAt(x, z + e)) / Cell;
				double l = Math.Sqrt(nx * nx + nz * nz + 1);
				nx /= l; ny = 1 / l; nz /= l;
				double slope = Math.Acos(Math.Min(ny, 1)) * 180 / Math.PI;
				if (height == null && (slope < Slope[0] || slope > Slope[1])) return null;
			}
			if (!double.IsFinite(turn)) turn = Between(Turn, Unit(h, 3));
			if (!double.IsFinite(size)) size = Between(Scale, Unit(h, 4));
			var q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)(turn * Math.PI / 180));
			if (Lean > 0) {
				var (s, c) = Math.SinCos(Unit(h, 5) * Math.Tau);
				q = Quaternion.Concatenate(q, Quaternion.CreateFromAxisAngle(new Vector3((float)c, 0, (float)s), (float)(Unit(h, 6) * Lean * Math.PI / 180)));
			}
			double flat = Math.Sqrt(nx * nx + nz * nz);
			if (Align > 0 && flat > 1e-6)
				q = Quaternion.Concatenate(q, Quaternion.CreateFromAxisAngle(new Vector3((float)(nz / flat), 0, (float)(-nx / flat)), (float)(Math.Acos(Math.Min(ny, 1)) * Align)));
			double tint = Unit(h, 7);
			byte Colour(int i) => (byte)Math.Clamp(Math.Sqrt(MaterialKeys.Linear(TintA[i] + (TintB[i] - TintA[i]) * tint)) * 255 + 0.5, 0, 255);
			static short Short(float v) => (short)Math.Clamp(MathF.Round(v * 32767), -32767, 32767);
			return new Plant {
				X = (float)x, Y = (float)y, Z = (float)z, Size = (float)Math.Max(size, 0), Qx = Short(q.X), Qy = Short(q.Y), Qz = Short(q.Z), Qw = Short(q.W),
				R = Colour(0), G = Colour(1), B = Colour(2),
			};
		}
	}

	// plants in square blocks, neighbours close to each other
	internal sealed class PlantField {
		internal static readonly PlantField Empty = new(new List<Plant>());
		private const int BLOCK = 192;       // plants, about
		internal readonly Plant[] Plants;
		internal readonly PlantBlock[] Blocks;
		internal readonly double Largest;

		internal PlantField(List<Plant> plants) {
			int n = plants.Count;
			Plants = new Plant[n];
			if (n == 0) { Blocks = Array.Empty<PlantBlock>(); return; }
			double x0 = double.MaxValue, z0 = double.MaxValue, x1 = double.MinValue, z1 = double.MinValue;
			foreach (ref readonly var p in CollectionsMarshal.AsSpan(plants)) { x0 = Math.Min(x0, p.X); x1 = Math.Max(x1, p.X); z0 = Math.Min(z0, p.Z); z1 = Math.Max(z1, p.Z); }
			double wide = Math.Max(x1 - x0, z1 - z0), room = Math.Max(x1 - x0, wide * 1e-3) * Math.Max(z1 - z0, wide * 1e-3);
			double side = Math.Max(Math.Sqrt(room * BLOCK / n), wide / 32768) + 1e-6;
			var keys = new ulong[n]; var order = new int[n];
			for (int i = 0; i < n; i++) {
				var p = plants[i];
				keys[i] = Weave((uint)((p.X - x0) / side), (uint)((p.Z - z0) / side)) << 32 | (uint)PlantRules.Stir((ulong)i);   // mixed within a block
				order[i] = i;
			}
			Array.Sort(keys, order);
			var blocks = new List<PlantBlock>();
			for (int from = 0, to; from < n; from = to) {
				for (to = from + 1; to < n && keys[to] >> 32 == keys[from] >> 32; to++) { }
				double ax = double.MaxValue, ay = double.MaxValue, az = double.MaxValue, bx = double.MinValue, by = double.MinValue, bz = double.MinValue, size = 0;
				for (int i = from; i < to; i++) {
					var p = plants[order[i]];
					p.Rank = (byte)((i - from + 0.5) / (to - from) * 255);
					Plants[i] = p;
					ax = Math.Min(ax, p.X); ay = Math.Min(ay, p.Y); az = Math.Min(az, p.Z); bx = Math.Max(bx, p.X); by = Math.Max(by, p.Y); bz = Math.Max(bz, p.Z);
					size = Math.Max(size, p.Size);
				}
				blocks.Add(new PlantBlock { First = from, Count = to - from, X = (ax + bx) / 2, Y = (ay + by) / 2, Z = (az + bz) / 2, Hx = (bx - ax) / 2, Hy = (by - ay) / 2, Hz = (bz - az) / 2, Size = size });
				Largest = Math.Max(Largest, size);
			}
			Blocks = blocks.ToArray();
		}
		// neighbours in both directions get close numbers
		private static ulong Weave(uint x, uint z) {
			static ulong Spread(uint v) {
				v &= 0xFFFF;
				v = (v | v << 8) & 0x00FF00FF; v = (v | v << 4) & 0x0F0F0F0F; v = (v | v << 2) & 0x33333333; v = (v | v << 1) & 0x55555555;
				return v;
			}
			return Spread(x) | Spread(z) << 1;
		}
	}
}
