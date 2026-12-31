using System;
using System.Collections.Generic;
using System.Diagnostics;
using Silk.NET.OpenGLES;

namespace OpDk {
	// one program per MatKey, shared by every scene
	internal sealed partial class GpuRasterizer {
		private const int LOOK_WARN = 33, LOOK_CAP = 96;
		private const uint BLOCK_VIEW = 0, BLOCK_LIGHTS = 1, BLOCK_MAT = 2, BLOCK_USER = 3, BLOCK_BAKE = 8;

		private sealed class LookProgram {
			internal MatKey Key;
			internal MaterialCode? Code;
			internal string Log = "";   // of a failed one
			internal string Vs = "", Fs = "";
			internal uint Id;
			internal bool Failed, Bound, Asked;   // Bound: units and blocks are set. Asked: a build was started
			internal uint View, Lights, Mat, User, Clusters, Air, Bake;
			internal uint Scatter; internal int Card, CardBall;
			internal OutLoc Out;
			internal int Model, NormalMat, PeerModel, PeerNormal, Tint, Glow, Flat, Disp, ShadeL, Unpack, UvUnpack, Uv2Unpack, UvAnim, VColor, Alpha, ObjLayers, WasView, WasModel, ObjId, LmAt, Probe, GroundEye;
			internal SkinLoc Skin;
		}
		private readonly Dictionary<MatKey, LookProgram> _lookPrograms = new();
		private int _lookLinked, _lookMixes;   // mixes: without prepass programs
		private bool _lookWarm;

		// bits another program must share to stand in
		private const MatBits SAME = MatBits.Lit | MatBits.Cutout | MatBits.Blend | MatBits.Dither | MatBits.OneSide | MatBits.VColor | MatBits.Foliage | MatBits.Skin
			| MatBits.Displace | MatBits.Ground | MatBits.Scatter | MatBits.Impostor | MatBits.AirVolume
			| MatBits.FogLin | MatBits.Peers | MatBits.Tone | MatBits.Instanced | MatBits.Fade | MatBits.Skinned | MatBits.AirFog | MatBits.Prepass | MatBits.Motion | MatBits.Lmap | MatBits.Probes;

		private string LookSource(string file, MatKey key, MaterialCode? code) {
			string src = ShaderSources.Full(file);
			int at = src.IndexOf('\n') + 1;   // after #version
			src = src[..at] + key.Defines(PropGroups.Peers, !HdrOk, code != null && code.Slots[MaterialCode.OUTPUT] != "") + src[at..];
			if (code != null && code.Slots[2] != "") src = src[..at] + "#define SLOT_LIGHT\n" + src[at..];
			if (code != null) src = code.Insert(src, file.EndsWith(".frag", StringComparison.Ordinal));
			if (key.Has(MatBits.Motion) && file.EndsWith(".vert", StringComparison.Ordinal)) src = WithMotion(src, "// motion\n");
			return Ascii(Toned(src));
		}
		private LookProgram LookEntry(MatKey key, MaterialCode? code) {
			if (!_lookPrograms.TryGetValue(key, out var p))
				_lookPrograms[key] = p = new LookProgram { Key = key, Code = code, Vs = LookSource("material.vert", key, code), Fs = LookSource("material.frag", key, code) };
			return p;
		}

		// null: nothing to draw with
		private LookProgram? LookProgramFor(Material m, MatKey key) {
			if (_lookErrorOf == m && _lookErrorCode != m.CodeId) { ForgetLookError(); DataFor(m).BadCode = 0; }
			var code = m.Snippets;
			var p = LookProgramFor(m, key, code);
			if (code != null && p != null && p.Key.Code == code.Id) { var d = DataFor(m); d.Good = code; d.BadCode = 0; }
			return p;
		}
		// the last snippets that worked, else null
		private LookProgram? LastLook(Material m, MatKey key, MaterialCode code) =>
			DataFor(m).Good is { } good && good.Id != code.Id ? LookProgramFor(m, key with { Code = good.Id }, good) : null;
		private LookProgram? LookProgramFor(Material m, MatKey key, MaterialCode? code) {
			if (_lookPrograms.TryGetValue(key, out var p) && p.Id != 0) return p;
			if (code == null && p == null && _lookPrograms.Count >= LOOK_CAP && StandIn(key, true) is { } cover) return cover;
			p ??= LookEntry(key, code);
			if (code is { Error: not "" } && !p.Failed) { p.Failed = true; p.Log = code.Error; }
			if (p.Failed) {
				if (code == null) return StandIn(key, false);
				if (m.CodeId == code.Id && DataFor(m) is var d && d.BadCode != code.Id) { d.BadCode = code.Id; LookFailed(m, p.Log); }
				return LastLook(m, key, code) ?? LookProgramFor(m, key with { Code = 0 }, null);
			}
			string source = SourceKey(p.Vs, p.Fs);
			// asked for and gone: it failed, built here for the error text
			if (GraphicsInfo.ParallelCompile && (code != null || !IsBuilt(source) && (!p.Asked || SharedBuilds.ContainsKey(source)))) {
				var builds = code != null ? _builds : SharedBuilds;
				if (!builds.TryGetValue(source, out var build)) builds[source] = build = new(p.Vs, p.Fs);
				if (!build.Ready && ((code != null ? LastLook(m, key, code) : null) ?? StandIn(key with { Code = 0 }, false)) is { } other) {
					build.Start(); p.Asked = true;
					_counts.LookWaits++;
					return other;
				}
			}
			try {
				p.Id = code != null ? OwnProgram(p.Vs, p.Fs) : CachedProg(p.Vs, p.Fs);
				Locate(p);
				CountLook(p);
				return p;
			} catch (Exception e) {
				p.Failed = true; p.Id = 0; p.Log = e.Message;
				if (code == null) LookFailed(m, e.Message);
				Trace.TraceError($"{key}\n{e}");
				return LookProgramFor(m, key, code);
			}
		}

		private void CountLook(LookProgram p) {
			_lookLinked++;
			if (!p.Key.Has(MatBits.Prepass) && ++_lookMixes == LOOK_WARN) Trace.TraceWarning($"{LOOK_WARN} material programs in one scene. Each new mix of features compiles another one");
		}

		// a linked program that draws nearly the same
		private LookProgram? StandIn(MatKey key, bool cover) {
			LookProgram? best = null; int least = int.MaxValue;
			foreach (var p in _lookPrograms.Values) {
				if (p.Id == 0 || p.Key.Code != 0) continue;
				ulong other = p.Key.Bits ^ key.Bits;
				// ENV without a picture draws black, ENVBOX needs its block
				if ((other & (ulong)SAME) != 0 || (other & p.Key.Bits & (ulong)(MatBits.Env | MatBits.EnvBox | MatBits.ScreenAo | MatBits.Shine | MatBits.Clusters | MatBits.Cookies | MatBits.Decals | MatBits.SceneCopy)) != 0 || cover && (key.Bits & ~p.Key.Bits) != 0) continue;
				if (p.Key.Has(MatBits.Grid) && key.Has(MatBits.Cookies)) continue;   // the same unit
				if (p.Key.Has(MatBits.ScreenAo) && key.Has(MatBits.Shine) && !p.Key.Has(MatBits.Shine)) continue;   // another sampler
				int n = System.Numerics.BitOperations.PopCount(other);
				if (n < least) { least = n; best = p; }
			}
			return best;
		}

		private void Locate(LookProgram p) {
			int g(string n) => Gl.GetUniformLocation(p.Id, n);
			uint b(string n) => Gl.GetUniformBlockIndex(p.Id, n);
			p.View = b("View"); p.Lights = b("Lights"); p.Mat = b("Mat"); p.User = b("User"); p.Clusters = b("Clusters"); p.Air = b("Air"); p.Bake = b("Bake");
			p.Out = OutLoc.Of(Gl, p.Id);
			p.Scatter = b("Scatter"); p.Card = g("uCard"); p.CardBall = g("uCardBall");
			p.Model = g("uModel"); p.NormalMat = g("uNormalMat"); p.PeerModel = g("uPeerModel[0]"); p.PeerNormal = g("uPeerNormal[0]");
			p.Tint = g("uObjTint"); p.Glow = g("uObjGlow"); p.Flat = g("uObjFlat"); p.Disp = g("uDisp"); p.ShadeL = g("uShadeL");
			p.Unpack = g("uUnpack"); p.UvUnpack = g("uUvUnpack"); p.Uv2Unpack = g("uUv2Unpack"); p.UvAnim = g("uUVAnim"); p.VColor = g("uVColor"); p.Alpha = g("uObjAlpha"); p.ObjLayers = g("uObjLayers");
			p.WasView = g("uWasView[0]"); p.WasModel = g("uWasModel"); p.ObjId = g("uObjId"); p.LmAt = g("uLmAt"); p.Probe = g("uProbe[0]"); p.GroundEye = g("uGrEye");
			if (p.Key.Has(MatBits.Skinned)) p.Skin = SkinLoc.Of(Gl, p.Id);
		}

		private void UseLook(LookProgram p) {
			_shadeLook = true; UseProgram(p.Id); _shadeLook = false;
			// OpenGL under ANGLE loses the bindings: again after every change of program
			if (!p.Bound || GraphicsInfo.Backend == "gl") {
				void Bind(uint block, uint at) { if (block != uint.MaxValue) Gl.UniformBlockBinding(p.Id, block, at); }
				Bind(p.View, BLOCK_VIEW); Bind(p.Lights, BLOCK_LIGHTS); Bind(p.Mat, BLOCK_MAT); Bind(p.User, BLOCK_USER); Bind(p.Clusters, BLOCK_CLUSTERS); Bind(p.Air, BLOCK_AIR); Bind(p.Bake, BLOCK_BAKE);
				if (p.GroundEye >= 0) Bind(Gl.GetUniformBlockIndex(p.Id, "Ground"), BLOCK_GROUND);
				Bind(p.Scatter, BLOCK_SCATTER);
			}
			if (!p.Bound) {
				p.Bound = true;
				foreach (var (unit, name) in MaterialKeys.UnitsOf(p.Key, p.Code?.Textures)) Uniform1(Gl.GetUniformLocation(p.Id, name), unit);
				if (p.Key.Has(MatBits.ScreenAo)) Uniform2(Gl.GetUniformLocation(p.Id, "uScreenUse"), 1f, 1f);
				if (p.GroundEye >= 0) Uniform1(Gl.GetUniformLocation(p.Id, "uGrHeights"), UNIT_HEIGHTS);
			}
			SetOut(p.Out, _out);
		}

		// ── start-up and Warm ──
		private int LookState(Scene3D s) {
			if (s._liveLooks == 0) return 0;
			return HashCode.Combine(s._lookRevision, (ulong)LookFrame(s, _shadowOk && CastsShadows(s), GridLikely(s))) | 1;
		}
		private bool GridLikely(Scene3D s) {
			if (!s._lightGrid) return false;
			int ranged = 0;
			foreach (var l in s._lights) if (l.Range > 0 && !s.InBake(l)) ranged++;
			return ranged >= LG_MIN;
		}
		private MatBits LookFrame(Scene3D s, bool shadows, bool grid) {
			var bits = (MatBits)((uint)(_color >> 2 & 7) << 28);
			if (shadows) bits |= MatBits.Shadows;
			if (shadows && Cascaded) bits |= MatBits.Cascades;
			if ((_shade & SHADE_CONTACT) != 0) bits |= MatBits.SoftShadows;
			if (BlockBits(s) is not 0 and var blocks) bits |= (_shade & SHADE_LAMPS) != 0 ? blocks | MatBits.LampShadows : blocks;
			else if (grid) bits |= MatBits.Grid;
			if (s._fog && s._fogSky[3] > 0) bits |= MatBits.FogSky;
			if ((_color & 2) != 0) bits |= MatBits.FogLin;
			if (_airOn) bits |= MatBits.AirFog;
			if (_volOn) bits |= MatBits.AirVolume;
			if (s._environment != null) bits |= MatBits.Env;   // also without a picture: one program for faces and view
			if (s._environment?.Box != null) bits |= MatBits.EnvBox;
			return bits;
		}
		private readonly HashSet<LookProgram> _lookAsked = new();   // in this pass: their long texts are compared once
		private readonly HashSet<(int, bool)> _codeAsked = new();
		private void WantLook(MatKey key, MaterialCode? code) {
			var p = LookEntry(key, code);
			if (p.Id == 0 && !p.Failed && _lookAsked.Add(p)) Want(p.Vs, p.Fs, own: code != null);
		}
		private void GatherLooks(Scene3D s, bool shadows) {
			if (s._liveLooks == 0) return;
			_lookAsked.Clear(); _codeAsked.Clear();
			var frame = LookFrame(s, shadows, GridLikely(s)) | ScreenBits;
			var used = new HashSet<Material>();
			void Add(Material m, MatBits batch, int texture, bool lit, bool solid = false, bool overlay = false) {
				used.Add(m);
				var code = m.Snippets;
				if (code?.Error is { Length: > 0 }) return;   // fails when it is drawn
				WantCode(code, shadows, m.Displaces);
				bool holes = !solid && m.Alpha == 0 && HasHoles(s, m.MapOn(0) ? m.Maps[0].Tex : texture);
				for (int warm = _lookWarm ? 1 : 0; warm >= 0; warm--) {
					var key = LookKey(m, overlay ? frame & ~(MatBits.Shadows | SCREEN) : m.Blends ? frame & ~SCREEN : frame, batch, holes, lit, warm == 1);
					var copied = s_noSceneGl != Gl ? SceneKey(key, m) : key;
					void Need(MatKey one) {
						if (_lookPrograms.Count >= LOOK_CAP && !_lookPrograms.ContainsKey(one)) return;
						WantLook(one, code);
					}
					Need(copied);
					if (_sawViews && copied != key) Need(key);   // mirrors and environment faces
					if (_sawViews && (frame & SCREEN) != 0 && !m.Blends && !overlay) Need(LookKey(m, frame & ~SCREEN, batch, holes, lit, warm == 1));
					if (_screen != 0 && !m.Blends && !overlay) WantPreLook(copied, code);
				}
			}
			foreach (var o in s._objects.Values) {
				if (!o.HasLook) continue;
				bool lit = s._useLights && o.Lit;
				if (o.Ground != null) { if (o.Look is { } ground) Add(ground, MatBits.Ground, 0, lit, true); continue; }
				var many = ManyBits(o);
				if (o.UsesMesh) {
					for (int i = 0; i < (o.MeshParts?.Length ?? o.Mesh!.Parts.Length); i++) {
						int at = o.MeshParts?[i] ?? i;
						ref var part = ref o.Mesh!.Parts[at];
						if (o.LookOf(at) is not { } m) continue;
						var batch = BatchBits(s, o, part.Solid, part.Lacks) | many;
						for (int skin = CanSkin(o) && !_skinFailed ? 1 : 0, plain = skin == 0 || _frame > 1 && !_skinOn ? 0 : 1; skin >= plain; skin--)
							Add(m, skin == 1 ? SkinBits(batch) : batch, part.Solid ? 0 : TexOfPart(o, part), lit, part.Solid, o.Overlay);
					}
				} else if (LookOf(o, default) is { } look) {
					if (o.Kind is 0 or 2) TexIds(o, _foldIds); else _foldIds.Clear();
					Add(look, BatchBits(s, o, false) | many, 0, lit, overlay: o.Overlay);
					foreach (int id in _foldIds) Add(look, BatchBits(s, o, false) | many, id, lit, overlay: o.Overlay);
				}
			}
			WantBaked(s, (m, batch, texture, lit, solid, overlay) => Add(m, batch, texture, lit, solid, overlay));
			WantPlants(s, shadows, (m, batch, texture, lit, solid) => Add(m, batch, texture, lit, solid));
			// not on an object yet
			foreach (var m in s._looks) if (m != null && !used.Contains(m)) Add(m, 0, 0, s._useLights);
			foreach (var looks in s._modelLooks.Values) foreach (var made in looks.Made)
				if (!used.Contains(made.Look)) foreach (var has in made.Has) Add(made.Look, has | (s._instanceProps ? MatBits.Peers : 0), made.Texture, s._useLights);
		}
		private static int TexOfPart(SceneObject o, in MeshPart p) => o.MeshTex != null && (uint)p.Texture < (uint)o.MeshTex.Length ? o.MeshTex[p.Texture] : -1;

		// what the batches of an object have, and need
		private static MatBits BatchBits(Scene3D s, SceneObject o, bool solid, MatBits lacks = 0) {
			var bits = MatBits.None;
			if (o.UsesMesh) {
				bits |= o.Mesh!.Has & ~lacks;
				if (solid) bits &= ~MatBits.VColor;   // it is the base colour already
				if (s._instanceProps && o.Pass == 0) bits |= MatBits.Peers;
			}
			if (o.UvDu != 0 || o.UvDv != 0 || o.UvWarp > 0) bits |= MatBits.Uvx;
			if (s.LightProbes != null) bits |= BakeBits(s, o, bits);
			return bits;
		}
		private static MatKey LookKey(Material m, MatBits frame, MatBits batch, bool holes, bool lit, bool warm = false) {
			if (m.Blends) batch &= ~MatBits.Peers;
			if (m.TexNames.Length > 0) frame &= ~MatBits.SoftShadows;   // the units are taken
			if ((frame & MatBits.AirVolume) != 0) frame &= m.Blends && m.TexNames.Length < 2 ? ~MatBits.SoftShadows : ~MatBits.AirVolume;   // unit 14
			var key = m.Key(frame, batch, holes, warm);
			if ((batch & MatBits.Ground) != 0) key = key with { Bits = (ulong)MaterialKeys.Clean(MaterialKeys.OnGround((MatBits)key.Bits)) };
			return lit ? key : key with { Bits = (ulong)MaterialKeys.Clean((MatBits)key.Bits & ~MatBits.Lit) };
		}
	}
}
