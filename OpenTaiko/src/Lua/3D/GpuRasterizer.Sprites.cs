using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// transforms move the feet, card sizes stay in world units
	internal sealed class SpriteBounds {
		private int _version = int.MinValue;
		private double _x, _y, _z, _radius, _extent, _flat;

		public double Sphere(SceneObject o, double stretch, out double x, out double y, out double z) {
			if (_version != o.GeomVersion) {
				var d = o.D;
				double x0 = d[0], y0 = d[1], z0 = d[2], x1 = x0, y1 = y0, z1 = z0;
				_extent = _flat = 0;
				for (int i = 0; i < o.N; i++) {
					int k = i * PrimLayout.SpriteStride;
					x0 = Math.Min(x0, d[k]); x1 = Math.Max(x1, d[k]);
					y0 = Math.Min(y0, d[k + 1]); y1 = Math.Max(y1, d[k + 1]);
					z0 = Math.Min(z0, d[k + 2]); z1 = Math.Max(z1, d[k + 2]);
					double extent = Math.Abs(d[k + PrimLayout.SpriteW]) * 0.5 + Math.Abs(d[k + PrimLayout.SpriteH]);
					if ((int)d[k + PrimLayout.SpriteBillboard] == 3) _flat = Math.Max(_flat, extent);
					else _extent = Math.Max(_extent, extent);
				}
				_x = (x0 + x1) * 0.5; _y = (y0 + y1) * 0.5; _z = (z0 + z1) * 0.5;
				_radius = Math.Sqrt((_x - x0) * (_x - x0) + (_y - y0) * (_y - y0) + (_z - z0) * (_z - z0));
				_version = o.GeomVersion;
			}
			var t = o.Transform;
			GpuRasterizer.XfPt(t, _x, _y, _z, out x, out y, out z);
			return _radius * (t == null ? 1 : SceneObject.MaxStretch(t)) + Math.Max(_extent, _flat * Math.Max(stretch, 1)) + Math.Abs(o.SwayAmp);
		}
	}

	// Billboard and quad sprites, rebuilt every pass.
	internal sealed partial class GpuRasterizer {
		private readonly List<float> _sprVerts = new(2048);
		private struct SprBatch { public SceneObject Obj; public int Cutout, Start, Count, Pass; public uint Tex, Normal; public double Key; }   // Key: squared distance from the eye (transparent billboards)
		private readonly List<SprBatch> _sprBatches = new(64);

		private bool JoinQuads(SceneObject o, int cut, uint tex, int start, int count) {
			if (o.Kind != 4 || o.Pass != 1 || o.AfterPost || o.XrayAlpha > 0 || _sprBatches.Count == 0) return false;
			var prev = _sprBatches[^1];
			var p = prev.Obj;
			if (prev.Start + prev.Count != start || prev.Tex != tex || prev.Cutout != cut ||
				_scene?.LightProbes != null && o.SpriteLit > 0 ||
				p.Kind != 4 || prev.Pass != 1 || p.AfterPost || p.XrayAlpha > 0 || p.A != o.A ||
				p.Tag != o.Tag || p.SpriteLit != o.SpriteLit || p.TintR != o.TintR || p.TintG != o.TintG || p.TintB != o.TintB) return false;
			prev.Count += count;
			_sprBatches[^1] = prev;
			return true;
		}

		private bool SpriteGroupInView(SceneObject o, double stretch) {
			if (o.Kind == 4)
				return o.BoundsSet || !o.WorldSphere(out double x, out double y, out double z, out double r) || _view.SphereInView(x, y, z, r);
			if (o.N == 1) return true;
			double radius = (o.Cards ??= new()).Sphere(o, stretch, out double cx, out double cy, out double cz);
			return _view.SphereInView(cx, cy, cz, radius);
		}

		// sort the original transparent run even if only part of it reaches the screen
		private struct SpriteSortBounds {
			private float _x0, _y0, _z0, _x1, _y1, _z1;
			private bool _set;

			public void Add(double x, double y, double z, double hx, double hy, double hz) {
				if (!_set) {
					_x0 = _y0 = _z0 = float.MaxValue; _x1 = _y1 = _z1 = float.MinValue;
					_set = true;
				}
				_x0 = Math.Min(_x0, (float)(x - hx)); _x1 = Math.Max(_x1, (float)(x + hx));
				_y0 = Math.Min(_y0, (float)(y - hy)); _y1 = Math.Max(_y1, (float)(y + hy));
				_z0 = Math.Min(_z0, (float)(z - hz)); _z1 = Math.Max(_z1, (float)(z + hz));
			}
			public readonly double Key(in ViewFrustum view) => view.DistSq((_x0 + (double)_x1) * 0.5, (_y0 + (double)_y1) * 0.5, (_z0 + (double)_z1) * 0.5);
		}

		private void BuildSprites(Lua3DScene s) {
			_sprVerts.Clear(); _sprBatches.Clear();
			SunPerp(s, out double spx, out double spz);
			foreach (var o in SpriteObjects(s)) {
				if ((o.Kind != 3 && o.Kind != 4) || o.N <= 0 || !o.Visible || (o.Layers & s._cameraLayers) == 0) continue;
				if (!SpriteGroupInView(o, s._GsLen)) {
					if (!s._rttPass) _counts.Rejected++;
					continue;
				}
				int before = _sprVerts.Count;
				var d = o.D; var t = o.Transform;
				bool sorted = o.Pass == 1 && o.Kind == 3 && !o.AfterPost;
				SpriteSortBounds bounds = default;
				int curCut = -1, curId = 0; uint curTex = 0; int start = _sprVerts.Count / STRIDE;
				void Flush() {
					int cnt = _sprVerts.Count / STRIDE - start;
					if (cnt > 0 && !(s._mergeQuads && JoinQuads(o, curCut, curTex, start, cnt))) {
						uint normal = 0;
						if (o.Kind == 3 && !o.AfterPost && s._sprites.TryGetValue(curId, out var sprite) && sprite.Normal >= 0)
							normal = TexFor(s, sprite.Normal);
						_sprBatches.Add(new SprBatch { Obj = o, Cutout = curCut, Tex = curTex, Normal = normal,
							Start = start, Count = cnt, Pass = o.Pass, Key = sorted ? bounds.Key(_view) : 0 });
					}
					start = _sprVerts.Count / STRIDE;
				}
				void Use(int id, int cut) {
					if (curId == id && curCut == cut) return;
					Flush(); curId = id; curCut = cut; curTex = 0; bounds = default;
				}
				void Finish() {
					Flush();
					if (s._rttPass) return;
					if (_sprVerts.Count == before) _counts.Rejected++;
					else _counts.Groups++;
				}
				if (o.Kind == 4) {
					// sprite drawn on an EXPLICIT world quad (4 corners) — e.g. a shadow draped over the terrain
					for (int i = 0; i < o.N; i++) {
						int k = i * PrimLayout.SpriteQuadStride; int id = (int)d[k + PrimLayout.SpriteQuadId];
						int cut = d[k + PrimLayout.SpriteQuadCutout] != 0 ? 1 : 0; Use(id, cut);
						if (curTex == 0 && (curTex = SpriteFor(s, id)) == 0) continue;
						XfPt(t, d[k], d[k + 1], d[k + 2], out double q0x, out double q0y, out double q0z);
						XfPt(t, d[k + 3], d[k + 4], d[k + 5], out double q1x, out double q1y, out double q1z);
						XfPt(t, d[k + 6], d[k + 7], d[k + 8], out double q2x, out double q2y, out double q2z);
						XfPt(t, d[k + 9], d[k + 10], d[k + 11], out double q3x, out double q3y, out double q3z);
						ReachPt(q0x, q0y, q0z); ReachPt(q1x, q1y, q1z); ReachPt(q2x, q2y, q2z); ReachPt(q3x, q3y, q3z);
						Vtx(_sprVerts, q0x, q0y, q0z, 0, 1, 1, 0, 0, 0); Vtx(_sprVerts, q1x, q1y, q1z, 1, 1, 1, 0, 0, 0); Vtx(_sprVerts, q2x, q2y, q2z, 1, 0, 1, 0, 0, 0);
						Vtx(_sprVerts, q0x, q0y, q0z, 0, 1, 1, 0, 0, 0); Vtx(_sprVerts, q2x, q2y, q2z, 1, 0, 1, 0, 0, 0); Vtx(_sprVerts, q3x, q3y, q3z, 0, 0, 1, 0, 0, 0);
					}
					Finish(); continue;
				}
				for (int i = 0; i < o.N; i++) {
					int k = i * PrimLayout.SpriteStride;
					double w = d[k + PrimLayout.SpriteW], hgt = d[k + PrimLayout.SpriteH]; int bb = (int)d[k + PrimLayout.SpriteBillboard]; int cut = d[k + PrimLayout.SpriteCutout] != 0 ? 1 : 0;
					int id = (int)d[k + PrimLayout.SpriteId];
					Use(id, cut);
					if (!s._deferUploads && curTex == 0 && (curTex = SpriteFor(s, id)) == 0) continue;
					if (o.A == 0 && cut != 0 && !o.AfterPost && o.XrayAlpha <= 0) continue;
					XfPt(t, d[k], d[k + 1], d[k + 2], out double cx, out double cy, out double cz);
					double rx, ry, rz, ux, uy, uz;
					if (bb == 2) { rx = s._Rx; ry = s._Ry; rz = s._Rz; ux = s._Ux; uy = s._Uy; uz = s._Uz; }
					else if (bb == 1) { rx = s._Lx; ry = 0; rz = s._Lz; double rl = Math.Sqrt(rx * rx + rz * rz); if (rl > 1e-6) { rx /= rl; rz /= rl; } ux = 0; uy = 1; uz = 0; }
					else if (bb == 3) { rx = s._GsLz; ry = 0; rz = -s._GsLx; ux = s._GsLx * s._GsLen; uy = 0; uz = s._GsLz * s._GsLen; }   // ground-flat cast shadow: lies on XZ, stretched along the light
					else { rx = 1; ry = 0; rz = 0; ux = 0; uy = 1; uz = 0; }
					double hw = w * 0.5, tx = ux * hgt, ty = uy * hgt, tz = uz * hgt;
					double x = cx + tx * 0.5, y = cy + ty * 0.5, z = cz + tz * 0.5;
					if (sorted) {
						bounds.Add(x, y, z, Math.Abs(rx * hw) + Math.Abs(tx) * 0.5, Math.Abs(ry * hw) + Math.Abs(ty) * 0.5, Math.Abs(rz * hw) + Math.Abs(tz) * 0.5);
					}
					double radius = Math.Sqrt(hw * hw + 0.25 * (tx * tx + ty * ty + tz * tz)) + Math.Abs(o.SwayAmp);
					if (!_view.SphereInView(x, y, z, radius)) {
						if (s._deferUploads && !s._rttPass && _view.SphereInView(x, y, z, radius + _fringe)) _nearSprites.Add(id);
						continue;
					}
					if (s._deferUploads && curTex == 0 && (curTex = SpriteFor(s, id)) == 0) continue;
					Reach(_view.Depth(x, y, z) + radius);
					SpriteVerts(_sprVerts, cx, cy, cz, rx, ry, rz, ux, uy, uz, w, hgt, (bb == 1 || bb == 2) && o.CastShadow && !o.AfterPost, spx, spz, s._fieldWind && o.SwayAmp != 0 ? id : 1);
				}
				Finish();
			}
			if (_sprVerts.Count > 0) { Gl.BindBuffer(BufferTargetARB.ArrayBuffer, _spriteVbo); UploadBuffer<float>(BufferTargetARB.ArrayBuffer, (ReadOnlySpan<float>)CollectionsMarshal.AsSpan(_sprVerts), BufferUsageARB.StreamDraw); }
		}
		/// <summary>A sprite's two triangles: base centre c, width axis r, height axis u. With <paramref name="twin"/> the
		/// normal slot holds the offset to the same uv on its sun-facing caster (width axis sp), where the sprite takes the
		/// sun shadow, so its own caster never shades it; else zero.</summary>
		internal static void SpriteVerts(List<float> v, double cx, double cy, double cz, double rx, double ry, double rz,
			double ux, double uy, double uz, double w, double hgt, bool twin, double spx, double spz, double species = 1) {
			double hw = w * 0.5;
			double b0x = cx - rx * hw, b0y = cy - ry * hw, b0z = cz - rz * hw;
			double b1x = cx + rx * hw, b1y = cy + ry * hw, b1z = cz + rz * hw;
			double tx = ux * hgt, ty = uy * hgt, tz = uz * hgt;
			double ox = 0, oy = 0, oz = 0, qx = 0, qy = 0, qz = 0;
			if (twin) { ox = (rx - spx) * hw; oy = ry * hw; oz = (rz - spz) * hw; qx = -tx; qy = hgt - ty; qz = -tz; }
			Vtx(v, b0x, b0y, b0z, 0, 1, species, ox, oy, oz); Vtx(v, b1x, b1y, b1z, 1, 1, species, -ox, -oy, -oz); Vtx(v, b1x + tx, b1y + ty, b1z + tz, 1, 0, species, qx - ox, qy - oy, qz - oz);
			Vtx(v, b0x, b0y, b0z, 0, 1, species, ox, oy, oz); Vtx(v, b1x + tx, b1y + ty, b1z + tz, 1, 0, species, qx - ox, qy - oy, qz - oz); Vtx(v, b0x + tx, b0y + ty, b0z + tz, 0, 0, species, qx + ox, qy + oy, qz + oz);
		}
		private bool AnyAfterPost(Lua3DScene s) {
			if (s._rttPass) return false;
			foreach (var bt in _sprBatches) if (bt.Obj.AfterPost) return true;
			return false;
		}
		// world-pass depth test, alpha blend; no depth write, light, shadow or fog; in the order added
		private void DrawAfterPost(Lua3DScene s) {
			GlPass.Target(Gl, _size.Fbo, s._w, s._h);
			GlPass.DepthTested(Gl); GlPass.Transparent(Gl); Gl.Disable(EnableCap.CullFace);
			BindWorldProgram(false); UseVao(_vao);
			SetCamera(_uFrame, s); Uniform1(_uTex, 0);
			SetOut(_uFrame.Out, 0);   // on the finished picture
			Uniform1(_uFrame.Fog, 0);
			if (_uFrame.Air >= 0) {   // density 0, 1/height 1, power 1, no grid
				Array.Clear(_airWide); _airWide[5] = _airWide[11] = 1f;
				Uniform4(_uFrame.Air, 6u, new ReadOnlySpan<float>(_airWide, 0, 24));
				if (_uFrame.AirGrid >= 0) { Uniform1(_uFrame.AirGrid, UNIT_GRID); Uniform4(_uFrame.AirMore, 2u, new ReadOnlySpan<float>(_airWide, 24, 8)); }
			}
			Uniform4(_uClip, 0f, 0f, 0f, -1e30f);
			Uniform1(_uNumLights, 0);
			if (_worldExt) SendLightGrid(WorldProg, false);
			UEmissive(0f, 0f, 0f); UFlatCol(0f, 0f, 0f, 0f);
			Bind3D(_spriteVbo);
			UModel(null); UMode(2); UCutout(0); ULit(0); USprLit(0f);
			foreach (var bt in _sprBatches) {
				var o = bt.Obj;
				if (!o.AfterPost) continue;
				USpriteWind(o);
				UTint((float)o.TintR, (float)o.TintG, (float)o.TintB); UAlpha(o.A / 255.0f);
				Gl.ActiveTexture(TextureUnit.Texture0); BindTexture(bt.Tex);
				Triangles(ref _counts.Sprites, bt.Start, bt.Count);
			}
			InvalidateDepth();
		}

		private void DrawSprite(SprBatch bt) {
			var o = bt.Obj;
			UModel(null);
			UMode(2); UCutout(bt.Cutout); ULit(0);
			USpriteWind(o);
			USprLit((float)o.SpriteLit); if (o.SpriteLit > 0) UAmb(_scene!, o);
			if (bt.Normal != 0) {
				Gl.ActiveTexture(TextureUnit.Texture6);
				BindTexture(bt.Normal);
				UNormOn(2);
			}
			if (o.Tag != 0) Uniform1(_uTag, o.Tag);
			UTint((float)o.TintR, (float)o.TintG, (float)o.TintB); UAlpha(o.A / 255.0f);
			Gl.ActiveTexture(TextureUnit.Texture0); BindTexture(bt.Tex);
			Triangles(ref _counts.Sprites, bt.Start, bt.Count);
			if (o.Tag != 0) Uniform1(_uTag, 0);
			if (bt.Normal != 0) UNormOn(0);
		}
	}
}
