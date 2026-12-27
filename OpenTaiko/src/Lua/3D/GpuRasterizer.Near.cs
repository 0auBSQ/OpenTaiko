using System;
using System.Collections.Generic;

namespace OpenTaiko {
	// which objects a pass looks at
	internal sealed partial class GpuRasterizer {
		private bool _indexed;                 // this pass searches the scene's grid
		private readonly List<SceneObject> _near = new(), _some = new();
		private Func<double, double, double, double, double, double, bool>? _inLight;

		// quads and triangles that may be in view, in dictionary order
		private List<SceneObject> Near(Lua3DScene s) {
			if (!_indexed) { _near.Clear(); _near.AddRange(s._objects.Values); return _near; }
			s._index.InView(_view, _near);
			if (SceneIndex.Check) {
				var found = new HashSet<SceneObject>(_near);
				foreach (var o in s._objects.Values)
					if (o.N > 0 && o.Kind is 0 or 1 or 2 && !found.Contains(o) && (o.Overlay || !o.WorldSphere(out double x, out double y, out double z, out double r) || _view.SphereInView(x, y, z, r)))
						throw new InvalidOperationException("the grid misses an object in view");
			}
			return _near;
		}
		private List<SceneObject> SpriteObjects(Lua3DScene s) {
			if (_indexed) s._index.Sprites(_some); else { _some.Clear(); _some.AddRange(s._objects.Values); }
			return _some;
		}
		private List<SceneObject> SplatObjects(Lua3DScene s) {
			if (_indexed) s._index.Splats(_some); else { _some.Clear(); _some.AddRange(s._objects.Values); }
			return _some;
		}
		// what GatherObjects collects without the grid
		private void FindCasters(Lua3DScene s, Func<double, double, double, double, double, double, bool>? box = null) {
			double rd = s._renderDist;
			s._index.InBox(box ?? (_inLight ??= BoxInLight), _some);
			_askCasts = false; _castsAt = _alone;
			foreach (var o in _some) {
				if (!o.Visible || o.N <= 0 || o.Pass != 0 || !o.Lit || !o.CastShadow || o.SplatSprite >= 0 || o.ScreenTex || o.Overlay || o.Ground != null || StaticMerged(o)) continue;
				if (rd > 0 && (s._index.SphereAt(o, out double x, out double y, out double z, out double r) || o.WorldSphere(out x, out y, out z, out r))) {
					x -= s._camX; y -= s._camY; z -= s._camZ;
					if (x * x + y * y + z * z > (rd + r) * (rd + r)) continue;
				}
				_casters.Add(o); _askCasts |= MayJoin(o);
			}
			if (!SceneIndex.Check || box != null) return;
			var found = new HashSet<SceneObject>(_some);
			foreach (var o in s._objects.Values)
				if (o.N > 0 && o.Kind is 0 or 1 or 2 && !found.Contains(o) && (!o.WorldSphere(out double x, out double y, out double z, out double r) || SphereInLight(x, y, z, r)))
					throw new InvalidOperationException("the grid misses a caster");
		}
	}
}
