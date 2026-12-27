using System;
using System.Collections.Generic;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// The world program and its uniform locations, the shader sources and the program cache.
	internal sealed partial class GpuRasterizer {
		private FrameLoc _uFrame;                                      // the bound world program's camera, projection and fog
		private int _uModel, _uNormalMat, _uPeerModel, _uPeerNormal;
		private int _uSpriteWind;
		private float _windAmp, _windSpeed;
		private int _uMode, _uTex, _uCutout, _uTint, _uAlpha, _uFlat, _uRsh;
		private int _uLit, _uSunDir, _uSunCol, _uAmb, _uNumLights, _uLightPosR, _uLightCol;
		private int _uTag, _uBounds;
		private int _uUnpack, _uUvUnpack, _uUv2Unpack, _uShadeL;       // packed vertices (vertex.glsl)
		private int _uEmissive, _uWet, _uTimeW, _uRipple, _uRttFlip;   // stylized-world uniforms (emissive / wetness / clock / mirror ripple / RTT row order)
		private int _uClip, _uFres, _uFlat2, _uDeepOn;                 // reflection clip plane + water fresnel/depth tint
		private int _uFlatCol;                                         // per-object flat albedo override (recolour a routed GLB part)
		private int _uTex2, _uTex3, _uTex4, _uSplat, _uSplatSize, _uTexScale;   // terrain splat blending
		private int _uNormOn;                                                   // normal-mapped textures
		private int _uUVAnim;                                                   // uv scroll + wobble (ObjSetUVScroll / ObjSetUVWarp)

		// cached world-program uniform locations per variant; BindWorldProgram copies the active set into _u*
		private struct WLoc { public FrameLoc Frame; public int Tag, Bounds, Model, NormalMat, PeerModel, PeerNormal, Mode, Tex, Cutout, Tint, Alpha, Flat, Rsh, Lit, SunDir, SunCol, Amb, NumLights, LightPosR, LightCol, LightVP, Shadow, ShadowTexel, Emissive, Wet, Time, Ripple, RttFlip, Clip, Fres, Flat2, DeepOn, Tex2, Tex3, Tex4, Splat, SplatSize, TexScale, FlatCol, NormOn, NormTex, UVAnim, ShadowCmp, ShadowF, SprLit, SprNear, SpriteWind, WindDir, Unpack, UvUnpack, Uv2Unpack, ShadeL; }
		private WLoc _locDef, _locSh;

		// EXT world variants (shadow filter, sprite light): built on first use, bound only for those scenes
		private uint _progExt, _progExtSh;
		private WLoc _locExt, _locExtSh;
		private bool _extOk = true, _extMade;
		private bool _worldExt;
		private int _uShadowCmp, _uShadowF, _uSprLit;
		private float _cSprLit;
		private uint _room, _roomSh;
		private WLoc _locRoom, _locRoomSh;
		private bool _worldRoom, _roomFailed;
		private int _roomTagged;
		private uint _solidProg, _solidProgSh;
		private WLoc _locSolid, _locSolidSh;
		private bool _worldSolid, _solidProgFailed;
		private uint WorldProg => _prepass ? _preNow!.Id : _worldCopies != null ? _worldCopies.Id : _worldSkin ? SkinProg : _worldSolid ? (_worldShadow ? _solidProgSh : _solidProg) : _worldRoom ? (_worldShadow ? _roomSh : _room) : _worldExt ? (_worldShadow ? _progExtSh : _progExt) : (_worldShadow ? _progShadow : _prog);
		private static string WorldVertex(bool instances) {
			var vertex = Ascii(VS);
			if (instances)
				vertex = vertex.Replace("#version 300 es", $"#version 300 es\n#define PROP_PEERS {PropGroups.Peers}");
			return vertex;
		}

		private bool RoomProgram(Lua3DScene s) {
			if (_roomFailed || s._wetness != 0) return false;
			_roomTagged = 0;
			foreach (var o in _opaque) {
				if (o.Tag == 0) continue;
				if (o.StyleAnchor < 0) return false;
				_roomTagged++;
			}
			foreach (var o in _trans) if (o.Tag != 0) return false;
			foreach (var o in _overlay) if (o.Tag != 0) return false;
			foreach (var o in _lookObjs) if (o.Tag != 0 && o.PartLooks != null) return false;
			foreach (var b in _sprBatches) if (b.Obj.Tag != 0) return false;
			if (!EnsureRoom(s)) return false;
			if (!s._rttPass) { _counts.Room = 1; _counts.RoomTagged = _roomTagged; }
			return true;
		}

		internal void WarmRoomPrograms(Lua3DScene s, bool world, string window, string shaft, string marker) {
			if (Gl == null) return;
			UseColor(s);
			UseShade(s);
			ResetStyles(s);
			if (GraphicsInfo.ParallelCompile) {
				_wanted.Clear();
				if (world && _room == 0 && !_roomFailed) WantRoom(s, "", true);
				if (world && s._roomSolids && _solidProg == 0 && !_solidProgFailed) WantRoom(s, SOLIDS, true);
				WantSurface(window); WantSurface(shaft); WantSurface(marker);
				foreach (var build in _wanted) build.Start();
				_wanted.Clear();
			}
			if (world && !_roomFailed && EnsureRoom(s) && s._roomSolids) EnsureSolids(s);
			foreach (var p in _surfProgs.Values) p.Warm = false;
			if (!string.IsNullOrEmpty(window)) SurfFor(window).Warm = true;
			if (!string.IsNullOrEmpty(shaft)) SurfFor(shaft).Warm = true;
			if (!string.IsNullOrEmpty(marker)) SurfFor(marker).Warm = true;
		}

		private void RoomPrograms(Lua3DScene s, string defines, out uint plain, out uint shadow, out WLoc loc, out WLoc locShadow) {
			string vertex = WorldVertex(s._instanceProps);
			plain = StyleProgram(s, "world", vertex, RoomFragment(defines, false));
			loc = QueryWLoc(plain);
			shadow = StyleProgram(s, "world", vertex, RoomFragment(defines, true));
			locShadow = QueryWLoc(shadow);
		}

		private bool EnsureSolids(Lua3DScene s) {
			if (_solidProgFailed) return false;
			if (_solidProg == 0) {
				try {
					RoomPrograms(s, SOLIDS, out _solidProg, out _solidProgSh, out _locSolid, out _locSolidSh);
				} catch (Exception e) {
					_solidProgFailed = true;
					LastShaderError = "room solids: " + e.Message;
					return false;
				}
			}
			return true;
		}

		private bool EnsureRoom(Lua3DScene s) {
			if (_room == 0) {
				try {
					RoomPrograms(s, "", out _room, out _roomSh, out _locRoom, out _locRoomSh);
				} catch (Exception e) {
					_roomFailed = true;
					LastShaderError = "room: " + e.Message;
					return false;
				}
			}
			return true;
		}

		private void EnsureExt(Lua3DScene s, bool shadow) {
			if (!_extOk || _extMade && (shadow ? _progExtSh : _progExt) != 0) return;
			try {
				if (!_extMade) _progExt = _progExtSh = 0;
				uint program = StyleProgram(s, "world", WorldVertex(_scene?._instanceProps == true), ExtFragment(shadow));
				if (shadow) { _progExtSh = program; _locExtSh = QueryWLoc(program); }
				else { _progExt = program; _locExt = QueryWLoc(program); }
				_extMade = true;
			} catch (Exception e) {
				_extOk = _extMade = false; LastShaderError = "world ext: " + e.Message;
				System.Diagnostics.Trace.TraceError("Extended world programs failed, using the plain ones: " + e);
			}
		}
		private void USprLit(float v) { if (_worldExt && v != _cSprLit) { _cSprLit = v; Uniform1(_uSprLit, v); } }

		// Last values sent to the bound world program's per-draw uniforms, so a draw skips the ones that did not
		// change. Reset whenever a world program is bound: programs are shared between scenes.
		private int _cMode, _cCutout, _cLit, _cNormOn;
		private float _cTr, _cTg, _cTb, _cAlpha, _cEr, _cEg, _cEb, _cFr, _cFg, _cFb, _cKr, _cKg, _cKb, _cKa;
		private bool _cIdent;
		private bool _cUvAnim;       // the bound program's uUVAnim is non-zero (only animated objects set it)
		private double[]? _cModel;   // the transform last sent, by reference (nothing changes a transform during a pass)

		// the shader sources (src/Lua/3D/Shaders, embedded in the assembly)
		private static string VS => ShaderSources.Full("world.vert");
		// Lit/textured world FS. Compiled TWICE: as-is (default — no shadow code) and with `#define SHADOWS`
		// prepended (adds the sun depth-map sampling). The `#version` is prepended at compile time so the define
		// can sit right after it. A separate VARIANT — not a `uShadowOn` uniform branch — is what keeps the shadow
		// taps from running (predicated) on every stage's fragments. In the default variant shf folds to 1.0.
		private static string FS => ShaderSources.Get("world.frag");

		// shadow depth pass — opaque casters (terrain/objects): write depth from the light's POV
		private static string VSD => ShaderSources.Full("depth.vert");
		private static string FSD => ShaderSources.Full("depth.frag");
		// shadow depth pass — alpha-tested casters (the character sprites, textured object batches): the cut-out texels cast nothing
		private static string VSDS => ShaderSources.Full("depth_sprite.vert");
		private static string FSDS => ShaderSources.Full("depth_sprite.frag");

		private static string VSP => ShaderSources.Full("particle.vert");
		// distance fog: alpha-blended particles fade to the fog colour, additive glows fade out (fog toward black)
		private static string FSP => ShaderSources.Get("particle.frag");
		private static string VSPOST => ShaderSources.Full("fullscreen.vert");
		private static string VSSKY => ShaderSources.Full("sky.vert");
		private static string FSPOST => ShaderSources.Full("post.frag");
		private static string FSOUTLINE => ShaderSources.Full("outline.frag");
		// 'Diorama' grade: SCREEN-SPACE tilt-shift (sharp middle band, blur ramping to the
		// top/bottom — only the edge bands pay the 4 taps, the centre is 1 tap) + saturation/contrast/vignette.
		// No depth sample, so it's cheap and needs no special FBO.
		private static string FSDIORAMA => ShaderSources.Full("diorama.frag");
		// grass: one instance per blade (foot pos, height, phase, shade), its six corners from gl_VertexID; the VS
		// billboards each blade around its foot with the camera right axis, sways the top with two crossed sines, and
		// shrinks blades toward zero between uFade.x..uFade.y so the field pops nothing at the draw distance.
		private static string VSGRASS => ShaderSources.Full("grass.vert");
		private static string FSGRASS => ShaderSources.Get("grass.frag");
		private static string VS2D => ShaderSources.Full("overlay2d.vert");
		private static string FS2D => ShaderSources.Full("overlay2d.frag");

		// ANGLE's GLSL ES translator rejects ANY byte >127 (even inside // comments) -> the shader fails to
		// compile -> EnsureGL throws -> the WHOLE GPU rasterizer silently falls back to the CPU one (no shadows,
		// CPU-speed lag). That bug has bitten twice (a stray arrow/em-dash in a comment), so strip non-ASCII
		// defensively here — harmless in comments, and code shouldn't contain any.
		private static string Ascii(string s) {
			bool clean = true; foreach (char c in s) if (c > 127) { clean = false; break; }
			if (clean) return s;
			var sb = new System.Text.StringBuilder(s.Length);
			foreach (char c in s) if (c <= 127) sb.Append(c);
			return sb.ToString();
		}

		// look up every world-program uniform for one variant (locations differ between the two compiled programs)
		private WLoc QueryWLoc(uint p) {
			int g(string n) => Gl.GetUniformLocation(p, n);
			return new WLoc {
				Frame = FrameLoc.Of(Gl, p), Model = g("uModel"),
				PeerModel = g("uPeerModel[0]"), PeerNormal = g("uPeerNormal[0]"),
				NormalMat = g("uNormalMat"), Mode = g("uMode"), Tex = g("uTex"), Cutout = g("uCutout"), Tint = g("uTint"), Alpha = g("uAlpha"), Flat = g("uFlat"),
				Rsh = g("uRsh"),
				Lit = g("uLit"), SunDir = g("uSunDir"), SunCol = g("uSunCol"), Amb = g("uAmb"),
				NumLights = g("uNumLights"), LightPosR = g("uLightPosR[0]"), LightCol = g("uLightCol[0]"),
				LightVP = g("uLightVP"), Shadow = g("uShadow"), ShadowTexel = g("uShadowTexel"),
				Tag = g("uTag"), Bounds = g("uBounds"), SpriteWind = g("uSpriteWind"), WindDir = g("uWindDir"), Emissive = g("uEmissive"), Wet = g("uWet"), Time = g("uTime"), Ripple = g("uRipple"),
				RttFlip = g("uRttFlip"),
				Clip = g("uClip"), Fres = g("uFres"), Flat2 = g("uFlat2"), DeepOn = g("uDeepOn"),
				Tex2 = g("uTex2"), Tex3 = g("uTex3"), Tex4 = g("uTex4"), Splat = g("uSplat"),
				SplatSize = g("uSplatSize"), TexScale = g("uTexScale"), FlatCol = g("uFlatCol"),
				NormOn = g("uNormOn"), NormTex = g("uNormTex"), UVAnim = g("uUVAnim"),
					ShadowCmp = g("uShadowCmp"), ShadowF = g("uShadowF"), SprLit = g("uSprLit"), SprNear = g("uSprNear"),
				Unpack = g("uUnpack"), UvUnpack = g("uUvUnpack"), Uv2Unpack = g("uUv2Unpack"), ShadeL = g("uShadeL"),
			};
		}

		// bind the chosen world variant AND point the active _u* fields at that program's locations, so every
		// Gl.Uniform* in the draw code targets the bound program (locations are NOT guaranteed equal across variants)
		private static bool WantsExt(Lua3DScene s) => s._shadowSoft > 0 || s._shadowFade > 0 || s._spriteLitUsed || s._hooks.Count > 0 || s._spriteNear > 0;
		private void BindWorldProgram(bool shadow, bool allowRoom = true, bool main = false, bool skins = false) {
			_worldShadow = shadow && _shadowOk;
			var sc = _scene;
			_worldExt = false;
			if (sc != null && !_prepass && WantsExt(sc)) { EnsureExt(sc, _worldShadow); _worldExt = _extMade; }
			if (!_worldExt && !_prepass) {
				if (_worldShadow) { EnsurePlain(true); _worldShadow = _shadowOk; }
				if (!_worldShadow) EnsurePlain(false);
			}
			_worldRoom = allowRoom && _worldExt && sc!._roomShader && RoomProgram(sc);
			_worldSolid = main && _worldRoom && sc!._roomSolids && SolidRoom(sc);
			if (_worldSolid) _counts.RoomSolids = 1;
			_worldSkin = skins && (_prepass || EnsureSkinWorld(sc!, SkinWorldAt));
			UseProgram(WorldProg);
			if (_worldSkin) SkinUnits(SkinNow);
			var L = _prepass ? _preNow!.Loc : _worldCopies != null ? _worldCopies.Loc : _worldSkin ? _skinWorldLocs[SkinWorldAt] : _worldSolid ? (_worldShadow ? _locSolidSh : _locSolid) : _worldRoom ? (_worldShadow ? _locRoomSh : _locRoom) : _worldExt ? (_worldShadow ? _locExtSh : _locExt) : (_worldShadow ? _locSh : _locDef);
			if (sc != null && sc._fieldWind) Uniform2(L.WindDir, sc._gtP[12], sc._gtP[13]);
			_uTag = L.Tag; _uBounds = L.Bounds;
			Uniform1(_uTag, 0);
			Uniform4(_uBounds, 0f, 0f, 0f, 0f);
			_uUnpack = L.Unpack; _uUvUnpack = L.UvUnpack; _uUv2Unpack = L.Uv2Unpack; _uShadeL = L.ShadeL;
			Uniform4(_uUnpack, 0f, 0f, 0f, 0f);
			_uSpriteWind = L.SpriteWind; _windAmp = _windSpeed = 0; Uniform4(_uSpriteWind, 0f, 0f, 0f, 0f);
			_uFrame = L.Frame; _uModel = L.Model; _uNormalMat = L.NormalMat;
			_uPeerModel = L.PeerModel; _uPeerNormal = L.PeerNormal;
			_uMode = L.Mode; _uTex = L.Tex; _uCutout = L.Cutout; _uTint = L.Tint; _uAlpha = L.Alpha; _uFlat = L.Flat;
			_uRsh = L.Rsh;
			_uLit = L.Lit; _uSunDir = L.SunDir; _uSunCol = L.SunCol; _uAmb = L.Amb;
			_uNumLights = L.NumLights; _uLightPosR = L.LightPosR; _uLightCol = L.LightCol;
			_uLightVP = L.LightVP; _uShadow = L.Shadow; _uShadowTexel = L.ShadowTexel;
			_uEmissive = L.Emissive; _uWet = L.Wet; _uTimeW = L.Time; _uRipple = L.Ripple; _uRttFlip = L.RttFlip;
			_uClip = L.Clip; _uFres = L.Fres; _uFlat2 = L.Flat2; _uDeepOn = L.DeepOn;
			_uTex2 = L.Tex2; _uTex3 = L.Tex3; _uTex4 = L.Tex4; _uSplat = L.Splat;
			_uSplatSize = L.SplatSize; _uTexScale = L.TexScale; _uFlatCol = L.FlatCol;
			_uNormOn = L.NormOn; _uUVAnim = L.UVAnim;
			_uShadowCmp = L.ShadowCmp; _uShadowF = L.ShadowF; _uSprLit = L.SprLit;
			if (_worldExt) {
				Uniform1(_uSprLit, 0f); _cSprLit = 0f;
				Uniform1(L.SprNear, sc!._spriteNear);
			}
			Uniform1(L.NormTex, 6);   // normal maps sit on texture unit 6
			ResetUniformCache();
			UNormOn(0);
			Uniform4(_uUVAnim, 0f, 0f, 0f, 0f); _cUvAnim = false;
		}

		// ── per-draw uniforms of the world program, sent only when they change (see _cMode) ──
		private void ResetUniformCache() {
			_cMode = _cCutout = _cLit = _cNormOn = int.MinValue;
			_cTr = _cTg = _cTb = _cAlpha = _cEr = _cEg = _cEb = _cFr = _cFg = _cFb = _cKr = _cKg = _cKb = _cKa = float.NaN;
			_cIdent = false; _cModel = null;
			_cPart = -1;
		}
		// grid and shade of a packed object, then the uv grid of each part
		private int _cPart;   // part last sent for this object
		private void SendMesh(SceneObject o) {
			SendUnpack(_uUnpack, o);
			ModelPlacement.Light(o.ShadeYaw, out double x, out double y, out double z);
			Uniform4(_uShadeL, (float)x, (float)y, (float)z, o.MeshShade ? 1f : 0f);
			_cPart = -1;
		}
		private void SendPart(SceneObject o, int part, bool cells) {
			if (part == _cPart) return;
			_cPart = part;
			ref var p = ref o.Mesh!.Parts[part];
			SendUv(_uUvUnpack, p, cells);
			Uniform4(_uUv2Unpack, p.U2o, p.V2o, p.Uv2Step, 0f);
			if (_skinBound != null) SendSkin(SkinNow, o, part);
		}
		// the uv animation of one object; zero is sent only to clear a previous object's animation
		private void UUVAnim(SceneObject o, bool still = false) {
			if (still) { _cUvAnim = false; Uniform4(_uUVAnim, 0f, 0f, 0f, 0f); return; }
			bool on = o.UvMoves;
			if (!on && !_cUvAnim) return;
			_cUvAnim = on;
			Uniform4(_uUVAnim, (float)o.UvDu, (float)o.UvDv, (float)o.UvWarp, (float)o.UvWarpFreq);
		}
		private void USpriteWind(SceneObject? o) {
			float amp = o?.Kind == 3 ? o.SwayAmp : 0;
			float speed = amp == 0 ? 0 : o!.SwaySpeed;
			if (amp == _windAmp && speed == _windSpeed) return;
			_windAmp = amp; _windSpeed = speed;
			if (_prepass) PreWind(amp, speed);
			var scene = _scene!;
			float time = (float)scene._shaderTime;
			Uniform4(_uSpriteWind, amp, scene._fieldWind ? time : speed * time, scene._fieldWind ? speed : 0f, scene._heldFlutter ? 1f : 0f);
		}
		private void UMode(int v) {
			if (v == _cMode) return;
			if (_cMode == 2) USpriteWind(null);
			_cMode = v; Uniform1(_uMode, v);
		}
		private void UCutout(int v) { if (v != _cCutout) { _cCutout = v; Uniform1(_uCutout, v); } }
		private void ULit(int v) { if (v != _cLit) { _cLit = v; Uniform1(_uLit, v); } }
		private void UNormOn(int v) { if (v != _cNormOn) { _cNormOn = v; Uniform1(_uNormOn, v); } }
		private void UAlpha(float v) { if (v != _cAlpha) { _cAlpha = v; Uniform1(_uAlpha, v); } }
		private void UTint(float r, float g, float b) {
			if (r != _cTr || g != _cTg || b != _cTb) { _cTr = r; _cTg = g; _cTb = b; Uniform3(_uTint, r, g, b); }
		}
		private void UEmissive(float r, float g, float b) {
			if (r != _cEr || g != _cEg || b != _cEb) { _cEr = r; _cEg = g; _cEb = b; Uniform3(_uEmissive, r, g, b); }
		}
		private void UFlat(float r, float g, float b) {
			if (r != _cFr || g != _cFg || b != _cFb) { _cFr = r; _cFg = g; _cFb = b; Uniform3(_uFlat, r, g, b); }
		}
		private void UFlatCol(float r, float g, float b, float a) {
			if (r != _cKr || g != _cKg || b != _cKb || a != _cKa) { _cKr = r; _cKg = g; _cKb = b; _cKa = a; Uniform4(_uFlatCol, r, g, b, a); }
		}
		// the model matrix and its normal matrix; null = identity
		private void UModel(double[]? t) {
			if (t == null) {
				if (_cIdent) return;
				_cIdent = true; _cModel = null;
				UniformMatrix4(_uModel, 1, false, (ReadOnlySpan<float>)_ident);
				UniformMatrix3(_uNormalMat, 1, false, (ReadOnlySpan<float>)_ident3);
				return;
			}
			if (ReferenceEquals(t, _cModel)) return;
			_cIdent = false; _cModel = t;
			UniformMatrix4(_uModel, 1, false, (ReadOnlySpan<float>)ModelMatrix(t));
			UniformMatrix3(_uNormalMat, 1, false, (ReadOnlySpan<float>)NormalMatrix(t, _nmtx));
		}

		// The GLSL programs are byte-identical for every GpuRasterizer and stay valid for the whole GL
		// context, yet each offscreen scene (every ModelIcon preview) used to be a fresh renderer that
		// RECOMPILED all ~10 programs — GLSL compile+link is 100s of ms each, so a handful of previews
		// stalled for seconds (and a shop of previews would be unusable). Compile each source pair ONCE
		// and share the handle. The glIsProgram guard recompiles automatically if the GL context is
		// recreated (the old handle is no longer a program), so context loss stays correct.
		private static readonly Dictionary<string, uint> s_progCache = new();
		private uint CachedProg(string vs, string fs) {   // instance method: Gl is a per-instance handle to the shared context
			string key = SourceKey(vs, fs);
			if (IsBuilt(key)) return s_progCache[key];
			return s_progCache[key] = Take(SharedBuilds, key, vs, fs);
		}
		private bool IsBuilt(string key) => s_progCache.TryGetValue(key, out uint p) && p != 0 && Gl.IsProgram(p);
	}
}
