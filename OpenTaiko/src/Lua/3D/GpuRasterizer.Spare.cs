using System;

namespace OpenTaiko {
	// memory that resting geometry does not need
	internal sealed partial class GpuRasterizer {
		private const long SPARE_COPY = 8 << 20;   // bytes copied in one look
		private int _spareMerge = -1;

		// every 120 frames
		private void TrimSpare(Lua3DScene s) {
			if (_spareMerge == _mergeUploads) {   // no bucket was rebuilt since the last look
				_scratch.Clear();
				_arrayJoined.V.Clear(); _arrayJoined.V.TrimExcess(); _arrayJoined.I.Clear(); _arrayJoined.I.TrimExcess();
				_arrayLayers.Clear(); _arrayLayers.TrimExcess();
				TrimVertices(_tmp);
			}
			_spareMerge = _mergeUploads;
			long left = SPARE_COPY;
			foreach (var o in s._objects.Values) {
				if (o.Kind is not (0 or 1 or 2) || o.N == 0 || o.Mesh != null || o.Shared || o.ReloadGeometry != null) continue;
				if (o.TrimSeen != o.GeomVersion) { o.TrimSeen = o.GeomVersion; continue; }
				// the primitives its group of copies holds already
				if (o.Copy is { Shape: { Dead: false } shape } slot && slot.ShapeVersion == o.GeomVersion && slot.Owner == _copyOwner && shape.N == o.N && shape.Kind == o.Kind) {
					o.Data = shape.Data; o.VN = shape.Vn; o.VnOn = shape.Vn != null; o.Shared = true;
					continue;
				}
				int need = o.N * PrimLayout.Stride(o.Kind), normals = o.N * 12;
				if (left > 0 && o.Data.Length > need + need / 8) { left -= need * 8L; Array.Resize(ref o.Data, need); }
				if (left > 0 && o.VN is { } vn && vn.Length > normals + normals / 8) { left -= normals * 8L; Array.Resize(ref vn, normals); o.VN = vn; }
			}
		}
	}
}
