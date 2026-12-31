using System;

namespace OpDk {
	/// <summary>
	/// Arbitrary-size (rows×cols) matrix for Lua stages, row-major and 1-indexed
	/// (Get(r,c) / Set(r,c,v)). Size-incompatible operations return an empty (0×0)
	/// result rather than throwing.
	/// </summary>
	public class MatN {
		public double[] M;
		public int Rows;
		public int Cols;

		public MatN(int rows, int cols) {
			Rows = Math.Max(0, rows);
			Cols = Math.Max(0, cols);
			M = new double[Rows * Cols];
		}
		private MatN(int rows, int cols, double[] m) { Rows = rows; Cols = cols; M = m; }

		public int RowCount() => Rows;
		public int ColCount() => Cols;
		public double Get(int r, int c) => (r >= 1 && r <= Rows && c >= 1 && c <= Cols) ? M[(r - 1) * Cols + (c - 1)] : 0.0;
		public void Set(int r, int c, double v) { if (r >= 1 && r <= Rows && c >= 1 && c <= Cols) M[(r - 1) * Cols + (c - 1)] = v; }

		public MatN Add(MatN o) {
			if (o == null || o.Rows != Rows || o.Cols != Cols) return new MatN(0, 0);
			var r = new double[M.Length];
			for (int i = 0; i < M.Length; i++) r[i] = M[i] + o.M[i];
			return new MatN(Rows, Cols, r);
		}
		public MatN Sub(MatN o) {
			if (o == null || o.Rows != Rows || o.Cols != Cols) return new MatN(0, 0);
			var r = new double[M.Length];
			for (int i = 0; i < M.Length; i++) r[i] = M[i] - o.M[i];
			return new MatN(Rows, Cols, r);
		}
		public MatN Scale(double s) {
			var r = new double[M.Length];
			for (int i = 0; i < M.Length; i++) r[i] = M[i] * s;
			return new MatN(Rows, Cols, r);
		}
		public MatN Mul(MatN o) {
			if (o == null || Cols != o.Rows) return new MatN(0, 0);
			var r = new double[Rows * o.Cols];
			for (int i = 0; i < Rows; i++)
				for (int j = 0; j < o.Cols; j++) {
					double s = 0;
					for (int k = 0; k < Cols; k++) s += M[i * Cols + k] * o.M[k * o.Cols + j];
					r[i * o.Cols + j] = s;
				}
			return new MatN(Rows, o.Cols, r);
		}
		public VecN MulVec(VecN v) {
			if (v == null || v.Size() != Cols) return new VecN(0);
			var res = new VecN(Rows);
			for (int i = 0; i < Rows; i++) {
				double s = 0;
				for (int k = 0; k < Cols; k++) s += M[i * Cols + k] * v.V[k];
				res.V[i] = s;
			}
			return res;
		}
		public MatN Transpose() {
			var r = new double[M.Length];
			for (int i = 0; i < Rows; i++)
				for (int j = 0; j < Cols; j++) r[j * Rows + i] = M[i * Cols + j];
			return new MatN(Cols, Rows, r);
		}
		public MatN Clone() => new(Rows, Cols, (double[])M.Clone());
	}

	public class MatNs {
		/// <summary>Create a zero-filled rows×cols matrix.</summary>
		public MatN CreateMatrix(int rows, int cols) => new(rows, cols);
		/// <summary>Create an n×n identity matrix.</summary>
		public MatN Identity(int n) {
			var m = new MatN(n, n);
			for (int i = 1; i <= n; i++) m.Set(i, i, 1);
			return m;
		}
	}
}
