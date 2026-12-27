using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// what copies drawn together share
	internal readonly record struct CopyKey(object Shape, int[]? Parts, int[]? Textures, Material? Look, Material?[]? FileLooks,
		bool Mirror, bool Shade, bool Flip, bool Lit, int PostMask, uint Layers, CopyLight Light = CopyLight.Scene, ushort[]? Uv2 = null, Material?[]? BakeLooks = null);

	// equal primitives of several objects
	internal sealed class CopyShape {
		internal int Kind, N;
		internal double[] Data = Array.Empty<double>();
		internal double[]? Vn;
		internal bool Dead;
	}

	// objects that have a shape
	internal sealed class CopyUse {
		internal int Count;
		internal bool Joined;             // has an active group
	}

	internal sealed class CopyGroup {
		internal CopyKey Key;
		internal int Id;
		internal readonly SceneObject Stand = new();   // holds the shared geometry and settings
		internal bool Look;            // drawn with a material
		internal bool Layered => Key.Textures is { Length: > 0 } t && GpuRasterizer.IsArray(t[0]);   // SetTextureArrays
		internal bool Ok, Active, Dead;
		internal int Serial, Count, LastFrame, MeshVersion;
		// picture: the whole copies, then the fading ones
		internal SceneObject[] Items = Array.Empty<SceneObject>();
		internal (float Dist, float Fade)[] Marks = Array.Empty<(float, float)>();
		internal int N, First, Whole;
		internal bool OneTurn;         // same shade light for all
		// shadow
		internal int CastSerial, CastFirst, CastCount;
		internal bool CastSolo;        // its material moves the shape
		internal ulong CastHash;
		internal readonly List<SceneObject> Fixed = new(), Moving = new(), All = new();   // All: of every map
		internal GpuRasterizer.SRect Rect;
	}

	// place of an object in the groups
	internal sealed class CopySlot {
		internal object? Owner;
		internal CopyKey Key;
		internal CopyGroup? Group, Now;   // Now: the answer of this pass
		internal int Serial;
		internal bool Own = true;         // may have a buffer of its own
		internal int Layer;
		internal object? Of; internal CopyUse? Use;   // counted for
		internal CopyShape? Shape;
		internal int ShapeVersion = int.MinValue, SeenVersion = int.MinValue, SeenAt = -1;
		internal ulong CastSig;
		internal int CastAt = int.MinValue / 2;
		internal bool CastSeen;
	}

	// objects with the same geometry and look in one draw call
	internal sealed partial class GpuRasterizer {
		internal static bool NoCopies;        // tests
		internal const int COPIES = 32;       // copies that make a group
		private const int COPY_FLOATS = 32, COPY_BYTES = COPY_FLOATS * sizeof(float);
		private const int SHAPE_MOST = 4096, SHAPE_REST = 30;   // primitives; frames a changed shape has to rest
		private const int COPY_IDLE = 600;    // frames until an unused group goes

		private object _copyOwner = new();
		private readonly Dictionary<CopyKey, CopyGroup> _groups = new();
		private readonly Dictionary<ulong, List<CopyShape>> _shapes = new();
		private readonly Dictionary<object, CopyUse> _uses = new();
		private static long s_alone;
		private long _alone = Interlocked.Increment(ref s_alone);   // another number: ask all objects again
		private bool _askOpaque, _askCasts;                          // some may have a group
		private long _castsAt;                                       // _alone while the casters were gathered
		private readonly List<CopyGroup> _copyGroups = new(), _castGroups = new();
		private readonly List<CopyGroup?> _copyOf = new();
		private int _copyIds;
		private bool _floatCopies, _castCopies;
		private int _castSerial;
		private float[] _copyData = Array.Empty<float>(), _copyKeys = Array.Empty<float>();
		private int[] _copyOrder = Array.Empty<int>();
		private readonly uint[] _copyVbos = new uint[6];
		private int _copyAt; private long _copyBytes;
		private uint _copyVbo, _vaoCopies, _vaoCopyMesh, _vaoCopyPos;

		private sealed class CopyProgram { internal uint Id; internal WLoc Loc; internal bool Failed, Asked; internal int Texs = -1; internal string Vs = "", Fs = ""; }
		private readonly CopyProgram?[] _copyPrograms = new CopyProgram?[24];
		private CopyProgram? _worldCopies;    // bound in place of the plain world program
		private LookDepth? _copyDepth, _copyCut;
		private bool _copyDepthAsked, _copyDepthFailed;

		// hooks and SetInstanceProps have their own ways to draw
		private static bool CopiesOn(Lua3DScene s) =>
			!NoCopies && s._hooks.Count == 0 && !s._instanceProps && !s._roomShader && !s._deferUploads && !s._streamImages;

		// ── groups ──
		private bool Joins(SceneObject o) => MayCopy(o) && LightOf(o, false) != null;
		private static bool MayCopy(SceneObject o) =>
			o.Kind is 0 or 1 or 2 && o.N > 0 && o.Pass == 0 && o.A == 255 && o.Tag == 0 && o.StyleAnchor < 0 && !o.AfterOpaque && !o.Overlay && !o.ScreenTex && !o.HasNormal
			&& o.SplatSprite < 0 && o.DepthBias == 0 && o.UvDu == 0 && o.UvDv == 0 && !(o.UvWarp > 0) && o.PartLooks == null && o.Params == null
			&& o.TerrainColumns == 0 && o.TerrainData == null && o.Ground == null && o.ReloadGeometry == null && o.Mesh?.Skin == null;

		// null: draw it alone. level: mesh in place of the object's own
		private CopyGroup? GroupOf(SceneObject o, ref CopySlot? slot, SceneMesh? level = null) {
			if (level == null && Alone(o)) return null;
			if (slot != null && slot.Serial == _passSerial && slot.Owner == _copyOwner) return slot.Now;
			if (!MayCopy(o) || LightOf(o, level != null) is not { } light) return null;
			var files = level == null ? o.FileLooks : null;
			var look = level?.Card?.material ?? o.Look;
			// flat colour and tint share one place
			if ((look != null || files != null || o.BakeLooks != null) && (o.FlatR >= 0 || o.Kind == 1) && (o.TintR != 1 || o.TintG != 1 || o.TintB != 1)) return null;
			if (slot == null || slot.Owner != _copyOwner) slot = new CopySlot { Owner = _copyOwner };
			object? shape = level?.Geometry ?? o.Mesh;
			if (shape == null && (!_floatCopies || (shape = ShapeOf(o, slot)) == null)) return null;
			if (level == null && Few(slot, shape)) { o.AloneAt = _alone; o.AloneOf = o.GeomVersion; return null; }
			bool mesh = shape is MeshGeometry, own = mesh && level == null;
			var textures = level != null ? level.Textures : own ? o.MeshTex : null;
			var baked = look == null ? o.BakeLooks : null;
			if (_arrays.Count > 0 && mesh && look == null && files == null && baked == null && light == CopyLight.Scene) textures = LayeredTextures(textures, out slot.Layer);
			var key = new CopyKey(shape, own ? o.MeshParts : null, textures, look, files,
				own && o.MeshMirror, own && o.MeshShade, mesh && Mirrors(o.Transform), o.Lit, o.PostMask, o.Layers,
				light, light == CopyLight.Page && !mesh ? o.Baked!.Uv2 : null, baked);
			var g = slot.Group;
			if (g == null || g.Dead || !slot.Key.Equals(key)) {
				if (!_groups.TryGetValue(key, out g)) _groups[key] = g = NewGroup(key);
				slot.Key = key; slot.Group = g;
			}
			if (g.Serial != _passSerial) BeginGroup(g);
			slot.Serial = _passSerial;
			if (++g.Count >= COPIES) Activate(g);
			return slot.Now = g.Ok ? g : null;
		}
		// true: too few objects have the shape for a group
		private bool Few(CopySlot slot, object shape) {
			if (slot.Of != shape) {
				if (slot.Use != null) slot.Use.Count--;
				slot.Of = shape; slot.Use = UseOf(shape);
				if (++slot.Use.Count == COPIES && !slot.Use.Joined) AskAgain();
			}
			return slot.Use!.Count < COPIES && !slot.Use.Joined;
		}
		private CopyUse UseOf(object shape) {
			if (!_uses.TryGetValue(shape, out var use)) _uses[shape] = use = new();
			return use;
		}
		private bool Alone(SceneObject o) => o.AloneAt == _alone && o.AloneOf == o.GeomVersion;
		private bool MayJoin(SceneObject o) => o.Lods != null || !Alone(o);   // levels have groups of their own
		private void AskAgain() => _alone = Interlocked.Increment(ref s_alone);
		private void Activate(CopyGroup g) {
			if (g.Active) return;
			g.Active = true;
			var use = UseOf(g.Key.Shape);
			if (use.Joined) return;
			use.Joined = true;
			if (use.Count < COPIES) AskAgain();
		}
		private CopyGroup NewGroup(CopyKey key) {
			var g = new CopyGroup { Key = key, Id = ++_copyIds, Look = key.Look != null || key.FileLooks != null || key.BakeLooks != null };
			var o = g.Stand;
			if (key.Shape is MeshGeometry m) { o.SetMesh(m, key.Textures, key.Parts, key.Mirror, key.Shade); g.MeshVersion = m.Version; }
			else {
				var shape = (CopyShape)key.Shape;
				o.Kind = shape.Kind; o.N = shape.N; o.Data = shape.Data; o.VN = shape.Vn; o.VnOn = shape.Vn != null; o.GeomVersion = 1;
				for (int i = 0; i < o.N; i++) o.GrowBounds(i * PrimLayout.Stride(o.Kind), PrimLayout.Corners(o.Kind), PrimLayout.CornerStep(o.Kind));
			}
			o.Look = key.Look; o.FileLooks = key.FileLooks; o.Lit = key.Lit; o.PostMask = key.PostMask; o.Layers = key.Layers;
			TakeLight(g);
			return g;
		}
		private void BeginGroup(CopyGroup g) {
			g.Serial = _passSerial; g.LastFrame = _frame; g.Count = g.N = 0;
			var o = g.Stand;
			if (g.Key.Shape is MeshGeometry m && m.Version != g.MeshVersion) { g.MeshVersion = m.Version; o.MeshChanged(); TakeLight(g); }
			g.Ok = o.N > 0 && !(g.Look && (o.LookBlends || o.Look == null && Unfit(o) || o.Look?.Snippets is { } code && NamesModel(code)));
		}
		// snippets that read the matrix or colour of one object
		private static bool NamesModel(MaterialCode code) => Array.Exists(code.Slots, c =>
			c.Contains("uModel", StringComparison.Ordinal) || c.Contains("uNormalMat", StringComparison.Ordinal) || c.Contains("uObj", StringComparison.Ordinal) || c.Contains("gl_InstanceID", StringComparison.Ordinal));

		// the shape equal to the object's own primitives, null while they keep changing
		private CopyShape? ShapeOf(SceneObject o, CopySlot slot) {
			if (slot.ShapeVersion == o.GeomVersion && slot.Shape?.Dead != true) return slot.Shape;
			if (slot.SeenVersion != o.GeomVersion) {
				bool first = slot.SeenAt < 0;
				slot.SeenVersion = o.GeomVersion; slot.SeenAt = _frame;
				if (!first) return null;
			} else if (slot.ShapeVersion != int.MinValue && _frame - slot.SeenAt < SHAPE_REST) return null;
			slot.ShapeVersion = o.GeomVersion; slot.Shape = null;
			if (o.N > SHAPE_MOST) return null;
			var data = o.Data.AsSpan(0, o.N * PrimLayout.Stride(o.Kind));
			var vn = o.VnOn && o.VN != null ? o.VN.AsSpan(0, o.N * 12) : default;
			ulong h = Mix(Mix(14695981039346656037UL, (uint)o.Kind), (uint)o.N);
			foreach (double v in data) h = Mix(h, (ulong)BitConverter.DoubleToInt64Bits(v));
			foreach (double v in vn) h = Mix(h, (ulong)BitConverter.DoubleToInt64Bits(v));
			if (!_shapes.TryGetValue(h, out var same)) _shapes[h] = same = new();
			foreach (var known in same)
				if (known.Kind == o.Kind && known.N == o.N && data.SequenceEqual(known.Data) && (known.Vn == null ? vn.Length == 0 : vn.SequenceEqual(known.Vn))) return slot.Shape = known;
			same.Add(slot.Shape = new CopyShape { Kind = o.Kind, N = o.N, Data = data.ToArray(), Vn = vn.Length > 0 ? vn.ToArray() : null });
			return slot.Shape;
		}

		// ── picture ──
		private void Put(CopyGroup g, SceneObject o, float fade) {
			if (g.N == 0) _copyGroups.Add(g);
			if (g.N == g.Items.Length) { int n = Math.Max(COPIES, g.N * 2); Array.Resize(ref g.Items, n); Array.Resize(ref g.Marks, n); }
			g.Items[g.N] = o; g.Marks[g.N++] = ((float)o.Dist, fade);
		}
		// moves the copies out of the lists of single objects
		private void TakeCopies(Lua3DScene s) {
			if (!CopiesOn(s)) return;
			if (_askOpaque) TakeFrom(_opaque);
			TakeFrom(_lookObjs);
		}
		private static bool ManyFloats(List<SceneObject> objects) {
			int n = 0;
			foreach (var o in objects) if (o.Mesh == null && ++n >= COPIES) return true;
			return false;
		}
		private void TakeFrom(List<SceneObject> from) {
			if (from.Count < COPIES) return;
			_floatCopies = ManyFloats(from);
			bool any; long asked;
			do {   // again when a shape has got enough objects
				asked = _alone; any = false; _copyOf.Clear();
				foreach (var o in from) { var g = GroupOf(o, ref o.Copy); any |= g != null; _copyOf.Add(g); }
			} while (asked != _alone);
			if (!any) return;
			int kept = 0;
			for (int i = 0; i < from.Count; i++) {
				var o = from[i];
				if (_copyOf[i] is not { Active: true } g) { from[kept++] = o; continue; }
				Put(g, o, 0);
				if (!o.Copy!.Own || g.CastSolo) continue;
				o.Copy.Own = false;
				if (_cache.Remove(o, out var c)) FreeBuffers(c);
			}
			from.RemoveRange(kept, from.Count - kept);
		}
		// an object with levels. True: drawn here or hidden, false: draw its own mesh
		private bool TakeLod(Lua3DScene s, SceneObject o) {
			var l = o.Lods!;
			double share = l.Share(s, o);
			if (CopiesOn(s)) {
				LodSet.Choose(l.Sizes, share, out int a, out float fade, out int b);
				l.Wait(ref a, ref fade, ref b);
				if (a < 0) return true;
				var near = GroupOf(o, ref l.Slots[a], l.Meshes[a]);
				var far = b < 0 ? null : GroupOf(o, ref l.Slots[b], l.Meshes[b]);
				if (near != null && (b < 0 || far != null)) {
					Activate(near); Put(near, o, fade);
					if (far != null) { Activate(far); Put(far, o, -fade); }
					return true;
				}
			}
			int level = l.At(share);
			if (!s._rttPass) s.ShowLod(o, level);
			return level < 0;
		}

		// 32 floats per copy, see instance.glsl
		private float[] CopyRoom(int copies) {
			if (_copyData.Length < copies * COPY_FLOATS) _copyData = new float[Math.Max(copies * COPY_FLOATS, _copyData.Length * 2)];
			return _copyData;
		}
		private static void WriteRows(Span<float> d, double[]? t) {
			if (t == null) { d[..12].Clear(); d[0] = d[5] = d[10] = 1; return; }
			for (int i = 0; i < 12; i++) d[i] = (float)t[i];
		}
		private static float LinearOf(double c) => c == 1 ? 1 : c == 0 ? 0 : (float)ToLinear(c);
		private void WriteCopy(Span<float> d, SceneObject o, bool linear, float fade) {
			WriteRows(d, o.Transform);
			var n = o.Transform == null ? _ident3 : NormalMatrix(o.Transform, _nmtx);
			d[12] = n[0]; d[13] = n[1]; d[14] = n[2];
			d[16] = n[3]; d[17] = n[4]; d[18] = n[5];
			d[20] = n[6]; d[21] = n[7]; d[22] = n[8];
			bool flat = o.FlatR >= 0 || o.Kind == 1;
			double r = o.TintR, g = o.TintG, b = o.TintB;
			if (o.FlatR >= 0) { r = o.FlatR; g = o.FlatG; b = o.FlatB; }
			else if (flat) { r = o.R / 255.0; g = o.G / 255.0; b = o.B / 255.0; }
			if (linear) { d[15] = LinearOf(r); d[19] = LinearOf(g); d[23] = LinearOf(b); d[24] = LinearOf(o.EmR); d[25] = LinearOf(o.EmG); d[26] = LinearOf(o.EmB); }
			else { d[15] = (float)r; d[19] = (float)g; d[23] = (float)b; d[24] = (float)o.EmR; d[25] = (float)o.EmG; d[26] = (float)o.EmB; }
			double turn = o.ShadeYaw * Math.PI / 180.0 % (2 * Math.PI);
			d[27] = (float)(turn < 0 ? turn + 2 * Math.PI : turn) + (flat ? 64 : 0);
			d[28] = o.Id; d[29] = 0; d[30] = fade; d[31] = 0;   // number, joints, fade
		}
		// all groups of the pass in one buffer, each near first
		private void SendGroups() {
			if (_groupsOf == _passSerial) return;
			_groupsOf = _passSerial;
			bool was = Screens(Screen.Motion) && !_scene!._rttPass;
			int total = 0;
			foreach (var g in _copyGroups) total += g.N;
			var data = CopyRoom(total);
			int at = 0;
			foreach (var g in _copyGroups) {
				if (_copyKeys.Length < g.N) _copyKeys = new float[g.N * 2];
				g.First = at; g.Whole = g.N;
				for (int i = 0; i < g.N; i++) { bool fades = g.Marks[i].Fade != 0; if (fades) g.Whole--; _copyKeys[i] = fades ? float.MaxValue : g.Marks[i].Dist; }
				if (_copyOrder.Length < g.N) _copyOrder = new int[g.N * 2];
				for (int i = 0; i < g.N; i++) _copyOrder[i] = i;
				Array.Sort(_copyKeys, _copyOrder, 0, g.N);
				g.OneTurn = true;
				double turn = g.Items[0].ShadeYaw;
				for (int i = 0; i < g.N; i++) {
					var o = g.Items[_copyOrder[i]];
					if (o.ShadeYaw != turn) g.OneTurn = false;
					if (was) WriteWas(at, total, WasModel(o));
					WriteCopy(data.AsSpan(at++ * COPY_FLOATS, COPY_FLOATS), o, g.Look, g.Marks[_copyOrder[i]].Fade);
					if (g.Layered) data[(at - 1) * COPY_FLOATS + 29] = LayerOf(g, o);
					if (g.Key.Light != CopyLight.Scene) WriteLight(data.AsSpan((at - 1) * COPY_FLOATS, COPY_FLOATS), o, g);
				}
				Pose(g.Stand, g.Items[0]);
				g.Stand.TintR = g.Stand.TintG = g.Stand.TintB = 1; g.Stand.EmR = g.Stand.EmG = g.Stand.EmB = 0; g.Stand.FlatR = -1;
			}
			_copyVbo = SendCopies(data, total);
			if (was) SendWasRows(total);
		}
		private uint SendCopies(float[] data, int copies) {
			_copyAt = (_copyAt + 1) % _copyVbos.Length;
			ref uint vbo = ref _copyVbos[_copyAt];
			if (vbo == 0) vbo = Gl.GenBuffer();
			Gl.BindBuffer(BufferTargetARB.ArrayBuffer, vbo);
			UploadBuffer<float>(BufferTargetARB.ArrayBuffer, data.AsSpan(0, copies * COPY_FLOATS), BufferUsageARB.StreamDraw);
			_copyBytes = Math.Max(_copyBytes, (long)copies * COPY_BYTES);
			return vbo;
		}
		// ── last frame, attributes 5 to 7 ──
		private int _groupsOf = -1;
		private float[] _wasRows = Array.Empty<float>();
		private uint _wasVbo, _vaoWas, _vaoWasMesh;
		private void WriteWas(int at, int total, float[] m) {
			if (_wasRows.Length < total * 12) _wasRows = new float[total * 24];
			for (int row = 0; row < 3; row++) for (int i = 0; i < 4; i++) _wasRows[at * 12 + row * 4 + i] = m[i * 4 + row];
		}
		private void SendWasRows(int total) {
			if (_wasVbo == 0) _wasVbo = Gl.GenBuffer();
			Gl.BindBuffer(BufferTargetARB.ArrayBuffer, _wasVbo);
			UploadBuffer<float>(BufferTargetARB.ArrayBuffer, _wasRows.AsSpan(0, total * 12), BufferUsageARB.StreamDraw);
		}
		private void WasLayout(uint vao) {
			Gl.BindVertexArray(vao);
			for (uint i = 0; i < 3; i++) {
				Gl.EnableVertexAttribArray(5 + i);
				if (_splitFormat) { Gl.VertexAttribFormat(5 + i, 4, VertexAttribType.Float, false, i * 16); Gl.VertexAttribBinding(5 + i, 3); }
				else Gl.VertexAttribDivisor(5 + i, 1);
			}
			if (_splitFormat) Gl.VertexBindingDivisor(3, 1);
			Gl.BindVertexArray(0);
			_boundVao = 0;
		}
		private unsafe void BindWas(int first) {
			nint at = (nint)first * 48;
			if (_splitFormat) { Gl.BindVertexBuffer(3, _wasVbo, at, 48); return; }
			Gl.BindBuffer(BufferTargetARB.ArrayBuffer, _wasVbo);
			for (uint i = 0; i < 3; i++) Gl.VertexAttribPointer(5 + i, 4, VertexAttribPointerType.Float, false, 48, (void*)(at + (nint)i * 16));
		}
		private static void Pose(SceneObject stand, SceneObject o) {
			stand.Transform = o.Transform; stand.ShadeYaw = o.ShadeYaw;
			stand.TintR = o.TintR; stand.TintG = o.TintG; stand.TintB = o.TintB;
			stand.EmR = o.EmR; stand.EmG = o.EmG; stand.EmB = o.EmB;
			stand.FlatR = o.FlatR; stand.FlatG = o.FlatG; stand.FlatB = o.FlatB;
			stand.R = o.R; stand.G = o.G; stand.B = o.B;
		}

		// attributes 8 to 15
		private void CopyLayout(uint vao) {
			Gl.BindVertexArray(vao);
			for (uint i = 0; i < 8; i++) {
				Gl.EnableVertexAttribArray(8 + i);
				if (_splitFormat) { Gl.VertexAttribFormat(8 + i, 4, VertexAttribType.Float, false, i * 16); Gl.VertexAttribBinding(8 + i, 2); }
				else Gl.VertexAttribDivisor(8 + i, 1);
			}
			if (_splitFormat) Gl.VertexBindingDivisor(2, 1);
			Gl.BindVertexArray(0);
			_boundVao = 0;
		}
		private unsafe void BindCopies(ObjCache c, uint vbo, int first, bool depth) {
			if (_vaoCopies == 0) {
				CopyLayout(_vaoCopies = MakeVao(MeshFormat, 0));
				CopyLayout(_vaoCopyMesh = MakePackedVao(true));
				CopyLayout(_vaoCopyPos = MakePackedVao(false));
			}
			bool was = _prepass && Screens(Screen.Motion);
			if (was && _vaoWas == 0) {
				CopyLayout(_vaoWas = MakeVao(MeshFormat, 0)); WasLayout(_vaoWas);
				CopyLayout(_vaoWasMesh = MakePackedVao(true)); WasLayout(_vaoWasMesh);
			}
			if (c.Mesh != null) BindMesh(c.Mesh, depth, depth ? _vaoCopyPos : was ? _vaoWasMesh : _vaoCopyMesh);
			else { UseVao(was ? _vaoWas : _vaoCopies); BindVertices(MeshFormat, c.Vbo, 0, STRIDE); }
			if (was) BindWas(first);
			PointCopies(vbo, first);
		}
		private unsafe void PointCopies(uint vbo, int first) {
			nint at = (nint)first * COPY_BYTES;
			if (_splitFormat) { Gl.BindVertexBuffer(2, vbo, at, COPY_BYTES); return; }
			Gl.BindBuffer(BufferTargetARB.ArrayBuffer, vbo);
			for (uint i = 0; i < 8; i++) Gl.VertexAttribPointer(8 + i, 4, VertexAttribPointerType.Float, false, COPY_BYTES, (void*)(at + (nint)i * 16));
		}
		private unsafe void CopyTriangles(ref DrawCount category, ObjCache c, int start, int count, int copies) {
			CountDraw(ref category, count * copies);
			_counts.Copies += copies; _counts.CopyDraws++;
			if (c.Mesh is { IndexBytes: > 0 } m)
				Gl.DrawElementsInstanced(PrimitiveType.Triangles, (uint)count, m.IndexSize == 2 ? DrawElementsType.UnsignedShort : DrawElementsType.UnsignedInt, (void*)((nint)start * m.IndexSize), (uint)copies);
			else Gl.DrawArraysInstanced(PrimitiveType.Triangles, start, (uint)count, (uint)copies);
		}

		// ── programs ──
		private static string WithCopies(string vertex, bool fade = false, bool light = false) => vertex.Replace("#version 300 es", "#version 300 es\n#define INSTANCED" + (fade ? "\n#define FADE" : "") + (light ? "\n#define COPY_LIGHT" : ""));
		private string CopyFragment(bool ext, bool shadow, bool fade, bool light = false) =>
			Colored(Screened("#version 300 es\n#define INSTANCED\n" + (fade ? "#define FADE\n" : "") + (light ? "#define COPY_LIGHT\n" : "") + ShadeDefines(shadow) + (ext ? "#define EXT\n" : "") + FS));
		// true: still being built. The first frames wait for it
		private bool Waits(Dictionary<string, Build> builds, string vs, string fs, ref bool asked) {
			if (!GraphicsInfo.ParallelCompile || _frame <= 2) return false;
			string key = SourceKey(vs, fs);
			if (builds == s_builds && IsBuilt(key)) return false;
			if (!builds.TryGetValue(key, out var build)) {
				if (asked) return false;   // failed, built again for the error text
				builds[key] = build = new(vs, fs);
			}
			if (build.Ready) return false;
			build.Start(); asked = true;
			return true;
		}
		// kind: 0 plain, 1 with a texture array, 2 with baked light
		private CopyProgram? WorldCopies(bool fade, int kind) {
			ref var p = ref _copyPrograms[(_worldExt ? 1 : 0) | (_worldShadow ? 2 : 0) | (fade ? 4 : 0) | kind << 3];
			p ??= new CopyProgram { Vs = WithCopies(Ascii(VS), fade, kind == 2), Fs = CopyFragment(_worldExt, _worldShadow, fade, kind == 2) };
			if (kind == 1) return LayeredCopies(p);
			if (p.Id != 0) return p;
			if (p.Failed || Waits(SharedBuilds, p.Vs, p.Fs, ref p.Asked)) return null;
			try { p.Id = CachedProg(p.Vs, p.Fs); p.Loc = QueryWLoc(p.Id); return p; }
			catch (Exception e) {
				p.Failed = true; LastShaderError = "copies: " + e.Message;
				System.Diagnostics.Trace.TraceError("The world program of copies failed, drawing them one by one: " + e);
				return null;
			}
		}
		// true: draw the copies one by one for now. Plants have no single copies: only while nothing can stand in
		private bool LookWaits(Material m, MatKey key) {
			if (_lookPrograms.TryGetValue(key, out var p) && p.Id != 0) return false;
			var code = m.Snippets;
			if (p == null && _lookPrograms.Count >= LOOK_CAP) return _plants == null;
			p ??= LookEntry(key, code);
			if (p.Failed) return _plants == null;
			return code is not { Error: not "" } && Waits(code != null ? _builds : SharedBuilds, p.Vs, p.Fs, ref p.Asked)
				&& (_plants == null || (code == null || LastLook(m, key, code) == null) && StandIn(key with { Code = 0 }, false) == null);
		}

		// ── drawing ──
		private CopyGroup? _copies;    // the group DrawLookBatches draws
		private bool _copyFade, _copyLate;

		private static (int First, int Count) Range(CopyGroup g, bool fade) => fade ? (g.First + g.Whole, g.N - g.Whole) : (g.First, g.Whole);
		private static int KindOf(CopyGroup g) => g.Layered ? 1 : g.Key.Light != CopyLight.Scene ? 2 : 0;
		private void DrawCopies(Lua3DScene s, int litScene, bool opaquePost) {
			if (_copyGroups.Count == 0) return;
			SendGroups();
			if (_prepass) { PreCopies(s, opaquePost); return; }
			bool bound = false;
			int late = 0;
			for (int step = 0; step < 6; step++) {
				bool fade = (step & 1) != 0; int kind = step >> 1;
				bool Now(CopyGroup g) => !g.Look && KindOf(g) == kind;
				if (!_copyGroups.Exists(g => Now(g) && Range(g, fade).Count > 0)) continue;
				if (WorldCopies(fade, kind) is not { } p) { late |= 1 << step; continue; }
				_worldCopies = p; bound = true;
				try {
					BindWorldProgram(_worldShadow); if (kind == 1) Uniform1(p.Texs, UNIT_ARRAY); SetFrameUniforms(s);
					foreach (var g in _copyGroups) if (Now(g)) DrawGroup(s, g, litScene, opaquePost, fade);
				} finally { _worldCopies = null; }
			}
			if (bound) {
				if (_arrays.Count > 0) UnbindArray();
				BindWorldProgram(_worldShadow); UseVao(_vao);
				if (GraphicsInfo.Backend == "gl") DrawNothing();
			}
			if (late == 0) return;
			foreach (var g in _copyGroups) {
				if (g.Look || g.Layered) continue;
				for (int i = 0; i < g.N; i++) if ((late & (g.Marks[i].Fade != 0 ? 2 : 1) << 2 * KindOf(g)) != 0 && Stands(g, i)) DrawObj(s, g.Stand, litScene, mark: opaquePost);
			}
		}
		// the group's stand takes the place of copy i; false for the smaller part of a fade
		private static bool Stands(CopyGroup g, int i) {
			float fade = g.Marks[i].Fade;
			if (fade > 0 && fade < 0.5f || fade < 0 && fade <= -0.5f) return false;
			Pose(g.Stand, g.Items[i]);
			if (g.Stand.Baked is { } spot) spot.Place = g.Items[i].Baked!.Place;
			return true;
		}
		private void DrawGroup(Lua3DScene s, CopyGroup g, int litScene, bool opaquePost, bool fade) {
			var (first, copies) = Range(g, fade);
			if (copies == 0) return;
			var o = g.Stand; var c = EnsureObj(o);
			if (c.Batches.Count == 0) return;
			var mesh = c.Mesh;
			BindCopies(c, _copyVbo, first, false);
			if (mesh != null) {
				SendMesh(o);
				if (o.MeshShade && !g.OneTurn) Uniform4(_uShadeL, 0f, 0f, 0f, 2f);
			}
			UAlpha((opaquePost ? o.PostMask : 255) / 255.0f); UCutout(1);
			ULit(litScene == 1 && o.Lit ? 1 : 0);
			foreach (var bt in c.Batches) {
				if (mesh != null) { SendPart(o, bt.Part, bt.Pal); Cull(s, o, bt.Cull, bt.Cull && o.Mesh!.Parts[bt.Part].Turned); }
				if (!bt.Plain && IsArray(bt.TexId)) { UNormOn(0); UMode(PICTURES); BindArray(bt.TexId); CopyTriangles(ref _counts.Models, c, bt.Start, bt.Count, copies); continue; }
				if (!bt.Plain) {
					Gl.ActiveTexture(TextureUnit.Texture0);
					uint gt = bt.Pal ? PaletteTex() : TexFor(s, bt.TexId);
					if (gt == 0) continue;
					BindNormalFor(s, bt.TexId); Gl.ActiveTexture(TextureUnit.Texture0); BindTexture(gt);
				}
				UMode(bt.Mode);
				CopyTriangles(ref _counts.Models, c, bt.Start, bt.Count, copies);
			}
			if (mesh != null) { Cull(s, o, false); Uniform4(_uUnpack, 0f, 0f, 0f, 0f); }
		}
		private void DrawCopyLooks(Lua3DScene s, int litScene, bool opaquePost) {
			if (!_copyGroups.Exists(g => g.Look)) return;
			BeginLooks(s);
			foreach (var g in _copyGroups) {
				if (!g.Look) continue;
				for (int step = 0; step < 2; step++) {
					bool fade = step == 1;
					if (Range(g, fade).Count == 0) continue;
					_copies = g; _copyFade = fade; _copyLate = false;
					try { DrawLookBatches(s, g.Stand, litScene, LookPart.Opaque, 0, int.MaxValue, opaquePost, 0); }
					finally { _copies = null; }
					if (!_copyLate || _prepass) continue;
					for (int i = 0; i < g.N; i++)
						if (g.Marks[i].Fade != 0 == fade && Stands(g, i)) DrawLookBatches(s, g.Stand, litScene, LookPart.Opaque, 0, int.MaxValue, opaquePost, 0);
					Pose(g.Stand, g.Items[0]);
					g.Stand.TintR = g.Stand.TintG = g.Stand.TintB = 1; g.Stand.EmR = g.Stand.EmG = g.Stand.EmB = 0; g.Stand.FlatR = -1;
				}
			}
			EndLooks();
		}

		// ── sun shadow ──
		private bool CopyDepthReady() {
			if (_copyDepthFailed) return false;
			if (_copyCut != null) return true;
			string solid = WithCopies(VSD), cut = WithCopies(LookDepthVertex), holes = Ascii(ShaderSources.Full("depth_mat.frag"));
			bool asked = _copyDepthAsked, again = asked;
			bool waits = Waits(SharedBuilds, solid, FSD, ref asked) | Waits(SharedBuilds, cut, holes, ref again);
			_copyDepthAsked |= asked | again;
			if (waits) return false;
			try {
				var a = new LookDepth { Id = CachedProg(solid, FSD) }; LocateDepth(a);
				var b = new LookDepth { Id = CachedProg(cut, holes) }; LocateDepth(b);
				_copyDepth = a; _copyCut = b;
				return true;
			} catch (Exception e) {
				_copyDepthFailed = true; LastShaderError = "shadows of copies: " + e.Message;
				System.Diagnostics.Trace.TraceError("The shadow programs of copies failed, drawing them one by one: " + e);
				return false;
			}
		}
		// counts the copies among the casters. False: all are drawn alone
		private bool BeginCasts(Lua3DScene s) {
			_castGroups.Clear(); _castSerial++;
			if (_bent || !CopiesOn(s) || !_askCasts && _castsAt == _alone || _casters.Count < COPIES && !_casters.Exists(o => o.Lods != null)) return false;
			_floatCopies = ManyFloats(_casters);
			bool any; long asked;
			do {
				asked = _alone; any = false;
				foreach (var o in _casters) any |= o.Lods != null || GroupOf(o, ref o.Copy) != null;
			} while (asked != _alone);
			return any;
		}
		private void BeginCast(Lua3DScene s, CopyGroup g) {
			g.CastSerial = _castSerial;
			g.Fixed.Clear(); g.Moving.Clear();
			g.Rect = new SRect { X0 = SHADOW_SIZE, Y0 = SHADOW_SIZE };
			var c = EnsureObj(g.Stand);
			ulong h = Mix(Mix(Mix(14695981039346656037UL, (uint)g.Id), (uint)c.Serial), (uint)g.MeshVersion);
			g.CastHash = LookHash(s, g.Stand, c, h);
			g.CastSolo = c.Batches.Exists(bt => MovedDepth(LookOf(g.Stand, bt), out _) != null);
			_castGroups.Add(g);
		}
		// true: the object casts with its group
		private bool CastCopy(Lua3DScene s, SceneObject o) {
			CopyGroup? g;
			if (o.Lods is { } l) {
				int level = l.Solid(l.At(l.Share(s, o)));   // an impostor casts as the mesh in front of it
				if (level < 0) return true;
				g = GroupOf(o, ref l.Slots[level], l.Meshes[level]);
				if (g != null) Activate(g);
				if (o.Copy == null || o.Copy.Owner != _copyOwner) o.Copy = new CopySlot { Owner = _copyOwner };
			} else g = GroupOf(o, ref o.Copy);
			if (g is not { Active: true }) return false;
			if (g.CastSerial != _castSerial) BeginCast(s, g);
			if (g.CastSolo || !CopyDepthReady()) { o.Copy!.Own = true; return false; }
			var slot = o.Copy!;
			ulong h = Mix(14695981039346656037UL, (uint)g.Id);
			if (o.Transform is { } t) for (int i = 0; i < 12; i++) h = Mix(h, (ulong)BitConverter.DoubleToInt64Bits(t[i]));
			if (!slot.CastSeen) { slot.CastSeen = true; slot.CastSig = h; }
			else if (h != slot.CastSig) { slot.CastSig = h; slot.CastAt = _frame; }
			if (_frame - slot.CastAt >= SHADOW_SETTLE) {
				if (g.Fixed.Count == 0) _sigStatic = Mix(_sigStatic, g.CastHash);
				g.Fixed.Add(o); _sigStatic = Mix(_sigStatic, h);
				return true;
			}
			if (g.Moving.Count == 0) _sigDyn = Mix(_sigDyn, g.CastHash);
			g.Moving.Add(o); _sigDyn = Mix(_sigDyn, h);
			g.Stand.Transform = o.Transform;
			if (ObjTexels(_lightVP, g.Stand, out var r)) g.Rect = Union(g.Rect, r);
			return true;
		}
		private void EndCasts() {
			foreach (var g in _castGroups) if (g.Rect.X0 < g.Rect.X1 && g.Rect.Y0 < g.Rect.Y1) _dynRects.Add(g.Rect);
		}
		// into the bound shadow target
		private void DepthCopies(Lua3DScene s, bool statics, bool dynamics) {
			int total = 0;
			foreach (var g in _castGroups) {
				g.CastFirst = total;
				g.CastCount = (statics ? g.Fixed.Count : 0) + (dynamics ? g.Moving.Count : 0);
				total += g.CastCount;
			}
			if (total == 0) return;
			var data = CopyRoom(total);
			int at = 0;
			void Write(List<SceneObject> objects) { foreach (var o in objects) WriteRows(data.AsSpan(at++ * COPY_FLOATS, COPY_FLOATS), o.Transform); }
			foreach (var g in _castGroups) { if (statics) Write(g.Fixed); if (dynamics) Write(g.Moving); }
			uint vbo = SendCopies(data, total);
			if (GraphicsInfo.Backend == "gl") DrawNothing();   // the program before may not have drawn

			LookDepth? now = null;
			void Use(LookDepth d) {
				if (d == now) return;
				now = d;
				UseProgram(d.Id);
				UniformMatrix4(d.LightVP, 1, false, (ReadOnlySpan<float>)_lightVP);
				Uniform1(d.Tex, 0); Uniform1(d.Time, (float)s._shaderTime);
				Uniform4(d.ShadeL, 0f, 0f, 0f, 0f); Uniform4(d.UvUnpack, 0f, 0f, 0f, 0f); Uniform4(d.Uv2Unpack, 0f, 0f, 0f, 0f);
			}
			foreach (var g in _castGroups) {
				if (g.CastCount == 0) continue;
				var o = g.Stand; var c = EnsureObj(o);
				int first = 0, count = 0; bool bound = false;
				void Flush() {
					if (count == 0) return;
					if (!bound) {
						bound = true; Use(_copyDepth!);
						BindCopies(c, vbo, g.CastFirst, true);
						if (c.Mesh != null) SendUnpack(_copyDepth!.Unpack, o); else Uniform4(_copyDepth!.Unpack, 0f, 0f, 0f, 0f);
					}
					CopyTriangles(ref _counts.Shadows, c, first, count, g.CastCount);
					count = 0;
				}
				foreach (var bt in c.Batches) {
					if (CastOf(s, o, bt, out _, out _, out _, out _) != Casts.Solid) continue;
					if (count > 0 && first + count != bt.Start) Flush();
					if (count == 0) first = bt.Start;
					count += bt.Count;
				}
				Flush();
			}
			foreach (var g in _castGroups) {
				if (g.CastCount == 0) continue;
				var o = g.Stand; var c = EnsureObj(o);
				bool bound = false;
				foreach (var bt in c.Batches) {
					if (CastOf(s, o, bt, out var m, out int texture, out float opacity, out float cutoff) != Casts.Cut) continue;
					Gl.ActiveTexture(TextureUnit.Texture0);
					uint tex = m != null ? MapFor(s, texture, out _) : AlphaFor(s, texture);
					if (tex == 0) continue;
					var d = _copyCut!;
					if (!bound) {
						bound = true; Use(d);
						BindCopies(c, vbo, g.CastFirst, false);
						if (c.Mesh != null) SendUnpack(d.Unpack, o); else { Uniform4(d.Unpack, 0f, 0f, 0f, 0f); Uniform4(d.UvUnpack, 0f, 0f, 0f, 0f); Uniform4(d.Uv2Unpack, 0f, 0f, 0f, 0f); }
					}
					if (c.Mesh != null) { ref var p = ref o.Mesh!.Parts[bt.Part]; SendUv(d.UvUnpack, p); Uniform4(d.Uv2Unpack, p.U2o, p.V2o, p.Uv2Step, 0f); }
					var (a, b) = DepthUv(s, o, m);
					Uniform4(d.UvA, a.X, a.Y, a.Z, a.W); Uniform4(d.UvB, b.X, b.Y, b.Z, 0f);
					Uniform2(d.Cut, opacity, cutoff);
					BindTexture(tex);
					CopyTriangles(ref _counts.Shadows, c, bt.Start, bt.Count, g.CastCount);
				}
			}
			UseVao(_vao);
		}

		// ── start-up ──
		private readonly Dictionary<(MeshGeometry?, int, int, Material?), int> _many = new();
		private static (MeshGeometry?, int, int, Material?) ManyKey(SceneObject o) => o.Mesh != null ? (o.Mesh, 0, 0, o.Look) : (null, o.Kind, o.N, o.Look);
		private bool Many(SceneObject o) => o.Lods != null || _many.TryGetValue(ManyKey(o), out int n) && n >= COPIES;
		private MatBits ManyBits(SceneObject o) => _many.Count > 0 && Joins(o) && !o.LookBlends && Many(o) ? MatBits.Instanced : 0;
		// programs of the copies the scene is likely to have
		private void GatherCopies(Lua3DScene s, bool ext, bool shadow) {
			_many.Clear();
			if (s._texArrays && CopiesOn(s)) WantArrays(ext, shadow);
			if (!CopiesOn(s) || s._objects.Count < COPIES && !s._objects.Values.Any(o => o.Lods != null)) return;
			foreach (var o in s._objects.Values)
				if (!o.MergeCandidate && Joins(o)) CollectionsMarshal.GetValueRefOrAddDefault(_many, ManyKey(o), out _)++;
			bool any = false, bare = false, fade = false;
			foreach (var o in s._objects.Values) {
				if (o.MergeCandidate || !Joins(o) || !Many(o)) continue;
				any = true; bare |= !o.HasLook; fade |= !o.HasLook && o.Lods != null;
			}
			if (Screens(Screen.Prepass)) {
				if (bare) { var (vs, fs) = PreSource(s, Shape.Copies, Screens(Screen.Motion), false); Want(vs, fs); }
				if (fade) { var (vs, fs) = PreSource(s, Shape.FadingCopies, Screens(Screen.Motion), false); Want(vs, fs); }
			}
			if (bare) Want(WithCopies(Ascii(VS)), CopyFragment(ext, shadow, false));
			if (fade) Want(WithCopies(Ascii(VS), true), CopyFragment(ext, shadow, true));
			if (bare && ProbesNear(s)) for (int i = fade ? 1 : 0; i >= 0; i--) Want(WithCopies(Ascii(VS), i == 1, true), CopyFragment(ext, shadow, i == 1, true));
			if (any && shadow) { Want(WithCopies(VSD), FSD); Want(WithCopies(LookDepthVertex), Ascii(ShaderSources.Full("depth_mat.frag"))); }
		}

		// ── freeing ──
		private void PruneCopies(Lua3DScene s) {
			if (_uses.Count == 0 && _groups.Count == 0) return;
			List<CopyGroup>? idle = null;
			foreach (var g in _groups.Values) if (_frame - g.LastFrame > COPY_IDLE) (idle ??= new()).Add(g);
			if (idle != null) {
				foreach (var g in idle) { g.Dead = true; _groups.Remove(g.Key); }   // Prune frees the buffer of its stand
				_copyGroups.Clear(); _castGroups.Clear();
			}
			// count again: objects may be gone
			foreach (var use in _uses.Values) { use.Count = 0; use.Joined = false; }
			foreach (var o in s._objects.Values) {
				if (o.Copy is not { Use: { } use } slot || slot.Owner != _copyOwner) continue;
				if (!StaticMerged(o) && (slot.Of is CopyShape ? slot.ShapeVersion == o.GeomVersion && o.Mesh == null : slot.Of == o.Mesh)) { use.Count++; continue; }
				// merged or another shape by now
				slot.Of = null; slot.Use = null; slot.Shape = null; o.AloneAt = 0;
				if (slot.ShapeVersion == o.GeomVersion) slot.ShapeVersion = int.MinValue;
			}
			var used = new HashSet<object>();
			foreach (var g in _groups.Values) { used.Add(g.Key.Shape); if (g.Active) UseOf(g.Key.Shape).Joined = true; }
			foreach (var (shape, use) in _uses) if (use.Count > 0) used.Add(shape); else if (!used.Contains(shape)) _uses.Remove(shape);
			List<ulong>? empty = null;
			foreach (var (hash, same) in _shapes) {
				same.RemoveAll(x => { if (used.Contains(x)) return false; x.Dead = true; return true; });
				if (same.Count == 0) (empty ??= new()).Add(hash);
			}
			if (empty != null) foreach (ulong hash in empty) _shapes.Remove(hash);
		}
		private void ResetCopyPrograms() { Array.Clear(_copyPrograms); Array.Clear(_arrayPrograms); }   // they stay in the shared cache
		// all: also the vertex arrays and programs. The stands' buffers are in _cache
		private void DropCopies(bool all) {
			_groups.Clear(); _shapes.Clear(); _uses.Clear(); _copyGroups.Clear(); _castGroups.Clear(); _copyOf.Clear(); _many.Clear();
			_copyOwner = new(); AskAgain();
			_copyData = _copyKeys = Array.Empty<float>(); _copyOrder = Array.Empty<int>();
			for (int i = 0; i < _copyVbos.Length; i++) { if (_copyVbos[i] != 0) Gl.DeleteBuffer(_copyVbos[i]); _copyVbos[i] = 0; }
			_copyVbo = 0; _copyBytes = 0; _groupsOf = -1;
			if (_wasVbo != 0) { Gl.DeleteBuffer(_wasVbo); _wasVbo = 0; }
			if (!all) return;
			ResetCopyPrograms();
			_copyDepth = _copyCut = null; _copyDepthAsked = _copyDepthFailed = false;
			void Free(ref uint vao) { if (vao != 0) Gl.DeleteVertexArray(vao); vao = 0; }
			Free(ref _vaoCopies); Free(ref _vaoCopyMesh); Free(ref _vaoCopyPos); Free(ref _vaoCopyBake); Free(ref _vaoWas); Free(ref _vaoWasMesh);
		}
	}
}
