using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenTaiko {
	/// <summary>Light of the probes at one object. Rows: xyzw for r, g, b, then the weight as x.</summary>
	internal sealed class ProbeSpot {
		internal int Revision = -1;
		internal Vector3 At;
		internal readonly float[] Rows = new float[16];
		internal float Weight { get => Rows[12]; set => Rows[12] = value; }
	}

	// light of the shown bake at a point
	internal static class ProbeLight {
		internal const float FULL = 0.25f, FADE = 0.75f;   // units outside a box

		/// <summary>Twelve numbers, light(m) = max(dot(xyz, m) + w, 0). weight: share against the scene's ambient. False: no box counts.</summary>
		internal static bool At(Lua3DScene s, Vector3 p, Span<float> rows, out float weight) => At(s.LightProbes, p, rows, out weight);
		internal static bool At(List<ProbeBox>? boxes, Vector3 p, Span<float> rows, out float weight) {
			weight = 0;
			rows[..12].Clear();
			if (boxes == null) return false;
			Span<float> one = stackalloc float[12];
			float sum = 0, near = FADE;
			foreach (var box in boxes) {
				var (low, high) = (p - box.Min, End(box) - p);
				float depth = MathF.Min(Least(low), Least(high));
				if (depth < 0 || !Sample(box, p, one)) continue;
				float k = MathF.Max(depth, 1e-4f);
				for (int i = 0; i < 12; i++) rows[i] += one[i] * k;
				sum += k;
			}
			if (sum > 0) weight = 1;
			else {
				foreach (var box in boxes) {
					var edge = Vector3.Clamp(p, box.Min, End(box));
					float d = Vector3.Distance(p, edge);
					if (d <= 0 || d >= FADE || !Sample(box, edge, one)) continue;
					float k = 1 / MathF.Max(d, 1e-4f);
					for (int i = 0; i < 12; i++) rows[i] += one[i] * k;
					sum += k; near = MathF.Min(near, d);
				}
				if (sum <= 0) return false;
				weight = Math.Min((FADE - near) / (FADE - FULL), 1);
			}
			for (int i = 0; i < 12; i++) rows[i] /= sum;
			return true;
		}
		private static float Least(Vector3 v) => MathF.Min(v.X, MathF.Min(v.Y, v.Z));
		private static Vector3 End(ProbeBox b) => b.Min + b.Step * new Vector3(b.Nx - 1, b.Ny - 1, b.Nz - 1);

		// between eight probes, those in walls left out
		private static bool Sample(ProbeBox b, Vector3 p, Span<float> to) {
			to.Clear();
			if (b.Nx < 1 || b.Ny < 1 || b.Nz < 1) return false;
			static (int, float) Axis(float at, float step, int n) {
				float f = step > 0 ? Math.Clamp(at / step, 0, n - 1) : 0;
				int i = Math.Min((int)f, Math.Max(n - 2, 0));
				return (i, f - i);
			}
			var (x, fx) = Axis(p.X - b.Min.X, b.Step.X, b.Nx);
			var (y, fy) = Axis(p.Y - b.Min.Y, b.Step.Y, b.Ny);
			var (z, fz) = Axis(p.Z - b.Min.Z, b.Step.Z, b.Nz);
			float sum = 0;
			for (int c = 0; c < 8; c++) {
				int i = x + (c & 1), j = y + (c >> 1 & 1), k = z + (c >> 2);
				if (i >= b.Nx || j >= b.Ny || k >= b.Nz) continue;
				int at = i + b.Nx * (j + b.Ny * k);
				if (b.Valid[at] == 0) continue;
				float w = ((c & 1) != 0 ? fx : 1 - fx) * ((c & 2) != 0 ? fy : 1 - fy) * ((c & 4) != 0 ? fz : 1 - fz);
				w = MathF.Max(w, 1e-5f);   // a probe in a wall leaves it to its neighbours
				for (int n = 0; n < 12; n++) to[n] += (float)b.Sh[at * 12 + n] * w;
				sum += w;
			}
			if (sum <= 0) return false;
			for (int n = 0; n < 12; n++) to[n] /= sum;
			return true;
		}

		/// <summary>Null outside every box. Looked up again when the object moves or the bake changes.</summary>
		internal static ProbeSpot? Of(Lua3DScene s, SceneObject o) {
			if (s.LightProbes is not { Count: > 0 } boxes || o.ScreenTex || o.SplatSprite >= 0 || o.N <= 0) return null;
			var at = Centre(o);
			var spot = o.Probe ??= new();
			if (spot.Revision != s.ProbeRevision || spot.At != at) {
				(spot.Revision, spot.At) = (s.ProbeRevision, at);
				At(boxes, at, spot.Rows, out float weight);
				spot.Weight = weight;
			}
			return spot.Weight > 0 ? spot : null;
		}
		// billboards: half their height above the feet
		private static Vector3 Centre(SceneObject o) {
			double x, y, z;
			if (o.Kind != 3) o.WorldSphere(out x, out y, out z, out _);
			else {
				(o.Cards ??= new()).Sphere(o, 1, out x, out y, out z);
				if ((int)o.D[PrimLayout.SpriteBillboard] != 3) y += o.D[PrimLayout.SpriteH] * 0.5;
			}
			return new((float)x, (float)y, (float)z);
		}
	}
}
