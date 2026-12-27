using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// Per-object vertex buffers and the world pass: gathering what the view shows and drawing it.
	internal sealed partial class GpuRasterizer {
		private readonly List<SceneObject> _screenTex = new(8);    // ScreenTex mirror/portal surfaces

		// Pal: the batch samples the solid-colour palette (TexId is then PAL_TEX)
		// Part, Cull: packed meshes
		internal struct OBatch { public int Mode, TexId, Start, Count; public bool Pal; public int Part; public bool Cull; public float Su, Sv; public readonly bool Plain => Mode == 0 || Mode == SOLID; }
		internal const int PAL_TEX = int.MinValue;
		private class BufferRing {
			// a buffer rebuilt frame after frame: the frame it was last built, how many rebuilds came in a row, and the
			// buffers it takes turns with (Vbo is the current one)
			public uint Vbo;
			public int BuiltAt = int.MinValue / 2, Streak, RingAt; public uint[]? Ring;
		}
		private sealed class ObjCache : BufferRing {
			public int Version = int.MinValue; public readonly List<OBatch> Batches = new();
			public MeshCache? Mesh;                           // the packed mesh it draws, else its own Vbo
			public bool MeshCells;                            // MeshCache.Cells at the last build of Batches
			public int Bytes;
			public List<TerrainRegion>? Regions;
			public bool Cells;
			public SurfProg? Surf; public string? SurfSrc;   // the custom surface program last resolved for this object
			public readonly List<Piece> Pieces = new(); public int PieceVersion = int.MinValue;   // transparent queue pieces
			public int Serial;                                // bumped by every rebuild of the buffer
			public Dictionary<Material, UserBlock>? Users;    // ObjSetParam
			public uint BakeVbo; public BakedSpot? BakeOf;    // second uv of a baked object
			// the solid textures folded into the palette (id, revision, pixel array), and the scene's texture and
			// live-target revisions they were last checked at
			public readonly List<(int id, int rev, int[]? pix)> Folded = new();
			public int TexStamp, RttStamp;
			// as a shadow caster: the hash of what it casts and the frame that hash last changed (a new caster starts settled)
			public ulong ShadowSig; public int ShadowAt = int.MinValue / 2; public bool ShadowSeen;
		}
		// Rebuilt vertices go into a buffer the GPU may still be drawing from: the driver then waits for the GPU before
		// taking them. An object rebuilt frame after frame takes turns with RING buffers instead.
		private const int RING = 3;
		private void NextBuffer(BufferRing c) {
			c.Streak = _frame - c.BuiltAt <= 2 ? c.Streak + 1 : 0;
			c.BuiltAt = _frame;
			if (c.Streak < 2) return;
			if (c.Ring == null) { c.Ring = new uint[RING]; c.Ring[0] = c.Vbo; for (int i = 1; i < RING; i++) c.Ring[i] = Gl.GenBuffer(); }
			c.RingAt = (c.RingAt + 1) % RING; c.Vbo = c.Ring[c.RingAt];
		}
		private void FreeBuffers(BufferRing c) {
			if (c is ObjCache obj) { FreeUsers(obj); DropBakeUv(obj); }
			if (c.Ring == null) { Gl.DeleteBuffer(c.Vbo); return; }
			foreach (uint b in c.Ring) Gl.DeleteBuffer(b);
		}
		private readonly Dictionary<SceneObject, ObjCache> _cache = new();
		private readonly List<float> _tmp = new(4096);
		private Lua3DScene? _scene;   // the scene of the pass being prepared (a renderer serves one scene)
		private readonly List<int> _foldIds = new(16);
		private readonly Dictionary<int, (float u, float v)> _fold = new();
		private readonly List<SceneObject> _opaque = new(256), _trans = new(64), _overlay = new(16);

		private static readonly float[] _ident = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };
		private static readonly float[] _ident3 = { 1, 0, 0, 0, 1, 0, 0, 0, 1 };
		private readonly float[] _mtx = new float[16], _nmtx = new float[9];

		private float[] ModelMatrix(double[]? t) {
			if (t == null) return _ident;
			var m = _mtx;
			m[0] = (float)t[0]; m[1] = (float)t[4]; m[2] = (float)t[8]; m[3] = 0;
			m[4] = (float)t[1]; m[5] = (float)t[5]; m[6] = (float)t[9]; m[7] = 0;
			m[8] = (float)t[2]; m[9] = (float)t[6]; m[10] = (float)t[10]; m[11] = 0;
			m[12] = (float)t[3]; m[13] = (float)t[7]; m[14] = (float)t[11]; m[15] = 1;
			return m;
		}
		/// <summary>The normal matrix (column-major mat3) of a row-major transform: the inverse transpose of its linear
		/// part up to a positive scale (the adjugate, sign-corrected), so normals stay perpendicular under any scale.
		/// Shaders normalise the result.</summary>
		internal static float[] NormalMatrix(double[] t, float[] m) {
			double ax = t[0], ay = t[1], az = t[2], bx = t[4], by = t[5], bz = t[6], cx = t[8], cy = t[9], cz = t[10];
			// the adjugate, row-major, read as column-major, is the transpose of the inverse times the determinant
			double a0 = by * cz - bz * cy, a3 = bz * cx - bx * cz, a6 = bx * cy - by * cx;
			double a1 = cy * az - cz * ay, a4 = cz * ax - cx * az, a7 = cx * ay - cy * ax;
			double a2 = ay * bz - az * by, a5 = az * bx - ax * bz, a8 = ax * by - ay * bx;
			double sg = ax * a0 + ay * a3 + az * a6 < 0 ? -1 : 1;
			m[0] = (float)(sg * a0); m[1] = (float)(sg * a1); m[2] = (float)(sg * a2);
			m[3] = (float)(sg * a3); m[4] = (float)(sg * a4); m[5] = (float)(sg * a5);
			m[6] = (float)(sg * a6); m[7] = (float)(sg * a7); m[8] = (float)(sg * a8);
			return m;
		}

		private static void Vtx(List<float> d, double x, double y, double z, double u, double v, double sh, double nx, double ny, double nz) {
			d.Add((float)x); d.Add((float)y); d.Add((float)z); d.Add((float)u); d.Add((float)v); d.Add((float)sh);
			d.Add((float)nx); d.Add((float)ny); d.Add((float)nz);
		}
		// per-primitive normal: the object's own normal if set, else the triangle's geometric normal
		private static void Nrm(SceneObject o, double ax, double ay, double az, double bx, double by, double bz, double cx, double cy, double cz, out double nx, out double ny, out double nz) {
			if (o.HasNormal) { nx = o.Nx; ny = o.Ny; nz = o.Nz; return; }
			double e1x = bx - ax, e1y = by - ay, e1z = bz - az, e2x = cx - ax, e2y = cy - ay, e2z = cz - az;
			nx = e1y * e2z - e1z * e2y; ny = e1z * e2x - e1x * e2z; nz = e1x * e2y - e1y * e2x;
			double l = Math.Sqrt(nx * nx + ny * ny + nz * nz); if (l > 1e-9) { nx /= l; ny /= l; nz /= l; }
		}

		/// <summary>Takes an object's quads and triangles from <see cref="Walk"/>: their model-space corners in the
		/// object's primitive array (<see cref="PrimLayout"/>), uvs, shade and normal.</summary>
		internal interface IPrimSink {
			/// <summary>Whether to take the primitives that follow, drawn in this mode (0 flat, 1 textured) with this
			/// texture id (0 for flat ones).</summary>
			bool Use(int mode, int tex);
			/// <summary>A quad at d[k]: its corners take the uvs (0, vM), (uM, vM), (uM, 0), (0, 0).</summary>
			void Quad(double[] d, int k, double uM, double vM, double sh, double nx, double ny, double nz);
			/// <summary>A textured triangle at d[k], with the uvs it holds.</summary>
			void Tri(double[] d, int k, double sh, double nx, double ny, double nz);
			/// <summary>A textured triangle at d[k] with a shade and a normal per corner: vn[j..j+12) holds three
			/// corners of (shade, nx, ny, nz) (smooth shading).</summary>
			void TriV(double[] d, int k, double[] vn, int j);
		}

		private static void WalkQuads<T>(SceneObject o, int first, int end, ref T sink) where T : struct, IPrimSink {
			var d = o.D;
			for (int i = first; i < end; i++) {
				int k = i * PrimLayout.TexQuadStride;
				if (!sink.Use(1, (int)d[k + PrimLayout.TexQuadTex])) continue;
				Nrm(o, d[k], d[k + 1], d[k + 2], d[k + 3], d[k + 4], d[k + 5], d[k + 9], d[k + 10], d[k + 11], out double nx, out double ny, out double nz);
				sink.Quad(d, k, d[k + PrimLayout.TexQuadUMax], d[k + PrimLayout.TexQuadVMax], d[k + PrimLayout.TexQuadShade], nx, ny, nz);
			}
		}

		// one object's quads and triangles into the sink, in order; a flat quad is a quad with no uv extent and full shade
		internal static void Walk<T>(SceneObject o, ref T sink) where T : struct, IPrimSink {
			var d = o.D;
			if (o.Kind == 0) {
				WalkQuads(o, 0, o.N, ref sink);
			} else if (o.Kind == 1) {
				if (!sink.Use(0, 0)) return;
				for (int i = 0; i < o.N; i++) {
					int k = i * PrimLayout.FlatQuadStride;
					Nrm(o, d[k], d[k + 1], d[k + 2], d[k + 3], d[k + 4], d[k + 5], d[k + 9], d[k + 10], d[k + 11], out double nx, out double ny, out double nz);
					sink.Quad(d, k, 0, 0, 1, nx, ny, nz);
				}
			} else if (o.Kind == 2) {
				var vn = o.VnOn ? o.VN : null;
				for (int i = 0; i < o.N; i++) {
					int k = i * PrimLayout.TexTriStride;
					if (!sink.Use(1, (int)d[k + PrimLayout.TexTriTex])) continue;
					if (vn != null) { sink.TriV(d, k, vn, i * 12); continue; }
					Nrm(o, d[k], d[k + 1], d[k + 2], d[k + 5], d[k + 6], d[k + 7], d[k + 10], d[k + 11], d[k + 12], out double nx, out double ny, out double nz);
					sink.Tri(d, k, d[k + PrimLayout.TexTriShade], nx, ny, nz);
				}
			}
		}

		// emits an object's primitives as plain triangles (a quad's two share no vertex), grouped into batches of one mode
		// and texture id. Every primitive is emitted: one whose texture is not registered yet is skipped at draw time and
		// shows once it is. With Fold, the primitives of the textures it lists take their palette uv and join palette
		// batches.
		internal struct Batcher : IPrimSink {
			public List<OBatch> Batches; public List<float> Dst; public int Mode, Tex, Start;
			public bool Pal;
			public Dictionary<int, (float u, float v)>? Fold;
			private int _raw; private bool _haveRaw, _rawPal; private float _pu, _pv;   // the last texture id seen and its fold
			public bool Use(int mode, int tex) {
				bool pal = false;
				if (Fold != null && mode == 1) {
					if (!_haveRaw || tex != _raw) { _haveRaw = true; _raw = tex; _rawPal = Fold.TryGetValue(tex, out var uv); _pu = uv.u; _pv = uv.v; }
					pal = _rawPal;
				}
				int key = pal ? PAL_TEX : tex;
				if (mode != Mode || key != Tex || pal != Pal) { Flush(); Mode = mode; Tex = key; Pal = pal; }
				return true;
			}
			public void Flush() { int end = Dst.Count / STRIDE; if (end > Start) Batches.Add(new OBatch { Mode = Mode, TexId = Tex, Start = Start, Count = end - Start, Pal = Pal }); Start = end; }
			public void Quad(double[] d, int k, double uM, double vM, double sh, double nx, double ny, double nz) {
				double u0 = 0, v0 = 0, u1 = uM, v1 = vM;
				if (Pal) { u0 = u1 = _pu; v0 = v1 = _pv; }
				var w = Grow(6);
				Put(w, 0, d[k], d[k + 1], d[k + 2], u0, v1, sh, nx, ny, nz); Put(w, 9, d[k + 3], d[k + 4], d[k + 5], u1, v1, sh, nx, ny, nz); Put(w, 18, d[k + 6], d[k + 7], d[k + 8], u1, v0, sh, nx, ny, nz);
				Put(w, 27, d[k], d[k + 1], d[k + 2], u0, v1, sh, nx, ny, nz); Put(w, 36, d[k + 6], d[k + 7], d[k + 8], u1, v0, sh, nx, ny, nz); Put(w, 45, d[k + 9], d[k + 10], d[k + 11], u0, v0, sh, nx, ny, nz);
			}
			public void Tri(double[] d, int k, double sh, double nx, double ny, double nz) {
				var w = Grow(3);
				if (Pal) {
					Put(w, 0, d[k], d[k + 1], d[k + 2], _pu, _pv, sh, nx, ny, nz);
					Put(w, 9, d[k + 5], d[k + 6], d[k + 7], _pu, _pv, sh, nx, ny, nz);
					Put(w, 18, d[k + 10], d[k + 11], d[k + 12], _pu, _pv, sh, nx, ny, nz);
					return;
				}
				Put(w, 0, d[k], d[k + 1], d[k + 2], d[k + 3], d[k + 4], sh, nx, ny, nz);
				Put(w, 9, d[k + 5], d[k + 6], d[k + 7], d[k + 8], d[k + 9], sh, nx, ny, nz);
				Put(w, 18, d[k + 10], d[k + 11], d[k + 12], d[k + 13], d[k + 14], sh, nx, ny, nz);
			}
			public void TriV(double[] d, int k, double[] vn, int j) {
				var w = Grow(3);
				for (int c = 0; c < 3; c++) {
					int q = k + c * 5, p = j + c * 4;
					double u = Pal ? _pu : d[q + 3], v = Pal ? _pv : d[q + 4];
					Put(w, c * 9, d[q], d[q + 1], d[q + 2], u, v, vn[p], vn[p + 1], vn[p + 2], vn[p + 3]);
				}
			}
			// room for n more vertices at the end of Dst
			private readonly Span<float> Grow(int n) {
				int at = Dst.Count;
				CollectionsMarshal.SetCount(Dst, at + n * STRIDE);
				return CollectionsMarshal.AsSpan(Dst).Slice(at);
			}
			private static void Put(Span<float> w, int i, double x, double y, double z, double u, double v, double sh, double nx, double ny, double nz) {
				w[i] = (float)x; w[i + 1] = (float)y; w[i + 2] = (float)z; w[i + 3] = (float)u; w[i + 4] = (float)v; w[i + 5] = (float)sh;
				w[i + 6] = (float)nx; w[i + 7] = (float)ny; w[i + 8] = (float)nz;
			}
		}

		// the palette uvs of the object's solid textures, recorded in c.Folded; null when none fold (screen-texture and
		// splat surfaces draw their textures as they are)
		private Dictionary<int, (float u, float v)>? FoldFor(SceneObject o, ObjCache c) {
			c.Folded.Clear();
			var s = _scene;
			if (s == null || (o.Kind != 0 && o.Kind != 2) || o.ScreenTex || o.SplatSprite >= 0 || o.HasLook || o.UvMoves) return null;
			c.TexStamp = s._texRevision; c.RttStamp = _rttRev;
			TexIds(o, _foldIds);
			_fold.Clear();
			foreach (int id in _foldIds)
				if (SolidUv(s, id, out float u, out float v, out int rev, out int[]? pix)) { _fold[id] = (u, v); c.Folded.Add((id, rev, pix)); }
			return _fold.Count > 0 ? _fold : null;
		}
		// whether the object's folds still hold: every folded texture unchanged, and the object still draws by uv
		private bool FoldsHold(SceneObject o, ObjCache c) {
			if (c.Folded.Count == 0) return true;
			if (o.ScreenTex || o.SplatSprite >= 0 || o.HasLook || o.UvMoves) return false;
			var s = _scene;
			if (s == null || (c.TexStamp == s._texRevision && c.RttStamp == _rttRev)) return true;
			foreach (var (id, rev, pix) in c.Folded) if (!StillSolid(s, id, rev, pix)) return false;
			c.TexStamp = s._texRevision; c.RttStamp = _rttRev;
			return true;
		}

		internal bool Uploaded(SceneObject o) =>
			_cache.TryGetValue(o, out var entry) && entry.Vbo != 0 && entry.Version == o.GeomVersion && entry.Bytes > 0;

		private ObjCache EnsureObj(SceneObject o) {
			if (!_cache.TryGetValue(o, out var c)) { c = new ObjCache(); _cache[o] = c; }
			if (o.UsesMesh) return EnsureMeshObj(o, c);
			if (c.Mesh != null) { c.Mesh = null; c.Version = c.PieceVersion = int.MinValue; }
			if (c.Vbo == 0) { c.Vbo = Gl.GenBuffer(); NewUpload(); }
			bool grid = o.Kind == 0 && o.TerrainColumns > 0 && o.N % o.TerrainColumns == 0 && o.SplatSprite >= 0 && o.Pass == 0 && !o.ScreenTex;
			bool cells = grid && o.TerrainMaps && _scene?._terrainCells == true && CellDepthReady();
			if (c.Version == o.GeomVersion && grid == (c.Regions != null) && cells == c.Cells && FoldsHold(o, c)) return c;
			c.Version = o.GeomVersion; c.Batches.Clear(); _tmp.Clear(); c.Serial++;
			NextBuffer(c);
			var b = new Batcher { Batches = c.Batches, Dst = _tmp, Mode = -1, Tex = int.MinValue, Fold = FoldFor(o, c) };
			c.Cells = cells;
			if (cells) {
				BuildTerrainCells(o, _tmp, c.Regions ??= new());
				c.Batches.Add(new OBatch { Count = o.N * 6 });
			} else {
				if (grid) BuildTerrainRegions(o, ref b, c.Regions ??= new());
				else { c.Regions = null; Walk(o, ref b); }
				b.Flush();
				SizeBatches(c.Batches, CollectionsMarshal.AsSpan(_tmp));
			}
			Gl.BindBuffer(BufferTargetARB.ArrayBuffer, c.Vbo);
			UploadBuffer<float>(BufferTargetARB.ArrayBuffer, (ReadOnlySpan<float>)CollectionsMarshal.AsSpan(_tmp), BufferUsageARB.StaticDraw);
			c.Bytes = _tmp.Count * sizeof(float);
			_stUploads++; _stUploadVerts += cells ? o.N * 6 : _tmp.Count / STRIDE;
			if (grid && _scene?._trimUploads == true) TrimVertices(_tmp);
			return c;
		}

		internal static void XfPt(double[]? t, double px, double py, double pz, out double x, out double y, out double z) {
			if (t == null) { x = px; y = py; z = pz; return; }
			x = t[0] * px + t[1] * py + t[2] * pz + t[3];
			y = t[4] * px + t[5] * py + t[6] * pz + t[7];
			z = t[8] * px + t[9] * py + t[10] * pz + t[11];
		}

		// Split the per-frame object scan + the world draw out of Render so the off-screen reflection
		// pass (RenderToTexture) can reuse them with a different camera/target. Per-object draws and merge buckets
		// are culled to this pass's view: behind the camera, off screen, past SetRenderDistance, or facing away
		// (ObjSetNormal, like the CPU rasterizer).
		private void GatherObjects(Lua3DScene s) {
			_opaque.Clear(); _trans.Clear(); _overlay.Clear(); _screenTex.Clear(); _casters.Clear(); _mergeVis.Clear(); _lookObjs.Clear(); _copyGroups.Clear(); _groundsSeen.Clear();
			_askOpaque = _askCasts = false; _castsAt = _alone;
			double rd = s._renderDist;
			foreach (var o in Near(s)) {
				if (o.Kind < 0 || o.Kind == 3 || o.Kind == 4 || o.N <= 0) continue;   // 3/4 = sprites, drawn in the sprite pass
				if (StaticMerged(o)) continue;
				if (!o.Visible) continue;
				bool shown = (o.Layers & s._cameraLayers) != 0;
				if (o.Ground != null) { if (shown) SeeGround(o); continue; }
				if (!shown && (o.ScreenTex || o.Overlay)) continue;
				bool bounded = CullBounds(s, o, out double cx, out double cy, out double cz, out double r, out var box);
				if (o.ScreenTex) {   // mirror/portal surfaces: own draw (never inside an RTT)
					if (!s._rttPass && InView(o, bounded, cx, cy, cz, r) && (!s._surfaceBounds || SurfaceVisible(o))) _screenTex.Add(o);
					continue;
				}
				if (o.Overlay) {   // viewmodels: own pass, never culled
					_overlay.Add(o); Reach(bounded ? _view.Depth(cx, cy, cz) + r : FAR);
					continue;
				}
				double dx = cx - s._camX, dy = cy - s._camY, dz = cz - s._camZ;
				o.Dist = dx * dx + dy * dy + dz * dz;   // an unbounded object sorts by its origin
				if (bounded && rd > 0) { double rr = rd + r; if (o.Dist > rr * rr) continue; }
				if (!_indexed && o.Pass == 0 && o.Lit && o.CastShadow && o.SplatSprite < 0) { _casters.Add(o); _askCasts |= MayJoin(o); }   // off-screen casters still shadow the view
				if (!shown) continue;
				if (s._deferUploads && bounded && o.Kind == 2 && !o.BoundsSet && o.Pose is { Anim: -1 } && o.SwayAmp == 0) {
					var (hx, hy, hz) = box?.Half ?? Extents(o);
					if (!_view.BoxInView(cx, cy, cz, hx, hy, hz)) {
						if (!s._rttPass && o.Pass == 0 && !_view.SeesBack(o)
							&& _view.BoxInView(cx, cy, cz, hx + _fringe, hy + _fringe, hz + _fringe)) _approaching.Add(o);
						continue;
					}
				}
				if (!InView(o, bounded, cx, cy, cz, r)) continue;
				// preserve full-pass depth and light selection
				if (bounded && _mirrorWindow.HasValue && !_mirrorWindow.Value.SphereInView(cx, cy, cz, r)) continue;
				if (o.Lods != null && TakeLod(s, o)) continue;
				if (o.Pass == 0 && o.HasLook) {   // drawn after the other opaque objects
					if (o.PartLooks != null || o.Look?.Blends != true) _lookObjs.Add(o);
					if (o.LookBlends) _trans.Add(o);
					continue;
				}
				if (o.Pass != 0) _trans.Add(o); else if (Skins(o)) _skinObjs.Add(o); else { _opaque.Add(o); _askOpaque |= !Alone(o); }
			}
			TakeCopies(s);
			_opaque.Sort(_nearFirst);   // front to back: the depth test rejects hidden fragments before they shade
			// merge buckets: their vertex boxes against the view, and against the render distance by camera depth like
			// the fog, so a bucket left out at the screen sides lies past the fog end too
			if ((s._cameraLayers & 1) != 0) foreach (var kv in _merge) {   // merged objects are in layer 1
				var mb = kv.Value;
				if (mb.Count == 0) continue;
				if (rd > 0 && _view.NearDepth(mb.Cx, mb.Cy, mb.Cz, mb.Hx, mb.Hy, mb.Hz) > rd) continue;
				if (!_view.BoxInView(mb.Cx, mb.Cy, mb.Cz, mb.Hx, mb.Hy, mb.Hz)) continue;
				Reach(_view.FarDepth(mb.Cx, mb.Cy, mb.Cz, mb.Hx, mb.Hy, mb.Hz));
				_mergeVis.Add((kv.Key.tex, mb));
			}
		}
		// whether a per-object draw can show: its world sphere (when it has bounds) against the view, its facing plane
		// against the eye; a drawn object pushes the far plane out to its sphere (to the cap without bounds)
		private bool InView(SceneObject o, bool bounded, double cx, double cy, double cz, double r) {
			if (bounded && !_view.SphereInView(cx, cy, cz, r)) return false;
			if (_view.SeesBack(o)) return false;
			Reach(bounded ? _view.Depth(cx, cy, cz) + r : FAR);
			return true;
		}
		private readonly List<SceneObject> _approaching = new();
		private readonly HashSet<int> _nearSprites = new();

		internal static bool CullBounds(Lua3DScene s, SceneObject o, out double x, out double y, out double z, out double r, out SceneObject.PropBox? box) {
			if (!s._propBounds || o.LookReach > 0 || o.Kind != 2 || !o.HasBounds || o.BoundsSet || o.Transform == null || o.SwayAmp != 0 || o.Pose is not { Anim: -1 }) {
				box = null;
				return s._index.SphereAt(o, out x, out y, out z, out r) || o.WorldSphere(out x, out y, out z, out r);
			}
			box = o.Placed ??= new();
			if (box.Matrix != o.Transform) {
				o.WorldSphere(out box.X, out box.Y, out box.Z, out box.Radius);
				box.Half = Extents(o);
				box.Matrix = o.Transform;
			}
			x = box.X; y = box.Y; z = box.Z; r = box.Radius;
			return true;
		}

		internal static (double x, double y, double z) Extents(SceneObject o) {
			double x = (o.MaxX - o.MinX) * 0.5, y = (o.MaxY - o.MinY) * 0.5, z = (o.MaxZ - o.MinZ) * 0.5;
			if (o.Transform is not { } t) return (x, y, z);
			double Axis(int i) => Math.Abs(t[i]) * x + Math.Abs(t[i + 1]) * y + Math.Abs(t[i + 2]) * z;
			return (Axis(0), Axis(4), Axis(8));
		}

		// visible draws and shadow casters take priority
		private void UploadApproaching(Lua3DScene s) {
			long remaining = UPLOAD_BYTES - _counts.RetainedBytes - _counts.TextureBytes - _warmBytes;
			int slots = UPLOADS;
			if (remaining <= 0) return;
			bool Take(long bytes) {
				if (slots == 0 || bytes > remaining) return false;
				remaining -= bytes;
				slots--;
				return true;
			}
			static long Bytes(TexEntry e) => e.Blocks?.Data.LongLength
				?? (4L * e.W * e.H + (e.Filter >= 2 ? MipBytes(e.W, e.H, 32) : 0));
			foreach (var o in _approaching) {
				if (slots == 0) return;
				if (!_cache.TryGetValue(o, out var c) || c.Version != o.GeomVersion || !FoldsHold(o, c)) {
					if (!Take(!o.UsesMesh ? 3L * o.N * STRIDE * sizeof(float) : _meshes.TryGetValue(o.Mesh!, out var m) && m.Version == o.Mesh!.Version ? 0 : (long)o.Mesh!.Vertices * VertexPack.Bytes)) continue;
					c = EnsureObj(o);
				}
				foreach (var b in c.Batches) {
					var look = LookOf(o, b);
					if (b.Pal || b.Plain || look?.MapOn(0) == true || (look != null ? _glTex.Holds(b.TexId) : _glTex.ContainsKey(b.TexId))) continue;
					if (!s._tex.TryGetValue(b.TexId, out var e) || e.Material == null) continue;
					if (s._streamImages && e.Evicted && e.Blocks == null) {
						if (CanPrefetch(s, e) && (e.ReadBlocks != null || Bytes(e) <= remaining)) RequestImage(s, b.TexId, e, false);
					} else if (Take(Bytes(e))) { if (look != null) MapFor(s, b.TexId, out _); else TexFor(s, b.TexId); }
				}
			}
			foreach (int id in _nearSprites) {
				if (slots == 0) return;
				if (_glSprite.ContainsKey(id) || !s._sprites.TryGetValue(id, out var e)) continue;
				if (s._streamImages && e.Evicted) {
					if (CanPrefetch(s, e) && (s._decodes == null || Bytes(e) <= remaining)) RequestImage(s, id, e, true);
				}
				else if (Take(Bytes(e))) SpriteFor(s, id);
			}
		}

		internal static (float r, float g, float b)? ReloadColour(TexEntry e, SceneObject? o) {
			if (!e.Evicted || e.Opaque != true) return null;
			return o == null ? (e.AvR, e.AvG, e.AvB)
				: (e.AvR * (float)o.TintR, e.AvG * (float)o.TintG, e.AvB * (float)o.TintB);
		}

		private bool DrawAverage(Lua3DScene s, int id, SceneObject? o = null) {
			if (!s._streamImages || !s._tex.TryGetValue(id, out var e) || ReloadColour(e, o) is not { } colour) return false;
			UMode(0);
			UFlat(colour.r, colour.g, colour.b);
			return true;
		}

		private static readonly Comparison<SceneObject> _nearFirst = (a, b) => a.Dist.CompareTo(b.Dist);

		// Opaque (merged + per-object + screen-tex + sprites), the sky shader behind them, then transparent (surfaces, then
		// the queue back to front). Assumes the program/VAO are bound and SetFrameUniforms already ran. w x h is the bound
		// target's size; skyOwnBasis: the sky takes this pass's camera (DrawSky).
		private void DrawWorld(Lua3DScene s, int litScene, int w, int h, bool skyOwnBasis) {
			GlPass.Opaque(Gl);
			// merged static opaque (one draw per bucket·texture in view)
			bool arrays = BeginArrays(s);
			UMode(1); UCutout(0); UTint(1f, 1f, 1f); UAlpha(1f);
			ULit(litScene); UModel(null);
			bool back = OrderMerged(s);
			if (back) { Gl.DepthFunc(DepthFunction.Less); if (!s._rttPass) _counts.MergedBack = 1; }
			foreach (int k in _mergeOrder) {
				var (tex, mb) = _mergeVis[k];
				if (IsArray(tex)) { DrawArrayMerged(tex, mb, back); continue; }
				Gl.ActiveTexture(TextureUnit.Texture0);
				uint gt = TexFor(s, tex);
				if (gt == 0) {
					if (DrawAverage(s, tex)) { DrawMerged(mb, back: back); UMode(1); }
					continue;
				}
				BindNormalFor(s, tex);
				Gl.ActiveTexture(TextureUnit.Texture0); BindTexture(gt);
				DrawMerged(mb, back: back);
			}
			if (back) Gl.DepthFunc(DepthFunction.Lequal);
			if (arrays) EndArrays();
			bool opaquePost = HasOpaque && !skyOwnBasis && !s._rttPass;
			DrawCopies(s, litScene, opaquePost);
			if (s._instanceProps && _uPeerModel >= 0 && _uPeerNormal >= 0) DrawProps(s, litScene, opaquePost);
			else foreach (var o in _opaque) {
				if ((opaquePost && o.AfterOpaque) || (_worldRoom && o.Tag != 0)) continue;
				DrawObj(s, o, litScene, mark: opaquePost && o.A == 255);
			}
			if (_worldRoom && (_worldSolid || _roomTagged > 0)) {
				// restore cutouts before glass, foliage and sprites
				BindWorldProgram(_worldShadow, allowRoom: _roomTagged == 0);
				SetFrameUniforms(s);
				if (_roomTagged > 0)
					foreach (var o in _opaque)
						if (o.Tag != 0 && !(opaquePost && o.AfterOpaque))
							DrawObj(s, o, litScene, mark: opaquePost && o.A == 255);
			}
			DrawSkinned(s, litScene, opaquePost);
			DrawLooks(s, litScene, opaquePost);
			DrawGrounds(s, litScene, opaquePost);
			DrawCopyLooks(s, litScene, opaquePost);
			DrawScatters(s, litScene, opaquePost);
			EndScreen();
			bool measure = s._profile && s._worldTimings && !s._rttPass && !skyOwnBasis;
			long at = _profT;
			if (opaquePost) {
				foreach (var o in _screenTex) if (o.Pass == 0) DrawScreenTex(s, o);
				if (measure) _counts.OpaqueUs = WorldTime(s, ref at);
				Time(Timed.Post);
				RunOpaque(s);
				Time(Timed.World);
				if (measure) _counts.OpaquePostUs = WorldTime(s, ref at);
				foreach (var o in _opaque) if (o.AfterOpaque) DrawObj(s, o, litScene);
				foreach (var o in _lookObjs) if (o.AfterOpaque) DrawObj(s, o, litScene);
			}
			if (measure && !opaquePost) _counts.OpaqueUs = WorldTime(s, ref at);
			// test silhouettes against opaque scenery before tuft depth
			bool earlyXray = s._earlyXray && _gtRuns.Count > 0 && !s._rttPass;
			if (earlyXray) {
				GlPass.Transparent(Gl);
				DrawXray(s);
				GlPass.Opaque(Gl);
			}
			DrawGrassTile(s);                                    // tuft cards (cutout, depth-written)
			DrawGrass(s);                                        // wind-swayed blade field (cutout, depth-written)
			if (!opaquePost) foreach (var o in _screenTex) if (o.Pass == 0) DrawScreenTex(s, o);
			if (measure) _counts.FoliageUs = WorldTime(s, ref at);
			// pass boundary: assert opaque state (never assume); soft sprite edges must not lower the canvas alpha
			GlPass.Covered(Gl);
			if (_sprBatches.Count > 0) Time(Timed.Sprites);
			Bind3D(_spriteVbo);
			foreach (var bt in _sprBatches) if (bt.Pass == 0 && !bt.Obj.AfterPost) DrawSprite(bt);
			// the sky on the pixels the opaque world left uncovered (the depth test skips the rest, before they shade); the
			// transparent pass blends over it
			if (_skyOk && !s._blackSky) {
				Time(Timed.Sky);
				DrawSky(s, w, h, skyOwnBasis);
				DrawAirSky(s, w, h);
				UseProgram(WorldProg); UseVao(_vao);
			} else if (s._volume != null && !s._rttPass && !_envFace && (s._blackSky || s._canvas.Opaque)) {
				DrawAirSky(s, w, h);
				UseProgram(WorldProg); UseVao(_vao);
			}
			if (_airPhase == 1) DrawVolume(s);

			if (measure) _counts.SpriteUs = WorldTime(s, ref at);
			// Transparent pass, no depth write. The surfaces come first: translucent screen-tex surfaces (water, whose
			// reflection blends over the bottom drawn beneath), then the sprite quads laid on the world (foam, ripples,
			// ground shadows), so whatever stands over them layers on top. Then the queue back to front: the transparent
			// objects by piece and the billboard sprites, with every particle between them (a pane of glass blends over
			// the smoke behind it, and the smoke in front of it over the pane).
			Time(Timed.Transparent);
			if (_samples == 0 && !skyOwnBasis && !s._rttPass) KeepSeen(s);
			if (_taa && !s._rttPass) KeepSolid(s);
			CopyScene(s);
			GlPass.Transparent(Gl);
			foreach (var o in _screenTex) if (o.Pass == 1) DrawScreenTex(s, o);
			Bind3D(_spriteVbo);
			foreach (var bt in _sprBatches) if (bt.Pass == 1 && bt.Obj.Kind == 4 && !bt.Obj.AfterPost) DrawSprite(bt);
			DrawQueue(s, litScene);

			if (!earlyXray) DrawXray(s);
			if (measure) _counts.TransparentUs = WorldTime(s, ref at);
		}

		private void DrawXray(Lua3DScene s) {
			// X-RAY silhouettes: sprites flagged ObjSetXray re-draw ONLY where they lost the depth test
			// (DepthFunc GREATER, no depth write) as a faint ghost — the player reads through walls/hills.
			bool anyXray = false;
			foreach (var bt in _sprBatches) if (bt.Obj.XrayAlpha > 0) { anyXray = true; break; }
			if (anyXray && !s._rttPass) {
				Gl.DepthFunc(DepthFunction.Greater);
				Bind3D(_spriteVbo);
				UModel(null);
				UMode(2); UCutout(0); ULit(0);
				foreach (var bt in _sprBatches) {
					var o = bt.Obj;
					if (o.XrayAlpha <= 0) continue;
					USpriteWind(o);
					USprLit((float)o.SpriteLit); if (o.SpriteLit > 0) UAmb(s, o);
					UTint((float)(o.TintR * 0.75), (float)(o.TintG * 0.85), (float)o.TintB);
					UAlpha((float)(o.A / 255.0 * o.XrayAlpha));
					Gl.ActiveTexture(TextureUnit.Texture0); BindTexture(bt.Tex);
					Triangles(ref _counts.Sprites, bt.Start, bt.Count);
				}
				Gl.DepthFunc(DepthFunction.Lequal);
			}
		}

		// an object, or the part of its batches within the vertex range [from, to) (a piece of the transparent queue)
		private void DrawObj(Lua3DScene s, SceneObject o, int litScene, int from = 0, int to = int.MaxValue, bool mark = false, int instances = 1, bool queue = false) {
			bool look = o.HasLook;
			if (look && !_bareOnly && !DrawLook(s, o, litScene, from, to, mark, queue)) return;
			var c = EnsureObj(o);
			if (c.Batches.Count == 0) return;
			var mesh = c.Mesh;
			if (mesh != null) { BindMesh(mesh, false); SendMesh(o); }
			else if (!c.Cells) Bind3D(c.Vbo);
			UModel(o.Transform);
			if (_prepass) PreObject(o);
			UTint((float)o.TintR, (float)o.TintG, (float)o.TintB);
			// mask only on the main opaque pass
			UAlpha((mark ? o.PostMask : o.A) / 255.0f); UCutout(1);   // alpha-test: free for opaque texels, makes VRM hair/lashes cut out
			ULit((litScene == 1 && o.Lit) ? 1 : 0);
			if (litScene == 1 && o.Lit) UAmb(s, o);
			UEmissive((float)o.EmR, (float)o.EmG, (float)o.EmB);
			if (o.FlatR >= 0) UFlatCol((float)o.FlatR, (float)o.FlatG, (float)o.FlatB, 1f);
			else UFlatCol(0f, 0f, 0f, 0f);
			if (o.SplatSprite >= 0) { if (_prepass) PreSplat(s, o, c); else DrawSplatObj(s, o, c); return; }   // terrain splat: its own shader mode
			// per-object depth bias (polygon offset): lets a coplanar decal/marking sit cleanly on its surface
			// instead of z-fighting it (road stripes on the road, ground shadows, etc.).
			if (o.DepthBias != 0f) Bias(o.DepthBias);
			float fr = (float)(o.R / 255.0), fg = (float)(o.G / 255.0), fb = (float)(o.B / 255.0);
			UUVAnim(o); bool flows = _cUvAnim;
			if (o.Tag != 0) Uniform1(_uTag, o.Tag);
			if (o.StyleAnchor >= 0) {
				if (o.Mesh?.Skin != null) o.FitMesh();   // the box of its vertices
				double height = o.MaxY - o.MinY;
				double centre = o.MinY + height * o.StyleAnchor;
				Uniform4(_uBounds, (float)o.CenX, (float)centre, (float)o.CenZ, (float)height);
			}
			foreach (var bt in c.Batches) {
				int a = Math.Max(bt.Start, from), b = Math.Min(bt.Start + bt.Count, to);
				if (a >= b || look && LookOf(o, bt) != null) continue;
				uint gt = 0;
				if (mesh != null) { SendPart(o, bt.Part, bt.Pal); Cull(s, o, bt.Cull, bt.Cull && o.Mesh!.Parts[bt.Part].Turned); }
				if (!bt.Plain) {
					Gl.ActiveTexture(TextureUnit.Texture0);
					gt = bt.Pal ? PaletteTex() : TexFor(s, bt.TexId);
					if (gt == 0) {
						if (DrawAverage(s, bt.TexId, o)) DrawPropBatch(a, b - a, instances, mesh);
						continue;
					}
				}
				if (flows && bt.Pal == _cUvAnim) UUVAnim(o, bt.Pal);   // palette cells stay
				UMode(bt.Mode);
				if (bt.Mode == 0) UFlat(fr, fg, fb);
				else if (bt.Mode != SOLID) { BindNormalFor(s, bt.TexId); Gl.ActiveTexture(TextureUnit.Texture0); BindTexture(gt); }
				DrawPropBatch(a, b - a, instances, mesh);
			}
			if (mesh != null) { Cull(s, o, false); Uniform4(_uUnpack, 0f, 0f, 0f, 0f); }   // floats again
			if (o.Tag != 0) Uniform1(_uTag, 0);
			if (o.StyleAnchor >= 0) Uniform4(_uBounds, 0f, 0f, 0f, 0f);
			if (_cUvAnim) { _cUvAnim = false; Uniform4(_uUVAnim, 0f, 0f, 0f, 0f); }   // later draws (merged geometry) never scroll
			if (o.DepthBias != 0f) NoBias();
		}
		// terrain floor with splat shading: bind the four layer textures + the weight sprite and draw
		// the whole object in ONE call (per-quad texture batching is irrelevant — the shader blends)
		private void DrawSplatObj(Lua3DScene s, SceneObject o, ObjCache c) {
			uint t1 = TexFor(s, o.LayerTex1), t2 = TexFor(s, o.LayerTex2), t3 = TexFor(s, o.LayerTex3), t4 = TexFor(s, o.LayerTex4);
			uint sp = SpriteFor(s, o.SplatSprite);
			if (t1 == 0 || sp == 0) return;
			if (o.TerrainMaps && DrawTerrainObj(s, o, c, t1, t2, t3, t4, sp)) return;
			UMode(5);
			Uniform1(_uTex2, 2); Uniform1(_uTex3, 3); Uniform1(_uTex4, 4); Uniform1(_uSplat, 5);
			Uniform2(_uSplatSize, o.SplatW, o.SplatH);
			Uniform1(_uTexScale, o.LayerUvScale);
			Gl.ActiveTexture(TextureUnit.Texture2); BindTexture(t2 != 0 ? t2 : t1);
			Gl.ActiveTexture(TextureUnit.Texture3); BindTexture(t3 != 0 ? t3 : t1);
			Gl.ActiveTexture(TextureUnit.Texture4); BindTexture(t4 != 0 ? t4 : t1);
			Gl.ActiveTexture(TextureUnit.Texture5); BindTexture(sp);
			Gl.ActiveTexture(TextureUnit.Texture0); BindTexture(t1);
			DrawTerrainRanges(o, c, false);
		}

		internal static void TrimVertices(List<float> vertices) {
			if (vertices.Capacity <= 1 << 20) return;
			vertices.Clear();
			vertices.Capacity = 4096;
		}

		internal void TrimUploads() {
			TrimVertices(_tmp);
			ReleaseScratch();
			_scratch.Clear();
		}

		internal void TrimHidden(Lua3DScene s) {
			Prune(s);
			foreach (var o in s._objects.Values)
				if (!o.Visible && o.TerrainColumns > 0 && _cache.Remove(o, out var c)) FreeBuffers(c);
		}

		private void Prune(Lua3DScene s) {
			PruneMeshes(s);
			PruneCode(s);
			PruneCopies(s);
			PruneGrounds(s);
			TrimSpare(s);
			if (_cache.Count == 0 && _spriteCasters.Count == 0) return;
			_live.Clear(); foreach (var v in s._objects.Values) _live.Add(v);
			foreach (var g in _groups.Values) _live.Add(g.Stand);
			foreach (var o in PlantStands(s)) _live.Add(o);
			List<SceneObject>? dead = null;
			foreach (var kv in _cache) if (!_live.Contains(kv.Key)) { (dead ??= new()).Add(kv.Key); FreeBuffers(kv.Value); }
			if (dead != null) foreach (var o in dead) _cache.Remove(o);
			_gone.Clear();
			foreach (var (o, c) in _spriteCasters) {
				if (_live.Contains(o) && o.Kind == 3) continue;
				if (c.Vbo != 0) Gl.DeleteBuffer(c.Vbo);
				_gone.Add(o);
			}
			foreach (var o in _gone) _spriteCasters.Remove(o);
			_live.Clear();
			_gone.Clear();
		}
	}
}
