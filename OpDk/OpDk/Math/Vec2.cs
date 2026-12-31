using System;

namespace OpDk {
	/// <summary>2D vector for Lua stages. Methods return new vectors (immutable style).</summary>
	public class Vec2 {
		public double X;
		public double Y;

		public Vec2() { X = 0; Y = 0; }
		public Vec2(double x, double y) { X = x; Y = y; }

		public Vec2 Add(Vec2 o) => new(X + o.X, Y + o.Y);
		public Vec2 Sub(Vec2 o) => new(X - o.X, Y - o.Y);
		public Vec2 Mul(Vec2 o) => new(X * o.X, Y * o.Y);   // component-wise
		public Vec2 Scale(double s) => new(X * s, Y * s);
		public Vec2 Negate() => new(-X, -Y);

		public double Dot(Vec2 o) => X * o.X + Y * o.Y;
		public double Cross(Vec2 o) => X * o.Y - Y * o.X;          // scalar (z component)
		public double Length() => Math.Sqrt(X * X + Y * Y);
		public double LengthSq() => X * X + Y * Y;
		public double Distance(Vec2 o) { double dx = X - o.X, dy = Y - o.Y; return Math.Sqrt(dx * dx + dy * dy); }

		public Vec2 Normalized() {
			double l = Math.Sqrt(X * X + Y * Y);
			return l < 1e-12 ? new(0, 0) : new(X / l, Y / l);
		}
		public Vec2 Lerp(Vec2 o, double t) => new(X + (o.X - X) * t, Y + (o.Y - Y) * t);
		public Vec2 Rotate(double radians) {
			double c = Math.Cos(radians), s = Math.Sin(radians);
			return new(X * c - Y * s, X * s + Y * c);
		}

		public Vec2 Clone() => new(X, Y);
		public void Set(double x, double y) { X = x; Y = y; }
		public (double, double) Unpack() => (X, Y);                       // local x, y = v:Unpack()
		public override string ToString() => $"({X}, {Y})";
	}

	public class Vec2s {
		public Vec2 CreateVector2(double x, double y) => new(x, y);
		public Vec2 Zero() => new(0, 0);
		public Vec2 One() => new(1, 1);
	}
}
