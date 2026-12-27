using System;

namespace OpenTaiko {
	/// <summary>A pass's camera for culling: the eye, the forward axis and the four side planes of the view the world
	/// vertex shader projects (camera basis, projection scale and target size), widened a little so a cull never
	/// reaches into the screen edge.</summary>
	internal struct ViewFrustum {
		private const double SIDE_PAD = 1.08;   // the side planes' slopes, widened
		private const double DIST_PAD = 0.5;    // world units every sphere and box is grown by
		public double Ex, Ey, Ez, Fx, Fy, Fz;
		// outward unit normals of the right, left, top and bottom planes, which all pass through the eye
		private double _rx, _ry, _rz, _lx, _ly, _lz, _tx, _ty, _tz, _bx, _by, _bz;
		private double _rd, _ld, _td, _bd;   // their distances from the eye, 0 in perspective
		public bool Ortho;
		public double Far;                   // camera depth nothing is drawn behind

		public static ViewFrustum Of(Lua3DScene s) => Of(s._camX, s._camY, s._camZ, s._Rx, s._Ry, s._Rz, s._Ux, s._Uy, s._Uz, s._Fx, s._Fy, s._Fz, s._scale, s._w, s._h, s._orthoHeight > 0, s._farSet);

		/// <summary>The view of an eye at (ex, ey, ez) with right, up and forward axes r, u, f and a projection of
		/// <paramref name="scale"/> pixels per unit at depth 1 over a <paramref name="w"/> x <paramref name="h"/> target.</summary>
		public static ViewFrustum Of(double ex, double ey, double ez, double rx, double ry, double rz, double ux, double uy, double uz,
			double fx, double fy, double fz, double scale, int w, int h, bool ortho = false, double far = 0) {
			double kx = w * 0.5 / scale * SIDE_PAD, ky = h * 0.5 / scale * SIDE_PAD;   // the half-width and half-height at depth 1
			var v = Window(ex, ey, ez, rx, ry, rz, ux, uy, uz, fx, fy, fz, kx, kx, ky, ky, ortho);
			if (far > 0) v.Far = far;
			return v;
		}

		// slopes from the centre, positive along each outward axis; world units when orthographic
		internal static ViewFrustum Window(double ex, double ey, double ez, double rx, double ry, double rz, double ux, double uy, double uz,
			double fx, double fy, double fz, double right, double left, double top, double bottom, bool ortho = false) {
			var v = new ViewFrustum { Ex = ex, Ey = ey, Ez = ez, Fx = fx, Fy = fy, Fz = fz, Ortho = ortho, Far = double.PositiveInfinity };
			if (ortho) {
				(v._rx, v._ry, v._rz, v._rd) = (rx, ry, rz, right);
				(v._lx, v._ly, v._lz, v._ld) = (-rx, -ry, -rz, left);
				(v._tx, v._ty, v._tz, v._td) = (ux, uy, uz, top);
				(v._bx, v._by, v._bz, v._bd) = (-ux, -uy, -uz, bottom);
				return v;
			}
			Plane(rx, ry, rz, fx, fy, fz, right, out v._rx, out v._ry, out v._rz);
			Plane(-rx, -ry, -rz, fx, fy, fz, left, out v._lx, out v._ly, out v._lz);
			Plane(ux, uy, uz, fx, fy, fz, top, out v._tx, out v._ty, out v._tz);
			Plane(-ux, -uy, -uz, fx, fy, fz, bottom, out v._bx, out v._by, out v._bz);
			return v;
		}
		// the side plane through the eye that contains the forward-going line at slope k along axis a
		private static void Plane(double ax, double ay, double az, double fx, double fy, double fz, double k, out double nx, out double ny, out double nz) {
			nx = ax - k * fx; ny = ay - k * fy; nz = az - k * fz;
			double l = Math.Sqrt(nx * nx + ny * ny + nz * nz);
			if (l > 1e-12) { nx /= l; ny /= l; nz /= l; }
		}

		/// <summary>Camera depth (along the forward axis) of a point.</summary>
		public readonly double Depth(double x, double y, double z) => (x - Ex) * Fx + (y - Ey) * Fy + (z - Ez) * Fz;
		/// <summary>Sort key of a point: the squared distance from the eye, orthographic the squared depth.</summary>
		public readonly double DistSq(double x, double y, double z) {
			if (Ortho) { double d = Depth(x, y, z); return d * Math.Abs(d); }
			return (x - Ex) * (x - Ex) + (y - Ey) * (y - Ey) + (z - Ez) * (z - Ez);
		}
		/// <summary>Whether an object's facing plane is turned away from the view.</summary>
		public readonly bool SeesBack(SceneObject o) {
			double back = Ortho ? 1e6 : 0;
			return o.FacesAway(Ex - Fx * back, Ey - Fy * back, Ez - Fz * back);
		}
		/// <summary>The largest camera depth of a box given by its centre and half extents.</summary>
		public readonly double FarDepth(double cx, double cy, double cz, double hx, double hy, double hz)
			=> Depth(cx, cy, cz) + Math.Abs(Fx) * hx + Math.Abs(Fy) * hy + Math.Abs(Fz) * hz;
		/// <summary>The smallest camera depth of a box given by its centre and half extents.</summary>
		public readonly double NearDepth(double cx, double cy, double cz, double hx, double hy, double hz)
			=> Depth(cx, cy, cz) - (Math.Abs(Fx) * hx + Math.Abs(Fy) * hy + Math.Abs(Fz) * hz);
		/// <summary>The squared distance from the eye to the nearest point of a box.</summary>
		public readonly double BoxDistSq(double cx, double cy, double cz, double hx, double hy, double hz) {
			double dx = Math.Max(Math.Abs(cx - Ex) - hx, 0), dy = Math.Max(Math.Abs(cy - Ey) - hy, 0), dz = Math.Max(Math.Abs(cz - Ez) - hz, 0);
			return dx * dx + dy * dy + dz * dz;
		}

		/// <summary>False when the sphere lies wholly behind the eye or outside a side plane.</summary>
		public readonly bool SphereInView(double x, double y, double z, double r) {
			double vx = x - Ex, vy = y - Ey, vz = z - Ez, rr = r + DIST_PAD;
			double depth = vx * Fx + vy * Fy + vz * Fz;
			if (depth < -rr || depth > Far + rr) return false;
			if (vx * _rx + vy * _ry + vz * _rz > rr + _rd) return false;
			if (vx * _lx + vy * _ly + vz * _lz > rr + _ld) return false;
			if (vx * _tx + vy * _ty + vz * _tz > rr + _td) return false;
			if (vx * _bx + vy * _by + vz * _bz > rr + _bd) return false;
			return true;
		}
		/// <summary>False when the box (centre, half extents) lies wholly behind the eye or outside a side plane.</summary>
		public readonly bool BoxInView(double cx, double cy, double cz, double hx, double hy, double hz) {
			double vx = cx - Ex, vy = cy - Ey, vz = cz - Ez;
			return !Outside(vx, vy, vz, -Fx, -Fy, -Fz, hx, hy, hz, 0) && !Outside(vx, vy, vz, Fx, Fy, Fz, hx, hy, hz, Far)
				&& !Outside(vx, vy, vz, _rx, _ry, _rz, hx, hy, hz, _rd) && !Outside(vx, vy, vz, _lx, _ly, _lz, hx, hy, hz, _ld)
				&& !Outside(vx, vy, vz, _tx, _ty, _tz, hx, hy, hz, _td) && !Outside(vx, vy, vz, _bx, _by, _bz, hx, hy, hz, _bd);
		}
		// whether a box centred at v (from the eye) lies wholly on the outer side of the plane with unit normal n, d from the eye
		private static bool Outside(double vx, double vy, double vz, double nx, double ny, double nz, double hx, double hy, double hz, double d)
			=> vx * nx + vy * ny + vz * nz - (Math.Abs(nx) * hx + Math.Abs(ny) * hy + Math.Abs(nz) * hz) > DIST_PAD + d;
	}
}
