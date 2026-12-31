using System;

namespace OpDk {
	/// <summary>4D vector for Lua stages. Methods return new vectors (immutable style).</summary>
	public class Vec4 {
		public double X;
		public double Y;
		public double Z;
		public double W;

		public Vec4() { X = 0; Y = 0; Z = 0; W = 0; }
		public Vec4(double x, double y, double z, double w) { X = x; Y = y; Z = z; W = w; }

		public Vec4 Add(Vec4 o) => new(X + o.X, Y + o.Y, Z + o.Z, W + o.W);
		public Vec4 Sub(Vec4 o) => new(X - o.X, Y - o.Y, Z - o.Z, W - o.W);
		public Vec4 Mul(Vec4 o) => new(X * o.X, Y * o.Y, Z * o.Z, W * o.W);
		public Vec4 Scale(double s) => new(X * s, Y * s, Z * s, W * s);
		public Vec4 Negate() => new(-X, -Y, -Z, -W);

		public double Dot(Vec4 o) => X * o.X + Y * o.Y + Z * o.Z + W * o.W;
		public double Length() => Math.Sqrt(X * X + Y * Y + Z * Z + W * W);
		public double LengthSq() => X * X + Y * Y + Z * Z + W * W;
		public double Distance(Vec4 o) {
			double dx = X - o.X, dy = Y - o.Y, dz = Z - o.Z, dw = W - o.W;
			return Math.Sqrt(dx * dx + dy * dy + dz * dz + dw * dw);
		}

		public Vec4 Normalized() {
			double l = Math.Sqrt(X * X + Y * Y + Z * Z + W * W);
			return l < 1e-12 ? new(0, 0, 0, 0) : new(X / l, Y / l, Z / l, W / l);
		}
		public Vec4 Lerp(Vec4 o, double t)
			=> new(X + (o.X - X) * t, Y + (o.Y - Y) * t, Z + (o.Z - Z) * t, W + (o.W - W) * t);

		public Vec4 Clone() => new(X, Y, Z, W);
		public void Set(double x, double y, double z, double w) { X = x; Y = y; Z = z; W = w; }
		public (double, double, double, double) Unpack() => (X, Y, Z, W);
		public override string ToString() => $"({X}, {Y}, {Z}, {W})";
	}

	public class Vec4s {
		public Vec4 CreateVector4(double x, double y, double z, double w) => new(x, y, z, w);
		public Vec4 Zero() => new(0, 0, 0, 0);
		public Vec4 One() => new(1, 1, 1, 1);
	}
}
