using System;
using System.Buffers.Binary;

namespace OpenTaiko {
	// 24-byte vertex: positions (8 bytes each), then attributes (16 bytes each)
	internal static class VertexPack {
		internal const int Bytes = 24, PosBytes = 8, AttrBytes = 16;
		private const int SIDE = 32767, TURN = 32768;

		// value = offset + number * Step
		internal readonly record struct Grid(float X, float Y, float Z, float Step);

		// first byte of a vertex in the attribute block
		internal static int AttrAt(int vertices, int vertex) => checked(vertices * PosBytes + vertex * AttrBytes);

		// smallest power of two that spans the extent in 65534 steps
		private static double StepOf(double extent) {
			double step = Math.ScaleB(1, Math.ILogB(extent / 65534));
			while (step * 65534 < extent) step *= 2;
			return step;
		}
		private static float Floor(double min, double step) => (float)(Math.Floor(min / step) * step);
		private static ushort Number(float v, float offset, double step) {
			double q = Math.Floor(((double)v - offset) / step + 0.5);
			return q >= 0 ? (ushort)Math.Min(q, 65535) : (ushort)0;   // not a number: 0
		}

		private static (double Min, double Max) Range(ReadOnlySpan<float> v, int first, int stride) {
			double min = double.MaxValue, max = double.MinValue;
			for (int i = first; i < v.Length; i += stride)
				if (float.IsFinite(v[i])) { min = Math.Min(min, v[i]); max = Math.Max(max, v[i]); }
			return min <= max ? (min, max) : (0, 0);
		}

		/// <summary>grid of a mesh from x, y, z triples; meshes with the same Step share their numbers.</summary>
		internal static Grid GridOf(ReadOnlySpan<float> pos) {
			var x = Range(pos, 0, 3); var y = Range(pos, 1, 3); var z = Range(pos, 2, 3);
			double extent = Math.Max(x.Max - x.Min, Math.Max(y.Max - y.Min, z.Max - z.Min));
			double step = extent > 0 ? Math.Max(StepOf(extent), Math.ScaleB(1, -64)) : Math.ScaleB(1, -16);
			return new(Floor(x.Min, step), Floor(y.Min, step), Floor(z.Min, step), (float)step);
		}

		/// <summary>grid of a part from u, v pairs. Wide (range over 8): two 16-bit numbers per value, Step is the fine one.
		/// wide = false keeps 16 bits for any range, for parts with a second uv set.</summary>
		internal static (float U, float V, float Step, bool Wide) UvGrid(ReadOnlySpan<float> uv, bool wide = true) {
			var u = Range(uv, 0, 2); var v = Range(uv, 1, 2);
			double extent = Math.Max(u.Max - u.Min, v.Max - v.Min), step = Math.ScaleB(1, -15);
			if (extent > 0) step = Math.Max(step, StepOf(extent));
			wide &= extent > 8;
			return (Floor(u.Min, step), Floor(v.Min, step), (float)(wide ? step / 65536 : step), wide);
		}

		/// <summary>low half: the uv slot, high half: the uv2 slot, 0 unless the grid is wide.</summary>
		internal static ulong Uv((float U, float V, float Step, bool Wide) grid, float u, float v) {
			if (!grid.Wide) return Number(u, grid.U, grid.Step) | (ulong)Number(v, grid.V, grid.Step) << 16;
			uint a = Fine(u, grid.U, grid.Step), b = Fine(v, grid.V, grid.Step);
			return a >> 16 | b & 0xffff0000 | (ulong)(a & 0xffff | b << 16) << 32;
		}
		private static uint Fine(float v, float offset, double step) {
			double q = Math.Floor(((double)v - offset) / step + 0.5);
			return q >= 0 ? (uint)Math.Min(q, uint.MaxValue) : 0;
		}
		internal static (float U, float V) Uv((float U, float V, float Step, bool Wide) grid, ulong packed) {
			uint a = (ushort)packed, b = (ushort)(packed >> 16);
			if (grid.Wide) { a = a << 16 | (ushort)(packed >> 32); b = b << 16 | (ushort)(packed >> 48); }
			return ((float)(grid.U + a * (double)grid.Step), (float)(grid.V + b * (double)grid.Step));
		}

		/// <summary>octahedral normal, two shorts, x low. Zero length gives (0, 1, 0).</summary>
		internal static uint Normal(float x, float y, float z) {
			double l = Math.Abs((double)x) + Math.Abs((double)y) + Math.Abs((double)z);
			if (!(l > 0 && double.IsFinite(l))) { x = 0; y = 1; z = 0; l = 1; }
			double a = x / l, b = y / l;
			if (z < 0) (a, b) = ((1 - Math.Abs(b)) * (a >= 0 ? 1 : -1), (1 - Math.Abs(a)) * (b >= 0 ? 1 : -1));
			int p = (int)Math.Floor(a * SIDE + 0.5), q = (int)Math.Floor(b * SIDE + 0.5);
			return (ushort)p | (uint)(ushort)q << 16;
		}
		internal static (float X, float Y, float Z) Normal(uint packed) {
			var (x, y, z, _) = Unpack(packed);
			return ((float)x, (float)y, (float)z);
		}
		// signs come from the whole numbers, as in the shader
		private static (double X, double Y, double Z, double Side) Unpack(uint packed) {
			int p = (short)packed, q = (short)(packed >> 16), r = SIDE - Math.Abs(p) - Math.Abs(q);
			double x = p, y = q, z = r;
			if (r < 0) { x = (SIDE - Math.Abs(q)) * (p >= 0 ? 1 : -1); y = (SIDE - Math.Abs(p)) * (q >= 0 ? 1 : -1); }
			double l = Math.Sqrt(x * x + y * y + z * z);
			return (x / l, y / l, z / l, r < 0 ? -1 : 1);
		}

		// two directions across the unpacked normal
		private static void Basis(uint normal, Span<double> t) {
			var (x, y, z, s) = Unpack(normal);
			double k = -1 / (s + z), m = x * y * k;
			t[0] = 1 + s * x * x * k; t[1] = s * m; t[2] = -s * x;
			t[3] = m; t[4] = s + y * y * k; t[5] = -y;
		}

		/// <summary>bits 0-14 angle around the packed normal, bit 15 set for hand -1.</summary>
		internal static ushort Tangent(uint normal, float x, float y, float z, float hand) {
			Span<double> t = stackalloc double[6];
			Basis(normal, t);
			double angle = Math.Atan2(x * t[3] + y * t[4] + z * t[5], x * t[0] + y * t[1] + z * t[2]);
			int a = double.IsFinite(angle) ? (int)Math.Floor(angle * (TURN / Math.Tau) + 0.5) & TURN - 1 : 0;
			return (ushort)(hand < 0 ? a | TURN : a);
		}
		internal static (float X, float Y, float Z, float Hand) Tangent(uint normal, ushort packed) {
			Span<double> t = stackalloc double[6];
			Basis(normal, t);
			var (s, c) = Math.SinCos((packed & TURN - 1) * (Math.Tau / TURN));
			return ((float)(t[0] * c + t[3] * s), (float)(t[1] * c + t[4] * s), (float)(t[2] * c + t[5] * s), packed >= TURN ? -1 : 1);
		}

		internal static void WritePosition(Span<byte> at, in Grid grid, float x, float y, float z, ushort tangent) {
			BinaryPrimitives.WriteUInt16LittleEndian(at, Number(x, grid.X, grid.Step));
			BinaryPrimitives.WriteUInt16LittleEndian(at[2..], Number(y, grid.Y, grid.Step));
			BinaryPrimitives.WriteUInt16LittleEndian(at[4..], Number(z, grid.Z, grid.Step));
			BinaryPrimitives.WriteUInt16LittleEndian(at[6..], tangent);
		}
		internal static (float X, float Y, float Z) ReadPosition(ReadOnlySpan<byte> at, in Grid grid) => (
			(float)(grid.X + BinaryPrimitives.ReadUInt16LittleEndian(at) * (double)grid.Step),
			(float)(grid.Y + BinaryPrimitives.ReadUInt16LittleEndian(at[2..]) * (double)grid.Step),
			(float)(grid.Z + BinaryPrimitives.ReadUInt16LittleEndian(at[4..]) * (double)grid.Step));

		/// <summary>uvs: Uv(uv) or, not wide, Uv(uv) | Uv(uv2) &lt;&lt; 32. rgba: red in the low byte.</summary>
		internal static void WriteAttributes(Span<byte> at, ulong uvs, uint normal, uint rgba) {
			BinaryPrimitives.WriteUInt64LittleEndian(at, uvs);
			BinaryPrimitives.WriteUInt32LittleEndian(at[8..], normal);
			BinaryPrimitives.WriteUInt32LittleEndian(at[12..], rgba);
		}
	}
}
