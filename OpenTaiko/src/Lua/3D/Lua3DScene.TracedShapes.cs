namespace OpenTaiko {
	// path tracer shapes with a material of CreateMaterial, nil = none
	public partial class Lua3DScene {
		private int Traced(Material? material, string call) { material?.CheckOwner(this, call); return material?.Id ?? -1; }

		public int AddSphere(double cx, double cy, double cz, double r, Material? mat) => AddSphere(cx, cy, cz, r, Traced(mat, "AddSphere"));
		public int AddPlane(double px, double py, double pz, double nx, double ny, double nz, Material? mat) => AddPlane(px, py, pz, nx, ny, nz, Traced(mat, "AddPlane"));
		public int AddBox(double minx, double miny, double minz, double maxx, double maxy, double maxz, Material? mat) => AddBox(minx, miny, minz, maxx, maxy, maxz, Traced(mat, "AddBox"));
		public int AddTorus(double cx, double cy, double cz, double R, double r, int axis, Material? mat) => AddTorus(cx, cy, cz, R, r, axis, Traced(mat, "AddTorus"));
		public int AddSDF(string preset, double cx, double cy, double cz, double sx, double sy, double sz, Material? mat) => AddSDF(preset, cx, cy, cz, sx, sy, sz, Traced(mat, "AddSDF"));
	}
}
