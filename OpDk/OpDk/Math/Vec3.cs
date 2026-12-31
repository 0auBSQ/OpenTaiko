using System;

namespace OpDk {
	/// <summary>3D vector for Lua stages. Methods return new vectors (immutable style).</summary>
	public class Vec3 {
		public double X;
		public double Y;
		public double Z;

		public Vec3() { X = 0; Y = 0; Z = 0; }
		public Vec3(double x, double y, double z) { X = x; Y = y; Z = z; }

		public Vec3 Add(Vec3 o) => new(X + o.X, Y + o.Y, Z + o.Z);
		public Vec3 Sub(Vec3 o) => new(X - o.X, Y - o.Y, Z - o.Z);
		public Vec3 Mul(Vec3 o) => new(X * o.X, Y * o.Y, Z * o.Z);
		public Vec3 Scale(double s) => new(X * s, Y * s, Z * s);
		public Vec3 Negate() => new(-X, -Y, -Z);

		public double Dot(Vec3 o) => X * o.X + Y * o.Y + Z * o.Z;
		public Vec3 Cross(Vec3 o) => new(
			Y * o.Z - Z * o.Y,
			Z * o.X - X * o.Z,
			X * o.Y - Y * o.X);
		public double Length() => Math.Sqrt(X * X + Y * Y + Z * Z);
		public double LengthSq() => X * X + Y * Y + Z * Z;
		public double Distance(Vec3 o) {
			double dx = X - o.X, dy = Y - o.Y, dz = Z - o.Z;
			return Math.Sqrt(dx * dx + dy * dy + dz * dz);
		}

		public Vec3 Normalized() {
			double l = Math.Sqrt(X * X + Y * Y + Z * Z);
			return l < 1e-12 ? new(0, 0, 0) : new(X / l, Y / l, Z / l);
		}
		public Vec3 Lerp(Vec3 o, double t) => new(X + (o.X - X) * t, Y + (o.Y - Y) * t, Z + (o.Z - Z) * t);
		public Vec3 Reflect(Vec3 n) {
			double d = 2.0 * (X * n.X + Y * n.Y + Z * n.Z);
			return new(X - d * n.X, Y - d * n.Y, Z - d * n.Z);
		}

		public Vec3 Clone() => new(X, Y, Z);
		public void Set(double x, double y, double z) { X = x; Y = y; Z = z; }
		public (double, double, double) Unpack() => (X, Y, Z);           // local x,y,z = v:Unpack()
		public override string ToString() => $"({X}, {Y}, {Z})";
	}

	public class Vec3s {
		public Vec3 CreateVector3(double x, double y, double z) => new(x, y, z);
		public Vec3 Zero() => new(0, 0, 0);
		public Vec3 One() => new(1, 1, 1);
	}
}
