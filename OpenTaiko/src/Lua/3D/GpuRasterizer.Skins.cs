using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// models posed in the vertex shader
	internal sealed partial class GpuRasterizer {
		private const int UNIT_JOINTS = 16, UNIT_SHAPES = 17, JOINT_ROW = 256;

		private sealed class SkinMesh : MeshCache { public uint SkinVbo, Shapes; public int ShapeBytes; }
		private struct SkinLoc {
			internal uint Program; internal int Unpack, Skin, Shape, Morph, Joints, Shapes;
			internal static SkinLoc Of(GL gl, uint p) => new() {
				Program = p, Unpack = gl.GetUniformLocation(p, "uUnpack"), Skin = gl.GetUniformLocation(p, "uSkin"), Shape = gl.GetUniformLocation(p, "uShape"),
				Morph = gl.GetUniformLocation(p, "uMorph[0]"), Joints = gl.GetUniformLocation(p, "uJoints"), Shapes = gl.GetUniformLocation(p, "uShapes"),
			};
		}
		private readonly Dictionary<SkinSet, SkinMesh> _skinMeshes = new();
		private SkinMesh? _skinBound;               // the mesh BindMesh bound, null for one without joints
		private bool _skinOn, _skinFailed;
		internal bool SkinsOn => _skinOn;

		// ── which objects ──
		// another program draws what this leaves out: the CPU poses it
		private static bool CanSkin(SceneObject o) => o.Mesh?.Skin is { Set.Broken: false } && o.UsesMesh && o.StyleAnchor < 0
			&& (o.Look != null || o.Pass == 0 && !o.Overlay && !o.AfterOpaque);
		private bool Skins(SceneObject o) => _skinOn && CanSkin(o);
		private static bool AnySkins(Lua3DScene s) {
			if (SkinSet.Made) foreach (var o in s._objects.Values) if (CanSkin(o)) return true;
			return false;
		}
		private static MatBits SkinBits(MatBits batch) => batch & ~MatBits.Peers | MatBits.Skinned;

		// before the objects of a pass are gathered
		private void PrepareSkins(Lua3DScene s) {
			_skinObjs.Clear(); _skinUnitsOf = 0;
			if (!s._rttPass) _mains++;
			_skinOn = AnySkins(s) && SkinsReady(s);
			if (!_skinOn) return;
			bool sent = false;
			foreach (var o in s._objects.Values) if (o.Visible && CanSkin(o)) sent |= PutJoints(s, o.Mesh!);
			if (sent) SendJoints();
		}

		// ── programs ──
		private bool _worldSkin;
		private readonly uint[] _skinProgs = new uint[4];   // +1 shadows, +2 ext
		private readonly WLoc[] _skinWorldLocs = new WLoc[4];
		private readonly SkinLoc[] _skinLocs = new SkinLoc[4];
		private int SkinWorldAt => (_worldShadow ? 1 : 0) + (_worldExt ? 2 : 0);
		private ref readonly SkinLoc SkinNow => ref _prepass ? ref _preNow!.Skin : ref _skinLocs[SkinWorldAt];
		private uint SkinProg => _skinProgs[SkinWorldAt];
		private static string Skinned(string src) => Ascii(src.Replace("#version 300 es", "#version 300 es\n#define SKINNED"));
		private string SkinFragment(int at) => (at & 2) != 0 ? ExtFragment((at & 1) != 0) : PlainFragment((at & 1) != 0);
		private static string SkinDepthVertex => Ascii(ShaderSources.Full("depth_skin.vert"));

		private void ResetSkins() {
			Array.Clear(_skinProgs);
			_skinSolid = _skinCut = null;
			_skinFailed = false;
		}
		private void SkinsFailed(Exception e) {
			_skinFailed = true;
			LastShaderError = "skinned: " + e.Message;
			Trace.TraceError("The programs of skinned models failed, the CPU poses them: " + e);
		}
		private bool EnsureSkinWorld(Lua3DScene s, int at) {
			if (_skinProgs[at] != 0) return true;
			if (_skinFailed) return false;
			try {
				uint p = StyleProgram(s, "world", Skinned(VS), SkinFragment(at));
				_skinWorldLocs[at] = QueryWLoc(p); _skinLocs[at] = SkinLoc.Of(Gl, p);
				_skinProgs[at] = p;
			} catch (Exception e) { SkinsFailed(e); }
			return _skinProgs[at] != 0;
		}
		private void WantSkins(Lua3DScene s, bool ext, bool shadow, bool mirror) {
			int at = ext ? 2 : 0;
			WantStyle(s, "world", Skinned(VS), SkinFragment(at + (shadow ? 1 : 0)));
			if (shadow && mirror) WantStyle(s, "world", Skinned(VS), SkinFragment(at));
			if (!shadow) return;
			WantStyle(s, "skinDepth", SkinDepthVertex, FSD); WantStyle(s, "skinDepth", SkinDepthVertex, FSDS);
			if (s._liveLooks > 0) Want(Skinned(LookDepthVertex), ShadowFragment);
		}
		// a model that comes later: the CPU poses it until its programs are built
		private bool SkinsReady(Lua3DScene s) {
			if (_skinFailed) return false;
			bool shadow = CastsShadows(s) && !s._rttPass && _shadowOk;
			if (WantsExt(s)) EnsureExt(s, shadow);
			int at = (WantsExt(s) && _extMade ? 2 : 0) + (shadow ? 1 : 0);
			if (GraphicsInfo.ParallelCompile && _frame > 1) {
				bool ready = _skinProgs[at] != 0 || BuiltAhead(s, "world", Skinned(VS), SkinFragment(at));
				if (shadow && _skinCut == null) ready &= BuiltAhead(s, "skinDepth", SkinDepthVertex, FSD) & BuiltAhead(s, "skinDepth", SkinDepthVertex, FSDS);
				if (!ready) return false;
			}
			return EnsureSkinWorld(s, at) && (!shadow || EnsureSkinDepth(s));
		}
		private bool BuiltAhead(Lua3DScene s, string target, string vs, string fs) {
			bool own = Styled(s, target, vs, fs, out string vertex, out string fragment);
			if (own ? _styles.ContainsKey((vertex, fragment)) : IsBuilt(SourceKey(vs, fs))) return true;
			if (own) { vertex = Ascii(vertex); fragment = Ascii(fragment); }
			var builds = own ? _builds : SharedBuilds;
			if (!builds.TryGetValue(SourceKey(vertex, fragment), out var build)) builds[SourceKey(vertex, fragment)] = build = new(vertex, fragment);
			if (!build.Ready) build.Start();
			return build.Ready;
		}

		// ── static buffers ──
		private uint _vaoSkin, _noShapes;
		private unsafe SkinMesh? EnsureSkin(MeshGeometry g) {
			var set = g.Skin!.Set;
			bool known = _skinMeshes.TryGetValue(set, out var m), hooked = _scene is { _hooks.Count: > 0 };
			if (known) { m!.Idle = false; if (m.Hooked == hooked) return m; }
			SkinSet.Data? data = null;
			try { data = set.Read(); } catch (Exception e) { Trace.TraceError("Model read failed: " + e.Message); }
			if (data == null || data.Vertices.Length != set.Vertices * VertexPack.Bytes) { set.Broken = true; return null; }
			if (!known) { _skinMeshes[set] = m = new SkinMesh { Vbo = Gl.GenBuffer(), Ebo = Gl.GenBuffer(), SkinVbo = Gl.GenBuffer() }; NewUpload(); }
			UseVao(SkinVao());
			m!.Hooked = hooked; m.Vertices = set.Vertices; m.Version = 0;
			m.Cells = hooked && Array.Exists(g.Parts, p => p.Solid && p.Count > 0) && PaletteCells(g, data.Vertices);
			Gl.BindBuffer(BufferTargetARB.ArrayBuffer, m.Vbo);
			UploadBuffer<byte>(BufferTargetARB.ArrayBuffer, m.Cells ? _cellBytes.AsSpan(0, data.Vertices.Length) : data.Vertices, BufferUsageARB.StaticDraw);
			m.Bytes = data.Vertices.Length + data.Skin.Length;
			_stUploads++; _stUploadVerts += set.Vertices;
			if (known) return m;
			Gl.BindBuffer(BufferTargetARB.ArrayBuffer, m.SkinVbo);
			UploadBuffer<byte>(BufferTargetARB.ArrayBuffer, data.Skin, BufferUsageARB.StaticDraw);
			m.IndexSize = data.Indices is ushort[] ? 2 : 4; m.IndexBytes = m.IndexSize * data.Indices.Length;
			Gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, m.Ebo);
			if (data.Indices is ushort[] small) UploadBuffer<ushort>(BufferTargetARB.ElementArrayBuffer, small, BufferUsageARB.StaticDraw);
			else UploadBuffer<uint>(BufferTargetARB.ElementArrayBuffer, (uint[])data.Indices, BufferUsageARB.StaticDraw);
			if (data.Shapes.Length > 0) {
				m.Shapes = PointTexture(UNIT_SHAPES);
				m.ShapeBytes = data.Shapes.Length * 4;
				fixed (uint* at = data.Shapes)
					Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)InternalFormat.Rgba32ui, SkinSet.SHAPE_WIDTH, (uint)(data.Shapes.Length / 4 / SkinSet.SHAPE_WIDTH), 0, PixelFormat.RgbaInteger, PixelType.UnsignedInt, at);
				Gl.ActiveTexture(TextureUnit.Texture0);
			}
			return m;
		}
		// bound on its unit, read by texelFetch only
		private uint PointTexture(int unit) {
			uint tex = Gl.GenTexture();
			Gl.ActiveTexture(TextureUnit.Texture0 + unit);
			BindTexture(tex);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
			return tex;
		}
		// the packed layout, joints and weights from binding 2
		private uint SkinVao() {
			if (_vaoSkin != 0) return _vaoSkin;
			uint vao = MakePackedVao(true);
			Gl.BindVertexArray(vao);
			Gl.EnableVertexAttribArray(5); Gl.EnableVertexAttribArray(6);
			if (_splitFormat) {
				Gl.VertexAttribIFormat(5, 4, VertexAttribIType.UnsignedShort, 0); Gl.VertexAttribFormat(6, 4, VertexAttribType.UnsignedShort, true, 8);
				Gl.VertexAttribBinding(5, 2); Gl.VertexAttribBinding(6, 2);
			}
			Gl.BindVertexArray(0);
			_boundVao = 0;
			return _vaoSkin = vao;
		}
		private unsafe void BindSkin(SkinMesh m) {
			UseVao(SkinVao());
			if (_splitFormat) Gl.BindVertexBuffer(2, m.SkinVbo, 0, 16);
			else {
				Gl.BindBuffer(BufferTargetARB.ArrayBuffer, m.SkinVbo);
				Gl.VertexAttribIPointer(5, 4, VertexAttribIType.UnsignedShort, 16, (void*)0);
				Gl.VertexAttribPointer(6, 4, VertexAttribPointerType.UnsignedShort, true, 16, (void*)8);
			}
			Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_JOINTS); BindTexture(_jointTex[_jointNow]);
			uint shapes = m.Shapes != 0 ? m.Shapes : _noShapes;
			if (shapes == 0) {
				_noShapes = PointTexture(UNIT_SHAPES);
				uint* none = stackalloc uint[4];
				Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)InternalFormat.Rgba32ui, 1, 1, 0, PixelFormat.RgbaInteger, PixelType.UnsignedInt, none);
			} else { Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_SHAPES); BindTexture(shapes); }
			Gl.ActiveTexture(TextureUnit.Texture0);
		}

		// ── joints ──
		// Now, Last: first joint of the two sets. NewFor: the main picture the set in Now was written for
		private sealed class SkinSlot { internal int Now, Last, Joints, Version = -1, NewFor = -1, Seen = -2, SeenBefore = -2; internal bool Idle; }
		private readonly Dictionary<MeshGeometry, SkinSlot> _skinSlots = new();
		private readonly Dictionary<int, Stack<int>> _freeJoints = new();   // by number of joints
		private float[] _jointData = Array.Empty<float>();
		private int _jointCount, _jointNow, _mains;
		private readonly uint[] _jointTex = new uint[RING]; private readonly int[] _jointRows = new int[RING];

		private int NewJoints(int joints) {
			if (_freeJoints.TryGetValue(joints, out var free) && free.Count > 0) return free.Pop();
			int at = _jointCount;
			_jointCount += joints;
			int floats = (_jointCount + JOINT_ROW - 1) / JOINT_ROW * JOINT_ROW * 12;
			if (_jointData.Length < floats) Array.Resize(ref _jointData, Math.Max(floats, _jointData.Length * 2));
			return at;
		}
		private void FreeSlot(SkinSlot slot) {
			if (!_freeJoints.TryGetValue(slot.Joints, out var free)) _freeJoints[slot.Joints] = free = new();
			free.Push(slot.Now); free.Push(slot.Last);
		}
		// true: something to send
		private bool PutJoints(Lua3DScene s, MeshGeometry g) {
			var pose = g.Skin!;
			if (_skinSlots.TryGetValue(g, out var slot) && slot.Joints != pose.Set.Joints) { FreeSlot(slot); _skinSlots.Remove(g); slot = null; }
			if (slot == null) _skinSlots[g] = slot = new SkinSlot { Joints = pose.Set.Joints, Now = NewJoints(pose.Set.Joints), Last = NewJoints(pose.Set.Joints) };
			slot.Idle = false;
			bool changed = slot.Version != pose.Version;
			if (changed) {
				slot.Version = pose.Version;
				// a set the main picture showed is kept as the last one
				if (slot.Seen >= slot.NewFor && slot.Seen >= 0) { (slot.Now, slot.Last) = (slot.Last, slot.Now); slot.SeenBefore = slot.Seen; }
				slot.NewFor = s._rttPass ? _mains + 1 : _mains;
				var to = _jointData.AsSpan(slot.Now * 12, slot.Joints * 12);
				for (int i = 0; i < to.Length; i++) to[i] = (float)pose.Joints[i];
			}
			if (!s._rttPass) slot.Seen = _mains;
			return changed;
		}
		// first joint of this picture and of the last one
		private (int Now, int Last) JointsOf(MeshGeometry g) =>
			!_skinSlots.TryGetValue(g, out var slot) ? (0, 0) : (slot.Now, slot.NewFor == _mains && slot.SeenBefore == _mains - 1 ? slot.Last : slot.Now);
		private unsafe void SendJoints() {
			_jointNow = (_jointNow + 1) % RING;
			int rows = (_jointCount + JOINT_ROW - 1) / JOINT_ROW;
			if (_jointTex[_jointNow] == 0) { _jointTex[_jointNow] = PointTexture(UNIT_JOINTS); _jointRows[_jointNow] = 0; NewUpload(); }
			else { Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_JOINTS); BindTexture(_jointTex[_jointNow]); }
			fixed (float* at = _jointData) {
				if (_jointRows[_jointNow] < rows) {
					_jointRows[_jointNow] = _jointData.Length / (JOINT_ROW * 12);
					Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)InternalFormat.Rgba32f, JOINT_ROW * 3, (uint)_jointRows[_jointNow], 0, PixelFormat.Rgba, PixelType.Float, at);
				} else Gl.TexSubImage2D(TextureTarget.Texture2D, 0, 0, 0, JOINT_ROW * 3, (uint)rows, PixelFormat.Rgba, PixelType.Float, at);
			}
			_counts.StreamBytes += (long)rows * JOINT_ROW * 48;
			Gl.ActiveTexture(TextureUnit.Texture0);
		}

		// ── drawing ──
		private readonly List<SceneObject> _skinObjs = new();   // opaque pass
		private uint _skinUnitsOf;
		private readonly float[] _morphData = new float[SkinSet.MORPHS * 2];
		// before the first draw of a program: two kinds of sampler on unit 0 are an error
		private void SkinUnits(in SkinLoc l) {
			if (_skinUnitsOf == l.Program) return;
			_skinUnitsOf = l.Program;
			Uniform1(l.Joints, UNIT_JOINTS); Uniform1(l.Shapes, UNIT_SHAPES);
		}
		// for the mesh BindMesh bound
		private void SendSkin(in SkinLoc l, SceneObject o, int at) {
			SkinUnits(l);
			var pose = o.Mesh!.Skin!; ref var part = ref pose.Set.Parts[at];
			var (now, last) = JointsOf(o.Mesh);
			int morphs = 0;
			if (pose.Morphs[at] is { } w)
				for (int m = 0; m < w.Length && morphs < SkinSet.MORPHS; m++) if (w[m] != 0) { _morphData[morphs * 2] = m; _morphData[morphs++ * 2 + 1] = w[m]; }
			Uniform4(l.Unpack, part.Grid.X, part.Grid.Y, part.Grid.Z, part.Grid.Step);
			Gl.Uniform4(l.Skin, now + part.Joint, last + part.Joint, (o.MeshMirror ? 1 : 0) + (part.Upright ? 2 : 0), morphs);
			Gl.Uniform4(l.Shape, part.First, part.Triangles, part.Morph, part.PerTarget);
			_counts.Uniforms += 2;
			if (morphs > 0) { Gl.Uniform2(l.Morph, (uint)morphs, (ReadOnlySpan<float>)_morphData); _counts.Uniforms++; }
		}

		// objects without a material, and parts without one
		private void DrawSkinned(Lua3DScene s, int litScene, bool opaquePost) {
			if (!_skinOn) return;
			static bool Bare(SceneObject o, ObjCache c) => o.Look == null && c.Batches.Exists(b => LookOf(o, b) == null);
			bool any = _skinObjs.Count > 0;
			foreach (var o in _lookObjs) any |= Skins(o) && Bare(o, EnsureObj(o));
			if (!any) return;
			var pre = _preNow;
			if (_prepass) { if (PreFor(s, Shape.Skinned) is not { } p) return; BindPre(s, p, skins: true); }
			bool room = _worldRoom;
			if (!_prepass) BindWorldProgram(_worldShadow, allowRoom: false, skins: true);
			UseVao(_vao);
			if (!_prepass) SetFrameUniforms(s);
			if (_worldSkin) {
				_skinObjs.Sort(_nearFirst);
				foreach (var o in _skinObjs) if (EnsureObj(o).Mesh is SkinMesh) DrawObj(s, o, litScene, mark: opaquePost && o.A == 255);
				_bareOnly = true;
				foreach (var o in _lookObjs) if (Skins(o) && EnsureObj(o) is { Mesh: SkinMesh } c && Bare(o, c)) DrawObj(s, o, litScene, mark: opaquePost && o.A == 255);
				_bareOnly = false;
			}
			if (_prepass) { BindPre(s, pre!); return; }
			BindWorldProgram(_worldShadow, allowRoom: room); UseVao(_vao);
			SetFrameUniforms(s);
		}
		// back to front by the boxes of the parts
		private static void SkinPieces(SceneObject o, ObjCache c, List<Piece> pieces) {
			pieces.Clear();
			foreach (var b in c.Batches) {
				ref var p = ref o.Mesh!.Parts[b.Part];
				var piece = new Piece { Start = b.Start, Count = b.Count, MinX = p.MinX, MinY = p.MinY, MinZ = p.MinZ, MaxX = p.MaxX, MaxY = p.MaxY, MaxZ = p.MaxZ };
				if (o.MeshMirror) (piece.MinX, piece.MinY, piece.MinZ, piece.MaxX, piece.MaxY, piece.MaxZ) = (-p.MaxX, -p.MaxY, -p.MaxZ, -p.MinX, -p.MinY, -p.MinZ);
				pieces.Add(piece);
			}
		}

		// ── shadows ──
		private sealed class SkinDepth { internal uint Id; internal int LightVP, Model, Uv, Tex; internal SkinLoc Skin; internal BendLoc Bend; }
		private SkinDepth? _skinSolid, _skinCut;
		private bool EnsureSkinDepth(Lua3DScene s) {
			if (_skinCut != null) return true;
			if (_skinFailed) return false;
			SkinDepth Make(string fs) {
				uint p = StyleProgram(s, "skinDepth", SkinDepthVertex, fs);
				int g(string n) => Gl.GetUniformLocation(p, n);
				return new() { Id = p, LightVP = g("uLightVP"), Model = g("uModel"), Uv = g("uUvUnpack"), Tex = g("uTex"), Skin = SkinLoc.Of(Gl, p), Bend = BendOf(p) };
			}
			try { _skinSolid = Make(FSD); _skinCut = Make(FSDS); } catch (Exception e) { _skinCut = null; SkinsFailed(e); }
			return _skinCut != null;
		}
		private void DepthSkinned(Lua3DScene s, bool statics, bool dynamics) {
			if (!_skinOn || !EnsureSkinDepth(s)) return;
			SkinDepth? now = null;
			void All(List<(SceneObject o, ObjCache c, bool solid)> objs, SkinDepth d) {
				foreach (var (o, c, solid) in objs) {
					if (c.Mesh is not SkinMesh m || o.HasLook && (_bent || d == _skinCut)) continue;
					bool bound = false;
					foreach (var bt in c.Batches) {
						uint tex = 0;
						if (o.HasLook) { if (CastOf(s, o, bt, out var look, out _, out _, out _) != Casts.Solid || MovedDepth(look, out _, true) != null) continue; }
						else {
							bool whole = solid || bt.Plain || bt.Pal || SolidMaterial(s, bt.TexId);
							if (whole != (d == _skinSolid) || !whole && (tex = TexFor(s, bt.TexId)) == 0) continue;
						}
						if (now != d) {
							if (now == null && GraphicsInfo.Backend == "gl") DrawNothing();   // the program before may not have drawn
							now = d;
							UseProgram(d.Id);
							UniformMatrix4(d.LightVP, 1, false, (ReadOnlySpan<float>)_lightVP);
							Uniform1(d.Tex, 0);
							if (_bent) BendFrame(s, d.Id, d.Bend);
						}
						if (!bound) {
							bound = true;
							BindMesh(m, false);
							UniformMatrix4(d.Model, 1, false, (ReadOnlySpan<float>)ModelMatrix(o.Transform));
							if (_bent) { BendCaster(d.Bend, o.Transform, o.Tag); BendMesh(d.Bend, d.Skin.Unpack, o); }
						}
						if (_bent) BendPart(d.Bend, o.Mesh!.Parts[bt.Part], bt.Pal); else SendUv(d.Uv, o.Mesh!.Parts[bt.Part]);
						SendSkin(d.Skin, o, bt.Part);
						if (tex != 0) { Gl.ActiveTexture(TextureUnit.Texture0); BindTexture(tex); }
						MeshTriangles(ref _counts.Shadows, m, bt.Start, bt.Count);
					}
				}
			}
			foreach (var d in new[] { _skinSolid!, _skinCut! }) {
				if (statics) All(_shadowObjs, d);
				if (dynamics) All(_shadowDyn, d);
			}
		}

		// ── loaded ahead ──
		private bool SendSkinBuffers(Lua3DScene s, MeshGeometry g) {
			_skinOn = !_skinFailed;
			var set = g.Skin!.Set;
			if (!_skinOn) return SendMeshBuffer(g);
			if (_skinMeshes.ContainsKey(set)) return true;
			if (!TakeUpload((long)set.Vertices * (VertexPack.Bytes + 16 + 4) + 16L * set.Texels)) return false;
			if (EnsureSkin(g) == null) return SendMeshBuffer(g);
			PutJoints(s, g);
			for (int i = 0; i < RING; i++) if (_jointTex[i] == 0) SendJoints();
			return true;
		}

		// ── end of life ──
		private void FreeSkin(SkinMesh m) {
			FreeMesh(m);
			Gl.DeleteBuffer(m.SkinVbo);
			if (m.Shapes != 0) Gl.DeleteTexture(m.Shapes);
		}
		private void FreeSkins() {
			foreach (var m in _skinMeshes.Values) FreeSkin(m);
			_skinMeshes.Clear(); _skinSlots.Clear(); _freeJoints.Clear();
			_jointCount = 0; _jointData = Array.Empty<float>(); _skinBound = null;
			for (int i = 0; i < RING; i++) { if (_jointTex[i] != 0) Gl.DeleteTexture(_jointTex[i]); _jointTex[i] = 0; }
			if (_noShapes != 0) { Gl.DeleteTexture(_noShapes); _noShapes = 0; }
			if (_vaoSkin != 0) { Gl.DeleteVertexArray(_vaoSkin); _vaoSkin = 0; ForgetVao(); }
		}
		// what no object showed at two prunes in a row
		private void PruneSkins(Lua3DScene s) {
			if (_skinMeshes.Count + _skinSlots.Count == 0) return;
			var sets = new HashSet<SkinSet>(); var meshes = new HashSet<MeshGeometry>();
			foreach (var o in s._objects.Values) if (o.Mesh?.Skin is { } pose) { sets.Add(pose.Set); meshes.Add(o.Mesh); }
			foreach (var (set, m) in _skinMeshes) {
				if (sets.Contains(set)) m.Idle = false;
				else if (!m.Idle) m.Idle = true;
				else { FreeSkin(m); _skinMeshes.Remove(set); }
			}
			foreach (var (g, slot) in _skinSlots) {
				if (meshes.Contains(g)) continue;
				if (!slot.Idle) { slot.Idle = true; continue; }
				FreeSlot(slot); _skinSlots.Remove(g);
			}
			if (_skinSlots.Count == 0) { _jointCount = 0; _freeJoints.Clear(); }
		}
		private long SkinStorage() {
			long bytes = 0;
			foreach (var m in _skinMeshes.Values) bytes += (long)m.Bytes + m.IndexBytes + m.ShapeBytes;
			for (int i = 0; i < RING; i++) if (_jointTex[i] != 0) bytes += 48L * JOINT_ROW * _jointRows[i];
			return bytes;
		}
	}
}
