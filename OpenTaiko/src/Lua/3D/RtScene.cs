using System;
using System.Collections.Generic;

namespace OpenTaiko {
	/// <summary>
	/// The path tracers' snapshot of a <see cref="Lua3DScene"/>, shared by the CPU <see cref="Raytracer"/> and the
	/// <see cref="GpuRaytracer"/>. Every visible quad, triangle or sprite object becomes a block of object-space
	/// triangles with its own bounding volume hierarchy (BVH), placed in the world by an instance (transform, material,
	/// flat colour, tint, colour override, emissive, alpha cut); a top-level BVH over the instances' world boxes finds
	/// the objects a ray can reach. Texels whose alpha is under the instance's alpha cut are holes: rays pass them.
	///
	/// <see cref="Update"/> rebuilds only what changed: an object's triangles and BVH when its geometry changes (a refit
	/// when the triangle count stays the same) and a camera-facing sprite object's when the camera turns, the instances
	/// and the top level when objects move or change material,
	/// the primitive, material and light arrays when they change, and the texture slots when textures do. The arrays are
	/// flat floats in the layout the GPU kernel reads (<see cref="Geo"/>, <see cref="Top"/>, <see cref="Mats"/>,
	/// <see cref="Lights"/>), and the CPU tracer walks the same arrays with <see cref="ClosestTri"/> and <see cref="AnyTri"/>,
	/// which visit the same nodes and triangles as the kernel's walk.
	/// </summary>
	internal sealed partial class RtScene {
		// float strides, whole vec4s for the GPU kernel
		public const int TRI = 20;    // A(3) e1(3) e2(3) |e1 x e2|(1) texture slot(1) shade(1) uv0..2(6) unused(2), object space
		public const int NODE = 8;    // box min(3) max(3); a leaf's first item and item count, or an inner node's left child and 0
		public const int INST = 40;   // world->object rows(12) object->world linear rows(9) node base(1) triangle base(1) material(1) flat rgb(3) normal sign(1)
		                              // tint rgb(3) colour override rgb(3, r < 0: none) emissive rgb(3) alpha cut, < 0 = no holes(1) glow(1) slot of the material's colour map, -1 = none(1)
		public const int PRM = 12;    // kind(1) c or box min(3) abc or box max(3) material(1) preset(1) SDF bounding radius(1) glow(1) unused(1)
		public const int MTL = 32;    // RtMaterial.Pack
		public const int LGT = 16;    // pos(3) range, 0 = none(1) col(3) kind(1) direction(3) cone scale or half width(1) up(3) cone offset or half height(1)
		public const int TGLOW = 16;  // emissive triangle, world space: A(3) end of its share(1) e1(3) r(1) e2(3) g(1) b(1) glow(1) start of its share(1) 0, 1 = a torus with centre(3), R, r and axis for e1, or box primitive + 2(1)
		public const int NRM = 4;     // a triangle's corner normals(3, first < 0: none) unused(1)
		/// <summary>Most emissive triangles the light samples use.</summary>
		public const int MaxGlow = 4096;
		// node depth limits: a traversal stack of their sum never overflows (each level pushes at most one node)
		public const int TlasDepth = 16, BlasDepth = 32, Stack = TlasDepth + BlasDepth;
		/// <summary>A ray this close to parallel to a triangle (|cos| of the angle to its normal) misses it.</summary>
		public const double DetEps = 1e-7;
		/// <summary>Box exits are pushed out by this factor, past float rounding's relative error, so a box the ray
		/// touches is never culled.</summary>
		public const double BoxSlack = 1.000001;
		/// <summary>The "no hit" distance.</summary>
		public const double NoHit = 1e30;
		private const int Bins = 16, MaxLeaf = 8;

		/// <summary>[bottom-level nodes of every object][triangles][their corner normals]; the triangles start at float
		/// <see cref="TriOff"/>, the normals at <see cref="NormOff"/>, 0 = none.</summary>
		public float[] Geo = new float[NODE];
		public int GeoLen, TriOff, NormOff, NumTri;
		/// <summary>[primitives][instances in top-level order][top-level nodes].</summary>
		public float[] Top = new float[PRM];
		public int TopLen, NumPrim, NumInst, InstOff, TlasOff;
		public float[] Mats = new float[MTL], Lights = new float[LGT];
		public int NumMat, NumLight;
		/// <summary>A primitive is a ray-marched SDF / a material or a texture uses a normal map / a texture or sprite
		/// has holes: the GPU kernel compiles that code only then.</summary>
		public bool HasSdf, HasNormalMaps, HasCutout;
		/// <summary>A material has a procedural pattern / lets light through / has a highlight that is not a plain mirror.</summary>
		public bool HasPatterns, HasGlass, HasRoughMetal;
		/// <summary>Emissive triangles, boxes and tori the light samples use, <see cref="TGLOW"/> floats each. An instance or box in it
		/// holds its density per area in "glow".</summary>
		public float[] Glow = Array.Empty<float>();
		public int NumGlow;
		public bool GlowChanged;
		/// <summary>A used texture or sprite has pixels.</summary>
		public bool HasTextures;

		// ── changes since the consumer last called ClearChanges ──
		/// <summary>The whole of <see cref="Geo"/> moved (layout change); otherwise <see cref="GeoRanges"/> lists the
		/// float ranges that changed in place.</summary>
		public bool GeoFull;
		public readonly List<(int off, int len)> GeoRanges = new();
		public bool TopChanged, MatsChanged, LightsChanged;
		/// <summary>The set of used textures, or the registration or size of one, changed: the atlas is packed again.</summary>
		public bool TexLayoutChanged;
		/// <summary>Slots whose pixels changed at the same size.</summary>
		public readonly List<int> TexDirty = new();
		/// <summary>A slot's cut mode (<see cref="SlotCut"/>) or normal map (<see cref="SlotNormal"/>) changed.</summary>
		public bool SlotInfoChanged;
		public bool Changed => GlowChanged || GeoFull || GeoRanges.Count > 0 || TopChanged || MatsChanged || LightsChanged || TexLayoutChanged || TexDirty.Count > 0 || SlotInfoChanged;
		/// <summary>Bottom-level builds and refits done so far.</summary>
		public int Builds, Refits;

		public void ClearChanges() {
			GeoFull = false; GeoRanges.Clear(); TopChanged = MatsChanged = LightsChanged = TexLayoutChanged = SlotInfoChanged = GlowChanged = false; TexDirty.Clear(); Touched.Clear();
		}
		/// <summary>Flag every array as changed (the consumer lost its copies).</summary>
		public void MarkAllChanged() {
			GeoFull = TopChanged = MatsChanged = LightsChanged = TexLayoutChanged = SlotInfoChanged = GlowChanged = true; GeoRanges.Clear(); TexDirty.Clear();
		}

		// ── texture slots: kernels see slots, never ids (ids can be anywhere in int range) ──
		// a slot is given to every texture id a triangle or material names and every sprite id a sprite names,
		// registered or not; it never moves while it exists, so the triangle blocks that store it stay valid. Unregistered
		// or unused slots have no pixels. A sprite's key is its id plus SpriteKey, so texture and sprite ids never meet.
		private const long SpriteKey = 1L << 32;
		private readonly List<long> _slotIds = new();
		private readonly Dictionary<long, int> _slotOf = new();
		private int[]?[] _slotPix = Array.Empty<int[]?>();
		private int[] _slotW = Array.Empty<int>(), _slotH = Array.Empty<int>(), _slotRev = Array.Empty<int>(), _slotNorm = Array.Empty<int>();
		private byte[] _slotCut = Array.Empty<byte>(), _slotFilter = Array.Empty<byte>();
		private bool[] _slotUsed = Array.Empty<bool>();
		private int _usedSlots;
		public int SlotCount => _slotIds.Count;
		/// <summary>Pixels of a used, registered slot (packed RGB for a texture, whose negative texels are holes; ARGB for
		/// a sprite), or null.</summary>
		public int[]? SlotPixels(int slot, out int w, out int h) {
			if (slot < 0 || slot >= _slotIds.Count || _slotPix[slot] == null) { w = h = 0; return null; }
			w = _slotW[slot]; h = _slotH[slot]; return _slotPix[slot];
		}
		/// <summary>Whether the slot holds a sprite (ARGB pixels) rather than a texture.</summary>
		public bool SlotIsSprite(int slot) => slot >= 0 && slot < _slotIds.Count && _slotIds[slot] >= SpriteKey;
		/// <summary>How hits on a used slot's texels are tested: 0 never cut, 1 cut where the texel's alpha is under the
		/// instance's alpha cut, 2 always cut (a sprite that is not registered).</summary>
		public int SlotCut(int slot) => slot >= 0 && slot < _slotIds.Count && slot < _slotUsed.Length && _slotUsed[slot] ? _slotCut[slot] : 0;
		/// <summary>The slot of the normal map SetTextureNormalMap gave a used texture slot, or -1.</summary>
		public int SlotNormal(int slot) => slot >= 0 && slot < _slotIds.Count && slot < _slotUsed.Length && _slotUsed[slot] ? _slotNorm[slot] : -1;
		/// <summary>How a slot is read: 0 nearest, 1 linear, 2 mipmap. Sprites: 0.</summary>
		internal int SlotFilter(int slot) => slot >= 0 && slot < _slotIds.Count ? _slotFilter[slot] : 0;
		internal int SlotRev(int slot) => _slotRev[slot];
		/// <summary>The slot of texture <paramref name="id"/>, or -1.</summary>
		public int SlotIndex(int id) => id >= 0 && _slotOf.TryGetValue(id, out int k) ? k : -1;
		private int SlotOf(int id) => id < 0 ? -1 : SlotOfKey(id);
		private int SpriteSlotOf(int id) => id < 0 ? -1 : SlotOfKey(SpriteKey | (long)id);
		private int SlotOfKey(long key) {
			if (_slotOf.TryGetValue(key, out int k)) return k;
			k = _slotIds.Count; _slotIds.Add(key); _slotOf[key] = k;
			return k;
		}

		// ── per-object blocks ──
		private sealed class Entry {
			public SceneObject? Obj;
			public int GeomVersion, Kind = -1, N; public double ShadeYaw;
			public bool Baked, Live; public int Pass;
			public int Material;                            // of all its triangles
			public int[]? Parts;                            // of the mesh, null = all
			public readonly double[] Xf = new double[12];   // the transform a baked block was built with
			public bool XfNull;                             // ... none (a sprite block)
			public bool Billboard;                          // the block holds camera-facing sprites, built facing Cam
			public readonly double[] Cam = new double[8];
			public Tree B = new() { Users = 1 };
			public float[] Nodes => B.Nodes; public int NodeCount => B.NodeCount;
			public float[] Tris => B.Tris; public int TriCount => B.TriCount;
			public double GlowR, GlowG, GlowB, GlowSum;   // emission, and its sum times the world area
			public float Glow;
			public int[] Order => B.Order;
			public long[] TexIds => B.TexIds;
			public int NodeBase => B.NodeBase; public int TriBase => B.TriBase;
			public readonly float[] Inst = new float[INST];
			public readonly float[] Box = new float[6];   // world box
		}
		private readonly Dictionary<(int Id, int Group), Entry> _objs = new();
		private readonly List<Entry> _live = new();
		private int _pass;
		private bool _linear;   // object colours through the exact sRGB curve, else power 2.2
		private bool _built;
		private float[] _src = Array.Empty<float>(), _boxes = Array.Empty<float>();
		private float[] _primBuf = Array.Empty<float>(), _instBoxes = Array.Empty<float>(), _tlas = Array.Empty<float>();
		private int[] _instOrder = Array.Empty<int>();
		private readonly HashSet<long> _texSet = new();
		private readonly double[] _cam = { 1, 0, 0, 0, 1, 0, 1, 0 };   // camera right and up axes, right without the roll (x, z), for the sprites that face it

		internal bool Update(Lua3DScene s, bool linear = false) {
			Span<double> cam = stackalloc double[8] { s._Rx, s._Ry, s._Rz, s._Ux, s._Uy, s._Uz, s._Lx, s._Lz };
			return Update(s._objects, s._primitives, s._materials, s.TracedLights(), s._tex, s._sprites, cam, s._rtRanges || linear, linear);
		}

		/// <summary>Bring the arrays up to date with the scene data; the change flags say what moved. Returns
		/// <see cref="Changed"/>. <paramref name="tex"/> and <paramref name="sprites"/> hold the registered textures (with
		/// their SetTextureNormalMap normal maps) and sprites, and <paramref name="cam"/> is the camera's right and up
		/// axes (Rx, Ry, Rz, Ux, Uy, Uz, then x and z of right without the roll) that camera-facing sprites turn to. With <paramref name="ranges"/> the lights keep
		/// their range.</summary>
		internal bool Update(Dictionary<int, SceneObject> objects, List<ScenePrimitive> prims, List<Material> mats,
			List<SceneLight> lights, Dictionary<int, TexEntry> tex, Dictionary<int, TexEntry>? sprites = null,
			ReadOnlySpan<double> cam = default, bool ranges = false, bool linear = false) {
			_linear = linear;
			if (_slotIds.Count > 256 && _slotIds.Count > 4 * _usedSlots) ResetSlots();   // drop slots of textures no longer used
			bool first = !_built; _built = true;
			if (first) MarkAllChanged();
			if (cam.Length >= 6) { cam[..6].CopyTo(_cam); (_cam[6], _cam[7]) = cam.Length >= 8 ? (cam[6], cam[7]) : (cam[0], cam[2]); }
			_pass++;
			bool layout = TakeBuilt() | first | _relayout;
			_relayout = false;
			// ── objects: build or refit the blocks whose geometry changed ──
			foreach (var kv in objects) {
				var o = kv.Value;
				int tris = TriCount(o);
				if (tris == 0) continue;
				if (Parted(o)) foreach (var (m, parts) in Groups(o)) {
					int n = 0;
					foreach (int i in parts) n += PartTris(o, i);
					if (n > 0) Block(o, (kv.Key, m), m, parts, n, ref layout);
				} else Block(o, (kv.Key, Whole), o.Material, null, tris, ref layout);
			}
			List<(int, int)>? gone = null;
			foreach (var kv in _objs) {
				var e = kv.Value;
				if (e.Pass == _pass) continue;
				if (e.Live) { e.Live = false; layout = true; }
				if (!objects.TryGetValue(kv.Key.Id, out var o) || TriCount(o) > 0) (gone ??= new()).Add(kv.Key);   // hidden ones keep their block
			}
			if (gone != null) foreach (var k in gone) if (_objs.Remove(k, out var e)) Leave(e);
			_live.Clear();
			foreach (var e in _objs.Values) if (e.Live) _live.Add(e);
			if (layout) Layout();
			else foreach (var e in _trees) {
				if (!e.Dirty) continue;
				e.Dirty = false;
				if (!Touched.Contains(e)) Touched.Add(e);
				if (NoGeo) continue;
				Array.Copy(e.Nodes, 0, Geo, e.NodeBase * NODE, e.NodeCount * NODE);
				Array.Copy(e.Tris, 0, Geo, TriOff + e.TriBase * TRI, e.TriCount * TRI);
				if (e.Norms != null) Array.Copy(e.Norms, 0, Geo, NormOff + e.TriBase * NRM, e.TriCount * NRM);
				if (!GeoFull) {
					GeoRanges.Add((e.NodeBase * NODE, e.NodeCount * NODE)); GeoRanges.Add((TriOff + e.TriBase * TRI, e.TriCount * TRI));
					if (e.Norms != null) GeoRanges.Add((NormOff + e.TriBase * NRM, e.TriCount * NRM));
				}
			}

			bool nmaps = ReadMaterials(mats);   // they name texture slots too

			// ── lights ──
			NumLight = lights.Count;
			if (FillCompare(ref Lights, lights.Count * LGT, (f) => {
				for (int i = 0; i < lights.Count; i++) {
					var l = lights[i]; int b = i * LGT;
					f[b] = (float)l.X; f[b + 1] = (float)l.Y; f[b + 2] = (float)l.Z; f[b + 3] = ranges ? (float)Math.Max(0, l.Range) : 0;
					f[b + 4] = (float)l.R; f[b + 5] = (float)l.G; f[b + 6] = (float)l.B; f[b + 7] = l.Kind;
					f[b + 8] = (float)l.Dx; f[b + 9] = (float)l.Dy; f[b + 10] = (float)l.Dz; f[b + 12] = (float)l.Ux; f[b + 13] = (float)l.Uy; f[b + 14] = (float)l.Uz;
					var (scale, offset) = l.Cone;
					f[b + 11] = (float)(l.Kind == 2 ? l.HalfW : scale); f[b + 15] = (float)(l.Kind == 2 ? l.HalfH : offset);
				}
			})) LightsChanged = true;

			UpdateTextures(tex, sprites, out bool texNmaps);
			HasNormalMaps = nmaps || texNmaps;

			// ── primitives, instances and the top level ──
			bool sdf = false;
			int np = prims.Count;
			if (_primBuf.Length < np * PRM) _primBuf = new float[np * PRM + PRM * 8];
			for (int i = 0; i < np; i++) {
				var pr = prims[i]; int b = i * PRM;
				bool cube = pr.Kind == 2;
				_primBuf[b] = pr.Kind;
				_primBuf[b + 1] = (float)(cube ? pr.MinX : pr.X); _primBuf[b + 2] = (float)(cube ? pr.MinY : pr.Y); _primBuf[b + 3] = (float)(cube ? pr.MinZ : pr.Z);
				_primBuf[b + 4] = (float)(cube ? pr.MaxX : pr.A); _primBuf[b + 5] = (float)(cube ? pr.MaxY : pr.B); _primBuf[b + 6] = (float)(cube ? pr.MaxZ : pr.C);
				_primBuf[b + 7] = pr.Material; _primBuf[b + 8] = pr.SdfPreset; _primBuf[b + 9] = (float)SdfBound(pr);
				_primBuf[b + 10] = _primBuf[b + 11] = 0;
				if (pr.Kind >= 3) sdf = true;
			}
			HasSdf = sdf;
			BuildGlow(prims);
			bool top = np != NumPrim || !_primBuf.AsSpan(0, np * PRM).SequenceEqual(Top.AsSpan(0, Math.Min(np * PRM, Top.Length)));
			foreach (var e in _live) if (SetInstance(e)) top = true;
			if (layout) top = true;   // another set of live objects, or blocks at new offsets
			if (top || first) BuildTop(np);
			return Changed;
		}

		// triangles and tree of an object, or of its parts with material m
		private void Block(SceneObject o, (int, int) key, int m, List<int>? parts, int tris, ref bool layout) {
			if (!_objs.TryGetValue(key, out var e)) { e = new Entry(); _objs[key] = e; }
			e.Pass = _pass; e.Obj = o; e.Material = m;
			// sprites are built in the world: the transform moves their centres, the camera turns them
			bool baked = o.Kind == 3 || (o.Transform != null && !Invertible(o.Transform));
			bool same = parts == null ? e.Parts == null : e.Parts != null && parts.Count == e.Parts.Length && System.Runtime.InteropServices.CollectionsMarshal.AsSpan(parts).SequenceEqual(e.Parts);
			if (e.NodeCount == 0 && e.B.Work == null || !same || e.GeomVersion != o.GeomVersion || e.ShadeYaw != o.ShadeYaw || e.Kind != o.Kind || e.N != o.N || e.Baked != baked
				|| (baked && !SameXf(e, o.Transform)) || (e.Billboard && !_cam.AsSpan().SequenceEqual(e.Cam))) {
				var was = e.B; int nn = e.NodeCount, nt = e.TriCount; bool smooth = was.Norms != null;
				if (!same) e.Parts = parts?.ToArray();
				if (Share(e, o, baked)) { Stamp(e, o, baked); layout |= e.B != was; }
				else {
					BuildBlock(e, o, baked, tris, same, parts == null ? null : TrisOf(o, parts, tris));
					if (!e.Live || e.B != was || nn != e.NodeCount || nt != e.TriCount || smooth != (e.B.Norms != null)) layout = true;
					else e.B.Dirty = true;
				}
			}
			if (e.NodeCount == 0) {   // a worker builds it
				layout |= e.Live; e.Live = false;
				return;
			}
			if (!e.Live) { e.Live = true; layout = true; }
		}

		/// <summary>Radius around an SDF primitive's centre (Kind 3 torus, Kind 4 presets) that holds all of its surface,
		/// padded so a march that starts on it starts outside; 0 for the other kinds.</summary>
		internal static double SdfBound(ScenePrimitive p) {
			double a = Math.Abs(p.A), b = Math.Abs(p.B), c = Math.Abs(p.C), r;
			if (p.Kind == 3) r = a + b;
			else if (p.Kind != 4) return 0;
			else r = p.SdfPreset switch {
				1 or >= ScenePrimitive.OwnShape => Math.Sqrt(a * a + b * b + c * c),   // rounded box, own shapes: inside the half-extents
				2 or 3 => a + b,                         // torus (R + r), capsule (half-height + radius)
				4 => 2.2 * a,                            // gyroid: cut by a ball of 2.2 A
				_ => a,                                  // sphere, octahedron, gem (the unit gem fits in 0.83)
			};
			return r * 1.001 + 1e-4;
		}

		// ── traversal ──
		// 1/d with no zero component, so a slab test never multiplies 0 by infinity
		private static double SafeInv(double v) => 1.0 / (v >= 0 ? Math.Max(v, 1e-20) : Math.Min(v, -1e-20));
		// entry distance of the ray into the box at f[b], or NoHit when it misses it within [tmin, tmax]
		private static double Slab(float[] f, int b, double ox, double oy, double oz, double ix, double iy, double iz, double tmin, double tmax) {
			double t0x = (f[b] - ox) * ix, t1x = (f[b + 3] - ox) * ix;
			double t0y = (f[b + 1] - oy) * iy, t1y = (f[b + 4] - oy) * iy;
			double t0z = (f[b + 2] - oz) * iz, t1z = (f[b + 5] - oz) * iz;
			double a = Math.Max(Math.Max(Math.Min(t0x, t1x), Math.Min(t0y, t1y)), Math.Max(Math.Min(t0z, t1z), tmin));
			double c = Math.Min(Math.Min(Math.Max(t0x, t1x), Math.Max(t0y, t1y)), Math.Min(Math.Max(t0z, t1z), tmax));
			return a <= c * BoxSlack ? a : NoHit;
		}
		// Moller-Trumbore against triangle k (object space; d need not be unit length, dl is its length), t in (tmin, tmax)
		internal bool TriHit(int k, double ox, double oy, double oz, double dx, double dy, double dz, double dl, double tmin, double tmax,
			out double t, out double u, out double v) {
			var g = Geo; int b = TriOff + k * TRI;
			double e1x = g[b + 3], e1y = g[b + 4], e1z = g[b + 5], e2x = g[b + 6], e2y = g[b + 7], e2z = g[b + 8];
			double px = dy * e2z - dz * e2y, py = dz * e2x - dx * e2z, pz = dx * e2y - dy * e2x;
			double det = e1x * px + e1y * py + e1z * pz;
			t = u = v = 0;
			if (Math.Abs(det) <= DetEps * dl * g[b + 9]) return false;
			double idet = 1.0 / det;
			double tx = ox - g[b], ty = oy - g[b + 1], tz = oz - g[b + 2];
			u = (tx * px + ty * py + tz * pz) * idet; if (u < 0 || u > 1) return false;
			double qx = ty * e1z - tz * e1y, qy = tz * e1x - tx * e1z, qz = tx * e1y - ty * e1x;
			v = (dx * qx + dy * qy + dz * qz) * idet; if (v < 0 || u + v > 1) return false;
			t = (e2x * qx + e2y * qy + e2z * qz) * idet;
			return t > tmin && t < tmax;
		}
		// cosine between the direction d of length dl and triangle k's normal
		private double TriCos(int k, double dx, double dy, double dz, double dl) {
			var g = Geo; int b = TriOff + k * TRI;
			double x = g[b + 4] * g[b + 8] - g[b + 5] * g[b + 7], y = g[b + 5] * g[b + 6] - g[b + 3] * g[b + 8], z = g[b + 3] * g[b + 7] - g[b + 4] * g[b + 6];
			return (x * dx + y * dy + z * dz) / (dl * g[b + 9]);
		}
		// the world ray in instance ib's own space
		internal static void InstRay(float[] f, int ib, double ox, double oy, double oz, double dx, double dy, double dz,
			out double lox, out double loy, out double loz, out double ldx, out double ldy, out double ldz) {
			lox = f[ib] * ox + f[ib + 1] * oy + f[ib + 2] * oz + f[ib + 3];
			loy = f[ib + 4] * ox + f[ib + 5] * oy + f[ib + 6] * oz + f[ib + 7];
			loz = f[ib + 8] * ox + f[ib + 9] * oy + f[ib + 10] * oz + f[ib + 11];
			ldx = f[ib] * dx + f[ib + 1] * dy + f[ib + 2] * dz;
			ldy = f[ib + 4] * dx + f[ib + 5] * dy + f[ib + 6] * dz;
			ldz = f[ib + 8] * dx + f[ib + 9] * dy + f[ib + 10] * dz;
		}
		private bool EmissiveMat(int m) => m >= 0 && m < NumMat && (int)Mats[m * MTL + 3] == RtMaterial.Glow;
		internal bool GlassMat(int m) => m >= 0 && m < NumMat && (int)Mats[m * MTL + 3] == RtMaterial.Glass;
		/// <summary>One face of glass m crossed at cosine c: what is left of the light in vis, per colour. ib: instance in Top,
		/// its own colour counts as in a hit.</summary>
		internal void GlassFace(int m, double c, Span<double> vis, int ib = -1) {
			ref var s = ref SurfaceOf(m);
			if (s.Clear) { for (int i = 0; i < 3; i++) vis[i] *= s.Through; return; }
			double r0 = (s.Ior - 1) / (s.Ior + 1.0), x = 1 - Math.Min(Math.Abs(c), 1), k = s.Through * (1 - r0 * r0) * (1 - x * x * x * x * x);
			double cr = s.R, cg = s.G, cb = s.B;
			if (ib >= 0 && Top[ib + 31] >= 0) { if (s.Old) cr = cg = cb = 1; cr *= Top[ib + 31]; cg *= Top[ib + 32]; cb *= Top[ib + 33]; }
			vis[0] *= cr * k; vis[1] *= cg * k; vis[2] *= cb * k;
		}

		/// <summary>Whether the hit at barycentrics (u, v) of triangle k lands on a hole of its texture or sprite: a texel
		/// whose alpha is under <paramref name="cut"/> (the instance's alpha cut), or any texel of a sprite that is not
		/// registered. The GPU kernel's cutOut.</summary>
		internal bool CutOut(int k, double u, double v, double cut, int map = -1, int mat = -1) {
			if (cut < 0) return false;
			var g = Geo; int b = TriOff + k * TRI;
			int slot = map >= 0 ? map : (int)g[b + 10];
			int mode = SlotCut(slot);
			if (mode == 0) return false;
			if (mode == 2) return true;
			var px = _slotPix[slot]!; int w = _slotW[slot], h = _slotH[slot];
			double c = 1 - u - v;
			double tu = g[b + 12] * c + g[b + 14] * u + g[b + 16] * v, tv = g[b + 13] * c + g[b + 15] * u + g[b + 17] * v;
			if (map >= 0) (tu, tv) = MovedUv(mat, tu, tv);
			int p = px[Raytracer.WrapTexel(tv, h) * w + Raytracer.WrapTexel(tu, w)];
			double a = _slotIds[slot] >= SpriteKey ? ((p >> 24) & 255) / 255.0 : (p < 0 ? 0.0 : 1.0);
			return a < cut;
		}

		/// <summary>uv of the maps of material m.</summary>
		internal (double, double) MovedUv(int m, double u, double v) {
			ref var s = ref SurfaceOf(m);
			return s.Moves ? (s.U.X * u + s.U.Y * v + s.U.Z, s.V.X * u + s.V.Y * v + s.V.Z) : (u, v);
		}

		/// <summary>The nearest triangle a world-space ray hits with t in (tmin, tBest): on a hit tBest becomes its
		/// distance, inst the instance (in top-level order), tri the triangle (index into the triangle region) and
		/// u, v the barycentrics.</summary>
		internal bool ClosestTri(double ox, double oy, double oz, double dx, double dy, double dz, double tmin, ref double tBest,
			out int hInst, out int hTri, out double hu, out double hv) {
			hInst = -1; hTri = -1; hu = 0; hv = 0;
			if (NumInst == 0) return false;
			if (_flat) return FlatClosest(ox, oy, oz, dx, dy, dz, tmin, ref tBest, out hInst, out hTri, out hu, out hv);
			var top = Top; var geo = Geo;
			Span<int> st = stackalloc int[Stack]; int sp = 0, node = 0;
			double ix = SafeInv(dx), iy = SafeInv(dy), iz = SafeInv(dz);
			while (true) {
				int b = TlasOff + node * NODE;
				int cnt = (int)top[b + 7];
				if (cnt > 0) {
					int first = (int)top[b + 6];
					for (int k = 0; k < cnt; k++) {
						int ib = InstOff + (first + k) * INST;
						InstRay(top, ib, ox, oy, oz, dx, dy, dz, out double lox, out double loy, out double loz, out double ldx, out double ldy, out double ldz);
						double lix = SafeInv(ldx), liy = SafeInv(ldy), liz = SafeInv(ldz);
						double dl = Math.Sqrt(ldx * ldx + ldy * ldy + ldz * ldz);
						int nb = (int)top[ib + 21], tb = (int)top[ib + 22];
						double cut = top[ib + 37]; int map = (int)top[ib + 39], mat = (int)top[ib + 23];
						if (Slab(geo, nb * NODE, lox, loy, loz, lix, liy, liz, tmin, tBest) >= NoHit) continue;
						int bas = sp, bn = 0;
						while (true) {
							int c = (nb + bn) * NODE;
							int bc = (int)geo[c + 7], bf = (int)geo[c + 6];
							if (bc > 0) {
								for (int j = 0; j < bc; j++) {
									if (TriHit(tb + bf + j, lox, loy, loz, ldx, ldy, ldz, dl, tmin, tBest, out double tt, out double uu, out double vv)
										&& !CutOut(tb + bf + j, uu, vv, cut, map, mat)) {
										tBest = tt; hInst = first + k; hTri = tb + bf + j; hu = uu; hv = vv;
									}
								}
							} else {
								double d1 = Slab(geo, (nb + bf) * NODE, lox, loy, loz, lix, liy, liz, tmin, tBest);
								double d2 = Slab(geo, (nb + bf + 1) * NODE, lox, loy, loz, lix, liy, liz, tmin, tBest);
								int n1 = bf, n2 = bf + 1;
								if (d2 < d1) { (d1, d2) = (d2, d1); n1 = bf + 1; n2 = bf; }
								if (d1 < NoHit) {
									if (d2 < NoHit && sp < Stack) st[sp++] = n2;
									bn = n1; continue;
								}
							}
							if (sp == bas) break;
							bn = st[--sp];
						}
					}
				} else {
					int l = (int)top[b + 6];
					double d1 = Slab(top, TlasOff + l * NODE, ox, oy, oz, ix, iy, iz, tmin, tBest);
					double d2 = Slab(top, TlasOff + (l + 1) * NODE, ox, oy, oz, ix, iy, iz, tmin, tBest);
					int n1 = l, n2 = l + 1;
					if (d2 < d1) { (d1, d2) = (d2, d1); n1 = l + 1; n2 = l; }
					if (d1 < NoHit) {
						if (d2 < NoHit && sp < Stack) st[sp++] = n2;
						node = n1; continue;
					}
				}
				if (sp == 0) break;
				node = st[--sp];
			}
			return hInst >= 0;
		}

		/// <summary>Whether a world-space ray hits any triangle with t in (tmin, tmax). The holes of textures and sprites
		/// let it through, and with <paramref name="passEmissive"/> so do instances with an emissive material (on a ray
		/// toward a light they stand for). With <paramref name="vis"/> (3 numbers) glass lets it through too, and vis is
		/// multiplied by what each face leaves of it.</summary>
		internal bool AnyTri(double ox, double oy, double oz, double dx, double dy, double dz, double tmin, double tmax, bool passEmissive, Span<double> vis = default) {
			if (NumInst == 0) return false;
			if (_flat) return FlatAny(ox, oy, oz, dx, dy, dz, tmin, tmax, passEmissive, vis);
			var top = Top; var geo = Geo;
			Span<int> st = stackalloc int[Stack]; int sp = 0, node = 0;
			double ix = SafeInv(dx), iy = SafeInv(dy), iz = SafeInv(dz);
			while (true) {
				int b = TlasOff + node * NODE;
				int cnt = (int)top[b + 7];
				if (cnt > 0) {
					int first = (int)top[b + 6];
					for (int k = 0; k < cnt; k++) {
						int ib = InstOff + (first + k) * INST;
						if (passEmissive && (top[ib + 38] < -1.5f || EmissiveMat((int)top[ib + 23]))) continue;
						bool glass = vis.Length > 0 && GlassMat((int)top[ib + 23]);
						InstRay(top, ib, ox, oy, oz, dx, dy, dz, out double lox, out double loy, out double loz, out double ldx, out double ldy, out double ldz);
						double lix = SafeInv(ldx), liy = SafeInv(ldy), liz = SafeInv(ldz);
						double dl = Math.Sqrt(ldx * ldx + ldy * ldy + ldz * ldz);
						int nb = (int)top[ib + 21], tb = (int)top[ib + 22];
						double cut = top[ib + 37]; int map = (int)top[ib + 39], mat = (int)top[ib + 23];
						if (Slab(geo, nb * NODE, lox, loy, loz, lix, liy, liz, tmin, tmax) >= NoHit) continue;
						int bas = sp, bn = 0;
						while (true) {
							int c = (nb + bn) * NODE;
							int bc = (int)geo[c + 7], bf = (int)geo[c + 6];
							if (bc > 0) {
								for (int j = 0; j < bc; j++)
									if (TriHit(tb + bf + j, lox, loy, loz, ldx, ldy, ldz, dl, tmin, tmax, out _, out double uu, out double vv)
										&& !CutOut(tb + bf + j, uu, vv, cut, map, mat)) {
										if (!glass) return true;
										GlassFace((int)top[ib + 23], TriCos(tb + bf + j, ldx, ldy, ldz, dl), vis, ib);
									}
							} else {
								bool h1 = Slab(geo, (nb + bf) * NODE, lox, loy, loz, lix, liy, liz, tmin, tmax) < NoHit;
								bool h2 = Slab(geo, (nb + bf + 1) * NODE, lox, loy, loz, lix, liy, liz, tmin, tmax) < NoHit;
								if (h1 || h2) {
									if (h1 && h2 && sp < Stack) st[sp++] = bf + 1;
									bn = h1 ? bf : bf + 1; continue;
								}
							}
							if (sp == bas) break;
							bn = st[--sp];
						}
					}
				} else {
					int l = (int)top[b + 6];
					bool h1 = Slab(top, TlasOff + l * NODE, ox, oy, oz, ix, iy, iz, tmin, tmax) < NoHit;
					bool h2 = Slab(top, TlasOff + (l + 1) * NODE, ox, oy, oz, ix, iy, iz, tmin, tmax) < NoHit;
					if (h1 || h2) {
						if (h1 && h2 && sp < Stack) st[sp++] = l + 1;
						node = h1 ? l : l + 1; continue;
					}
				}
				if (sp == 0) break;
				node = st[--sp];
			}
			return false;
		}

		// write n floats with fill into a scratch copy and swap it in when they differ from arr
		private float[] _cmp = Array.Empty<float>();
		private bool FillCompare(ref float[] arr, int n, Action<float[]> fill) {
			if (_cmp.Length < Math.Max(1, n)) _cmp = new float[Math.Max(1, n)];
			fill(_cmp);
			if (arr.Length >= n && _cmp.AsSpan(0, n).SequenceEqual(arr.AsSpan(0, n)) && arr.Length < 2 * n + 64) return false;
			if (arr.Length < Math.Max(1, n) || arr.Length >= 2 * n + 64) arr = new float[Math.Max(1, n)];
			Array.Copy(_cmp, arr, n);
			return true;
		}

		private void UpdateTextures(Dictionary<int, TexEntry> tex, Dictionary<int, TexEntry>? sprites,
			out bool texNmaps) {
			int n0 = _slotIds.Count;
			var used = new bool[n0];
			foreach (var e in _live) foreach (long key in e.TexIds) used[_slotOf[key]] = true;
			for (int i = 0; i < NumMat; i++) {
				ref var m = ref Surfaces[i];
				Use(m.Map); Use(m.NormalMap); Use(m.RoughMap); Use(m.GlowMap);
			}
			void Use(int id) { if (id >= 0) used[_slotOf[id]] = true; }
			// the normal maps SetTextureNormalMap gave the used textures (their slots may be new)
			var norm = new int[n0];
			texNmaps = false;
			for (int k = 0; k < n0; k++) {
				norm[k] = -1;
				long key = _slotIds[k];
				if (used[k] && key < SpriteKey && tex.TryGetValue((int)key, out var te) && te.Normal >= 0) {
					norm[k] = SlotOf(te.Normal); texNmaps = true;
				}
			}
			int n = _slotIds.Count;
			if (n > n0) Array.Resize(ref used, n);
			for (int k = 0; k < n0; k++) if (norm[k] >= 0) used[norm[k]] = true;
			if (_slotPix.Length < n) {
				int cap = Math.Max(n, _slotPix.Length * 2 + 8);
				Array.Resize(ref _slotPix, cap); Array.Resize(ref _slotW, cap); Array.Resize(ref _slotH, cap);
				Array.Resize(ref _slotRev, cap); Array.Resize(ref _slotUsed, cap); Array.Resize(ref _slotCut, cap);
				Array.Resize(ref _slotNorm, cap); Array.Resize(ref _slotFilter, cap);
				TexLayoutChanged = true;
			}
			_usedSlots = 0;
			bool cutout = false, textures = false;
			for (int k = 0; k < n; k++) {
				long key = _slotIds[k]; bool sprite = key >= SpriteKey; int id = (int)(key & 0xFFFFFFFFL);
				int[]? px = null; int w = 0, h = 0, rev = 0; byte filter = 0;
				if (used[k]) {
					_usedSlots++;
					var reg = sprite ? sprites : tex;
					if (reg != null && reg.TryGetValue(id, out var te) && te.Pix != null) { px = te.Pix; w = te.W; h = te.H; rev = te.Rev; if (!sprite) filter = (byte)te.Filter; }
				}
				bool fresh = used[k] != _slotUsed[k] || !ReferenceEquals(px, _slotPix[k]) || rev != _slotRev[k] || w != _slotW[k] || h != _slotH[k];
				if (used[k] != _slotUsed[k] || (px == null) != (_slotPix[k] == null) || w != _slotW[k] || h != _slotH[k]) TexLayoutChanged = true;
				else if (px != null && (!ReferenceEquals(px, _slotPix[k]) || rev != _slotRev[k])) TexDirty.Add(k);
				byte mode = fresh ? CutMode(used[k], sprite, px, w * h) : _slotCut[k];
				int nm = k < n0 ? norm[k] : -1;
				if (mode != _slotCut[k] || nm != _slotNorm[k] || filter != _slotFilter[k]) SlotInfoChanged = true;
				if (mode != 0) cutout = true;
				if (px != null) textures = true;
				_slotUsed[k] = used[k]; _slotPix[k] = px; _slotW[k] = w; _slotH[k] = h; _slotRev[k] = rev; _slotCut[k] = mode; _slotNorm[k] = nm; _slotFilter[k] = filter;
			}
			for (int k = n; k < _slotPix.Length; k++) {
				if (_slotUsed[k] || _slotPix[k] != null) TexLayoutChanged = true;
				_slotUsed[k] = false; _slotPix[k] = null; _slotW[k] = _slotH[k] = _slotRev[k] = 0; _slotCut[k] = 0; _slotNorm[k] = -1; _slotFilter[k] = 0;
			}
			if (TexLayoutChanged) TexDirty.Clear();
			HasCutout = cutout; HasTextures = textures;
		}

		// a used slot's cut mode (see SlotCut): a texture with negative texels or a sprite with texels that are not fully
		// opaque has holes; a sprite with no pixels is never hit
		private static byte CutMode(bool used, bool sprite, int[]? px, int n) {
			if (!used) return 0;
			if (px == null) return (byte)(sprite ? 2 : 0);
			if (sprite) { for (int i = 0; i < n; i++) if ((uint)px[i] < 0xFF000000u) return 1; }
			else { for (int i = 0; i < n; i++) if (px[i] < 0) return 1; }
			return 0;
		}

		// ── one object's block ──
		private static float Down(double v) { float f = (float)v; return f > v ? MathF.BitDecrement(f) : f; }
		private static float Up(double v) { float f = (float)v; return f < v ? MathF.BitIncrement(f) : f; }
		/// <summary>A colour channel (0..1) as linear light, through gamma 2.2 like the GPU kernel's pow; below 0 counts as 0.</summary>
		internal static double Srgb(double c) => Math.Pow(c < 0 ? 0 : c, 2.2);
		/// <summary>The same through the exact sRGB curve, as curve.glsl has it.</summary>
		internal static double SrgbExact(double c) => c < 0.04045 ? Math.Max(c, 0) / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
		private double Light(double c) => _linear ? SrgbExact(c) : Srgb(c);

		// triangle j of the source list: corners, uvs, shade, slot; its box (outward-rounded around what is stored) goes to _boxes
		private void Emit(int j, double ax, double ay, double az, double bx, double by, double bz, double cx, double cy, double cz,
			double u0, double v0, double u1, double v1, double u2, double v2, double shade, int slot) {
			var f = _src; int b = j * TRI, q = j * 6;
			double e1x = bx - ax, e1y = by - ay, e1z = bz - az, e2x = cx - ax, e2y = cy - ay, e2z = cz - az;
			if (!(double.IsFinite(ax + ay + az + e1x + e1y + e1z + e2x + e2y + e2z))) {
				Array.Clear(f, b, TRI); f[b + 10] = -1;   // a never-hit triangle (zero area) at the origin
				Array.Clear(_boxes, q, 6);
				return;
			}
			f[b] = (float)ax; f[b + 1] = (float)ay; f[b + 2] = (float)az;
			f[b + 3] = (float)e1x; f[b + 4] = (float)e1y; f[b + 5] = (float)e1z;
			f[b + 6] = (float)e2x; f[b + 7] = (float)e2y; f[b + 8] = (float)e2z;
			f[b + 10] = slot; f[b + 11] = (float)shade;
			f[b + 12] = (float)u0; f[b + 13] = (float)v0; f[b + 14] = (float)u1; f[b + 15] = (float)v1; f[b + 16] = (float)u2; f[b + 17] = (float)v2;
			// the triangle as the intersection tests see it: the stored corner plus the stored edges
			double sx = f[b], sy = f[b + 1], sz = f[b + 2];
			double px = sx + f[b + 3], py = sy + f[b + 4], pz = sz + f[b + 5], rx = sx + f[b + 6], ry = sy + f[b + 7], rz = sz + f[b + 8];
			double nx = (double)f[b + 4] * f[b + 8] - (double)f[b + 5] * f[b + 7];
			double ny = (double)f[b + 5] * f[b + 6] - (double)f[b + 3] * f[b + 8];
			double nz = (double)f[b + 3] * f[b + 7] - (double)f[b + 4] * f[b + 6];
			f[b + 9] = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
			var bx2 = _boxes;
			bx2[q] = Down(Math.Min(sx, Math.Min(px, rx))); bx2[q + 1] = Down(Math.Min(sy, Math.Min(py, ry))); bx2[q + 2] = Down(Math.Min(sz, Math.Min(pz, rz)));
			bx2[q + 3] = Up(Math.Max(sx, Math.Max(px, rx))); bx2[q + 4] = Up(Math.Max(sy, Math.Max(py, ry))); bx2[q + 5] = Up(Math.Max(sz, Math.Max(pz, rz)));
		}

		private static void Xf(double[]? t, double x, double y, double z, out double ox, out double oy, out double oz) {
			if (t == null) { ox = x; oy = y; oz = z; return; }
			ox = t[0] * x + t[1] * y + t[2] * z + t[3];
			oy = t[4] * x + t[5] * y + t[6] * z + t[7];
			oz = t[8] * x + t[9] * y + t[10] * z + t[11];
		}

		// the triangles an object gives the tracers: 0 when it is hidden or empty, or a sprite object faded past the
		// alpha cut. Ground-flat sprites (billboard 3) and blended sprite quads are shadow and decal stand-ins, and
		// sprites without a sprite id draw nothing: none of them is traced (the tracers cast real shadows).
		private static int TriCount(SceneObject o) {
			if (!o.Visible || o.N <= 0 || o.Kind < 0 || o.Kind > 4) return 0;
			if (o.Kind == 2) return o.N;
			if (o.Kind < 3) return o.N * 2;
			if (AlphaCut(o) > 1) return 0;
			int n = 0; var d = o.D;
			if (o.Kind == 3) {
				for (int i = 0; i < o.N; i++) {
					int k = i * PrimLayout.SpriteStride;
					if ((int)d[k + PrimLayout.SpriteBillboard] != 3 && (int)d[k + PrimLayout.SpriteId] >= 0) n += 2;
				}
			} else {
				for (int i = 0; i < o.N; i++) {
					int k = i * PrimLayout.SpriteQuadStride;
					if ((int)d[k + PrimLayout.SpriteQuadId] >= 0 && d[k + PrimLayout.SpriteQuadCutout] != 0) n += 2;
				}
			}
			return n;
		}

		// the alpha a texel needs to be hit: the rasterizer's alpha test, which for sprites scales the texel alpha by the
		// object's alpha (ObjSetPass)
		private static double AlphaCut(SceneObject o) => o.Kind >= 3 ? 0.5 * 255.0 / Math.Max(o.A, 1) : 0.5;

		// pick: triangles of D, null = all
		private void BuildBlock(Entry e, SceneObject o, bool baked, int nt, bool same, int[]? pick = null) {
			if (_src.Length < nt * TRI) _src = new float[nt * TRI];
			if (_boxes.Length < nt * 6) _boxes = new float[nt * 6];
			_texSet.Clear();
			e.Billboard = false;
			bool had = o.HoldsCopy;
			var d = o.D; var t = baked ? o.Transform : null;
			if (o.Kind == 3) {
				// a sprite stands with its foot at its centre (moved by the transform) and turns as the rasterizer turns it:
				// fixed in the XY plane (billboard 0), upright facing the camera (1), or facing it fully (2)
				var cam = _cam; int j = 0;
				for (int i = 0; i < o.N; i++) {
					int k = i * PrimLayout.SpriteStride, sid = (int)d[k + PrimLayout.SpriteId], bb = (int)d[k + PrimLayout.SpriteBillboard];
					if (bb == 3 || sid < 0) continue;
					_texSet.Add(SpriteKey | (long)sid);
					int slot = SpriteSlotOf(sid);
					Xf(o.Transform, d[k], d[k + 1], d[k + 2], out double cx, out double cy, out double cz);
					double rx = 1, ry = 0, rz = 0, ux = 0, uy = 1, uz = 0;
					if (bb == 2) { rx = cam[0]; ry = cam[1]; rz = cam[2]; ux = cam[3]; uy = cam[4]; uz = cam[5]; e.Billboard = true; }
					else if (bb == 1) {
						rx = cam[6]; rz = cam[7]; double rl = Math.Sqrt(rx * rx + rz * rz);
						if (rl > 1e-6) { rx /= rl; rz /= rl; }
						e.Billboard = true;
					}
					double hw = d[k + PrimLayout.SpriteW] * 0.5, hh = d[k + PrimLayout.SpriteH];
					double ax = cx - rx * hw, ay = cy - ry * hw, az = cz - rz * hw, bx = cx + rx * hw, by = cy + ry * hw, bz = cz + rz * hw;
					double tx = ux * hh, ty = uy * hh, tz = uz * hh;
					Emit(j++, ax, ay, az, bx, by, bz, bx + tx, by + ty, bz + tz, 0, 1, 1, 1, 1, 0, 1, slot);
					Emit(j++, ax, ay, az, bx + tx, by + ty, bz + tz, ax + tx, ay + ty, az + tz, 0, 1, 1, 0, 0, 0, 1, slot);
				}
				if (e.Billboard) Array.Copy(cam, e.Cam, 8);
			} else if (o.Kind == 4) {
				// a sprite on four given corners, mapped like a textured quad over the whole sprite (cut-out ones only)
				int j = 0;
				for (int i = 0; i < o.N; i++) {
					int k = i * PrimLayout.SpriteQuadStride, sid = (int)d[k + PrimLayout.SpriteQuadId];
					if (sid < 0 || d[k + PrimLayout.SpriteQuadCutout] == 0) continue;
					_texSet.Add(SpriteKey | (long)sid);
					int slot = SpriteSlotOf(sid);
					Xf(t, d[k], d[k + 1], d[k + 2], out double x0, out double y0, out double z0);
					Xf(t, d[k + 3], d[k + 4], d[k + 5], out double x1, out double y1, out double z1);
					Xf(t, d[k + 6], d[k + 7], d[k + 8], out double x2, out double y2, out double z2);
					Xf(t, d[k + 9], d[k + 10], d[k + 11], out double x3, out double y3, out double z3);
					Emit(j++, x0, y0, z0, x1, y1, z1, x2, y2, z2, 0, 1, 1, 1, 1, 0, 1, slot);
					Emit(j++, x0, y0, z0, x2, y2, z2, x3, y3, z3, 0, 1, 1, 0, 0, 0, 1, slot);
				}
			} else if (o.Kind == 0) {
				for (int i = 0; i < o.N; i++) {
					int k = i * PrimLayout.TexQuadStride; int texId = (int)d[k + PrimLayout.TexQuadTex];
					if (texId >= 0) _texSet.Add(texId);
					int slot = SlotOf(texId);
					double uMax = d[k + PrimLayout.TexQuadUMax], vMax = d[k + PrimLayout.TexQuadVMax], shade = d[k + PrimLayout.TexQuadShade];
					Xf(t, d[k], d[k + 1], d[k + 2], out double x0, out double y0, out double z0);
					Xf(t, d[k + 3], d[k + 4], d[k + 5], out double x1, out double y1, out double z1);
					Xf(t, d[k + 6], d[k + 7], d[k + 8], out double x2, out double y2, out double z2);
					Xf(t, d[k + 9], d[k + 10], d[k + 11], out double x3, out double y3, out double z3);
					Emit(2 * i, x0, y0, z0, x1, y1, z1, x2, y2, z2, 0, vMax, uMax, vMax, uMax, 0, shade, slot);
					Emit(2 * i + 1, x0, y0, z0, x2, y2, z2, x3, y3, z3, 0, vMax, uMax, 0, 0, 0, shade, slot);
				}
			} else if (o.Kind == 1) {
				for (int i = 0; i < o.N; i++) {
					int k = i * PrimLayout.FlatQuadStride;
					Xf(t, d[k], d[k + 1], d[k + 2], out double x0, out double y0, out double z0);
					Xf(t, d[k + 3], d[k + 4], d[k + 5], out double x1, out double y1, out double z1);
					Xf(t, d[k + 6], d[k + 7], d[k + 8], out double x2, out double y2, out double z2);
					Xf(t, d[k + 9], d[k + 10], d[k + 11], out double x3, out double y3, out double z3);
					Emit(2 * i, x0, y0, z0, x1, y1, z1, x2, y2, z2, 0, 0, 0, 0, 0, 0, 1, -1);
					Emit(2 * i + 1, x0, y0, z0, x2, y2, z2, x3, y3, z3, 0, 0, 0, 0, 0, 0, 1, -1);
				}
			} else {
				for (int i = 0; i < nt; i++) {
					int k = (pick?[i] ?? i) * PrimLayout.TexTriStride; int texId = (int)d[k + PrimLayout.TexTriTex];
					if (texId >= 0) _texSet.Add(texId);
					Xf(t, d[k], d[k + 1], d[k + 2], out double x0, out double y0, out double z0);
					Xf(t, d[k + 5], d[k + 6], d[k + 7], out double x1, out double y1, out double z1);
					Xf(t, d[k + 10], d[k + 11], d[k + 12], out double x2, out double y2, out double z2);
					Emit(i, x0, y0, z0, x1, y1, z1, x2, y2, z2, d[k + 3], d[k + 4], d[k + 8], d[k + 9], d[k + 13], d[k + 14], d[k + PrimLayout.TexTriShade], SlotOf(texId));
				}
			}
			float[]? norms = null;
			if (o.Kind == 2 && o.VnOn && o.VN != null && !baked) {
				norms = new float[nt * NRM];
				for (int j = 0; j < nt; j++) PackNormals(o.VN, (pick?[j] ?? j) * 12, norms, j * NRM);
			}
			if (o.Mesh != null && !had) o.DropExpanded();
			var texIds = _texSet.Count == 0 ? Array.Empty<long>() : new long[_texSet.Count];
			_texSet.CopyTo(texIds);
			// same triangles in the same order as last time: refit the tree, unless that made it much worse
			var b = e.B; bool refit = same && b.NodeCount > 0 && b.TriCount == nt && e.Kind == o.Kind && e.Baked == baked, worse = false;
			bool busy = b.Work != null, late = !Wait && nt >= WorkerTris && !busy;
			if (busy && b.Work!.Src != null) { b.Work = null; refit = false; }
			Stamp(e, o, baked);
			if (refit) {
				if (b.Kept) { b.Nodes = b.Nodes.AsSpan(0, b.NodeCount * NODE).ToArray(); b.Order = (int[])b.Order.Clone(); b.Kept = false; }
				Refit(b.Nodes, b.NodeCount, _boxes, b.Order);
				worse = NodeAreaSum(b.Nodes, b.NodeCount) > 1.5 * b.Cost0;
				if (worse && !busy && !late) refit = false;
				else Refits++;
			}
			if (!refit && !TakeKept(b, nt)) {
				if (late) { Begin(b, nt, _src.AsSpan(0, nt * TRI).ToArray(), norms, texIds); return; }
				if (b.Kept) { b.Nodes = Array.Empty<float>(); b.Order = Array.Empty<int>(); b.Kept = false; }
				if (b.Order.Length < nt) b.Order = new int[nt];
				b.NodeCount = Build(_boxes, nt, b.Order, ref b.Nodes, BlasDepth);
				b.Cost0 = NodeAreaSum(b.Nodes, b.NodeCount);
				Builds++;
				Keep(b);
			}
			if (!refit) b.Work = null;
			b.TexIds = texIds;
			Fill(b, _src, norms, nt);
			if (refit && worse && late) Begin(b, nt, null, null, texIds);
		}

		// three corners of (shade, x, y, z): each normal on an octahedron, 12 bits a side, one whole number under 2^24
		private static void PackNormals(double[] vn, int from, float[] to, int at) {
			for (int c = 0; c < 3; c++) {
				double x = vn[from + c * 4 + 1], y = vn[from + c * 4 + 2], z = vn[from + c * 4 + 3], l = Math.Abs(x) + Math.Abs(y) + Math.Abs(z);
				if (!(l > 1e-12) || !double.IsFinite(l)) { to[at] = -1; return; }
				x /= l; y /= l;
				if (z < 0) { double ox = x; x = (1 - Math.Abs(y)) * (x < 0 ? -1 : 1); y = (1 - Math.Abs(ox)) * (y < 0 ? -1 : 1); }
				to[at + c] = (float)(Math.Round((x + 1) * 2047.5) * 4096 + Math.Round((y + 1) * 2047.5));
			}
		}
		/// <summary>A normal stored by PackNormals.</summary>
		internal static (double x, double y, double z) UnpackNormal(float f) {
			double a = Math.Floor(f / 4096.0), x = a / 2047.5 - 1, y = (f - a * 4096) / 2047.5 - 1, z = 1 - Math.Abs(x) - Math.Abs(y), t = Math.Max(-z, 0);
			x -= t * Math.Sign(x); y -= t * Math.Sign(y);
			double l = 1 / Math.Sqrt(x * x + y * y + z * z);
			return (x * l, y * l, z * l);
		}

		// ── emissive triangles, boxes and tori as lights ──
		private readonly List<(double sum, Entry? e, int prim)> _glows = new();
		private float[] _glowBuf = Array.Empty<float>();
		private void BuildGlow(List<ScenePrimitive> prims) {
			_glows.Clear();
			foreach (var e in _live) {
				if (Dark != null && Dark.TryGetValue(e.Obj!, out e.Glow)) continue;
				e.Glow = 0;
				if (!GlowColour(e) || e.TriCount > MaxGlow) continue;
				double area = 0;
				for (int j = 0; j < e.TriCount; j++) { GlowTri(e, j, out _, out var a, out var b); area += Area(a, b); }
				double sum = area * (e.GlowR + e.GlowG + e.GlowB);
				if (sum > 0 && double.IsFinite(sum)) _glows.Add((sum, e, -1));
			}
			for (int i = 0; i < prims.Count; i++) {
				var p = prims[i];
				if (p.Kind != 2 && !Torus(p) || SurfaceOf(p.Material) is not { Kind: RtMaterial.Glow } m) continue;
				double x = p.MaxX - p.MinX, y = p.MaxY - p.MinY, z = p.MaxZ - p.MinZ, sum = (double)m.ER + m.EG + m.EB;
				sum *= p.Kind == 2 ? 2 * (x * y + y * z + z * x) : 4 * Math.PI * Math.PI * p.A * p.B;
				if (x >= 0 && y >= 0 && z >= 0 && sum > 0 && double.IsFinite(sum)) _glows.Add((sum, null, i));
			}
			// the brightest that fit
			_glows.Sort((a, b) => b.sum.CompareTo(a.sum));
			int n = 0, kept = 0; double all = 0;
			for (int i = 0; i < _glows.Count; i++) {
				var g = _glows[i];
				int c = g.e?.TriCount ?? (Torus(prims[g.prim]) ? 1 : 12);
				if (n + c > MaxGlow) continue;
				_glows[kept++] = g; n += c; all += g.sum;
			}
			if (_glowBuf.Length < n * TGLOW) _glowBuf = new float[n * TGLOW];
			int at = 0; double done = 0;
			void Add(Vector3d a, Vector3d e1, Vector3d e2, double r, double g, double b, int box = 0) {
				var f = _glowBuf; double from = done / all; done += Area(e1, e2) * (r + g + b);
				f[at] = (float)a.X; f[at + 1] = (float)a.Y; f[at + 2] = (float)a.Z; f[at + 3] = (float)(done / all);
				f[at + 4] = (float)e1.X; f[at + 5] = (float)e1.Y; f[at + 6] = (float)e1.Z; f[at + 7] = (float)r;
				f[at + 8] = (float)e2.X; f[at + 9] = (float)e2.Y; f[at + 10] = (float)e2.Z; f[at + 11] = (float)g;
				f[at + 12] = (float)b; f[at + 13] = (float)((r + g + b) / all); f[at + 14] = (float)from; f[at + 15] = box;
				at += TGLOW;
			}
			for (int k = 0; k < kept; k++) {
				var (_, e, i) = _glows[k];
				if (e != null) {
					e.Glow = (float)((e.GlowR + e.GlowG + e.GlowB) / all);
					for (int j = 0; j < e.TriCount; j++) { GlowTri(e, j, out var a, out var b, out var c); Add(a, b, c, e.GlowR, e.GlowG, e.GlowB); }
					continue;
				}
				var p = prims[i]; var m = SurfaceOf(p.Material);
				double r = m.ER, g = m.EG, bl = m.EB;
				_primBuf[i * PRM + 10] = (float)((r + g + bl) / all);
				if (Torus(p)) {   // centre, share, (R, r, axis), and a mark at the end
					var f = _glowBuf; double from = done / all; done += _glows[k].sum;
					f[at] = (float)p.X; f[at + 1] = (float)p.Y; f[at + 2] = (float)p.Z; f[at + 3] = (float)(done / all);
					f[at + 4] = (float)p.A; f[at + 5] = (float)p.B; f[at + 6] = (int)p.C is 0 or 2 ? (int)p.C : 1; f[at + 7] = (float)r;
					f[at + 8] = f[at + 9] = f[at + 10] = 0; f[at + 11] = (float)g; f[at + 12] = (float)bl;
					f[at + 13] = (float)((r + g + bl) / all); f[at + 14] = (float)from; f[at + 15] = 1;
					at += TGLOW;
					continue;
				}
				Vector3d lo = new(p.MinX, p.MinY, p.MinZ), hi = new(p.MaxX, p.MaxY, p.MaxZ), x = new(hi.X - lo.X, 0, 0), y = new(0, hi.Y - lo.Y, 0), z = new(0, 0, hi.Z - lo.Z);
				foreach (var (u, v) in new[] { (x, y), (y, z), (z, x) }) {   // e1 x e2 points out of the box
					Add(lo, v, u, r, g, bl, i + 2); Add(new(lo.X + u.X + v.X, lo.Y + u.Y + v.Y, lo.Z + u.Z + v.Z), new(-v.X, -v.Y, -v.Z), new(-u.X, -u.Y, -u.Z), r, g, bl, i + 2);
					Add(hi, new(-u.X, -u.Y, -u.Z), new(-v.X, -v.Y, -v.Z), r, g, bl, i + 2); Add(new(hi.X - u.X - v.X, hi.Y - u.Y - v.Y, hi.Z - u.Z - v.Z), u, v, r, g, bl, i + 2);
				}
			}
			if (n > 0) _glowBuf[at - TGLOW + 3] = 1;
			if (n != NumGlow || !_glowBuf.AsSpan(0, at).SequenceEqual(Glow.AsSpan(0, Math.Min(at, Glow.Length)))) {
				if (Glow.Length < at) Glow = new float[at];
				Array.Copy(_glowBuf, Glow, at); NumGlow = n; GlowChanged = true;
			}
		}
		private static bool Torus(ScenePrimitive p) => p.Kind == 3 && p.B > 0 && p.A > p.B;
		private readonly record struct Vector3d(double X, double Y, double Z);
		private static double Area(Vector3d a, Vector3d b) {
			double x = a.Y * b.Z - a.Z * b.Y, y = a.Z * b.X - a.X * b.Z, z = a.X * b.Y - a.Y * b.X;
			return 0.5 * Math.Sqrt(x * x + y * y + z * z);
		}
		// triangle j of a block in the world: corner and edges
		private static void GlowTri(Entry e, int j, out Vector3d a, out Vector3d e1, out Vector3d e2) {
			var f = e.Tris; int b = j * TRI; var t = e.Baked ? null : e.Obj!.Transform;
			Vector3d Turn(double x, double y, double z, double w) => t == null ? new(x, y, z)
				: new(t[0] * x + t[1] * y + t[2] * z + t[3] * w, t[4] * x + t[5] * y + t[6] * z + t[7] * w, t[8] * x + t[9] * y + t[10] * z + t[11] * w);
			a = Turn(f[b], f[b + 1], f[b + 2], 1); e1 = Turn(f[b + 3], f[b + 4], f[b + 5], 0); e2 = Turn(f[b + 6], f[b + 7], f[b + 8], 0);
		}
		// the object's emission, when it is the same everywhere
		private bool GlowColour(Entry e) {
			var o = e.Obj!; var m = SurfaceOf(e.Material); bool none = e.Material < 0 || e.Material >= NumMat;
			foreach (long key in e.TexIds) if (SlotCut(_slotOf[key]) != 0) return false;   // rays pass its holes
			if (m.Map >= 0 && SlotCut(SlotIndex(m.Map)) != 0) return false;
			double r = m.ER, g = m.EG, b = m.EB;
			if (m.GlowMap >= 0 && !m.Old && r + g + b > 0) return false;
			bool unlit = m.Kind == RtMaterial.Unlit;
			if (o.EmR > 0 || o.EmG > 0 || o.EmB > 0 || unlit) {
				double cr, cg, cb, one = unlit ? 1 : 0;
				if (o.FlatR >= 0 && (!none || e.TexIds.Length == 0)) { (cr, cg, cb) = Rgb(o.FlatR, o.FlatG, o.FlatB, m.Old); if (!m.Old) { cr *= m.R; cg *= m.G; cb *= m.B; } }
				else if (!m.Old) {
					if (m.Map >= 0 || e.TexIds.Length > 0) return false;
					(cr, cg, cb) = OwnColour(o); cr *= m.R; cg *= m.G; cb *= m.B;
				} else if (e.TexIds.Length > 0 && (none || m.Map >= 0)) return false;
				else if (!none) { cr = m.R; cg = m.G; cb = m.B; }
				else (cr, cg, cb) = Rgb(o.R / 255.0, o.G / 255.0, o.B / 255.0, true);
				r += cr * (one + Math.Max(0, o.EmR)); g += cg * (one + Math.Max(0, o.EmG)); b += cb * (one + Math.Max(0, o.EmB));
			}
			if (!(r > 0 || g > 0 || b > 0) || r < 0 || g < 0 || b < 0) return false;
			e.GlowR = r; e.GlowG = g; e.GlowB = b;
			return true;
		}
		// old: the scene's own colour curve, as without a material
		private (double, double, double) Rgb(double r, double g, double b, bool old) => old ? (Light(r), Light(g), Light(b)) : (SrgbExact(r), SrgbExact(g), SrgbExact(b));
		// under a material of CreateMaterial, without a texture
		private (double, double, double) OwnColour(SceneObject o) => o.Kind == 1 ? Rgb(o.R / 255.0, o.G / 255.0, o.B / 255.0, false) : Rgb(o.TintR, o.TintG, o.TintB, false);

		private void Layout() {
			int nodes = 0, tris = 0; bool smooth = false;
			_trees.Clear(); _listing++;
			foreach (var e in _live) if (e.B.Listed != _listing) { e.B.Listed = _listing; _trees.Add(e.B); }
			foreach (var e in _trees) { e.Dirty = false; e.NodeBase = nodes; e.TriBase = tris; nodes += e.NodeCount; tris += e.TriCount; smooth |= e.Norms != null; }
			TriOff = nodes * NODE; GeoLen = TriOff + tris * TRI; NumTri = tris; NormOff = 0;
			if (smooth) { NormOff = GeoLen; GeoLen += tris * NRM; }
			Touched.Clear();
			if (!NoGeo) CopyGeo(smooth);
			GeoFull = true; GeoRanges.Clear();
		}

		private void CopyGeo(bool smooth) {
			if (Geo.Length < Math.Max(1, GeoLen) || Geo.Length > 2 * GeoLen + 1024) Geo = new float[Math.Max(1, GeoLen + GeoLen / 4)];
			foreach (var e in _trees) {
				Array.Copy(e.Nodes, 0, Geo, e.NodeBase * NODE, e.NodeCount * NODE);
				Array.Copy(e.Tris, 0, Geo, TriOff + e.TriBase * TRI, e.TriCount * TRI);
				if (e.Norms != null) Array.Copy(e.Norms, 0, Geo, NormOff + e.TriBase * NRM, e.TriCount * NRM);
				else if (smooth) for (int j = 0; j < e.TriCount; j++) Geo[NormOff + (e.TriBase + j) * NRM] = -1;
			}
		}

		// a transform the tracers can invert: finite, with no direction squashed flat
		private static bool Invertible(double[] t) {
			double det = t[0] * (t[5] * t[10] - t[6] * t[9]) - t[1] * (t[4] * t[10] - t[6] * t[8]) + t[2] * (t[4] * t[9] - t[5] * t[8]);
			double r0 = Math.Sqrt(t[0] * t[0] + t[1] * t[1] + t[2] * t[2]), r1 = Math.Sqrt(t[4] * t[4] + t[5] * t[5] + t[6] * t[6]);
			double r2 = Math.Sqrt(t[8] * t[8] + t[9] * t[9] + t[10] * t[10]);
			for (int i = 0; i < 12; i++) if (!double.IsFinite(t[i])) return false;
			return Math.Abs(det) > 1e-6 * r0 * r1 * r2;
		}
		// whether a baked block was built with this transform (null: none)
		private static bool SameXf(Entry e, double[]? t) {
			if (t == null || e.XfNull) return t == null && e.XfNull;
			for (int i = 0; i < 12; i++) if (e.Xf[i] != t[i]) return false;
			return true;
		}

		// the instance of a live block: its transform both ways, block offsets, material, the object's colours (flat
		// colour, tint, colour override, emissive; the colours linear like every tracer colour), alpha cut and world box;
		// true when any of it changed
		private bool SetInstance(Entry e) {
			var o = e.Obj!;
			Span<float> f = stackalloc float[INST];
			Span<float> box = stackalloc float[6];
			var t = e.Baked ? null : o.Transform;
			double a = 1, b = 0, c = 0, tx = 0, d = 0, g = 1, h = 0, ty = 0, p = 0, q = 0, r = 1, tz = 0;
			if (t != null) { a = t[0]; b = t[1]; c = t[2]; tx = t[3]; d = t[4]; g = t[5]; h = t[6]; ty = t[7]; p = t[8]; q = t[9]; r = t[10]; tz = t[11]; }
			// inverse of the linear part: adjugate over determinant
			double i00 = g * r - h * q, i01 = -(b * r - c * q), i02 = b * h - c * g;
			double i10 = -(d * r - h * p), i11 = a * r - c * p, i12 = -(a * h - c * d);
			double i20 = d * q - g * p, i21 = -(a * q - b * p), i22 = a * g - b * d;
			double det = a * i00 + b * i10 + c * i20, inv = 1.0 / det;
			i00 *= inv; i01 *= inv; i02 *= inv; i10 *= inv; i11 *= inv; i12 *= inv; i20 *= inv; i21 *= inv; i22 *= inv;
			f[0] = (float)i00; f[1] = (float)i01; f[2] = (float)i02; f[3] = (float)-(i00 * tx + i01 * ty + i02 * tz);
			f[4] = (float)i10; f[5] = (float)i11; f[6] = (float)i12; f[7] = (float)-(i10 * tx + i11 * ty + i12 * tz);
			f[8] = (float)i20; f[9] = (float)i21; f[10] = (float)i22; f[11] = (float)-(i20 * tx + i21 * ty + i22 * tz);
			f[12] = (float)a; f[13] = (float)b; f[14] = (float)c; f[15] = (float)d; f[16] = (float)g; f[17] = (float)h;
			f[18] = (float)p; f[19] = (float)q; f[20] = (float)r;
			f[21] = e.NodeBase; f[22] = e.TriBase; f[23] = e.Material;
			ref var look = ref SurfaceOf(e.Material); bool old = look.Old;
			void Put(Span<float> to, (double R, double G, double B) c) { to[0] = (float)c.R; to[1] = (float)c.G; to[2] = (float)c.B; }
			Put(f[24..], old ? Rgb(o.R / 255.0, o.G / 255.0, o.B / 255.0, true) : OwnColour(o));
			f[27] = det < 0 ? -1 : 1;   // a mirroring transform flips the winding normal
			Put(f[28..], Rgb(o.TintR, o.TintG, o.TintB, old));
			if (o.FlatR >= 0) Put(f[31..], Rgb(o.FlatR, o.FlatG, o.FlatB, old));
			else { f[31] = -1; f[32] = f[33] = 0; }
			f[34] = (float)Math.Max(0, o.EmR); f[35] = (float)Math.Max(0, o.EmG); f[36] = (float)Math.Max(0, o.EmB);
			bool face = old || o.Kind >= 3;   // holes of the face's own texture
			f[37] = face ? (float)AlphaCut(o) : look.Cut; f[38] = e.Glow; f[39] = face ? -1 : SlotIndex(look.Map);
			// world box: the root box's centre moved, its half-extents through the absolute linear part
			Span<double> nb = stackalloc double[6];
			if (!Posed(o) || !o.Mesh!.Box(o, out nb[0], out nb[1], out nb[2], out nb[3], out nb[4], out nb[5]))
				for (int i = 0; i < 6; i++) nb[i] = e.Nodes[i];
			double cx = (nb[0] + (double)nb[3]) * 0.5, cy = (nb[1] + (double)nb[4]) * 0.5, cz = (nb[2] + (double)nb[5]) * 0.5;
			double ex = (nb[3] - (double)nb[0]) * 0.5, ey = (nb[4] - (double)nb[1]) * 0.5, ez = (nb[5] - (double)nb[2]) * 0.5;
			double wx = a * cx + b * cy + c * cz + tx, wy = d * cx + g * cy + h * cz + ty, wz = p * cx + q * cy + r * cz + tz;
			double hx = Math.Abs(a) * ex + Math.Abs(b) * ey + Math.Abs(c) * ez;
			double hy = Math.Abs(d) * ex + Math.Abs(g) * ey + Math.Abs(h) * ez;
			double hz = Math.Abs(p) * ex + Math.Abs(q) * ey + Math.Abs(r) * ez;
			box[0] = Down(wx - hx); box[1] = Down(wy - hy); box[2] = Down(wz - hz);
			box[3] = Up(wx + hx); box[4] = Up(wy + hy); box[5] = Up(wz + hz);
			if (f.SequenceEqual(e.Inst) && box.SequenceEqual(e.Box)) return false;
			f.CopyTo(e.Inst); box.CopyTo(e.Box);
			return true;
		}

		private void BuildTop(int np) {
			int ni = _live.Count;
			NumPrim = np; NumInst = ni; InstOff = np * PRM;
			if (_instBoxes.Length < ni * 6) _instBoxes = new float[ni * 6 + 48];
			if (_instOrder.Length < ni) _instOrder = new int[ni + 8];
			for (int i = 0; i < ni; i++) Array.Copy(_live[i].Box, 0, _instBoxes, i * 6, 6);
			int nn = ni > 0 ? Build(_instBoxes, ni, _instOrder, ref _tlas, TlasDepth) : 0;
			TlasOff = InstOff + ni * INST;
			TopLen = TlasOff + nn * NODE;
			if (Top.Length < Math.Max(1, TopLen) || Top.Length > 2 * TopLen + 1024) Top = new float[Math.Max(1, TopLen + TopLen / 4)];
			Array.Copy(_primBuf, 0, Top, 0, np * PRM);
			for (int i = 0; i < ni; i++) Array.Copy(_live[_instOrder[i]].Inst, 0, Top, InstOff + i * INST, INST);
			Array.Copy(_tlas, 0, Top, TlasOff, nn * NODE);
			TopChanged = true;
			if (!NoGeo) BuildPrims();
		}

		// ── BVH build ──
		/// <summary>Build a binned-SAH BVH over <paramref name="n"/> items whose boxes are boxes[i*6 .. i*6+5] (min xyz,
		/// max xyz). The nodes go to <paramref name="nodes"/> (grown as needed) in the <see cref="NODE"/> layout, root at 0,
		/// every inner node's children side by side and after it; <paramref name="order"/> lists the items in leaf order
		/// (a leaf's first item is a position in it). No node is deeper than <paramref name="maxDepth"/>. Returns the node count.</summary>
		internal static int Build(float[] boxes, int n, int[] order, ref float[] nodes, int maxDepth, int maxLeaf = MaxLeaf) {
			if (n <= 0) return 0;
			int cap = (2 * n - 1) * NODE;
			if (nodes.Length < cap) nodes = new float[cap];
			for (int i = 0; i < n; i++) order[i] = i;
			var cen = new float[n * 3];
			for (int i = 0; i < n; i++) {
				int q = i * 6;
				cen[i * 3] = (boxes[q] + boxes[q + 3]) * 0.5f; cen[i * 3 + 1] = (boxes[q + 1] + boxes[q + 4]) * 0.5f; cen[i * 3 + 2] = (boxes[q + 2] + boxes[q + 5]) * 0.5f;
			}
			Span<int> binN = stackalloc int[Bins];
			Span<float> binB = stackalloc float[Bins * 6];
			Span<double> rightA = stackalloc double[Bins];
			Span<int> rightN = stackalloc int[Bins];
			var work = new Stack<(int node, int start, int count, int depth)>();
			work.Push((0, 0, n, 0));
			int used = 1;
			while (work.Count > 0) {
				var (node, start, count, depth) = work.Pop();
				int b = node * NODE;
				float x0 = float.MaxValue, y0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue, z1 = float.MinValue;
				float cx0 = float.MaxValue, cy0 = float.MaxValue, cz0 = float.MaxValue, cx1 = float.MinValue, cy1 = float.MinValue, cz1 = float.MinValue;
				for (int i = start; i < start + count; i++) {
					int it = order[i], q = it * 6, c = it * 3;
					x0 = Math.Min(x0, boxes[q]); y0 = Math.Min(y0, boxes[q + 1]); z0 = Math.Min(z0, boxes[q + 2]);
					x1 = Math.Max(x1, boxes[q + 3]); y1 = Math.Max(y1, boxes[q + 4]); z1 = Math.Max(z1, boxes[q + 5]);
					cx0 = Math.Min(cx0, cen[c]); cy0 = Math.Min(cy0, cen[c + 1]); cz0 = Math.Min(cz0, cen[c + 2]);
					cx1 = Math.Max(cx1, cen[c]); cy1 = Math.Max(cy1, cen[c + 1]); cz1 = Math.Max(cz1, cen[c + 2]);
				}
				nodes[b] = x0; nodes[b + 1] = y0; nodes[b + 2] = z0; nodes[b + 3] = x1; nodes[b + 4] = y1; nodes[b + 5] = z1;
				int split = -1, axis = -1; double best = double.MaxValue;
				if (count > Math.Min(2, maxLeaf) && depth < maxDepth) {
					for (int a = 0; a < 3; a++) {
						float lo = a == 0 ? cx0 : a == 1 ? cy0 : cz0, hi = a == 0 ? cx1 : a == 1 ? cy1 : cz1;
						if (!(hi > lo)) continue;
						float scale = Bins / (hi - lo);
						binN.Clear();
						for (int k = 0; k < Bins; k++) { int p = k * 6; binB[p] = binB[p + 1] = binB[p + 2] = float.MaxValue; binB[p + 3] = binB[p + 4] = binB[p + 5] = float.MinValue; }
						for (int i = start; i < start + count; i++) {
							int it = order[i], k = BinOf(cen[it * 3 + a], lo, scale), p = k * 6, q = it * 6;
							binN[k]++;
							binB[p] = Math.Min(binB[p], boxes[q]); binB[p + 1] = Math.Min(binB[p + 1], boxes[q + 1]); binB[p + 2] = Math.Min(binB[p + 2], boxes[q + 2]);
							binB[p + 3] = Math.Max(binB[p + 3], boxes[q + 3]); binB[p + 4] = Math.Max(binB[p + 4], boxes[q + 4]); binB[p + 5] = Math.Max(binB[p + 5], boxes[q + 5]);
						}
						// sweep from the right: area and count of bins k..Bins-1
						float rx0 = float.MaxValue, ry0 = float.MaxValue, rz0 = float.MaxValue, rx1 = float.MinValue, ry1 = float.MinValue, rz1 = float.MinValue;
						int rn = 0;
						for (int k = Bins - 1; k > 0; k--) {
							int p = k * 6;
							if (binN[k] > 0) {
								rx0 = Math.Min(rx0, binB[p]); ry0 = Math.Min(ry0, binB[p + 1]); rz0 = Math.Min(rz0, binB[p + 2]);
								rx1 = Math.Max(rx1, binB[p + 3]); ry1 = Math.Max(ry1, binB[p + 4]); rz1 = Math.Max(rz1, binB[p + 5]);
							}
							rn += binN[k]; rightN[k] = rn; rightA[k] = rn > 0 ? HalfArea(rx0, ry0, rz0, rx1, ry1, rz1) : 0;
						}
						float lx0 = float.MaxValue, ly0 = float.MaxValue, lz0 = float.MaxValue, lx1 = float.MinValue, ly1 = float.MinValue, lz1 = float.MinValue;
						int ln = 0;
						for (int k = 0; k < Bins - 1; k++) {
							int p = k * 6;
							if (binN[k] > 0) {
								lx0 = Math.Min(lx0, binB[p]); ly0 = Math.Min(ly0, binB[p + 1]); lz0 = Math.Min(lz0, binB[p + 2]);
								lx1 = Math.Max(lx1, binB[p + 3]); ly1 = Math.Max(ly1, binB[p + 4]); lz1 = Math.Max(lz1, binB[p + 5]);
							}
							ln += binN[k];
							if (ln == 0 || rightN[k + 1] == 0) continue;
							double cost = ln * HalfArea(lx0, ly0, lz0, lx1, ly1, lz1) + rightN[k + 1] * rightA[k + 1];
							if (cost < best) { best = cost; axis = a; split = k + 1; }
						}
					}
				}
				int left = -1;
				if (axis >= 0 && (best < count * HalfArea(x0, y0, z0, x1, y1, z1) || count > maxLeaf)) {
					float lo = axis == 0 ? cx0 : axis == 1 ? cy0 : cz0, hi = axis == 0 ? cx1 : axis == 1 ? cy1 : cz1;
					float scale = Bins / (hi - lo);
					int i = start, j = start + count - 1;
					while (i <= j) {
						if (BinOf(cen[order[i] * 3 + axis], lo, scale) < split) i++;
						else { (order[i], order[j]) = (order[j], order[i]); j--; }
					}
					left = i - start;
				} else if (axis < 0 && count > maxLeaf && depth < maxDepth) {
					left = count / 2;   // the centroids coincide: halve by position to keep leaves small
				}
				if (left <= 0 || left >= count) {
					nodes[b + 6] = start; nodes[b + 7] = count;   // leaf
					continue;
				}
				int l = used; used += 2;
				nodes[b + 6] = l; nodes[b + 7] = 0;
				work.Push((l + 1, start + left, count - left, depth + 1));
				work.Push((l, start, left, depth + 1));
			}
			return used;
		}

		private static int BinOf(float c, float lo, float scale) {
			int k = (int)((c - lo) * scale);
			return k < 0 ? 0 : (k >= Bins ? Bins - 1 : k);
		}
		private static double HalfArea(double x0, double y0, double z0, double x1, double y1, double z1) {
			double dx = x1 - x0, dy = y1 - y0, dz = z1 - z0;
			return dx * dy + dy * dz + dz * dx;
		}
		// node box areas over the root's: how many boxes a ray through the root crosses on average (lower is better)
		private static double NodeAreaSum(float[] nodes, int count) {
			double s = 0;
			for (int i = 0; i < count; i++) { int b = i * NODE; s += HalfArea(nodes[b], nodes[b + 1], nodes[b + 2], nodes[b + 3], nodes[b + 4], nodes[b + 5]); }
			return s / Math.Max(HalfArea(nodes[0], nodes[1], nodes[2], nodes[3], nodes[4], nodes[5]), 1e-30);
		}

		/// <summary>Recompute the boxes of a tree built by <see cref="Build"/> for items that moved: leaves from their items'
		/// new boxes (boxes indexed by item, <paramref name="order"/> as Build left it), inner nodes from their children.</summary>
		internal static void Refit(float[] nodes, int count, float[] boxes, int[] order) {
			for (int i = count - 1; i >= 0; i--) {   // children always come after their parent
				int b = i * NODE, f = (int)nodes[b + 6], cnt = (int)nodes[b + 7];
				float x0 = float.MaxValue, y0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue, z1 = float.MinValue;
				if (cnt > 0) {
					for (int p = f; p < f + cnt; p++) {
						int q = order[p] * 6;
						x0 = Math.Min(x0, boxes[q]); y0 = Math.Min(y0, boxes[q + 1]); z0 = Math.Min(z0, boxes[q + 2]);
						x1 = Math.Max(x1, boxes[q + 3]); y1 = Math.Max(y1, boxes[q + 4]); z1 = Math.Max(z1, boxes[q + 5]);
					}
				} else {
					for (int c = f; c < f + 2; c++) {
						int q = c * NODE;
						x0 = Math.Min(x0, nodes[q]); y0 = Math.Min(y0, nodes[q + 1]); z0 = Math.Min(z0, nodes[q + 2]);
						x1 = Math.Max(x1, nodes[q + 3]); y1 = Math.Max(y1, nodes[q + 4]); z1 = Math.Max(z1, nodes[q + 5]);
					}
				}
				nodes[b] = x0; nodes[b + 1] = y0; nodes[b + 2] = z0; nodes[b + 3] = x1; nodes[b + 4] = y1; nodes[b + 5] = z1;
			}
		}
	}
}
