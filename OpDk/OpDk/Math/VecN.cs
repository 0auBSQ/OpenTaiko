using System;

namespace OpDk {
	/// <summary>
	/// Arbitrary-length vector for Lua stages. Components are 1-indexed (Lua convention):
	/// v:Get(1) is the first component. Operations between vectors require equal sizes
	/// (mismatches return a zero-length vector rather than throwing).
	/// </summary>
	public class VecN {
		public double[] V;

		public VecN(int n) { V = new double[Math.Max(0, n)]; }
		private VecN(double[] v) { V = v; }

		public int Size() => V.Length;
		public double Get(int i) => (i >= 1 && i <= V.Length) ? V[i - 1] : 0.0;
		public void Set(int i, double value) { if (i >= 1 && i <= V.Length) V[i - 1] = value; }

		private bool SameSize(VecN o) => o != null && o.V.Length == V.Length;

		public VecN Add(VecN o) {
			if (!SameSize(o)) return new VecN(0);
			var r = new double[V.Length];
			for (int i = 0; i < V.Length; i++) r[i] = V[i] + o.V[i];
			return new VecN(r);
		}
		public VecN Sub(VecN o) {
			if (!SameSize(o)) return new VecN(0);
			var r = new double[V.Length];
			for (int i = 0; i < V.Length; i++) r[i] = V[i] - o.V[i];
			return new VecN(r);
		}
		public VecN Mul(VecN o) {
			if (!SameSize(o)) return new VecN(0);
			var r = new double[V.Length];
			for (int i = 0; i < V.Length; i++) r[i] = V[i] * o.V[i];
			return new VecN(r);
		}
		public VecN Scale(double s) {
			var r = new double[V.Length];
			for (int i = 0; i < V.Length; i++) r[i] = V[i] * s;
			return new VecN(r);
		}
		public double Dot(VecN o) {
			if (!SameSize(o)) return 0.0;
			double sum = 0;
			for (int i = 0; i < V.Length; i++) sum += V[i] * o.V[i];
			return sum;
		}
		public double Length() {
			double sum = 0;
			for (int i = 0; i < V.Length; i++) sum += V[i] * V[i];
			return Math.Sqrt(sum);
		}
		public double LengthSq() {
			double sum = 0;
			for (int i = 0; i < V.Length; i++) sum += V[i] * V[i];
			return sum;
		}
		public double Distance(VecN o) {
			if (!SameSize(o)) return 0.0;
			double sum = 0;
			for (int i = 0; i < V.Length; i++) { double d = V[i] - o.V[i]; sum += d * d; }
			return Math.Sqrt(sum);
		}
		public VecN Normalized() {
			double l = Length();
			if (l < 1e-12) return new VecN(V.Length);
			var r = new double[V.Length];
			for (int i = 0; i < V.Length; i++) r[i] = V[i] / l;
			return new VecN(r);
		}
		public VecN Lerp(VecN o, double t) {
			if (!SameSize(o)) return new VecN(0);
			var r = new double[V.Length];
			for (int i = 0; i < V.Length; i++) r[i] = V[i] + (o.V[i] - V[i]) * t;
			return new VecN(r);
		}
		public VecN Clone() => new((double[])V.Clone());
	}

	public class VecNs {
		/// <summary>Create a zero-filled vector of length n.</summary>
		public VecN CreateVector(int n) => new(n);
	}
}
