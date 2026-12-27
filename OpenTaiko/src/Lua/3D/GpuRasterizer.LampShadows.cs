using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// shadows of lamps, one atlas
	internal sealed partial class GpuRasterizer {
		private const double OPEN_REACH = 40;      // shadow reach of a lamp without a range
		private const double LAMP_CLIP = 1.0 / 1024;   // keeps the clamp of the depth shaders away from the near plane; as in lampshadow.glsl
		private const int GUARD = 3;               // texels past a face of a point lamp, for the filter
		private const int FORGET = 600;            // frames an unseen lamp keeps its tiles

		private struct Face { public double Rx, Ry, Rz, Ux, Uy, Uz, Fx, Fy, Fz, Tan; }
		private sealed class LampTiles {
			internal int Count, Side;               // Side 0: holds no tiles
			internal readonly int[] X = new int[6], Y = new int[6];
			internal readonly ulong[] Sig = new ulong[6];
			internal int Drawn;                     // bit per face
			internal readonly Face[] Faces = new Face[6];
			// pose of the maps
			internal double Px, Py, Pz, Dx, Dy, Dz, Cone, Reach, Near;
			// this frame
			internal SceneLight Lamp;
			internal int Index, Seen, At;
			internal int Asked, Retry;              // side it wanted; a smaller one is tried again then
			internal double Rank, Want;
			internal readonly Dictionary<SceneObject, SpriteCaster> Cards = new();
			internal bool Ready => Side > 0 && Drawn == (1 << Count) - 1;
		}
		private readonly Dictionary<(Light? handle, int index), LampTiles> _lampTiles = new();
		private readonly List<LampTiles> _lampsNow = new();
		private readonly List<SceneObject> _lampCards = new();
		private TileAtlas? _tiles;
		private uint _atlasTex, _atlasFbo;
		private int _atlasSize;
		private bool _atlasOk = true;
		// the face being drawn: culling uses it instead of _lightVP
		private bool _face; private Face _faceNow; private double _faceX, _faceY, _faceZ, _faceReach;

		private uint AtlasTexture() {
			if (_atlasTex == 0 && _scene != null) MakeAtlas(_scene);
			return _atlasTex;
		}
		private bool MakeAtlas(Lua3DScene s) {
			int size = s._lampShadows.Size > 0 ? s._lampShadows.Size : _plan.Atlas;
			if (GraphicsInfo.MaxTextureSize > 0) size = Math.Min(size, GraphicsInfo.MaxTextureSize);
			size = 1 << System.Numerics.BitOperations.Log2((uint)size);
			if (_atlasTex != 0 && _atlasSize == size) return true;
			FreeAtlas();
			uint back = (uint)Gl.GetInteger(GLEnum.FramebufferBinding);
			_atlasSize = size;
			_atlasTex = DepthTexture(TextureTarget.Texture2D, size, 1);
			_atlasOk = DepthTarget(_atlasTex, -1, out _atlasFbo);
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, back);
			_tiles = new(size);
			if (!_atlasOk) FreeAtlas();
			return _atlasOk;
		}
		private void FreeAtlas() {
			if (_atlasFbo != 0) { Gl.DeleteFramebuffer(_atlasFbo); _atlasFbo = 0; }
			if (_atlasTex != 0) { Gl.DeleteTexture(_atlasTex); _atlasTex = 0; }
			_atlasSize = 0; _tiles = null;
			foreach (var t in _lampTiles.Values) { t.Side = 0; t.Drawn = 0; }
		}
		private void ForgetTiles() {
			foreach (var t in _lampTiles.Values) { t.Drawn = 0; FreeCards(t); }
		}
		private void FreeCards(LampTiles t) {
			foreach (var c in t.Cards.Values) if (c.Vbo != 0) Gl.DeleteBuffer(c.Vbo);
			t.Cards.Clear();
		}
		private void FreeLampShadows(Lua3DScene? s) {
			FreeAtlas();
			foreach (var t in _lampTiles.Values) FreeCards(t);
			_lampTiles.Clear(); _lampsNow.Clear();
			if (s != null) ClearLampTiles(s);
		}
		private static void ClearLampTiles(Lua3DScene s) {
			var lights = CollectionsMarshal.AsSpan(s._lights);
			foreach (ref var l in lights) l.ShadowTile = 0;
		}
		private void GiveBack(LampTiles t) {
			for (int i = 0; t.Side > 0 && i < t.Count; i++) _tiles?.Give(t.Side, t.X[i], t.Y[i]);
			t.Side = 0; t.Drawn = 0;
		}

		/// <summary>Side of a tile for a lamp that wants `want` texels; the held side stays while it is near enough.</summary>
		internal static int TileSide(double want, int held, int most) {
			int side = TileAtlas.LEAST;
			while (side < most && side * 1.42 < want) side *= 2;
			if (held > 0 && held <= most && (side == held * 2 && want < held * 1.8 || side * 2 == held && want > held * 0.55)) return held;
			return side;
		}

		// ── geometry ──
		private static readonly Face[] s_cube = {
			new() { Rz = 1, Uy = 1, Fx = 1 }, new() { Rz = 1, Uy = 1, Fx = -1 }, new() { Rx = 1, Uz = 1, Fy = 1 },
			new() { Rx = 1, Uz = 1, Fy = -1 }, new() { Rx = 1, Uy = 1, Fz = 1 }, new() { Rx = 1, Uy = 1, Fz = -1 },
		};
		// a wide spot and a rectangle take the six tiles of a point lamp
		private static int FacesOf(in SceneLight l) => l.Kind == 1 && l.CosOut > 0.25 ? 1 : 6;
		private static void PoseLamp(LampTiles t) {
			ref var l = ref t.Lamp;
			(t.Px, t.Py, t.Pz, t.Dx, t.Dy, t.Dz, t.Cone) = (l.X, l.Y, l.Z, l.Dx, l.Dy, l.Dz, l.CosOut);
			t.Reach = l.Range > 0 ? l.Range : OPEN_REACH;
			t.Near = Math.Clamp(t.Reach * 0.02, 0.05, 0.3);
			double guard = t.Side / (double)(t.Side - 2 * GUARD);
			if (t.Count == 6) {
				for (int i = 0; i < 6; i++) { t.Faces[i] = s_cube[i]; t.Faces[i].Tan = guard; }
				return;
			}
			var a = AxesOf(-l.Dx, -l.Dy, -l.Dz);
			t.Faces[0] = new Face { Rx = a.Rx, Ry = a.Ry, Rz = a.Rz, Ux = a.Ux, Uy = a.Uy, Uz = a.Uz, Fx = a.Fx, Fy = a.Fy, Fz = a.Fz, Tan = Math.Sqrt(1 / (l.CosOut * l.CosOut) - 1) * guard + 0.01 };
		}
		private static bool SamePose(LampTiles t) {
			ref var l = ref t.Lamp;
			return t.Px == l.X && t.Py == l.Y && t.Pz == l.Z && t.Reach == (l.Range > 0 ? l.Range : OPEN_REACH) && (t.Count == 6 || t.Dx == l.Dx && t.Dy == l.Dy && t.Dz == l.Dz && t.Cone == l.CosOut);
		}
		private static void FaceMatrix(LampTiles t, int i, Span<float> m) {
			ref var f = ref t.Faces[i];
			double a = (t.Reach + t.Near) / (t.Reach - t.Near), b = -2 * t.Reach * t.Near / (t.Reach - t.Near), k = LAMP_CLIP, s = k / f.Tan;
			double r = f.Rx * t.Px + f.Ry * t.Py + f.Rz * t.Pz, u = f.Ux * t.Px + f.Uy * t.Py + f.Uz * t.Pz, d = f.Fx * t.Px + f.Fy * t.Py + f.Fz * t.Pz;
			m[0] = (float)(f.Rx * s); m[1] = (float)(f.Ux * s); m[2] = (float)(f.Fx * a * k); m[3] = (float)(f.Fx * k);
			m[4] = (float)(f.Ry * s); m[5] = (float)(f.Uy * s); m[6] = (float)(f.Fy * a * k); m[7] = (float)(f.Fy * k);
			m[8] = (float)(f.Rz * s); m[9] = (float)(f.Uz * s); m[10] = (float)(f.Fz * a * k); m[11] = (float)(f.Fz * k);
			m[12] = (float)(-r * s); m[13] = (float)(-u * s); m[14] = (float)((-d * a + b) * k); m[15] = (float)(-d * k);
		}
		// a world box and the pyramid of the face
		private bool BoxInFace(double x, double y, double z, double hx, double hy, double hz) {
			ref var f = ref _faceNow;
			x -= _faceX; y -= _faceY; z -= _faceZ;
			double depth = x * f.Fx + y * f.Fy + z * f.Fz, ed = Math.Abs(f.Fx) * hx + Math.Abs(f.Fy) * hy + Math.Abs(f.Fz) * hz;
			if (depth + ed <= 0 || depth - ed > _faceReach) return false;
			double wide = (depth + ed) * f.Tan;
			return Math.Abs(x * f.Rx + y * f.Ry + z * f.Rz) - (Math.Abs(f.Rx) * hx + Math.Abs(f.Ry) * hy + Math.Abs(f.Rz) * hz) <= wide
				&& Math.Abs(x * f.Ux + y * f.Uy + z * f.Uz) - (Math.Abs(f.Ux) * hx + Math.Abs(f.Uy) * hy + Math.Abs(f.Uz) * hz) <= wide;
		}

		// ── casters ──
		private Func<double, double, double, double, double, double, bool>? _nearLamp;
		private bool NearLamp(double x, double y, double z, double hx, double hy, double hz) {
			foreach (var t in _lampsNow) if (Reaches(t, x, y, z, hx, hy, hz)) return true;
			return false;
		}
		private static bool Reaches(LampTiles t, double x, double y, double z, double hx, double hy, double hz) {
			ref var l = ref t.Lamp;
			double r = l.Range > 0 ? l.Range : OPEN_REACH;
			double dx = Math.Max(Math.Abs(x - l.X) - hx, 0), dy = Math.Max(Math.Abs(y - l.Y) - hy, 0), dz = Math.Max(Math.Abs(z - l.Z) - hz, 0);
			return dx * dx + dy * dy + dz * dz < r * r;
		}
		private void GatherLampCasters(Lua3DScene s) {
			_shadowBuckets.Clear(); _shadowCuts.Clear(); _shadowObjs.Clear(); _shadowDyn.Clear(); _fixedCards.Clear(); _movingCards.Clear(); _dynRects.Clear(); _lampCards.Clear();
			foreach (var kv in _merge) {
				var mb = kv.Value;
				if (mb.Count == 0 || !HasTex(s, kv.Key.tex) || !NearLamp(mb.Cx, mb.Cy, mb.Cz, mb.Hx, mb.Hy, mb.Hz)) continue;
				if (HasHoles(s, kv.Key.tex)) _shadowCuts.Add((mb, kv.Key.tex)); else _shadowBuckets.Add(mb);
			}
			foreach (var o in s._objects.Values) {
				if (!o.Visible || o.N <= 0 || !o.CastShadow) continue;
				if (o.Kind == 3) {
					if (o.AfterPost) continue;
					double r = (o.Cards ??= new()).Sphere(o, 1, out double x, out double y, out double z);
					if (NearLamp(x, y, z, r, r, r)) _lampCards.Add(o);
				} else if (o.SplatSprite >= 0 && (!o.WorldSphere(out double x, out double y, out double z, out double r) || NearLamp(x, y, z, r, r, r))) AddCaster(s, o);
			}
			GatherGroundCasts(s, _nearLamp ??= NearLamp);
			if (_indexed) { _casters.Clear(); FindCasters(s, _nearLamp); }
			_castCopies = BeginCasts(s);
			foreach (var o in _casters)
				if ((!CullBounds(s, o, out double x, out double y, out double z, out double r, out _) || NearLamp(x, y, z, r, r, r)) && !(_castCopies && CastCopy(s, o))) AddCaster(s, o);
			TakeCasters();
		}
		// upright cards turned to the lamp
		private void LampCards(Lua3DScene s, LampTiles t) {
			_allCards.Clear();
			foreach (var o in _lampCards) {
				double r = o.Cards!.Sphere(o, 1, out double x, out double y, out double z);
				if (!Reaches(t, x, y, z, r, r, r)) continue;
				if (!t.Cards.TryGetValue(o, out var c)) t.Cards[o] = c = new();
				var d = o.D;
				ulong h = Mix((uint)RuntimeHelpers.GetHashCode(o), 3);
				void Add(double v) => h = Mix(h, (ulong)BitConverter.DoubleToInt64Bits(v));
				Add(t.Lamp.X); Add(t.Lamp.Z);
				_selectedCards.Clear();
				for (int i = 0; i < o.N; i++) {
					int k = i * PrimLayout.SpriteStride;
					if ((int)d[k + PrimLayout.SpriteBillboard] is not (1 or 2)) continue;
					XfPt(o.Transform, d[k], d[k + 1], d[k + 2], out double px, out double py, out double pz);
					double w = d[k + PrimLayout.SpriteW], tall = d[k + PrimLayout.SpriteH];
					int id = (int)d[k + PrimLayout.SpriteId];
					uint tex = SpriteFor(s, id);
					if (tex == 0) continue;
					_selectedCards.Add((k, tex, px, py, pz));
					h = Mix(Mix(h, tex), (uint)s._sprites[id].Rev);
					Add(px); Add(py); Add(pz); Add(w); Add(tall);
				}
				c.Tag = o.Tag;
				if (!c.Ready || c.Geometry != h) {
					c.Geometry = h; c.Ready = c.Dirty = true;
					c.Vertices.Clear(); c.Batches.Clear();
					foreach (var (k, tex, px, py, pz) in _selectedCards) {
						if (c.Batches.Count == 0 || c.Batches[^1].tex != tex) c.Batches.Add((tex, c.Vertices.Count / STRIDE, 0));
						CollectionsMarshal.AsSpan(c.Batches)[^1].count += 6;
						double dx = px - t.Lamp.X, dz = pz - t.Lamp.Z, l = Math.Sqrt(dx * dx + dz * dz), rx = l > 1e-6 ? dz / l : 1, rz = l > 1e-6 ? -dx / l : 0;
						SpriteVerts(c.Vertices, px, py, pz, rx, 0, rz, 0, 1, 0, d[k + PrimLayout.SpriteW], d[k + PrimLayout.SpriteH], false, rx, rz);
					}
					CardBounds(c);
				}
				_allCards.Add(c);
			}
			if (t.Cards.Count <= _allCards.Count + 8) return;
			var gone = new List<SceneObject>();
			foreach (var (o, c) in t.Cards) if (!_allCards.Contains(c)) { if (c.Vbo != 0) Gl.DeleteBuffer(c.Vbo); gone.Add(o); }
			foreach (var o in gone) t.Cards.Remove(o);
		}

		// ── one frame ──
		private readonly float[] _sunVp = new float[16];
		private void UpdateLampShadows(Lua3DScene s) {
			ClearLampTiles(s);
			if (!s._useLights) return;
			EnsureDepth();
			BendDepth(s);
			if (!_shadowOk || !MakeAtlas(s)) return;
			PickLamps(s);
			if (_lampsNow.Count == 0) return;
			_lightVP.CopyTo(_sunVp, 0);
			GatherLampCasters(s);
			PlaceTiles(s);
			DrawTiles(s);
			_sunVp.CopyTo(_lightVP, 0);

			int at = 0;
			var lights = CollectionsMarshal.AsSpan(s._lights);
			foreach (var t in _lampsNow) {
				if (!t.Ready) continue;
				lights[t.Index].ShadowTile = at + 1;
				double a = (t.Reach + t.Near) / (t.Reach - t.Near), b = -2 * t.Reach * t.Near / (t.Reach - t.Near);
				for (int i = 0; i < t.Count; i++, at++) {
					FaceMatrix(t, i, _shadeData.AsSpan(AT_TILE_VP + at * 16, 16));
					double k = 1.0 / _atlasSize;
					PutShade(AT_RECT + at * 4, t.X[i] * k, t.Y[i] * k, t.Side * k, t.Side * k);
					PutShade(AT_TILE + at * 4, t.Px, t.Py, t.Pz, t.Count == 6 ? 1 : 0);
					PutShade(AT_TILE_Q + at * 4, 2 * t.Faces[i].Tan / t.Side, a * 0.5 + 0.5, b * 0.5, s._lampShadows.LightSize);
				}
			}
			_counts.LampViews = at;
		}

		// lamps in view that fit the limit, the largest on the screen first
		private void PickLamps(Lua3DScene s) {
			_lampsNow.Clear();
			for (int i = 0; i < s._lights.Count; i++) {
				var l = s._lights[i];
				if (!l.Shadow || s.InBake(l) || l.R + l.G + l.B <= 0 || l.Range > 0 && !_view.SphereInView(l.X, l.Y, l.Z, l.Range)) continue;
				var key = (l.Handle, l.Handle == null ? i : -1);
				if (!_lampTiles.TryGetValue(key, out var t)) _lampTiles[key] = t = new();
				int count = FacesOf(l);
				if (t.Count != count) { GiveBack(t); t.Count = count; }
				t.Lamp = l; t.Index = i; t.Seen = _frame;
				double dx = l.X - s._camX, dy = l.Y - s._camY, dz = l.Z - s._camZ, r = l.Range > 0 ? l.Range : 10;
				double near = s._orthoHeight > 0 ? 1 : Math.Max(Math.Sqrt(dx * dx + dy * dy + dz * dz), r * 0.5);
				double size = r * s._scale / near;   // pixels
				t.Want = size * (count == 6 ? 1.2 : 2);
				t.Rank = size * (t.Side > 0 ? 1.3 : 1);
				_lampsNow.Add(t);
			}
			_lampsNow.Sort((a, b) => a.Rank != b.Rank ? b.Rank.CompareTo(a.Rank) : a.Index.CompareTo(b.Index));
			int left = Math.Min(LampViews(s), Lua3DScene.MAX_TILES);
			_lampsNow.RemoveAll(t => { if (t.Count > left) return true; left -= t.Count; return false; });
			List<(Light?, int)>? old = null;
			foreach (var (key, t) in _lampTiles) if (_frame - t.Seen > FORGET) (old ??= new()).Add(key);
			if (old != null) foreach (var key in old) { GiveBack(_lampTiles[key]); FreeCards(_lampTiles[key]); _lampTiles.Remove(key); }
		}
		private int TileLimit(Lua3DScene s) => s._lampShadows.PerFrame > 0 ? s._lampShadows.PerFrame : _plan.PerFrame;
		private void PlaceTiles(Lua3DScene s) {
			int left = TileLimit(s); bool one = true;
			foreach (var t in _lampsNow) {
				int side = TileSide(t.Want, t.Asked, Math.Max(_atlasSize / (t.Count == 6 ? 4 : 2), TileAtlas.LEAST));
				if (t.Side > 0 && (t.Side == side || t.Asked == side && _frame < t.Retry)) continue;
				// drawn in the frame that moves it, else the lamp loses its shadow for a while
				if (t.Ready && (left < Math.Min(t.Count, TileLimit(s)) || !one)) continue;
				int held = t.Side;
				GiveBack(t);
				t.Asked = side; t.Retry = _frame + 240;
				while (side >= TileAtlas.LEAST && !TakeTiles(t, side)) if (!Evict()) side /= 2;
				if (t.Side == 0) continue;
				if (held > 0) { left -= t.Count; one = false; }
			}
		}
		private bool TakeTiles(LampTiles t, int side) {
			for (int i = 0; i < t.Count; i++) {
				if (_tiles!.Take(side, out t.X[i], out t.Y[i])) continue;
				while (--i >= 0) _tiles.Give(side, t.X[i], t.Y[i]);
				return false;
			}
			t.Side = side; t.Drawn = 0;
			return true;
		}
		// tiles of the lamp that was not drawn for longest
		private bool Evict() {
			LampTiles? oldest = null;
			foreach (var t in _lampTiles.Values) if (t.Side > 0 && !_lampsNow.Contains(t) && (oldest == null || t.Seen < oldest.Seen)) oldest = t;
			if (oldest == null) return false;
			GiveBack(oldest);
			return true;
		}

		private readonly List<LampTiles> _lampOrder = new();
		private void DrawTiles(Lua3DScene s) {
			_lampOrder.Clear();
			_lampOrder.AddRange(_lampsNow);
			_lampOrder.Sort((a, b) => a.Ready != b.Ready ? a.Ready.CompareTo(b.Ready) : a.At != b.At ? a.At.CompareTo(b.At) : b.Rank.CompareTo(a.Rank));
			int limit = TileLimit(s), done = 0;
			foreach (var t in _lampOrder) {
				if (t.Side == 0) continue;
				bool same = t.Ready && SamePose(t);
				// one lamp a frame may pass the limit: its faces belong together
				if (!same && done > 0 && done + t.Count > limit) continue;
				if (done >= limit) break;
				if (!same) { PoseLamp(t); t.Drawn = 0; }
				LampCards(s, t);
				_faceX = t.Px; _faceY = t.Py; _faceZ = t.Pz; _faceReach = t.Reach;
				_face = true;
				bool drew = false;
				for (int i = 0; i < t.Count; i++) {
					_faceNow = t.Faces[i];
					ulong sig = Select(s);
					if (same && (sig == t.Sig[i] || done >= limit)) continue;
					FaceMatrix(t, i, _lightVP);
					Gl.BindFramebuffer(FramebufferTarget.Framebuffer, _atlasFbo);
					Gl.Viewport(t.X[i], t.Y[i], (uint)t.Side, (uint)t.Side);
					Gl.Enable(EnableCap.ScissorTest);
					Gl.Scissor(t.X[i], t.Y[i], (uint)t.Side, (uint)t.Side);
					GlPass.ClearDepth(Gl);
					DrawSelected(s);
					Gl.Disable(EnableCap.ScissorTest);
					t.Sig[i] = sig; t.Drawn |= 1 << i;
					done++; drew = true;
				}
				_face = false;
				if (drew) t.At = _frame;
			}
			_counts.LampTiles = done;
		}
	}
}
