using System;
using System.Collections.Generic;
using System.Numerics;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// draws objects that have a material
	internal sealed partial class GpuRasterizer {
		private readonly List<SceneObject> _lookObjs = new();     // opaque pass
		private readonly float[] _viewData = new float[60], _lightData = new float[556];
		private bool _lookDirty = true, _bareOnly;
		private MatBits _lookFrame;
		private uint _envTex;
		private bool _lookFlip;           // the camera turns the winding

		// state between BeginLooks and EndLooks
		private LookProgram? _lookProg;
		private Material? _lookMat;
		private uint _lookUnits;          // units this pass changed
		private int _lookMapRev, _lookTexRev;
		private bool _glowDisplay;

		private static Material? LookOf(SceneObject o, in OBatch bt) => o.UsesMesh ? o.LookOf(bt.Part) : o.Look ?? o.BakeLooks?[0];

		// ── blocks of the pass ──
		private void WriteLookBlocks(Lua3DScene s) {
			_lookDirty = false;
			var v = _viewData;
			void Put(float[] to, int at, double x, double y, double z, double w) { to[at] = (float)x; to[at + 1] = (float)y; to[at + 2] = (float)z; to[at + 3] = (float)w; }
			DepthAB(s, out float A, out float B);
			double sx = 2.0 * s._scale / s._w, sy = -2.0 * s._scale / s._h;
			var (cam, right, up) = ShiftedCamera(s);
			Put(v, 0, cam.X, cam.Y, cam.Z, s._shaderTime);
			Put(v, 4, right.X, right.Y, right.Z, sx);
			Put(v, 8, up.X, up.Y, up.Z, sy);
			Put(v, 12, s._Fx, s._Fy, s._Fz, A);
			if (s._clipOn) Put(v, 16, s._clipNx, s._clipNy, s._clipNz, s._clipD); else Put(v, 16, 0, 0, 0, -1e30);
			_lookFrame = LookFrame(s, _worldShadow || s._rttPass && _shadowOk && CastsShadows(s), _lgOn);   // views share the programs of the main picture
			bool linearFog = (_lookFrame & MatBits.FogLin) != 0;
			double Fog(double c) => linearFog ? ToLinear(c) : c;
			Put(v, 20, Fog(s._fogR / 255.0), Fog(s._fogG / 255.0), Fog(s._fogB / 255.0), B);
			Put(v, 24, s._fogStart, s._fogInv, s._fog ? 1 : 0, s._wetness);
			s._fogSky.CopyTo(v, 28);
			if (linearFog) foreach (int row in FogColours) for (int i = 0; i < 3; i++) v[28 + row * 4 + i] = (float)ToLinear(v[28 + row * 4 + i]);
			Put(v, 52, s._w, s._h, 1.0 / s._w, 1.0 / s._h);
			Put(v, 56, s._orthoHeight > 0 ? 0 : 1, s._orthoHeight > 0 ? 1 : 0, 0, 0);
			double det = s._Rx * (s._Uy * s._Fz - s._Uz * s._Fy) - s._Ry * (s._Ux * s._Fz - s._Uz * s._Fx) + s._Rz * (s._Ux * s._Fy - s._Uy * s._Fx);
			_lookFlip = sx * sy * det >= 0;

			var l = _lightData;
			bool linear = (_color & 2) != 0;
			Put(l, 0, s._sunX, s._sunY, s._sunZ, _worldShadow ? 1 : 0);
			double Sun(double a, double c) => linear ? c : LightConvert.Sun(a, c);
			double sun = s.SunShare;
			Put(l, 4, Sun(s._ambR, s._sunR * sun), Sun(s._ambG, s._sunG * sun), Sun(s._ambB, s._sunB * sun), 1.0 / SHADOW_SIZE);
			double Ambient(double a) => linear ? a : LightConvert.ToLinear(a);
			int lamps = s._useLights ? _passLights : 0;
			Put(l, 8, Ambient(s._ambR), Ambient(s._ambG), Ambient(s._ambB), 0);
			l[11] = BitConverter.Int32BitsToSingle(lamps);
			Put(l, 12, s._shadowSoft, s._shadowFade, s.ShadowStep, 0);
			if (_worldShadow) _lightVP.AsSpan(0, 16).CopyTo(l.AsSpan(16));
			bool env = EnvironmentFor(s, out _envTex, out var parameters);
			if (env) Put(l, 32, parameters.X, parameters.Y, parameters.Z, parameters.W); else Put(l, 32, 1, 0, 0, 0);
			if (_lgOn) Put(l, 36, _lgX0, _lgZ0, 1 / _lgCell, LG_CELLS); else Put(l, 36, 0, 0, 0, 0);
			Array.Clear(l, 40, 4);
			l[40] = BitConverter.Int32BitsToSingle(_lgGlobal);
			double Lamp(double a, double c) => linear ? c : LightConvert.Lamp(a, c);
			for (int i = 0; i < lamps; i++) {
				float range = _lpos[i * 4 + 3], k = range > 0 ? 1 / (range * range) : 0;
				Put(l, 44 + i * 4, _lpos[i * 4], _lpos[i * 4 + 1], _lpos[i * 4 + 2], k);
				Put(l, 300 + i * 4, Lamp(s._ambR, _lcol[i * 3]), Lamp(s._ambG, _lcol[i * 3 + 1]), Lamp(s._ambB, _lcol[i * 3 + 2]), k > 0 ? 32 * k : 1);
			}
			if (_viewBlock == 0) { _viewBlock = Gl.GenBuffer(); _lightBlock = Gl.GenBuffer(); }
			SendBlock(_viewBlock, v); SendBlock(_lightBlock, l);
			if ((_lookFrame & MatBits.Clusters) != 0) WriteClusters(s);
			WriteAirBlock(s);
			WriteBakeBlock(s);
		}
		private static readonly int[] FogColours = { 0, 1, 2, 3 };

		// ── units and programs ──
		private void BeginLooks(Lua3DScene s) {
			if (_lookDirty) WriteLookBlocks(s);
			Gl.BindBufferBase(BufferTargetARB.UniformBuffer, BLOCK_VIEW, _viewBlock);
			Gl.BindBufferBase(BufferTargetARB.UniformBuffer, BLOCK_LIGHTS, _lightBlock);
			if ((_lookFrame & MatBits.Clusters) != 0) Gl.BindBufferBase(BufferTargetARB.UniformBuffer, BLOCK_CLUSTERS, _blockUniforms);
			BindAirBlock();
			if (_bakeBlock != 0) Gl.BindBufferBase(BufferTargetARB.UniformBuffer, BLOCK_BAKE, _bakeBlock);
			_lookProg = null; _lookMat = null; _lookUnits = 0; _lookUser = 0;
		}
		private void OnUnit(int unit, TextureTarget target, uint tex) {
			Gl.ActiveTexture(TextureUnit.Texture0 + unit);
			_counts.Binds++;
			Gl.BindTexture(target, tex);
			_lookUnits |= 1u << unit;
		}
		// textures of the whole pass
		private void PassUnits(LookProgram p) {
			bool Needs(MatBits bit, int unit) => p.Key.Has(bit) && (_lookUnits & 1u << unit) == 0;
			if (Needs(MatBits.Spec, 9)) OnUnit(9, TextureTarget.Texture2DArray, ReflectionLut((_lookFrame & MatBits.Area) != 0));
			if (_shade != 0) ShadeUnits(p);
			if (Needs(MatBits.Shadows, 10)) { Gl.ActiveTexture(TextureUnit.Texture10); OnUnit(10, TextureTarget.Texture2D, _shadowTex != 0 ? _shadowTex : BlankDepth()); Gl.BindSampler(10, ShadowSampler()); }
			if (Needs(MatBits.ScreenAo, UNIT_SCREEN)) { BindScreen(); _lookUnits |= 1u << UNIT_SCREEN; }
			if (Needs(MatBits.Grid, 12)) OnUnit(12, TextureTarget.Texture2D, _lgTex);
			if (Needs(MatBits.Clusters, UNIT_BLOCKS)) OnUnit(UNIT_BLOCKS, TextureTarget.Texture2D, _blockTex);
			if (Needs(MatBits.Cookies, UNIT_COOKIES)) OnUnit(UNIT_COOKIES, TextureTarget.Texture2DArray, _cookies.Made?.Tex ?? 0);
			if (Needs(MatBits.Decals, UNIT_DECALS)) OnUnit(UNIT_DECALS, TextureTarget.Texture2DArray, _decalMaps.Made?.Tex ?? 0);
			if (p.Key.Has(MatBits.SceneCopy)) SceneUnits();
			if (Needs(MatBits.Lmap, 6)) OnUnit(6, TextureTarget.Texture2DArray, BakeTexture(_scene!));
			if (Needs(MatBits.Env, 7)) { OnUnit(7, TextureTarget.Texture2DArray, _envTex); Gl.BindSampler(7, 0); }
		}
		private void EndLooks() {
			if (_shade != 0) EndShadeUnits();
			if ((_lookUnits & 1u << 10) != 0) Gl.BindSampler(10, 0);
			if ((_lookUnits & 1u << 7) != 0 && _shadowCmpBound) { Gl.BindSampler(UNIT_SHADOW_CMP, _shadowCmpSampler); }
			// unit 1 holds the shadow map of the world program, the others are bound at every draw
			if ((_lookUnits & 2) != 0 && _worldShadow) { Gl.ActiveTexture(TextureUnit.Texture1); BindTexture(_shadowTex); }
			bool style = (_lookUnits & 3u << 14) != 0;
			Gl.ActiveTexture(TextureUnit.Texture0);
			_lookProg = null; _lookMat = null; _lookUnits = 0;
			UseProgram(WorldProg); UseVao(_vao);
			if (style) BindStyle(_scene!, WorldProg);
		}

		// maps 1 to 12 and the block of a material
		private void BindLook(Lua3DScene s, Material m, LookProgram p) {
			var d = DataFor(m);
			if (_lookMat != m || _lookMapRev != m.MapRev || _lookTexRev != s._texRevision || _lookProg != p) {
				Gl.ActiveTexture(TextureUnit.Texture0);
				if (p.Key.Has(MatBits.NormalMap)) {
					uint t = m.MapOn(1) ? TexFor(s, m.Maps[1].Tex) : 0;
					m.SetTwoChannel(t != 0 && s._tex.TryGetValue(m.Maps[1].Tex, out var e) && e.TwoChannel);
					if (t == 0) t = FlatTex();
					OnUnit(1, TextureTarget.Texture2D, t);
					Gl.ActiveTexture(TextureUnit.Texture0);
				}
				if (p.Key.Has(MatBits.Impostor)) { OnUnit(1, TextureTarget.Texture2D, CardOf(m.Maps[0].Tex)?.More ?? FlatTex()); Gl.ActiveTexture(TextureUnit.Texture0); }
				if (p.Key.Has(MatBits.OrmMap)) {
					uint t = m.MapOn(2) ? TexFor(s, m.Maps[2].Tex) : 0;
					OnUnit(2, TextureTarget.Texture2D, t != 0 ? t : WhiteTex());
					Gl.ActiveTexture(TextureUnit.Texture0);
				}
				_glowDisplay = false;
				if (p.Key.Has(MatBits.EmisMap)) {
					uint t = m.MapOn(3) ? MapFor(s, m.Maps[3].Tex, out _glowDisplay) : 0;
					if (t == 0) { t = WhiteTex(); _glowDisplay = false; }
					OnUnit(3, TextureTarget.Texture2D, t);
					Gl.ActiveTexture(TextureUnit.Texture0);
				}
				if (p.Key.Has(MatBits.Layers)) {
					uint t = LayersFor(s, m, d);
					if (t != 0) OnUnit(4, TextureTarget.Texture2DArray, t);
					Gl.ActiveTexture(TextureUnit.Texture0);
				}
				// own textures, values as they are stored
				for (int i = 0; i < (p.Code?.Textures.Length ?? 0); i++) {
					int map = Array.IndexOf(m.TexNames, p.Code!.Textures[i]) is >= 0 and var n ? MaterialKeys.FREE_MAP + n : -1;
					uint t = map >= 0 && m.MapOn(map) ? TexFor(s, m.Maps[map].Tex) : 0;
					OnUnit(MaterialKeys.UserUnit(i), TextureTarget.Texture2D, t != 0 ? t : WhiteTex());
					Gl.ActiveTexture(TextureUnit.Texture0);
				}
				_lookMapRev = m.MapRev; _lookTexRev = s._texRevision;
			}
			int sent = d.BlockRev;
			UpdateBlock(m, d);
			if (_lookMat != m || sent != d.BlockRev) Gl.BindBufferBase(BufferTargetARB.UniformBuffer, BLOCK_MAT, d.Block);
			_lookMat = m;
		}

		// ── drawing ──
		private enum LookPart { All, Opaque, Blend }

		/// <summary>The batches with a material within [from, to). Between BeginLooks and EndLooks. True: others are left.</summary>
		private bool DrawLookBatches(Lua3DScene s, SceneObject o, int litScene, LookPart part, int from, int to, bool mark, int peers) {
			var c = EnsureObj(o);
			var mesh = c.Mesh;
			bool left = false, bound = false, lit = litScene == 1 && o.Lit, shaded = false;
			LookProgram? sent = null;
			foreach (var bt in c.Batches) {
				var m = LookOf(o, bt);
				if (m == null) { left = true; continue; }
				int a = Math.Max(bt.Start, from), b = Math.Min(bt.Start + bt.Count, to);
				if (a >= b || part == LookPart.Opaque && m.Blends || part == LookPart.Blend && !m.Blends) continue;

				// base colour: the map, else the texture of the batch
				Gl.ActiveTexture(TextureUnit.Texture0);
				bool solid = bt.Mode == SOLID || bt.Pal;   // Pal: solid part while the scene has hooks
				uint tex = 0; bool display = false;
				var flat = new Vector4(0, 0, 0, 0);
				if (bt.Mode == 0) flat = Linear(o.R / 255.0, o.G / 255.0, o.B / 255.0);
				else if (solid) { flat.W = 2; display = true; }
				else {
					int id = m.MapOn(0) ? m.Maps[0].Tex : bt.TexId;
					tex = MapFor(s, id, out display);
					if (tex == 0) {
						display = false;
						if (s._streamImages && s._tex.TryGetValue(id, out var e) && ReloadColour(e, null) is { } average) flat = Linear(average.r, average.g, average.b);
						else if (HasTex(s, id) || s._tex.TryGetValue(id, out var wait) && wait.W > 0) continue;   // still loading
					}
				}
				bool holes = bt.Mode == 1 && tex != 0 && m.Alpha == 0 && !OpaqueCopy(s, m.MapOn(0) ? m.Maps[0].Tex : bt.TexId);
				if (tex == 0) tex = WhiteTex();
				if (o.FlatR >= 0) { flat = Linear(o.FlatR, o.FlatG, o.FlatB); display = false; }

				var batch = BatchBits(s, o, solid, mesh != null ? o.Mesh!.Parts[bt.Part].Lacks : 0);
				if (part == LookPart.All) batch &= ~MatBits.Peers;
				if (_copies != null) batch = batch & ~BAKED | BitOf(_copies.Key.Light) | (_copyFade ? MatBits.Instanced | MatBits.Fade : MatBits.Instanced);
				else if (mesh is SkinMesh) batch = SkinBits(batch);
				if (_plants != null) batch = PlantBits(batch);
				var key = LookKey(m, _screenOn ? _lookFrame | ScreenBits : _lookFrame, batch, holes, lit);
				if (SceneCopied) key = SceneKey(key, m);
				if (_copies != null && LookWaits(m, key)) { _copyLate = true; continue; }
				var p = _capture ? CaptureFor(m, key) : _prepass ? PreLookFor(m, key) : LookProgramFor(m, key);
				if (p == null) { _copyLate = true; continue; }
				if (p != _lookProg) { UseLook(p); PassUnits(p); }
				BindLook(s, m, p);
				if (p.Code != null) BindUser(o, c, m, p.Code);
				_lookProg = p;
				Gl.ActiveTexture(TextureUnit.Texture0); BindTexture(tex);

				if (!bound) {
					bound = true;
					if (_plants != null) BindPlants(c);
					else if (_copies is { Key.Uv2: not null } && !_prepass) BindBakedCopies(o, c, Range(_copies, _copyFade).First);
					else if (_copies != null) BindCopies(c, _copyVbo, Range(_copies, _copyFade).First, false);
					else if (mesh != null) BindMesh(mesh, false);
					else if (o.OnPage && o.Baked!.Uv2 != null) BindBakeUv(o, c);
					else Bind3D(c.Vbo);
				}
				// a material of the model file keeps the model shade beside its other parts
				bool shade = o.MeshShade && (!lit || m.FromFile);
				if (sent != p || shaded != shade) { sent = p; shaded = shade; SendLookObject(s, o, p, mesh != null, shade, mark, peers); }
				if (mesh != null) {
					ref var g = ref o.Mesh!.Parts[bt.Part];
					SendUv(p.UvUnpack, g); Uniform4(p.Uv2Unpack, g.U2o, g.V2o, g.Uv2Step, 0f);
					if (_skinBound != null) SendSkin(p.Skin, o, bt.Part);
				}
				Uniform4(p.Flat, flat.X, flat.Y, flat.Z, flat.W);
				Uniform2(p.Disp, display ? 1f : 0f, _glowDisplay ? 1f : 0f);
				Uniform1(p.VColor, Math.Max(m.VertexColor, 0));
				if (p.Card >= 0) SendCard(m.Maps[0].Tex, p.Card, p.CardBall);

				bool cull = mesh != null && !m.DoubleSided;
				if (cull) {
					Gl.Enable(EnableCap.CullFace); Gl.CullFace(TriangleFace.Back);
					Gl.FrontFace(_lookFlip ^ Mirrored(o) ^ o.Mesh!.Parts[bt.Part].Turned ? FrontFaceDirection.CW : FrontFaceDirection.Ccw);
				}
				if (o.DepthBias != 0f) Bias(o.DepthBias);
				bool over = o.Overlay && m.Blends, writes = p.Key.Has(MatBits.SceneCopy) && _copyWrites;   // the nearest side of a solid shows
				if (over) GlPass.BlendOver(Gl);
				if (over || writes) Gl.DepthMask(writes);
				if (_plants != null) DrawPlants(ref _counts.Models, c, a, b - a, _plants);
				else if (_copies != null) CopyTriangles(ref _counts.Models, c, a, b - a, Range(_copies, _copyFade).Count);
				else DrawPropBatch(a, b - a, peers + 1, mesh);
				_counts.LookDraws++;
				if (over) GlPass.BlendCover(Gl);
				if (over || writes) Gl.DepthMask(over);
				if (o.DepthBias != 0f) NoBias();
				if (cull) { Gl.Disable(EnableCap.CullFace); Gl.FrontFace(FrontFaceDirection.Ccw); }
			}
			return left;
		}
		private static Vector4 Linear(double r, double g, double b) => new((float)ToLinear(r), (float)ToLinear(g), (float)ToLinear(b), 1);
		private static bool Mirrored(SceneObject o) => o.MeshMirror ^ (o.Transform is { } t && Det3(t) < 0);
		private static double Det3(double[] t) => t[0] * (t[5] * t[10] - t[6] * t[9]) - t[1] * (t[4] * t[10] - t[6] * t[8]) + t[2] * (t[4] * t[9] - t[5] * t[8]);
		// by the copy that is loaded
		private bool OpaqueCopy(Lua3DScene s, int id) => !HasHoles(s, id);

		private void SendLookObject(Lua3DScene s, SceneObject o, LookProgram p, bool mesh, bool shade, bool mark, int peers) {
			UniformMatrix4(p.Model, 1, false, (ReadOnlySpan<float>)ModelMatrix(o.Transform));
			UniformMatrix3(p.NormalMat, 1, false, (ReadOnlySpan<float>)(o.Transform == null ? _ident3 : NormalMatrix(o.Transform, _nmtx)));
			if (peers > 0) {
				UniformMatrix4(p.PeerModel, (uint)peers, false, (ReadOnlySpan<float>)_lookGroups!.Models);
				UniformMatrix3(p.PeerNormal, (uint)peers, false, (ReadOnlySpan<float>)_lookGroups.Normals);
			}
			if (_prepass) PreLookObject(p, o);
			var tint = Linear(o.TintR, o.TintG, o.TintB); var glow = Linear(o.EmR, o.EmG, o.EmB);
			Uniform4(p.Tint, tint.X, tint.Y, tint.Z, (mark ? o.PostMask : o.A) / 255.0f);
			Uniform4(p.Glow, glow.X, glow.Y, glow.Z, 0f);
			Uniform1(p.Alpha, (mark ? o.PostMask : o.A) / 255.0f);
			Uniform1(p.ObjLayers, unchecked((int)o.Layers));
			Uniform4(p.UvAnim, (float)o.UvDu, (float)o.UvDv, (float)o.UvWarp, (float)o.UvWarpFreq);
			if (p.LmAt >= 0 || p.Probe >= 0) SendBaked(s, o, p);
			if (mesh) {
				SendUnpack(p.Unpack, o);
				ModelPlacement.Light(o.ShadeYaw, out double x, out double y, out double z);
				Uniform4(p.ShadeL, (float)x, (float)y, (float)z, !shade ? 0f : _copies is { OneTurn: false } ? 2f : 1f);
			} else {
				Uniform4(p.Unpack, 0f, 0f, 0f, 0f); Uniform4(p.UvUnpack, 0f, 0f, 0f, 0f);
				Uniform4(p.Uv2Unpack, 0f, 0f, 0f, 0f); Uniform4(p.ShadeL, 0f, 0f, 0f, 0f);
			}
		}

		// one object out of the queue, the overlay or after the opaque effects; true: the world program draws the rest
		private bool DrawLook(Lua3DScene s, SceneObject o, int litScene, int from, int to, bool mark, bool queue) {
			BeginLooks(s);
			var part = o.Overlay || o.Pass != 0 ? LookPart.All : queue ? LookPart.Blend : LookPart.Opaque;
			bool left = DrawLookBatches(s, o, litScene, part, from, to, mark, 0);
			EndLooks();
			return left && part != LookPart.Blend;
		}

		// ── opaque pass ──
		private static readonly Comparison<SceneObject> _byLook = (a, b) => {
			int c = LookRank(a).CompareTo(LookRank(b));
			return c != 0 ? c : a.Dist.CompareTo(b.Dist);
		};
		private static int LookRank(SceneObject o) => o.Look?.Id ?? (o.FileLooks is { } f ? Array.Find(f, m => m != null)?.Id : null) ?? (o.BakeLooks is { } b ? Array.Find(b, m => m != null)?.Id : null) ?? -1;
		private void DrawLooks(Lua3DScene s, int litScene, bool opaquePost) {
			if (_lookObjs.Count == 0) return;
			_lookObjs.Sort(_byLook);
			bool join = s._instanceProps && !(_prepass && Screens(Screen.Motion | Screen.Ids)), left = false;
			if (join) (_lookGroups ??= new()).Gather(s, _lookObjs, litScene == 1);
			BeginLooks(s);
			for (int i = 0; i < _lookObjs.Count; i++) {
				var o = _lookObjs[i];
				if (opaquePost && o.AfterOpaque || join && _lookGroups!.Links[i].joined) continue;
				int peers = 0;
				if (join) for (int j = _lookGroups!.Links[i].next; j >= 0; j = _lookGroups.Links[j].next) {
					var t = _lookObjs[j].Transform!;
					ModelMatrix(t).CopyTo(_lookGroups.Models, peers * 16);
					NormalMatrix(t, _nmtx).CopyTo(_lookGroups.Normals, peers * 9);
					peers++;
				}
				_counts.PropPeers += peers;
				left |= DrawLookBatches(s, o, litScene, LookPart.Opaque, 0, int.MaxValue, opaquePost && o.A == 255, peers);
			}
			EndLooks();
			if (!left) return;
			// parts without a material
			_bareOnly = true;
			foreach (var o in _lookObjs)
				if (o.Look == null && o.BakeLooks == null && !(opaquePost && o.AfterOpaque) && !Skins(o)) DrawObj(s, o, litScene, mark: opaquePost && o.A == 255);
			_bareOnly = false;
		}

		// copies of one mesh with the same material
		private sealed class LookGroups {
			private readonly record struct Key(MeshGeometry Mesh, int[]? Parts, int[]? Textures, Material? Look, Material?[]? FileLooks, bool MeshMirror, bool Mirror, bool Lit, bool Shade, double Yaw, int PostMask, uint Layers);
			private readonly Dictionary<Key, (int head, int count)> _heads = new();
			internal (int next, bool joined)[] Links = Array.Empty<(int, bool)>();
			internal readonly float[] Models = new float[16 * PropGroups.Peers], Normals = new float[9 * PropGroups.Peers];
			internal void Gather(Lua3DScene s, List<SceneObject> visible, bool lights) {
				if (Links.Length < visible.Count) Array.Resize(ref Links, visible.Count * 2);
				for (int i = visible.Count - 1; i >= 0; i--) {
					Links[i] = (-1, false);
					var o = visible[i];
					if (!o.UsesMesh || o.Transform == null || o.PartLooks != null || o.Look?.Blends == true || o.Params != null || o.A != 255 || o.AfterOpaque
						|| o.TintR != 1 || o.TintG != 1 || o.TintB != 1 || o.EmR != 0 || o.EmG != 0 || o.EmB != 0
						|| o.FlatR >= 0 || o.DepthBias != 0 || o.UvDu != 0 || o.UvDv != 0 || o.UvWarp != 0 || o.OnPage || ProbeLight.Of(s, o) != null) continue;
					bool lit = lights && o.Lit;
					var key = new Key(o.Mesh!, o.MeshParts, o.MeshTex, o.Look, o.FileLooks, o.MeshMirror, Det3(o.Transform) < 0, lit, o.MeshShade, lit && o.Look != null ? 0 : o.ShadeYaw, o.PostMask, o.Layers);
					if (_heads.TryGetValue(key, out var chain) && chain.count <= PropGroups.Peers) {
						Links[chain.head].joined = true;
						Links[i].next = chain.head;
						_heads[key] = (i, chain.count + 1);
					} else _heads[key] = (i, 1);
				}
				_heads.Clear();
			}
		}
		private LookGroups? _lookGroups;
	}
}
