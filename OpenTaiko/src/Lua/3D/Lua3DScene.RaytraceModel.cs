using System;
using System.Collections.Generic;

namespace OpenTaiko {
	// The path tracers' model: revision, sky, materials, point lights and primitives.
	public partial class Lua3DScene {
		/// <summary>Bumped only when something the path tracers draw changes (camera, sky, sun, ambient, objects'
		/// geometry, transform, visibility, material, colours or alpha, materials, lights, primitives, textures, normal
		/// maps, sprites); the tracers restart their progressive accumulation when it moves.</summary>
		internal int _rtRevision;
		internal const int CAMERA_EDIT = 1 << 20;   // the bits below count the other edits
		// an edit that changes the raytraced image
		internal void RtEdit() { _rtRevision++; }

		internal bool _rtOneLight = true, _rtRanges, _rtCostView;
		internal int _rtBounces = Raytracer.MaxDepth;
		internal double _rtBudget = 9.0;   // ms

		/// <summary>One path tracer setting. "lights": "one" (one light per hit, picked by its share) or "all". "bounces": 1 to 8. "budget": GPU ms
		/// per frame. "ranges": whether AddLightRanged ranges end the light. "view": "normal" or "cost" (BVH tests per pixel).</summary>
		public void SetRaytraceSetting(string name, object value) {
			if (_disposedValue) return;
			string text = value as string ?? "";
			double number = value is string or bool or null ? double.NaN : Convert.ToDouble(value);
			ArgumentException Bad() => new($"Raytrace setting '{name}' cannot be '{value}'");
			void Set<T>(ref T field, T to) { if (!Equals(field, to)) { field = to; RtEdit(); } }
			switch (name) {
				case "lights": Set(ref _rtOneLight, text switch { "one" => true, "all" => false, _ => throw Bad() }); break;
				case "view": Set(ref _rtCostView, text switch { "cost" => true, "normal" => false, _ => throw Bad() }); break;
				case "ranges": Set(ref _rtRanges, value is bool on ? on : throw Bad()); break;
				case "bounces": Set(ref _rtBounces, number is >= 1 and <= Raytracer.MaxDepth ? (int)number : throw Bad()); break;
				case "budget": _rtBudget = number is >= 0.5 and <= 1000 ? number : throw Bad(); break;
				default: throw new ArgumentException($"Unknown raytrace setting '{name}'");
			}
		}

		/// <summary>Rays of a recent frame by type, its GPU ms and the ms per million rays, as space separated key=value
		/// pairs. "" without the GPU path tracer or before the first result. The first call starts the counting.</summary>
		public string GetRaytraceCounters() => _renderer is GpuRaytracer g ? g.Counters() : "";

		// the rasterizer's picture while the path tracer is not ready
		internal void RenderPreview() {
			int min = _gpuOnlyMin;
			_gpuOnlyMin = 0;   // the tracer still needs the pixels
			var (height, scale) = (_orthoHeight, _scale);
			if (!_renderer.DrawsOrtho) (_scale, _orthoHeight) = (PerspectiveScale, 0);   // the view the tracer will show
			try { (_gpuRasterizer ??= Made(new GpuRasterizer())).Render(this); }
			finally { _gpuOnlyMin = _reflectGpuFailed ? 0 : min; (_orthoHeight, _scale) = (height, scale); }
		}
		// bring back what the rasterizer let go of
		internal void EndPreview() {
			if (_depth.Length == 0) _depth = new float[_w * _h];
			_reloadNeeded = false;
			RestoreGeometry();
			RestorePixels(_tex, "texture");
			RestorePixels(_sprites, "sprite");
		}

		// Used only by the Raytracer; the Rasterizer ignores all of this. Lua builds materials,
		// point lights and analytic / SDF primitives, and tags objects with a material id.
		// Every edit bumps _rtRevision so the path tracer resets its accumulation.

		internal readonly List<Material> _materials = new();
		internal readonly List<SceneLight> _lights = new();
		internal readonly List<ScenePrimitive> _primitives = new();

		// Background / sky: a vertical gradient (top → bottom) that also serves as ambient light
		// for the path tracer when a ray escapes. Defaults to a soft daylight sky.
		internal double _skyTR = 0.55, _skyTG = 0.70, _skyTB = 1.00;
		internal double _skyBR = 0.85, _skyBG = 0.88, _skyBB = 0.95;
		internal double _skyStrength = 1.0;

		/// <summary>Sky/ambient gradient (linear 0-1 rgb) from horizon-up <paramref name="t*"/> to
		/// horizon-down <paramref name="b*"/>, scaled by <paramref name="strength"/>. Lights the
		/// path tracer when rays escape; set strength 0 for a black studio.</summary>
		public void SetSky(double tr, double tg, double tb, double br, double bg, double bb, double strength) {
			_skyTR = tr; _skyTG = tg; _skyTB = tb; _skyBR = br; _skyBG = bg; _skyBB = bb;
			_skyStrength = strength < 0 ? 0 : strength; RtEdit();
		}

		// ── Lights ──────────────────────────────────────────────────────────────────────
		/// <summary>Add a point light at (x,y,z), colour (r,g,b) linear 0-1 × intensity. The
		/// raytracer uses inverse-square falloff; the rasterizer (if lit) too. With linear light both use lightFall.</summary>
		public void AddLight(double x, double y, double z, double r, double g, double b, double intensity) {
			_lights.Add(new SceneLight { X = x, Y = y, Z = z, R = r * intensity, G = g * intensity, B = b * intensity }); RtEdit();
		}
		/// <summary>Like <see cref="AddLight"/> but with a finite falloff radius (light reaches zero
		/// at <paramref name="range"/>) — used by the rasterizer's forward lighting (e.g. voxel
		/// torches). The raytracer uses inverse-square, and ends it at the range with the "ranges" setting.</summary>
		public void AddLightRanged(double x, double y, double z, double r, double g, double b, double intensity, double range) {
			_lights.Add(new SceneLight { X = x, Y = y, Z = z, R = r * intensity, G = g * intensity, B = b * intensity, Range = range }); RtEdit();
		}
		/// <summary>update one light by zero-based insertion index since the last clear.</summary>
		public void SetLightColor(int index, double r, double g, double b, double intensity) {
			index = AddedLight(index);
			if ((uint)index >= (uint)_lights.Count) return;
			var light = _lights[index];
			light.R = r * intensity; light.G = g * intensity; light.B = b * intensity;
			_lights[index] = light;
			RtEdit();
		}
		public void ClearLights() { if (_heldLights == 0) _lights.Clear(); else _lights.RemoveAll(l => l.Handle == null); RtEdit(); }

		// ── Primitives (analytic + SDF) ───────────────────────────────────────────────────
		/// <summary>Sphere centred (cx,cy,cz) radius r with material <paramref name="mat"/> (r is kept above 0: a
		/// negative radius would turn the normals inward).</summary>
		public int AddSphere(double cx, double cy, double cz, double r, int mat) {
			if (!(r >= 1e-6)) r = 1e-6;
			_primitives.Add(new ScenePrimitive { Kind = 0, X = cx, Y = cy, Z = cz, A = r, Material = mat }); RtEdit(); return _primitives.Count - 1;
		}
		/// <summary>Infinite plane through (px,py,pz) with normal (nx,ny,nz) (auto-normalised).</summary>
		public int AddPlane(double px, double py, double pz, double nx, double ny, double nz, int mat) {
			double l = Math.Sqrt(nx * nx + ny * ny + nz * nz); if (l > 1e-12) { nx /= l; ny /= l; nz /= l; }
			_primitives.Add(new ScenePrimitive { Kind = 1, X = px, Y = py, Z = pz, A = nx, B = ny, C = nz, Material = mat }); RtEdit(); return _primitives.Count - 1;
		}
		/// <summary>Axis-aligned box from (minx,miny,minz) to (maxx,maxy,maxz).</summary>
		public int AddBox(double minx, double miny, double minz, double maxx, double maxy, double maxz, int mat) {
			_primitives.Add(new ScenePrimitive {
				Kind = 2, MinX = minx, MinY = miny, MinZ = minz, MaxX = maxx, MaxY = maxy, MaxZ = maxz,
				X = (minx + maxx) * 0.5, Y = (miny + maxy) * 0.5, Z = (minz + maxz) * 0.5, Material = mat
			}); RtEdit(); return _primitives.Count - 1;
		}
		/// <summary>Torus at (cx,cy,cz): major radius R, minor radius r, axis 0=X,1=Y,2=Z.</summary>
		public int AddTorus(double cx, double cy, double cz, double R, double r, int axis, int mat) {
			_primitives.Add(new ScenePrimitive { Kind = 3, X = cx, Y = cy, Z = cz, A = R, B = r, C = axis, Material = mat }); RtEdit(); return _primitives.Count - 1;
		}
		/// <summary>Ray-marched SDF preset: "sphere" | "roundbox" | "torus" | "capsule" | "gyroid"
		/// | "octahedron" | "gem"/"diamond" (round brilliant cut, axis +z) at (cx,cy,cz) with
		/// per-axis scale (sx,sy,sz).</summary>
		public int AddSDF(string preset, double cx, double cy, double cz, double sx, double sy, double sz, int mat) {
			int p = preset switch { "roundbox" => 1, "torus" => 2, "capsule" => 3, "gyroid" => 4, "octahedron" => 5, "gem" => 6, "diamond" => 6, _ => 0 };
			_primitives.Add(new ScenePrimitive { Kind = 4, X = cx, Y = cy, Z = cz, A = sx, B = sy, C = sz, SdfPreset = p, Material = mat }); RtEdit(); return _primitives.Count - 1;
		}
		public void ClearPrimitives() { _primitives.Clear(); RtEdit(); }
		/// <summary>Reset the whole raytracer model (materials, lights, primitives) for a scene swap.</summary>
		public void ClearRaytraceModel() { ClearLooks(); _materials.Clear(); _lights.Clear(); _heldLights = 0; _primitives.Clear(); RtEdit(); }
	}
}
