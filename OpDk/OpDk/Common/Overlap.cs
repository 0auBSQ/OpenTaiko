using System.Drawing;
using System.Numerics;

namespace OpDk;

/// <summary>Whether two flat shapes touch.</summary>
public static class Overlap {
	public static bool Rectangles(RectangleF a, RectangleF b) => a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;
	public static bool Circles(Vector2 a, float ra, Vector2 b, float rb) => Vector2.DistanceSquared(a, b) < (ra + rb) * (ra + rb);
	public static bool CircleRectangle(Vector2 centre, float radius, RectangleF r)
		=> Vector2.DistanceSquared(centre, new(Math.Clamp(centre.X, r.Left, r.Right), Math.Clamp(centre.Y, r.Top, r.Bottom))) < radius * radius;
	public static bool PointRectangle(Vector2 p, RectangleF r) => p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;

	/// <summary>Any shape, its points in order.</summary>
	public static bool PointPolygon(Vector2 p, ReadOnlySpan<Vector2> points) {
		bool inside = false;
		for (int i = 0, j = points.Length - 1; i < points.Length; j = i++) {
			Vector2 a = points[i], b = points[j];
			if (a.Y > p.Y != b.Y > p.Y && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
		}
		return inside;
	}

	/// <summary>Where two lines cross, null when they don't.</summary>
	public static Vector2? Lines(Vector2 a0, Vector2 a1, Vector2 b0, Vector2 b1) {
		Vector2 a = a1 - a0, b = b1 - b0, d = b0 - a0;
		float cross = a.X * b.Y - a.Y * b.X;
		if (cross == 0) return null;
		float t = (d.X * b.Y - d.Y * b.X) / cross, u = (d.X * a.Y - d.Y * a.X) / cross;
		return t is >= 0 and <= 1 && u is >= 0 and <= 1 ? a0 + a * t : null;
	}

	/// <summary>How far to move a so that it no longer touches b: the shortest way, zero when they don't touch.</summary>
	public static Vector2 PushOut(RectangleF a, RectangleF b) {
		if (!Rectangles(a, b)) return Vector2.Zero;
		float left = b.Left - a.Right, right = b.Right - a.Left, up = b.Top - a.Bottom, down = b.Bottom - a.Top;
		float x = -left < right ? left : right, y = -up < down ? up : down;
		return Math.Abs(x) < Math.Abs(y) ? new(x, 0) : new(0, y);
	}
}
