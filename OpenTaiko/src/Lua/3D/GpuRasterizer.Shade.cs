using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// what cascades and lamp shadows share: programs, block Shade, units, casters
	internal sealed partial class GpuRasterizer {
		private const uint BLOCK_SHADE = 5;
		private const int SHADE_CASCADES = 1, SHADE_LAMPS = 2, SHADE_CONTACT = 4;
		// world, terrain and grass programs; materials have their own (MaterialKeys)
		private const int UNIT_CASCADE_RAW = 1, UNIT_LAMP_CMP = 10, UNIT_LAMP_RAW = 12;
		// floats of block Shade (shade.glsl)
		private const int AT_CASCADE = 64, AT_SHADE = 80, AT_LAMPS = 92, AT_TILE_VP = 156, AT_RECT = 1180, AT_TILE = 1436, AT_TILE_Q = 1692, SHADE_FLOATS = 1948;

		private int _shade;             // SHADE_ bits its programs are built with
		private bool _lampsAsked, _shadeLook, _lampSampler;
		private uint _shadeBuf, _shadeUnits;
		private readonly float[] _shadeData = new float[SHADE_FLOATS], _shadeSent = new float[SHADE_FLOATS];
		private int _planOf = -1;
		private Lua3DScene.ShadowLimits _plan;

		private bool Cascaded => (_shade & SHADE_CASCADES) != 0;

		private void PlanShade() {
			int quality = OpenTaiko.ConfigIni?.nQuality3D ?? 0;
			if (_planOf == quality) return;
			_planOf = quality;
			_plan = Lua3DScene.LimitsOf(Lua3DSceneFunc.Quality());
		}
		private int LampViews(Lua3DScene s) => s._lampShadows.Tiles >= 0 ? s._lampShadows.Tiles : _plan.Tiles;

		// before any program of the scene is asked for
		private void UseShade(Lua3DScene s) {
			if (!_lampsAsked) foreach (var l in s._lights) if (l.Shadow) { _lampsAsked = true; break; }
			int shade = 0;
			if (s._cascades != null || _lampsAsked) {
				PlanShade();
				if (s._cascades != null && _cascadeOk) shade |= SHADE_CASCADES;
				if (_lampsAsked && _atlasOk && LampViews(s) > 0) shade |= SHADE_LAMPS;
				bool Contact(int asked) => asked < 0 ? _plan.Contact : asked > 0;
				if ((shade & SHADE_CASCADES) != 0 && Contact(s._cascades!.Contact) || (shade & SHADE_LAMPS) != 0 && Contact(s._lampShadows.Contact)) shade |= SHADE_CONTACT;
			}
			if (shade == _shade) return;
			if ((_shade & ~shade & SHADE_CASCADES) != 0) FreeCascades();
			if ((_shade & ~shade & SHADE_LAMPS) != 0) FreeLampShadows(s);
			_shade = shade;
			// the lit programs are built again
			_prog = _progShadow = 0; ResetCopyPrograms();
			_styleRevision = -1;
			ClearLooks();
			_gathered = null;
		}
		private string ShadeDefines(bool shadow, bool lamps = true) {
			string s = shadow ? "#define SHADOWS\n" : "";
			if (_shade == 0) return s;
			if (shadow && Cascaded) s += "#define CASCADES\n";
			if (lamps && (_shade & SHADE_LAMPS) != 0) s += "#define LAMP_SHADOWS\n";
			return (_shade & SHADE_CONTACT) != 0 ? s + "#define SHADOW_CONTACT\n" : s;
		}

		// ── block and units ──
		private void PutShade(int at, double x, double y, double z, double w) {
			_shadeData[at] = (float)x; _shadeData[at + 1] = (float)y; _shadeData[at + 2] = (float)z; _shadeData[at + 3] = (float)w;
		}
		// lights: those of the pass, in the order of _lightPick
		private void SendShade(Lua3DScene s, List<SceneLight> lights, int count) {
			double most = Math.Sqrt(_plan.Taps);
			var c = s._cascades; var l = s._lampShadows;
			if (c != null) {
				PutShade(AT_SHADE, _cascades.Length, Math.Max(c.Blend, 0.001), _plan.Taps, 1.0 / Math.Max(_cascadeSize, 1));
				bool contact = c.Contact < 0 ? _plan.Contact : c.Contact > 0;
				PutShade(AT_SHADE + 4, contact ? c.LightSize : 0, most * 2.5, 20, 0);
			}
			if ((_shade & SHADE_LAMPS) != 0) {
				bool contact = l.Contact < 0 ? _plan.Contact : l.Contact > 0;
				PutShade(AT_SHADE + 8, 1.0 / Math.Max(_atlasSize, 1), l.Softness, contact ? most * 2.5 : 0, Math.Max(_plan.Taps * 0.75, 4));
				var of = MemoryMarshal.Cast<float, int>(_shadeData.AsSpan(AT_LAMPS, MAXL));
				of.Clear();
				int at = 0;
				// the grid puts unranged lamps first
				for (int pass = 0; pass < (_lgOn ? 2 : 1); pass++)
					for (int i = 0; i < count; i++) {
						var lamp = lights[_lightPick[i]];
						if (_lgOn && lamp.Range > 0 != (pass == 1)) continue;
						of[at++] = lamp.ShadowTile;
					}
			}
			bool made = _shadeBuf == 0;
			if (made) _shadeBuf = Gl.GenBuffer();
			if (made || !MemoryMarshal.AsBytes<float>(_shadeData).SequenceEqual(MemoryMarshal.AsBytes<float>(_shadeSent))) {
				SendBlock(_shadeBuf, _shadeData);
				_shadeData.CopyTo(_shadeSent, 0);
			}
			Gl.BindBufferBase(BufferTargetARB.UniformBuffer, BLOCK_SHADE, _shadeBuf);
		}

		// at every change of program while _shade is on; the units are lent to others in between
		private void ShadeProgram(uint program) {
			uint block = Gl.GetUniformBlockIndex(program, "Shade");
			if (block != uint.MaxValue) Gl.UniformBlockBinding(program, block, BLOCK_SHADE);
			if (_shadeLook) return;   // ShadeUnits holds unit 10
			if (block == uint.MaxValue) { UnbindLamps(); return; }
			void Unit(string name, int unit, TextureTarget target, Func<uint> texture) {
				int at = Gl.GetUniformLocation(program, name);
				if (at < 0) return;
				Gl.GetUniform(program, at, out int now);
				if (now != unit) Uniform1(at, unit);
				uint tex = texture();
				Gl.ActiveTexture(TextureUnit.Texture0 + unit);
				Gl.BindTexture(target, tex);
				if (unit == UNIT_SHADOW_CMP) BindShadowCmp();
				if (unit == UNIT_LAMP_CMP) { Gl.BindSampler(UNIT_LAMP_CMP, ShadowSampler()); _lampSampler = true; }
				Gl.ActiveTexture(TextureUnit.Texture0);
			}
			Unit("uCascadeCmp", UNIT_SHADOW_CMP, TextureTarget.Texture2DArray, CascadeTexture);
			Unit("uCascadeRaw", UNIT_CASCADE_RAW, TextureTarget.Texture2DArray, CascadeTexture);
			if (Gl.GetUniformLocation(program, "uLampCmp") < 0) { UnbindLamps(); return; }
			Unit("uLampCmp", UNIT_LAMP_CMP, TextureTarget.Texture2D, AtlasTexture);
			Unit("uLampRaw", UNIT_LAMP_RAW, TextureTarget.Texture2D, AtlasTexture);
		}
		private void UnbindLamps() {
			if (!_lampSampler) return;
			_lampSampler = false;
			Gl.BindSampler(UNIT_LAMP_CMP, 0);
		}
		// units of a material program, once between BeginLooks and EndLooks
		private void ShadeUnits(LookProgram p) {
			if (_lookUnits == 0) _shadeUnits = 0;
			void Unit(MatBits bits, int unit, TextureTarget target, Func<uint> texture, bool compare) {
				if (!p.Key.Has(bits) || (_shadeUnits & 1u << unit) != 0) return;
				_shadeUnits |= 1u << unit;
				Gl.ActiveTexture(TextureUnit.Texture0 + unit);
				_counts.Binds++;
				Gl.BindTexture(target, texture());   // may create it on this unit
				if (compare) Gl.BindSampler((uint)unit, ShadowSampler());
			}
			Unit(MatBits.Cascades, 10, TextureTarget.Texture2DArray, CascadeTexture, true);
			Unit(MatBits.LampShadows, 8, TextureTarget.Texture2D, AtlasTexture, true);
			Unit(MatBits.Cascades | MatBits.SoftShadows, 14, TextureTarget.Texture2DArray, CascadeTexture, false);
			// own textures of materials use unit 15 too: again for every program
			if (p.Key.Has(MatBits.LampShadows | MatBits.SoftShadows)) { uint atlas = AtlasTexture(); OnUnit(15, TextureTarget.Texture2D, atlas); }
			_lookUnits |= _shadeUnits & 1u << 10;
		}
		private void EndShadeUnits() {
			if ((_shadeUnits & 1u << 10) != 0) Gl.BindSampler(10, 0);
			if ((_shadeUnits & 1u << 8) != 0) Gl.BindSampler(8, 0);
			_shadeUnits = 0;
		}

		// ── casters ──
		private readonly List<MergeBuf> _allBuckets = new();
		private readonly List<(MergeBuf mb, int tex)> _allCuts = new();
		private readonly List<(SceneObject o, ObjCache c, bool solid)> _allObjs = new();
		private readonly List<SpriteCaster> _allCards = new();
		private bool _filtered;   // the caster lists hold one map's share

		// takes over what was gathered for the whole reach
		private void TakeCasters() {
			_allBuckets.Clear(); _allCuts.Clear(); _allObjs.Clear(); _allCards.Clear();
			_allBuckets.AddRange(_shadowBuckets); _allCuts.AddRange(_shadowCuts);
			_allObjs.AddRange(_shadowObjs); _allObjs.AddRange(_shadowDyn);
			_allCards.AddRange(_fixedCards); _allCards.AddRange(_movingCards);
			_allGrounds.Clear(); _allGrounds.AddRange(_groundCasts);
			foreach (var c in _allCards) CardBounds(c);
			foreach (var g in _castGroups) { g.All.Clear(); g.All.AddRange(g.Fixed); g.All.AddRange(g.Moving); }
		}
		private static void CardBounds(SpriteCaster c) {
			if (c.BoundsOf == c.Geometry) return;
			c.BoundsOf = c.Geometry;
			var v = CollectionsMarshal.AsSpan(c.Vertices);
			double x0 = double.MaxValue, y0 = x0, z0 = x0, x1 = double.MinValue, y1 = x1, z1 = x1;
			for (int i = 0; i + 2 < v.Length; i += STRIDE) {
				x0 = Math.Min(x0, v[i]); x1 = Math.Max(x1, v[i]); y0 = Math.Min(y0, v[i + 1]); y1 = Math.Max(y1, v[i + 1]); z0 = Math.Min(z0, v[i + 2]); z1 = Math.Max(z1, v[i + 2]);
			}
			c.X = (x0 + x1) / 2; c.Y = (y0 + y1) / 2; c.Z = (z0 + z1) / 2; c.Hx = (x1 - x0) / 2; c.Hy = (y1 - y0) / 2; c.Hz = (z1 - z0) / 2;
		}
		// fills the caster lists for the map of _lightVP (or _face), returns a number for what it will show
		private ulong Select(Lua3DScene s) {
			_shadowBuckets.Clear(); _shadowCuts.Clear(); _shadowObjs.Clear(); _shadowDyn.Clear(); _fixedCards.Clear(); _movingCards.Clear();
			ulong sum = (_bent ? BendState(s) : 0) + (uint)_streamHoles;
			foreach (var mb in _allBuckets) {
				if (!BoxInLight(mb.Cx, mb.Cy, mb.Cz, mb.Hx, mb.Hy, mb.Hz)) continue;
				_shadowBuckets.Add(mb); sum += Mix(mb.Vbo, (ulong)mb.Rev);
			}
			foreach (var (mb, tex) in _allCuts) {
				if (!BoxInLight(mb.Cx, mb.Cy, mb.Cz, mb.Hx, mb.Hy, mb.Hz)) continue;
				_shadowCuts.Add((mb, tex)); sum += Mix(mb.Vbo, (ulong)mb.Rev);
				if (s._tex.TryGetValue(tex, out var e)) sum += Mix(Mix(mb.Vbo, (uint)RuntimeHelpers.GetHashCode(e)), (uint)e.Rev);
			}
			foreach (var caster in _allObjs) {
				var o = caster.o;
				if (CullBounds(s, o, out double x, out double y, out double z, out double r, out _) && !SphereInLight(x, y, z, r)) continue;
				_shadowObjs.Add(caster); sum += Mix(caster.c.ShadowSig, 1);
			}
			foreach (var g in _castGroups) {
				g.Fixed.Clear(); g.Moving.Clear();
				foreach (var o in g.All) {
					if (CullBounds(s, o, out double x, out double y, out double z, out double r, out _) && !SphereInLight(x, y, z, r)) continue;
					g.Fixed.Add(o); sum += Mix(o.Copy!.CastSig, 2);
				}
				if (g.Fixed.Count > 0) sum += Mix(g.CastHash, 3);
			}
			foreach (var c in _allCards) {
				if (c.Batches.Count == 0 || !BoxInLight(c.X, c.Y, c.Z, c.Hx, c.Hy, c.Hz)) continue;
				_fixedCards.Add(c); sum += Mix(c.Geometry, (uint)c.Tag);
			}
			sum += SelectGrounds(s) + CastPlants(s);
			return Mix(sum, 7);
		}
		private bool AnySelected => _shadowBuckets.Count + _shadowCuts.Count + _shadowObjs.Count + _fixedCards.Count + _groundCasts.Count + _plantCasts.Count > 0 || _castGroups.Exists(g => g.Fixed.Count > 0);
		private void DrawSelected(Lua3DScene s) {
			if (!AnySelected) return;
			_filtered = true;
			DrawCasters(s, true, true);
			_filtered = false;
		}

		// ── life ──
		private unsafe uint DepthTexture(TextureTarget target, int size, int layers) {
			uint tex = Gl.GenTexture();
			Gl.BindTexture(target, tex);
			if (target == TextureTarget.Texture2DArray) Gl.TexImage3D(target, 0, (int)InternalFormat.DepthComponent24, (uint)size, (uint)size, (uint)layers, 0, PixelFormat.DepthComponent, PixelType.UnsignedInt, (void*)0);
			else Gl.TexImage2D(target, 0, (int)InternalFormat.DepthComponent24, (uint)size, (uint)size, 0, PixelFormat.DepthComponent, PixelType.UnsignedInt, (void*)0);
			Gl.TexParameter(target, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
			Gl.TexParameter(target, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
			Gl.TexParameter(target, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
			Gl.TexParameter(target, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
			_counts.Targets++;
			return tex;
		}
		// layer -1: a plain texture. False: not complete. Leaves it bound
		private bool DepthTarget(uint tex, int layer, out uint fbo) {
			fbo = Gl.GenFramebuffer();
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
			if (layer < 0) Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, TextureTarget.Texture2D, tex, 0);
			else Gl.FramebufferTextureLayer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, tex, 0, layer);
			var state = Gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer);
			if (state == GLEnum.FramebufferComplete) return true;
			Trace.TraceError("Shadow target incomplete: " + state);
			return false;
		}
		private long ShadeBytes() => 4L * _cascadeSize * _cascadeSize * _cascades.Length + (_sunCopy == 0 ? 0 : 4L * _cascadeSize * _cascadeSize) + 4L * _atlasSize * _atlasSize;
		// the casters' buffers are gone: every map is drawn again
		private void ForgetShade() {
			foreach (var c in _cascades) c.Drawn = false;
			ForgetTiles();
		}
		private void FreeShade() {
			FreeCascades();
			FreeLampShadows(_scene);
			if (_shadeBuf != 0) { Gl.DeleteBuffer(_shadeBuf); _shadeBuf = 0; }
			_cascadeOk = _atlasOk = true;
		}
	}
}
