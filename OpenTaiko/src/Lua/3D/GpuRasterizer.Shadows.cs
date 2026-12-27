using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// The sun shadow map pass.
	internal sealed partial class GpuRasterizer {
		// ── sun SHADOW MAP. The lit fragment shader is compiled in TWO variants: the DEFAULT _prog has NO shadow
		// code at all (so stages that don't use shadows are byte-identical to before — no predicated texture
		// taps), and _progShadow adds the depth-map sampling. We SWITCH PROGRAMS per frame (BindWorldProgram)
		// rather than branch on a uniform inside one shared shader: a uniform branch is PREDICATED on GLES/ANGLE,
		// so the 4 shadow taps + the light-space transform would run for EVERY fragment of EVERY stage — that was
		// the 10× regression. Variants confine the cost to scenes that actually want shadows.
		private uint _progDepth, _progDepthSpr, _progShadow, _shadowFbo, _shadowTex;
		private int _uDLightVP, _uDModel, _uDSLightVP, _uDSTex, _uDSModel, _uDUnpack, _uDSUnpack, _uDSUvUnpack;
		private int _uLightVP, _uShadow, _uShadowTexel;
		private bool _shadowOk = true;
		private bool _worldShadow;       // which world variant is currently bound (so a mid-pass rebind matches)
		private const int SHADOW_SIZE = 1920;   // full-HD shadow map over a tight player-centred box (HALF 60) = ~16 texels/unit
		// shadow half-extent now lives on the scene (Lua3DScene._shadowHalf, SetShadowArea)
		private readonly float[] _lightVP = new float[16];

		private sealed class SpriteCaster {
			public uint Vbo;
			public ulong Selection, Geometry, Source, Light;
			public int ChangedAt = int.MinValue / 2;
			public bool Ready, Dirty;
			public int Tag;
			public ulong BoundsOf; public double X, Y, Z, Hx, Hy, Hz;   // CardBounds
			public readonly List<float> Vertices = new();
			public readonly List<(uint tex, int start, int count)> Batches = new();
		}
		private readonly Dictionary<SceneObject, SpriteCaster> _spriteCasters = new();
		private readonly List<SpriteCaster> _fixedCards = new(), _movingCards = new();
		private readonly List<(int k, uint tex, double x, double y, double z)> _selectedCards = new();

		// The shadow map is redrawn only when something it shows changed, told by two hashes. The static one covers the
		// light matrix, the merge buckets, and the objects and sprite silhouettes whose cast has not changed for
		// SHADOW_SETTLE frames; the dynamic one the objects and silhouettes that changed since. A static change redraws the
		// whole map. A dynamic change only mends it: the texels the dynamic casters covered and cover now are copied back
		// from a map of the static casters alone, then the dynamic casters are drawn over them.
		private bool _shadowValid; private ulong _shadowSig;
		private readonly List<MergeBuf> _shadowBuckets = new(256);
		private readonly List<(MergeBuf mb, int tex)> _shadowCuts = new();   // buckets whose texture has holes
		private readonly Dictionary<int, (int entry, int rev, bool holes)> _texHoles = new();
		// solid: every batch draws in the plain depth program (flat, palette, or a texture with no cut-out texel)
		private readonly List<(SceneObject o, ObjCache c, bool solid)> _shadowObjs = new(256), _shadowDyn = new(16);
		private readonly List<SceneObject> _casters = new(256);   // lit opaque objects that may cast, before view culling
		private const int SHADOW_SETTLE = 60;
		private ulong _sigStatic, _sigDyn, _shadowDynSig;
		private uint _shadowStaticFbo, _shadowStaticTex; private bool _shadowStaticOk = true, _shadowStaticValid; private ulong _shadowStaticSig;
		// texel rectangles, X1 and Y1 exclusive: what the dynamic casters cover now, what they covered in the map, the copy
		internal struct SRect { public int X0, Y0, X1, Y1; }
		private List<SRect> _dynRects = new(16), _drawnRects = new(16);
		private readonly List<SRect> _mend = new(16);

		private bool EnsureShadows(Lua3DScene s) {
			EnsureDepth();
			BendDepth(s);
			if (!WantsExt(s) || !_extOk) EnsurePlain(true);
			if (!_shadowOk) return false;
			if (_shadowFbo != 0) return true;
			_shadowValid = false;
			_shadowOk = MakeShadowTarget(out _shadowTex, out _shadowFbo);
			return _shadowOk;
		}
		// the static casters' map, made the first time dynamic casters mend the map
		private bool EnsureShadowStatic() {
			if (!_shadowStaticOk) return false;
			if (_shadowStaticFbo != 0) return true;
			_shadowStaticValid = false;
			_shadowStaticOk = MakeShadowTarget(out _shadowStaticTex, out _shadowStaticFbo);
			return _shadowStaticOk;
		}
		private unsafe bool MakeShadowTarget(out uint tex, out uint fbo) {
			tex = fbo = 0;
			try {
				tex = Gl.GenTexture();
				BindTexture(tex);
				Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)InternalFormat.DepthComponent24, SHADOW_SIZE, SHADOW_SIZE, 0, PixelFormat.DepthComponent, PixelType.UnsignedInt, (void*)0);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
				uint back = (uint)Gl.GetInteger(GLEnum.FramebufferBinding);
				fbo = Gl.GenFramebuffer();
				Gl.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
				Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, TextureTarget.Texture2D, tex, 0);
				var st = Gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer);
				Gl.BindFramebuffer(FramebufferTarget.Framebuffer, back);
				if (st != GLEnum.FramebufferComplete) { Trace.TraceError("Shadow FBO incomplete: " + st); return false; }
				return true;
			} catch (Exception e) { Trace.TraceError("Shadow FBO failed: " + e); return false; }
		}

		// orthographic light view-projection (column-major), looking along the sun, covering an area in front of
		// the camera. Maps a world point so clip.xy∈[-1,1] over ±HALF and clip.z (=p.z after *0.5+0.5) over [0,1].
		private void BuildLightVP(Lua3DScene s) {
			const double DEPTH = 260.0; double HALF = s._shadowHalf;
			// centre on the player (SetShadowFocus) when given — the faked-ortho iso camera sits far back, so
			// camera+forward*38 lands behind the action and the map would miss the player entirely.
			double fxC, fyC, fzC;
			if (s._shadowFocusSet) { fxC = s._sfx; fyC = s._sfy; fzC = s._sfz; }
			else { fxC = s._camX + s._Fx * 38; fyC = s._camY + s._Fy * 38; fzC = s._camZ + s._Fz * 38; }
			double lx = s._sunX, ly = s._sunY, lz = s._sunZ;
			double ll = Math.Sqrt(lx * lx + ly * ly + lz * lz); if (ll < 1e-6) { lx = 0; ly = 1; lz = 0; } else { lx /= ll; ly /= ll; lz /= ll; }
			double fX = -lx, fY = -ly, fZ = -lz;
			double ex = fxC + lx * DEPTH * 0.5, ey = fyC + ly * DEPTH * 0.5, ez = fzC + lz * DEPTH * 0.5;
			double upx = 0, upy = 1, upz = 0; if (Math.Abs(fY) > 0.95) { upx = 0; upy = 0; upz = 1; }
			double rX = fY * upz - fZ * upy, rY = fZ * upx - fX * upz, rZ = fX * upy - fY * upx;
			double rl = Math.Sqrt(rX * rX + rY * rY + rZ * rZ); rX /= rl; rY /= rl; rZ /= rl;
			double uX = rY * fZ - rZ * fY, uY = rZ * fX - rX * fZ, uZ = rX * fY - rY * fX;
			double sH = 1.0 / HALF, sD = 2.0 / DEPTH;
			double ef = ex * fX + ey * fY + ez * fZ;
			// texel snap on a grid tied to a point near the view centre: a turning sun turns the grid about that point
			double texel = (2.0 * HALF) / SHADOW_SIZE;
			ViewPivot(s, fxC, fyC, fzC, HALF, out double pxC, out double pzC);
			// half a texel off the pivot: a focus on the pivot stays clear of the grid lines
			_snapAt ??= new[] { pxC - (rX + uX) * texel * 0.5, fyC - (rY + uY) * texel * 0.5, pzC - (rZ + uZ) * texel * 0.5 };
			var (er, eu) = SnapLight(_snapAt, pxC, fyC, pzC, fxC, fyC, fzC, rX, rY, rZ, uX, uY, uZ, lx, ly, lz, texel);
			var m = _lightVP;   // column-major (m[col*4+row])
			m[0] = (float)(rX * sH); m[1] = (float)(uX * sH); m[2] = (float)(fX * sD); m[3] = 0;
			m[4] = (float)(rY * sH); m[5] = (float)(uY * sH); m[6] = (float)(fY * sD); m[7] = 0;
			m[8] = (float)(rZ * sH); m[9] = (float)(uZ * sH); m[10] = (float)(fZ * sD); m[11] = 0;
			m[12] = (float)(-er * sH); m[13] = (float)(-eu * sH); m[14] = (float)(-ef * sD - 1.0); m[15] = 1;
		}
		private double[]? _snapAt;   // world point the texel grid is tied to
		/// <summary>The line of sight at the focus height (x, z); the focus when the camera looks level or the point is a
		/// half extent away.</summary>
		internal static void ViewPivot(Lua3DScene s, double fx, double fy, double fz, double half, out double px, out double pz) {
			px = fx; pz = fz;
			if (s._Fy > -0.05) return;
			double t = (fy - s._camY) / s._Fy;
			double vx = s._camX + s._Fx * t, vz = s._camZ + s._Fz * t;
			if (t > 0 && (vx - fx) * (vx - fx) + (vz - fz) * (vz - fz) < half * half) { px = vx; pz = vz; }
		}
		/// <summary>Light-space x and y of the focus f, snapped to whole texels from the anchor a; the anchor follows the
		/// pivot p by whole texels across the light and freely along it, which leaves the grid in place.</summary>
		internal static (double er, double eu) SnapLight(double[] a, double px, double py, double pz, double fx, double fy, double fz,
			double rX, double rY, double rZ, double uX, double uY, double uZ, double lX, double lY, double lZ, double texel) {
			double dx = px - a[0], dy = py - a[1], dz = pz - a[2];
			double sr = Math.Floor((dx * rX + dy * rY + dz * rZ) / texel) * texel;
			double su = Math.Floor((dx * uX + dy * uY + dz * uZ) / texel) * texel;
			double sl = dx * lX + dy * lY + dz * lZ;
			// kept while the pivot stays in its texel: a still scene keeps the same matrix bits and its cached map
			if (sr != 0 || su != 0 || Math.Abs(sl) >= texel) { a[0] += rX * sr + uX * su + lX * sl; a[1] += rY * sr + uY * su + lY * sl; a[2] += rZ * sr + uZ * su + lZ * sl; }
			double ar = a[0] * rX + a[1] * rY + a[2] * rZ, au = a[0] * uX + a[1] * uY + a[2] * uZ;
			return (ar + Math.Floor((fx * rX + fy * rY + fz * rZ - ar) / texel) * texel, au + Math.Floor((fx * uX + fy * uY + fz * uZ - au) / texel) * texel);
		}

		// whether a world box (centre, half extents) reaches into the shadow map's light box: clip -1..1 across, and
		// not past the far end (casters nearer than the near end are clamped onto it by the depth shaders)
		private bool BoxInLight(double cx, double cy, double cz, double hx, double hy, double hz) {
			if (_face) return BoxInFace(cx, cy, cz, hx, hy, hz);
			var m = _lightVP;
			for (int i = 0; i < 3; i++) {
				double c = m[i] * cx + m[4 + i] * cy + m[8 + i] * cz + m[12 + i];
				double e = Math.Abs(m[i]) * hx + Math.Abs(m[4 + i]) * hy + Math.Abs(m[8 + i]) * hz;
				if (c - e > 1.0 || (i < 2 && c + e < -1.0)) return false;
			}
			return true;
		}
		// the same for a world sphere: each light axis is a scaled unit vector, so the sphere spans radius x its scale
		private bool SphereInLight(double cx, double cy, double cz, double r) {
			if (_face) return BoxInFace(cx, cy, cz, r, r, r);
			var m = _lightVP;
			for (int i = 0; i < 3; i++) {
				double c = m[i] * cx + m[4 + i] * cy + m[8 + i] * cz + m[12 + i];
				double e = r * Math.Sqrt(m[i] * m[i] + m[4 + i] * m[4 + i] + m[8 + i] * m[8 + i]);
				if (c - e > 1.0 || (i < 2 && c + e < -1.0)) return false;
			}
			return true;
		}

		private void ClearSpriteCasters() {
			foreach (var c in _spriteCasters.Values) if (c.Vbo != 0) Gl.DeleteBuffer(c.Vbo);
			_spriteCasters.Clear(); _fixedCards.Clear(); _movingCards.Clear();
			_shadowValid = _shadowStaticValid = false;
			ForgetShade();
		}

		private void BuildCasters(Lua3DScene s, ulong light) {
			_fixedCards.Clear(); _movingCards.Clear();
			SunPerp(s, out double rx, out double rz);
			ulong azimuth = Mix((ulong)BitConverter.DoubleToInt64Bits(rx), (ulong)BitConverter.DoubleToInt64Bits(rz));
			foreach (var o in SpriteObjects(s)) {
				if (o.Kind != 3 || o.N <= 0 || !o.Visible || !o.CastShadow || o.AfterPost) continue;
				if (o.N > 1) {
					double radius = (o.Cards ??= new()).Sphere(o, 1, out double x, out double y, out double z);
					if (!SphereInLight(x, y, z, radius)) continue;
				}
				if (!_spriteCasters.TryGetValue(o, out var c)) _spriteCasters[o] = c = new();
				ulong source = Mix((uint)RuntimeHelpers.GetHashCode(o), (uint)o.GeomVersion);
				if (o.Transform != null) foreach (double v in o.Transform) source = Mix(source, (ulong)BitConverter.DoubleToInt64Bits(v));
				ulong selection = Mix(Mix(Mix(source, light), azimuth), (uint)s._spriteRevision);
				if (!c.Ready || c.Selection != selection) {
					SelectCasters(s, o, c, source, light, azimuth, rx, rz);
					c.Selection = selection; c.Ready = true;
				}
				if (c.Batches.Count == 0) continue;
				if (_bent) { c.Tag = o.Tag; _sigStatic = Mix(_sigStatic, (uint)o.Tag); }
				if (_frame - c.ChangedAt >= SHADOW_SETTLE) {
					_fixedCards.Add(c); _sigStatic = Mix(_sigStatic, c.Geometry);
				} else {
					_movingCards.Add(c); _sigDyn = Mix(_sigDyn, c.Geometry);
					var v = CollectionsMarshal.AsSpan(c.Vertices);
					for (int k = 0; k < v.Length; k += 6 * STRIDE) {
						double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
						for (int i = k; i < k + 6 * STRIDE; i += STRIDE) LightBox(_lightVP, v[i], v[i + 1], v[i + 2], ref x0, ref y0, ref x1, ref y1);
						if (TexelRect(x0, y0, x1, y1, out var r)) _dynRects.Add(r);
					}
				}
			}
		}

		private void SelectCasters(Lua3DScene s, SceneObject o, SpriteCaster c, ulong source, ulong light, ulong azimuth, double rx, double rz) {
			_selectedCards.Clear();
			var d = o.D;
			ulong geometry = Mix((uint)RuntimeHelpers.GetHashCode(o), azimuth);
			for (int i = 0; i < o.N; i++) {
				int k = i * PrimLayout.SpriteStride;
				int bb = (int)d[k + PrimLayout.SpriteBillboard];
				if (bb != 1 && bb != 2) continue;
				XfPt(o.Transform, d[k], d[k + 1], d[k + 2], out double x, out double y, out double z);
				double w = d[k + PrimLayout.SpriteW], h = d[k + PrimLayout.SpriteH];
				if (!SphereInLight(x, y + h * 0.5, z, Math.Sqrt(w * w + h * h) * 0.5 + 0.001)) continue;
				int id = (int)d[k + PrimLayout.SpriteId];
				uint tex = SpriteFor(s, id);
				if (tex == 0) continue;
				_selectedCards.Add((k, tex, x, y, z));
				geometry = Mix(Mix(geometry, tex), (uint)s._sprites[id].Rev);
				geometry = Mix(Mix(geometry, (ulong)BitConverter.DoubleToInt64Bits(x)), (ulong)BitConverter.DoubleToInt64Bits(y));
				geometry = Mix(Mix(geometry, (ulong)BitConverter.DoubleToInt64Bits(z)), (ulong)BitConverter.DoubleToInt64Bits(w));
				geometry = Mix(geometry, (ulong)BitConverter.DoubleToInt64Bits(h));
			}
			// identical resubmissions keep the buffer, light motion alone is not object motion
			bool changed = c.Source != source || c.Light == light;
			c.Source = source; c.Light = light;
			if (c.Ready && c.Geometry == geometry) return;
			if (c.Ready && changed) c.ChangedAt = _frame;
			c.Geometry = geometry; c.Dirty = true;
			c.Vertices.Clear(); c.Batches.Clear();
			foreach (var (k, tex, x, y, z) in _selectedCards) {
				if (c.Batches.Count == 0 || c.Batches[^1].tex != tex) c.Batches.Add((tex, c.Vertices.Count / STRIDE, 0));
				CollectionsMarshal.AsSpan(c.Batches)[^1].count += 6;
				SpriteVerts(c.Vertices, x, y, z, rx, 0, rz, 0, 1, 0, d[k + PrimLayout.SpriteW], d[k + PrimLayout.SpriteH], false, rx, rz);
			}
		}

		// horizontal unit vector across the sun: the width axis of the sprite casters
		internal static void SunPerp(Lua3DScene s, out double rx, out double rz) {
			double sdx = s._sunX, sdz = s._sunZ;
			double shl = Math.Sqrt(sdx * sdx + sdz * sdz);
			if (shl > 1e-6) { rx = sdz / shl; rz = -sdx / shl; } else { rx = 1; rz = 0; }
		}

		// The shadow pass's casters, split into static and dynamic (see _shadowSig), with the two hashes and the texels the
		// dynamic casters cover. The hashes cover everything that decides the map: the light matrix, which merge buckets
		// and objects cast, their geometry and transforms, and the sprite silhouettes.
		private void GatherCasters(Lua3DScene s) {
			_shadowBuckets.Clear(); _shadowCuts.Clear(); _shadowObjs.Clear(); _shadowDyn.Clear(); _dynRects.Clear();
			ulong h = 14695981039346656037UL;
			foreach (float f in _lightVP) h = Mix(h, (uint)BitConverter.SingleToInt32Bits(f));
			ulong light = h;
			if (_bent) h = Mix(h, BendState(s));
			// only the geometry inside the light box casts into the map → skip merge buckets whose vertex box
			// misses it; the box is tested in light space, so tall casters upwind of a low sun stay.
			foreach (var kv in _merge) {
				var mb = kv.Value;
				if (mb.Count == 0 || !HasTex(s, kv.Key.tex)) continue;   // a bucket that draws nothing casts nothing
				if (!BoxInLight(mb.Cx, mb.Cy, mb.Cz, mb.Hx, mb.Hy, mb.Hz)) continue;
				h = Mix(h, (ulong)mb.Rev);
				if (!HasHoles(s, kv.Key.tex)) { _shadowBuckets.Add(mb); continue; }
				_shadowCuts.Add((mb, kv.Key.tex));
				var cut = s._tex[kv.Key.tex];
				h = Mix(Mix(h, (uint)RuntimeHelpers.GetHashCode(cut)), (uint)cut.Rev);
			}
			_sigStatic = h; _sigDyn = 14695981039346656037UL;
			// splat-shaded terrain draws solo (not merged) but must still cast — hills shadow valleys
			foreach (var o in SplatObjects(s)) {
				if (o.SplatSprite < 0 || !o.Visible || o.N <= 0 || !o.CastShadow) continue;
				if (o.WorldSphere(out double scx, out double scy, out double scz, out double sr) && !SphereInLight(scx, scy, scz, sr)) continue;
				AddCaster(s, o);
			}
			GatherGroundCasts(s);
			// the other lit opaque objects outside the merge (models and props placed by a transform, tinted,
			// emissive or recoloured objects, flat quads) cast with their own model matrix, on screen or not. Unlit
			// objects ignore the sun and cast nothing.
			if (_indexed) FindCasters(s);
			_castCopies = BeginCasts(s);
			foreach (var o in _casters) {
				if (CullBounds(s, o, out double ocx, out double ocy, out double ocz, out double orr, out var box) && !SphereInLight(ocx, ocy, ocz, orr)) continue;
				if (s._deferUploads && o.LookReach == 0 && o.HasBounds && !o.BoundsSet && o.Kind == 2 && o.Pose is { Anim: -1 } && o.SwayAmp == 0) {
					var (hx, hy, hz) = box?.Half ?? Extents(o);
					if (!BoxInLight(ocx, ocy, ocz, hx, hy, hz)) continue;
				}
				if (_castCopies && CastCopy(s, o)) continue;
				AddCaster(s, o);
			}
			if (_castCopies) EndCasts();
			GatherPlantCasts(s);
			BuildCasters(s, light);
			// the hook may move casters out of their boxes
			if (_bent && _shadowDyn.Count + _movingCards.Count > 0) { _dynRects.Clear(); _dynRects.Add(new SRect { X1 = SHADOW_SIZE, Y1 = SHADOW_SIZE }); }
		}
		// whether a merged texture has cut-out texels, without uploading it
		private bool HasHoles(Lua3DScene s, int id) {
			if (_views.ContainsKey(id) || !s._tex.TryGetValue(id, out var te)) return false;
			if (_glTex.TryGetValue(id, out var e) && e.Rev == te.Rev || _glTex.Srgb.TryGetValue(id, out e) && e.Rev == te.Rev) return !e.Opaque;
			if (te.Pix == null) return !(te.Pending?.Opaque ?? te.Opaque ?? true);
			int entry = RuntimeHelpers.GetHashCode(te);   // an id registered anew counts from one again
			if (_texHoles.TryGetValue(id, out var known) && known.entry == entry && known.rev == te.Rev) return known.holes;
			bool holes = Array.Exists(te.Pix, p => p < 0);
			_texHoles[id] = (entry, te.Rev, holes);
			return holes;
		}
		private void AddCaster(Lua3DScene s, SceneObject o) {
			var c = EnsureObj(o);
			if (c.Batches.Count == 0) return;
			ulong h = 14695981039346656037UL;
			h = Mix(h, (uint)RuntimeHelpers.GetHashCode(o)); h = Mix(h, (uint)o.GeomVersion); h = Mix(h, (uint)c.Serial);
			if (o.Mesh != null) h = Mix(h, (uint)o.Mesh.Version);
			var t = o.Transform;
			if (t != null) foreach (double v in t) h = Mix(h, (ulong)BitConverter.DoubleToInt64Bits(v));
			if (_bent) h = Mix(h, (uint)o.Tag);
			bool solid = true;
			if (o.HasLook) { h = LookHash(s, o, c, h); solid = false; }
			else if (o.SplatSprite < 0)   // the batches whose texture is missing are skipped, the others cast through their texture's alpha
				for (int i = 0; i < c.Batches.Count; i++) {
					var bt = c.Batches[i];
					if (bt.Plain || bt.Pal) continue;
					if (SolidMaterial(s, bt.TexId)) continue;
					if (!HasTex(s, bt.TexId)) { h = Mix(h, (uint)i + 1); solid = false; continue; }
					if (s._tex.TryGetValue(bt.TexId, out var te)) h = Mix(h, (uint)te.Rev);
					if (solid && !OpaqueTex(s, bt.TexId)) solid = false;
				}
			if (!c.ShadowSeen) { c.ShadowSeen = true; c.ShadowSig = h; }
			else if (h != c.ShadowSig) { c.ShadowSig = h; c.ShadowAt = _frame; }
			if (_frame - c.ShadowAt >= SHADOW_SETTLE) { _shadowObjs.Add((o, c, solid)); _sigStatic = Mix(_sigStatic, h); return; }
			_shadowDyn.Add((o, c, solid)); _sigDyn = Mix(_sigDyn, h);
			if (o.HasLook && Moves(o, c)) _dynRects.Add(new SRect { X1 = SHADOW_SIZE, Y1 = SHADOW_SIZE });   // may leave its box
			else if (ObjTexels(_lightVP, o, out var r)) _dynRects.Add(r);
		}
		private static ulong Mix(ulong h, ulong v) => (h ^ (v + 0x9E3779B97F4A7C15UL + (h << 6) + (h >> 2))) * 0x100000001B3UL;

		// widen a light-space xy box by a world point, through the light matrix m
		private static void LightBox(float[] m, double x, double y, double z, ref double x0, ref double y0, ref double x1, ref double y1) {
			double lx = m[0] * x + m[4] * y + m[8] * z + m[12], ly = m[1] * x + m[5] * y + m[9] * z + m[13];
			if (lx < x0) x0 = lx; if (lx > x1) x1 = lx;
			if (ly < y0) y0 = ly; if (ly > y1) y1 = ly;
		}
		/// <summary>The shadow-map texels an object covers through the light matrix <paramref name="m"/>: the corners of its
		/// box in its own space (its automatic bounds, or the box of its primitives when the stage set the bounds) through
		/// its transform. False when it misses the map.</summary>
		internal static bool ObjTexels(float[] m, SceneObject o, out SRect r) {
			double bx0, by0, bz0, bx1, by1, bz1;
			if (!o.BoundsSet) { bx0 = o.MinX; by0 = o.MinY; bz0 = o.MinZ; bx1 = o.MaxX; by1 = o.MaxY; bz1 = o.MaxZ; }
			else if (o.Mesh != null) o.Mesh.Box(o, out bx0, out by0, out bz0, out bx1, out by1, out bz1);
			else {
				bx0 = by0 = bz0 = double.MaxValue; bx1 = by1 = bz1 = double.MinValue;
				var d = o.D; int stride = PrimLayout.Stride(o.Kind), corners = PrimLayout.Corners(o.Kind), step = PrimLayout.CornerStep(o.Kind);
				for (int p = 0; p < o.N; p++)
					for (int i = 0, k = p * stride; i < corners; i++, k += step) {
						bx0 = Math.Min(bx0, d[k]); by0 = Math.Min(by0, d[k + 1]); bz0 = Math.Min(bz0, d[k + 2]);
						bx1 = Math.Max(bx1, d[k]); by1 = Math.Max(by1, d[k + 1]); bz1 = Math.Max(bz1, d[k + 2]);
					}
			}
			double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
			for (int i = 0; i < 8; i++) {
				XfPt(o.Transform, (i & 1) == 0 ? bx0 : bx1, (i & 2) == 0 ? by0 : by1, (i & 4) == 0 ? bz0 : bz1, out double wx, out double wy, out double wz);
				LightBox(m, wx, wy, wz, ref x0, ref y0, ref x1, ref y1);
			}
			return TexelRect(x0, y0, x1, y1, out r);
		}
		/// <summary>A light-space xy box (the map spans -1..1) as map texels, two texels wider on each side; the whole map
		/// when the box is not finite. False when it misses the map.</summary>
		internal static bool TexelRect(double x0, double y0, double x1, double y1, out SRect r) {
			const int N = SHADOW_SIZE;
			r = new SRect { X1 = N, Y1 = N };
			if (!(double.IsFinite(x0) && double.IsFinite(y0) && double.IsFinite(x1) && double.IsFinite(y1))) return true;
			if (x1 < -1.0 || x0 > 1.0 || y1 < -1.0 || y0 > 1.0) return false;
			r = new SRect {
				X0 = (int)Math.Max(0, Math.Floor((x0 * 0.5 + 0.5) * N) - 2), Y0 = (int)Math.Max(0, Math.Floor((y0 * 0.5 + 0.5) * N) - 2),
				X1 = (int)Math.Min(N, Math.Ceiling((x1 * 0.5 + 0.5) * N) + 2), Y1 = (int)Math.Min(N, Math.Ceiling((y1 * 0.5 + 0.5) * N) + 2),
			};
			return r.X0 < r.X1 && r.Y0 < r.Y1;
		}

		// Bring the map up to date (see _shadowSig): redrawn whole, mended where the dynamic casters were and are, or kept.
		private void UpdateShadowMap(Lua3DScene s) {
			bool whole = !_shadowValid || _sigStatic != _shadowSig;
			if (!whole && _sigDyn == _shadowDynSig) { _counts.Hits++; return; }
			if (!whole && !EnsureShadowStatic()) whole = true;
			if (whole) {
				_counts.Redraws++;
				GlPass.Target(Gl, _shadowFbo, SHADOW_SIZE, SHADOW_SIZE);
				GlPass.ClearDepth(Gl);
				DrawCasters(s, true, true);
				_shadowSig = _sigStatic; _shadowValid = true;
			} else {
				_counts.Repairs++;
				if (!_shadowStaticValid || _shadowStaticSig != _sigStatic) {
					_counts.StaticMaps++;
					GlPass.Target(Gl, _shadowStaticFbo, SHADOW_SIZE, SHADOW_SIZE);
					GlPass.ClearDepth(Gl);
					DrawCasters(s, true, false);
					_shadowStaticSig = _sigStatic; _shadowStaticValid = true;
				}
				// the texels to restore: every rectangle of the last and the current dynamic casters, overlapping ones joined
				_mend.Clear();
				foreach (var r in _drawnRects) JoinRect(_mend, r);
				foreach (var r in _dynRects) JoinRect(_mend, r);
				if (_mend.Count > 8) {
					var u = _mend[0];
					foreach (var r in _mend) u = Union(u, r);
					_mend.Clear(); _mend.Add(u);
				}
				Gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, _shadowStaticFbo);
				Gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer, _shadowFbo);
				_counts.Rects += _mend.Count;
				foreach (var r in _mend) _counts.RepairArea += (r.X1 - r.X0) * (r.Y1 - r.Y0);
				foreach (var r in _mend) Gl.BlitFramebuffer(r.X0, r.Y0, r.X1, r.Y1, r.X0, r.Y0, r.X1, r.Y1, (uint)ClearBufferMask.DepthBufferBit, GLEnum.Nearest);
				GlPass.Target(Gl, _shadowFbo, SHADOW_SIZE, SHADOW_SIZE);
				DrawCasters(s, false, true);
			}
			_shadowDynSig = _sigDyn;
			(_drawnRects, _dynRects) = (_dynRects, _drawnRects);
		}
		private static SRect Union(SRect a, SRect b) => new SRect { X0 = Math.Min(a.X0, b.X0), Y0 = Math.Min(a.Y0, b.Y0), X1 = Math.Max(a.X1, b.X1), Y1 = Math.Max(a.Y1, b.Y1) };
		/// <summary>Add a rectangle to a list, joined with every rectangle of it that it overlaps or touches.</summary>
		internal static void JoinRect(List<SRect> into, SRect r) {
			for (int i = 0; i < into.Count; i++) {
				var m = into[i];
				if (r.X0 > m.X1 || m.X0 > r.X1 || r.Y0 > m.Y1 || m.Y0 > r.Y1) continue;
				r = Union(r, m); into.RemoveAt(i); i = -1;
			}
			into.Add(r);
		}

		// Draw casters into the bound shadow target: the static ones (the merge buckets and _shadowObjs) and/or the dynamic
		// ones (_shadowDyn), with the sprite silhouettes in their group. The depth test keeps the nearest, so the order
		// changes nothing.
		private void DrawCasters(Lua3DScene s, bool statics, bool dynamics) {
			GlPass.DepthTested(Gl); Gl.DepthMask(true);
			Gl.Disable(EnableCap.CullFace); Gl.Disable(EnableCap.Blend);
			UseProgram(_progDepth); UseVao(_vao);
			UniformMatrix4(_uDLightVP, 1, false, (ReadOnlySpan<float>)_lightVP);
			UniformMatrix4(_uDModel, 1, false, (ReadOnlySpan<float>)_ident);
			Uniform4(_uDUnpack, 0f, 0f, 0f, 0f);
			bool textured = false;
			if (_bent) BendFrame(s, _progDepth, _bend);
			if (statics) {
				foreach (var mb in _shadowBuckets) DrawMerged(mb, true);
				textured |= DepthSolid(s, _shadowObjs);
			}
			if (dynamics) textured |= DepthSolid(s, _shadowDyn);
			if (_filtered && GraphicsInfo.Backend == "gl") DrawNothing();   // maybe nothing was drawn
			bool sprites = (statics && _fixedCards.Count > 0) || (dynamics && _movingCards.Count > 0);
			bool cuts = statics && _shadowCuts.Count > 0;
			if (s._liveLooks > 0) DepthLooks(s, statics, dynamics);
			DepthCopies(s, statics, dynamics);
			DepthPlants(s, statics, dynamics);
			DepthSkinned(s, statics, dynamics);
			if (statics) DepthGrounds(s);
			if (!textured && !sprites && !cuts) return;
			// the alpha-tested casters: merged buckets with holes, the objects' textured batches, whose cut-out texels the main pass discards, then
			// the sprite silhouettes
			UseProgram(_progDepthSpr); UseVao(_vao);
			UniformMatrix4(_uDSLightVP, 1, false, (ReadOnlySpan<float>)_lightVP);
			Uniform4(_uDSUnpack, 0f, 0f, 0f, 0f);
			Uniform1(_uDSTex, 0); Gl.ActiveTexture(TextureUnit.Texture0);
			if (_bent) BendFrame(s, _progDepthSpr, _bendSpr);
			if (cuts) {
				UniformMatrix4(_uDSModel, 1, false, (ReadOnlySpan<float>)_ident);
				foreach (var (mb, id) in _shadowCuts) {
					uint gt = AlphaFor(s, id); if (gt == 0) continue;   // the main pass skips it too
					BindTexture(gt);
					DrawMerged(mb, true);
				}
			}
			if (textured) {
				if (statics) DepthTextured(s, _shadowObjs);
				if (dynamics) DepthTextured(s, _shadowDyn);
			}
			if (sprites) {
				UniformMatrix4(_uDSModel, 1, false, (ReadOnlySpan<float>)_ident);
				if (_bent) BendCaster(_bendSpr, null, 0);
				if (statics) DrawSpriteCasters(_fixedCards, BufferUsageARB.StaticDraw);
				if (dynamics) DrawSpriteCasters(_movingCards, BufferUsageARB.StreamDraw);
			}
		}
		private void DrawSpriteCasters(List<SpriteCaster> cards, BufferUsageARB usage) {
			foreach (var c in cards) {
				if (c.Dirty) {
					if (c.Vbo == 0) c.Vbo = Gl.GenBuffer();
					Gl.BindBuffer(BufferTargetARB.ArrayBuffer, c.Vbo);
					UploadBuffer<float>(BufferTargetARB.ArrayBuffer, (ReadOnlySpan<float>)CollectionsMarshal.AsSpan(c.Vertices), usage);
					_counts.CasterBytes += (long)c.Vertices.Count * sizeof(float);
					c.Dirty = false;
				}
				Bind3D(c.Vbo);
				if (_bent) Uniform1(_bendSpr.Tag, c.Tag);
				foreach (var (tex, start, count) in c.Batches) {
					BindTexture(tex);
					_counts.ShadowSprites.Add(count);
					Triangles(ref _counts.Shadows, start, count);
				}
			}
		}
		// the casters' depth in the plain depth program; true when textured batches are left for DepthTextured
		internal static bool SolidMaterial(Lua3DScene s, int id) =>
			s._decodes != null && s._tex.TryGetValue(id, out var entry) && entry is { Material: not null, Opaque: true };

		private bool DepthSolid(Lua3DScene s, List<(SceneObject o, ObjCache c, bool solid)> objs) {
			bool textured = false;
			foreach (var (o, c, solid) in objs) {
				if (o.HasLook && _bent || c.Mesh is SkinMesh) continue;   // the hook is for objects without a material
				if (_bent) BendCaster(_bend, o.Transform, o.Tag);
				UniformMatrix4(_uDModel, 1, false, (ReadOnlySpan<float>)ModelMatrix(o.Transform));
				if (o.HasLook) { DepthLookSolid(s, o, c); continue; }
				if (c.Mesh != null) { textured |= DepthMesh(s, o, c, solid); continue; }
				if (!c.Cells) Bind3D(c.Vbo);
				if (solid && o.SplatSprite < 0) {
					int all = 0; foreach (var bt in c.Batches) all += bt.Count;
					Triangles(ref _counts.Shadows, 0, all);
					continue;
				}
				if (o.SplatSprite >= 0) {
					bool rest = _bent && o.TerrainMaps && !c.Cells;
					if (rest) RestDepth(o);
					DrawTerrainRanges(o, c, true);
					if (rest) UseProgram(_progDepth);
					continue;
				}
				foreach (var bt in c.Batches) {
					if (bt.Mode != 0 && (bt.Pal || !SolidMaterial(s, bt.TexId))) { textured = true; continue; }   // drawn alpha-tested below
					Triangles(ref _counts.Shadows, bt.Start, bt.Count);
				}
			}
			return textured;
		}
		// batches that need no texture, joined where they touch; true when others are left
		private bool DepthMesh(Lua3DScene s, SceneObject o, ObjCache c, bool solid) {
			BindMesh(c.Mesh!, !_bent);
			if (_bent) BendMesh(_bend, _uDUnpack, o); else SendUnpack(_uDUnpack, o);
			bool textured = false; int first = 0, count = 0;
			foreach (var bt in c.Batches) {
				if (!solid && !bt.Plain && !bt.Pal && !SolidMaterial(s, bt.TexId)) { textured = true; continue; }
				if (count > 0 && (_bent || first + count != bt.Start)) { MeshTriangles(ref _counts.Shadows, c.Mesh!, first, count); count = 0; }
				if (_bent) BendPart(_bend, o.Mesh!.Parts[bt.Part], bt.Pal);
				if (count == 0) first = bt.Start;
				count += bt.Count;
			}
			if (count > 0) MeshTriangles(ref _counts.Shadows, c.Mesh!, first, count);
			Uniform4(_uDUnpack, 0f, 0f, 0f, 0f);
			return textured;
		}
		// the casters' textured batches in the alpha-tested depth program (bound)
		private void DepthTextured(Lua3DScene s, List<(SceneObject o, ObjCache c, bool solid)> objs) {
			foreach (var (o, c, solid) in objs) {
				if (o.SplatSprite >= 0 || solid || o.HasLook || c.Mesh is SkinMesh) continue;
				bool bound = false;
				if (_bent) BendCaster(_bendSpr, o.Transform, o.Tag);
				foreach (var bt in c.Batches) {
					if (bt.Plain || (bt.Pal ? c.Mesh != null : SolidMaterial(s, bt.TexId))) continue;
					uint gt = bt.Pal ? PaletteTex() : TexFor(s, bt.TexId); if (gt == 0) continue;   // the main pass skips it too
					if (!bound) { bound = true; UniformMatrix4(_uDSModel, 1, false, (ReadOnlySpan<float>)ModelMatrix(o.Transform)); if (c.Mesh == null) Bind3D(c.Vbo); else { BindMesh(c.Mesh, false); if (_bent) BendMesh(_bendSpr, _uDSUnpack, o); else SendUnpack(_uDSUnpack, o); } }
					BindTexture(gt);
					if (c.Mesh != null) { if (_bent) BendPart(_bendSpr, o.Mesh!.Parts[bt.Part], false); else SendUv(_uDSUvUnpack, o.Mesh!.Parts[bt.Part]); MeshTriangles(ref _counts.Shadows, c.Mesh, bt.Start, bt.Count); continue; }
					Triangles(ref _counts.Shadows, bt.Start, bt.Count);
				}
				if (bound && c.Mesh != null) Uniform4(_uDSUnpack, 0f, 0f, 0f, 0f);
			}
		}
	}
}
