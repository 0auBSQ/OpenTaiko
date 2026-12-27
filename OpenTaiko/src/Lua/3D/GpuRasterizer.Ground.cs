using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// terrain of CreateTerrain: blocks of one grid, layers out of arrays
	internal sealed partial class GpuRasterizer {
		private const uint BLOCK_GROUND = 10;
		private const int UNIT_HEIGHTS = 18;   // vertex stage only
		private const int GROUND_FLOATS = 4 * (3 + 5 * Ground.LAYERS);
		private enum GroundMap { Color, Normal, Orm }

		private sealed class GroundCache {
			internal uint Heights, Block;
			internal long HeightBytes;
			internal int HeightRev = -1, WeightRev = -1, Rev = -1, TexRev = -1, Quality = -1;
			internal readonly LayerArray?[] Maps = new LayerArray?[3];
			internal LayerArray? Weights;
			internal readonly ObjCache Obj = new();   // buffers of ObjSetParam
		}
		private readonly Dictionary<Ground, GroundCache> _grounds = new();
		private readonly Dictionary<string, LayerArray> _groundArrays = new();
		private readonly List<SceneObject> _groundsSeen = new(), _groundCasts = new(), _allGrounds = new();
		private readonly List<GroundNode> _nodes = new();
		private readonly float[] _groundData = new float[GROUND_FLOATS];
		private uint _groundVao, _groundGrid, _groundIndex, _groundNodes;
		private const int NODE_INDICES = Ground.NODE * Ground.NODE * 6;

		// ── blocks to draw ──
		private static double GroundRange() => Lua3DSceneFunc.Quality() switch { "low" => Ground.LEAST, "medium" => 6, "ultra" => 12, _ => 8 };
		private static int GroundReads() => Lua3DSceneFunc.Quality() is "low" or "medium" ? 3 : 4;
		private static int GroundTextures() => Lua3DSceneFunc.Quality() switch { "low" => 512, "medium" => 1024, _ => 2048 };

		// steady: moves in steps, for shadow maps that are kept
		private static GroundEye EyeOf(Lua3DScene s, SceneObject o, bool steady) {
			var g = o.Ground!;
			double x = s._camX, y = s._camY, z = s._camZ, stretch = 1;
			if (o.Transform is { } t) { o.ToLocal(x, y, z, out x, out y, out z); stretch = Math.Max(SceneObject.MaxStretch(t), 1e-6); }
			double zoom = s._orthoHeight > 0 ? 1 : Math.Clamp(2 * s._scale / s._h / 1.73, 1, 8);
			double range = Math.Max(GroundRange() * g.Detail * zoom, Ground.LEAST) * Ground.NODE * g.Cell, over = Math.Max(y - g.High, 0);
			if (steady) {
				double step = range / 16;
				x = Math.Round(x / step) * step; z = Math.Round(z / step) * step; over = Math.Floor(over / step) * step;
			}
			return new GroundEye { X = x, Z = z, Over2 = over * over, Range = range, Flat = s._orthoHeight > 0 ? s._orthoHeight * 0.866 / stretch : -1 };
		}
		// a box of the map in the world
		private static void GroundBox(double[]? t, ref double x, ref double y, ref double z, ref double hx, ref double hy, ref double hz) {
			if (t == null) return;
			XfPt(t, x, y, z, out x, out y, out z);
			(hx, hy, hz) = (Math.Abs(t[0]) * hx + Math.Abs(t[1]) * hy + Math.Abs(t[2]) * hz, Math.Abs(t[4]) * hx + Math.Abs(t[5]) * hy + Math.Abs(t[6]) * hz, Math.Abs(t[8]) * hx + Math.Abs(t[9]) * hy + Math.Abs(t[10]) * hz);
		}
		private static void GroundBox(SceneObject o, out double x, out double y, out double z, out double hx, out double hy, out double hz) {
			var g = o.Ground!;
			(x, y, z, hx, hy, hz) = (g.SizeX / 2, (g.Low + g.High) / 2, g.SizeZ / 2, g.SizeX / 2, (g.High - g.Low) / 2, g.SizeZ / 2);
			GroundBox(o.Transform, ref x, ref y, ref z, ref hx, ref hy, ref hz);
		}
		private double[]? _nodeAt;   // transform of the terrain in PickNodes
		private Func<double, double, double, double, double, double, bool>? _nodeSeen, _nodeLit;
		private bool NodeInView(double x, double y, double z, double hx, double hy, double hz) {
			GroundBox(_nodeAt, ref x, ref y, ref z, ref hx, ref hy, ref hz);
			double far = _scene!._renderDist;
			return _view.BoxInView(x, y, z, hx, hy, hz) && !(far > 0 && _view.NearDepth(x, y, z, hx, hy, hz) > far)
				&& (_mirrorWindow is not { } window || window.BoxInView(x, y, z, hx, hy, hz));
		}
		private bool NodeInLight(double x, double y, double z, double hx, double hy, double hz) {
			GroundBox(_nodeAt, ref x, ref y, ref z, ref hx, ref hy, ref hz);
			return BoxInLight(x, y, z, hx, hy, hz);
		}
		private bool PickNodes(SceneObject o, in GroundEye eye, bool light) {
			_nodes.Clear();
			_nodeAt = o.Transform;
			o.Ground!.Select(eye, light ? _nodeLit ??= NodeInLight : _nodeSeen ??= NodeInView, _nodes);
			return _nodes.Count > 0;
		}
		private void SeeGround(SceneObject o) {
			GroundBox(o, out double x, out double y, out double z, out double hx, out double hy, out double hz);
			if (!_view.BoxInView(x, y, z, hx, hy, hz)) return;
			_scene!.GiveGroundLook(o);
			_groundsSeen.Add(o);
			Reach(_view.FarDepth(x, y, z, hx, hy, hz));
		}

		// ── drawing ──
		private void DrawGrounds(Lua3DScene s, int litScene, bool mark) {
			if (_groundsSeen.Count == 0) return;
			BeginLooks(s);
			foreach (var o in _groundsSeen) {
				if (o.Look is not { } m) continue;
				var eye = EyeOf(s, o, false);
				if (!PickNodes(o, eye, false)) continue;
				var c = GroundFor(s, o.Ground!);
				var key = LookKey(m, _screenOn ? _lookFrame | ScreenBits : _lookFrame, MatBits.Ground, false, litScene == 1 && o.Lit);
				var p = _prepass ? PreLookFor(m, key) : LookProgramFor(m, key);
				if (p == null || !p.Key.Has(MatBits.Ground)) continue;
				if (p != _lookProg) { UseLook(p); PassUnits(p); }
				BindLook(s, m, p);
				if (p.Code != null) BindUser(o, c.Obj, m, p.Code);
				_lookProg = p;

				uint tex = 0; bool display = false;
				Gl.ActiveTexture(TextureUnit.Texture0);
				if (m.MapOn(0)) tex = MapFor(s, m.Maps[0].Tex, out display);
				if (tex == 0) { tex = WhiteTex(); display = false; }
				BindTexture(tex);
				for (int i = 0; i < 4; i++) OnUnit(GroundUnits[i], TextureTarget.Texture2DArray, (i < 3 ? c.Maps[i] : c.Weights)?.Tex ?? 0);
				BindHeights(c);
				SendLookObject(s, o, p, false, false, mark && o.A == 255, 0);
				var flat = o.FlatR >= 0 ? Linear(o.FlatR, o.FlatG, o.FlatB) : default;
				Uniform4(p.Flat, flat.X, flat.Y, flat.Z, flat.W);
				Uniform2(p.Disp, display ? 1f : 0f, 0f);
				Uniform4(p.GroundEye, (float)eye.X, (float)eye.Z, (float)eye.Over2, (float)eye.Flat);

				bool cull = !m.DoubleSided;
				if (cull) {
					Gl.Enable(EnableCap.CullFace); Gl.CullFace(TriangleFace.Back);
					Gl.FrontFace(_lookFlip ^ (o.Transform is { } t && Det3(t) < 0) ? FrontFaceDirection.CW : FrontFaceDirection.Ccw);
				}
				if (o.DepthBias != 0f) Bias(o.DepthBias);
				DrawNodes(ref _counts.Terrain);
				if (o.DepthBias != 0f) NoBias();
				if (cull) { Gl.Disable(EnableCap.CullFace); Gl.FrontFace(FrontFaceDirection.Ccw); }
				_counts.LookDraws++;
				_lookMat = null;   // its units are taken
			}
			EndLooks();
		}
		// colour, normal, orm, weights
		private static readonly int[] GroundUnits = { 4, 1, 2, 3 };

		private unsafe void DrawNodes(ref DrawCount category) {
			if (_groundVao == 0) MakeGrid();
			UseVao(_groundVao);
			Gl.BindBuffer(BufferTargetARB.ArrayBuffer, _groundNodes);
			UploadBuffer<GroundNode>(BufferTargetARB.ArrayBuffer, CollectionsMarshal.AsSpan(_nodes), BufferUsageARB.StreamDraw);
			CountDraw(ref category, NODE_INDICES * _nodes.Count);
			_counts.GroundNodes += _nodes.Count;
			Gl.DrawElementsInstanced(PrimitiveType.Triangles, NODE_INDICES, DrawElementsType.UnsignedShort, (void*)0, (uint)_nodes.Count);
		}
		// cut along the same corners as the quads of the physics world
		private unsafe void MakeGrid() {
			const int N = Ground.NODE, ROW = N + 1;
			var corners = new float[ROW * ROW * 2]; var index = new ushort[NODE_INDICES];
			for (int i = 0; i < ROW * ROW; i++) { corners[i * 2] = i % ROW; corners[i * 2 + 1] = i / ROW; }
			int at = 0;
			for (int z = 0; z < N; z++) for (int x = 0; x < N; x++) {
				int a = z * ROW + x, b = a + ROW;
				foreach (int i in stackalloc[] { a, b, b + 1, a, b + 1, a + 1 }) index[at++] = (ushort)i;
			}
			_groundGrid = Gl.GenBuffer(); _groundIndex = Gl.GenBuffer(); _groundNodes = Gl.GenBuffer();
			uint vao = Gl.GenVertexArray();
			Gl.BindVertexArray(vao);
			Gl.BindBuffer(BufferTargetARB.ArrayBuffer, _groundGrid);
			UploadBuffer<float>(BufferTargetARB.ArrayBuffer, corners, BufferUsageARB.StaticDraw);
			Gl.EnableVertexAttribArray(0);
			Gl.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, 2 * sizeof(float), (void*)0);
			Gl.BindBuffer(BufferTargetARB.ArrayBuffer, _groundNodes);
			Gl.EnableVertexAttribArray(8);
			Gl.VertexAttribPointer(8, 4, VertexAttribPointerType.Float, false, 4 * sizeof(float), (void*)0);
			Gl.VertexAttribDivisor(8, 1);
			Gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _groundIndex);
			UploadBuffer<ushort>(BufferTargetARB.ElementArrayBuffer, index, BufferUsageARB.StaticDraw);
			Gl.BindVertexArray(0);
			_boundVao = 0;
			_groundVao = vao;
			NewUpload();
		}
		private void BindHeights(GroundCache c) {
			Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_HEIGHTS); BindTexture(c.Heights);
			Gl.ActiveTexture(TextureUnit.Texture0);
			Gl.BindBufferBase(BufferTargetARB.UniformBuffer, BLOCK_GROUND, c.Block);
		}

		// ── shadows ──
		private uint _groundDepth;
		private int _gdLightVP, _gdModel, _gdEye, _gdHeights;
		private static string GroundDepthVertex => Ascii(ShaderSources.Full("depth_ground.vert"));
		private void WantGround(Lua3DScene s) { if (s.Grounds().Count > 0) Want(GroundDepthVertex, FSD); }
		private bool CastsGround(SceneObject o) => o.Visible && o.CastShadow && o.Lit;
		private ulong GroundHash(Lua3DScene s, SceneObject o) {
			var g = o.Ground!; var eye = EyeOf(s, o, true);
			ulong h = Mix((uint)RuntimeHelpers.GetHashCode(g), (uint)g.HeightRev);
			void Add(double v) => h = Mix(h, (ulong)BitConverter.DoubleToInt64Bits(v));
			Add(g.Cell); Add(g.Low); Add(g.High); Add(eye.X); Add(eye.Z); Add(eye.Over2); Add(eye.Flat); Add(eye.Range);
			if (o.Transform != null) foreach (double v in o.Transform) Add(v);
			return h;
		}
		// box: null = the map of _lightVP
		private void GatherGroundCasts(Lua3DScene s, Func<double, double, double, double, double, double, bool>? box = null) {
			_groundCasts.Clear();
			foreach (var o in s.Grounds()) {
				if (!CastsGround(o)) continue;
				GroundBox(o, out double x, out double y, out double z, out double hx, out double hy, out double hz);
				if (!(box ?? (_inLight ??= BoxInLight))(x, y, z, hx, hy, hz)) continue;
				_groundCasts.Add(o); _sigStatic = Mix(_sigStatic, GroundHash(s, o));
			}
		}
		private ulong SelectGrounds(Lua3DScene s) {
			_groundCasts.Clear();
			ulong sum = 0;
			foreach (var o in _allGrounds) {
				GroundBox(o, out double x, out double y, out double z, out double hx, out double hy, out double hz);
				if (!BoxInLight(x, y, z, hx, hy, hz)) continue;
				_groundCasts.Add(o); sum += Mix(GroundHash(s, o), 5);
			}
			return sum;
		}
		private void DepthGrounds(Lua3DScene s) {
			if (_groundCasts.Count == 0 || !EnsureGroundDepth()) return;
			bool bound = false;
			foreach (var o in _groundCasts) {
				var eye = EyeOf(s, o, true);
				if (!PickNodes(o, eye, true)) continue;
				var c = GroundFor(s, o.Ground!);
				if (!bound) {
					bound = true;
					if (GraphicsInfo.Backend == "gl") DrawNothing();   // the program before may not have drawn
					UseProgram(_groundDepth);
					Gl.UniformBlockBinding(_groundDepth, Gl.GetUniformBlockIndex(_groundDepth, "Ground"), BLOCK_GROUND);
					Uniform1(_gdHeights, UNIT_HEIGHTS);
					UniformMatrix4(_gdLightVP, 1, false, (ReadOnlySpan<float>)_lightVP);
				}
				BindHeights(c);
				UniformMatrix4(_gdModel, 1, false, (ReadOnlySpan<float>)ModelMatrix(o.Transform));
				Uniform4(_gdEye, (float)eye.X, (float)eye.Z, (float)eye.Over2, (float)eye.Flat);
				_counts.ShadowTerrain.Add(NODE_INDICES * _nodes.Count);
				DrawNodes(ref _counts.Shadows);
			}
			if (bound) UseVao(_vao);
		}
		private bool _groundDepthFailed;
		private bool EnsureGroundDepth() {
			if (_groundDepth != 0 || _groundDepthFailed) return _groundDepth != 0;
			try {
				_groundDepth = CachedProg(GroundDepthVertex, FSD);
				int g(string n) => Gl.GetUniformLocation(_groundDepth, n);
				_gdLightVP = g("uLightVP"); _gdModel = g("uModel"); _gdEye = g("uGrEye"); _gdHeights = g("uGrHeights");
			} catch (Exception e) {
				_groundDepthFailed = true;
				Trace.TraceError("Terrain shadow program failed: " + e);
			}
			return _groundDepth != 0;
		}

		// ── buffers and textures ──
		private GroundCache GroundFor(Lua3DScene s, Ground g) {
			if (!_grounds.TryGetValue(g, out var c)) _grounds[g] = c = new();
			int quality = OpenTaiko.ConfigIni?.nQuality3D ?? 0;
			if (c.HeightRev != g.HeightRev) { c.HeightRev = g.HeightRev; SendHeights(g, c); }
			if (c.Rev == g.Rev && c.TexRev == s._texRevision && c.Quality == quality) return c;
			c.Rev = g.Rev; c.TexRev = s._texRevision; c.Quality = quality;
			if (c.WeightRev != g.WeightRev) { c.WeightRev = g.WeightRev; SendWeights(g, c); }
			WriteGround(s, g, c);
			Gl.ActiveTexture(TextureUnit.Texture0);
			return c;
		}
		private unsafe void SendHeights(Ground g, GroundCache c) {
			if (c.Heights == 0) c.Heights = PointTexture(UNIT_HEIGHTS);
			else { Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_HEIGHTS); BindTexture(c.Heights); }
			Gl.PixelStore(PixelStoreParameter.UnpackAlignment, 2);
			fixed (ushort* at = g.Heights) Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)InternalFormat.R16ui, (uint)g.W, (uint)g.H, 0, PixelFormat.RedInteger, PixelType.UnsignedShort, at);
			Gl.PixelStore(PixelStoreParameter.UnpackAlignment, 4);
			c.HeightBytes = 2L * g.W * g.H;
			CountTexture(c.HeightBytes);
			NewUpload();
			Gl.ActiveTexture(TextureUnit.Texture0);
		}
		private uint GroundTexture() {
			uint tex = Gl.GenTexture();
			Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_HEIGHTS);
			Gl.BindTexture(TextureTarget.Texture2DArray, tex);
			return tex;
		}
		private unsafe void SendWeights(Ground g, GroundCache c) {
			if (c.Weights != null) { Gl.DeleteTexture(c.Weights.Tex); c.Weights = null; }
			if (g.Weights.Length == 0) return;
			var (w, h) = g.WeightSize;
			c.Weights = new() { Tex = GroundTexture(), Bytes = (4L * w * h + MipBytes(w, h, 32)) * g.Weights.Length };
			Gl.TexStorage3D(TextureTarget.Texture2DArray, (uint)System.Numerics.BitOperations.Log2((uint)Math.Max(w, h)) + 1, SizedInternalFormat.Rgba8, (uint)w, (uint)h, (uint)g.Weights.Length);
			for (int i = 0; i < g.Weights.Length; i++)
				fixed (byte* at = g.Weights[i]) Gl.TexSubImage3D(TextureTarget.Texture2DArray, 0, 0, 0, i, (uint)w, (uint)h, 1, PixelFormat.Rgba, PixelType.UnsignedByte, at);
			ArraySampling(GLEnum.LinearMipmapLinear, GLEnum.ClampToEdge);
			Gl.GenerateMipmap(TextureTarget.Texture2DArray);
			CountTexture(c.Weights.Bytes);
			NewUpload();
		}

		private void WriteGround(Lua3DScene s, Ground g, GroundCache c) {
			var layers = g.Layers;
			var at = new int[3, Ground.LAYERS];
			foreach (GroundMap kind in Enum.GetValues<GroundMap>()) {
				var old = c.Maps[(int)kind];
				c.Maps[(int)kind] = GroundArray(s, g, kind, at);
				if (old != null) DropGroundArray(old);
			}
			var d = _groundData;
			Array.Clear(d);
			void Put(int row, double x, double y, double z, double w) { d[row * 4] = (float)x; d[row * 4 + 1] = (float)y; d[row * 4 + 2] = (float)z; d[row * 4 + 3] = (float)w; }
			void Ramp(int row, (double, double, double, double) r) => Put(row, r.Item1, r.Item2, r.Item3, r.Item4);
			Put(0, g.Cell, 1 / g.SizeX, 1 / g.SizeZ, g.MinY);
			Put(1, g.HeightStep, layers.Length, g.Reads > 0 ? g.Reads : GroundReads(), g.Blend);
			Put(2, g.W - 1, g.H - 1, g.Weights.Length, c.Maps[0] is { Display: true } ? 1 : 0);
			for (int i = 0; i < layers.Length; i++) {
				var l = layers[i];
				double Tint(int k) => MaterialKeys.Linear(l.Tint[k]);
				bool tall = l.Height >= 0 && s._tex.ContainsKey(l.Height) || at[2, i] >= 0 && s._tex.TryGetValue(l.Orm, out var e) && (e.Packed != null ? e.Opaque != true : e.Fmt == 1);
				Put(3 + i, 1 / l.Size, at[0, i], at[1, i], at[2, i]);
				Put(3 + Ground.LAYERS + i, Tint(0), Tint(1), Tint(2), l.NormalScale);
				Put(3 + 2 * Ground.LAYERS + i, l.Roughness, l.Metalness, (l.Steep ? 1 : 0) + (l.Rule ? 2 : 0) + (tall ? 4 : 0), l.Channel);
				Ramp(3 + 3 * Ground.LAYERS + i, Ground.SlopeRamp(l));
				Ramp(3 + 4 * Ground.LAYERS + i, Ground.AltitudeRamp(l));
			}
			if (c.Block == 0) c.Block = Gl.GenBuffer();
			SendBlock(c.Block, d);
		}

		private static string NameOf(Lua3DScene s, int id) => s._tex.TryGetValue(id, out var e) ? $"{id}.{RuntimeHelpers.GetHashCode(e)}.{e.Rev}" : "-";
		private static bool Has(Lua3DScene s, int id) => id >= 0 && s._tex.TryGetValue(id, out var e) && e.W > 0;
		// at: place in the array per layer, -1 none
		private LayerArray? GroundArray(Lua3DScene s, Ground g, GroundMap kind, int[,] at) {
			var ids = new List<(int Id, int Height)>();
			for (int i = 0; i < g.Layers.Length; i++) {
				var l = g.Layers[i];
				var use = (Id: kind switch { GroundMap.Color => l.Color, GroundMap.Normal => l.Normal, _ => l.Orm }, Height: kind == GroundMap.Orm && Has(s, l.Height) ? l.Height : -1);
				if (!Has(s, use.Id)) use.Id = -1;
				if (use == (-1, -1)) { at[(int)kind, i] = -1; continue; }
				int place = ids.IndexOf(use);
				if (place < 0) { place = ids.Count; ids.Add(use); }
				at[(int)kind, i] = place;
			}
			if (ids.Count == 0) return null;
			int most = g.TextureSize > 0 ? g.TextureSize : GroundTextures();
			var name = new StringBuilder(kind.ToString()).Append(most);
			foreach (var (id, height) in ids) name.Append(' ').Append(NameOf(s, id)).Append('+').Append(NameOf(s, height));
			string key = name.ToString();
			if (!_groundArrays.TryGetValue(key, out var a)) {
				a = BlockArray(s, ids, kind, most) ?? PixelArray(s, ids, kind, most);
				a.Key = key;
				_groundArrays[key] = a;
				CountTexture(a.Bytes);
				NewUpload();
			}
			a.Users++;
			return a;
		}
		private void DropGroundArray(LayerArray a) {
			if (--a.Users > 0) return;
			Gl.DeleteTexture(a.Tex);
			_groundArrays.Remove(a.Key);
		}
		private void GroundSampling(bool mips) {
			ArraySampling(mips ? GLEnum.LinearMipmapLinear : GLEnum.Linear, GLEnum.Repeat);
			float most = Math.Min(GraphicsInfo.MaxAnisotropy, Lua3DSceneFunc.Quality() switch { "low" => 1, "medium" => 2, "ultra" => 8, _ => 4 });
			if (mips && most > 1f) Gl.TexParameter(TextureTarget.Texture2DArray, (TextureParameterName)0x84FE, most);
		}

		// compressed files of one format, null: they do not go together
		private unsafe LayerArray? BlockArray(Lua3DScene s, List<(int Id, int Height)> ids, GroundMap kind, int most) {
			var files = new List<(TexEntry E, TextureBlocks B)>();
			foreach (var (id, height) in ids) {
				if (height >= 0 || !s._tex.TryGetValue(id, out var e) || e.Packed is not { Block: > 1, Hdr: false } f || files.Count > 0 && files[0].E.Packed != f || (e.Blocks ?? e.ReadBlocks?.Invoke()) is not { } b) return null;
				files.Add((e, b));
			}
			static int All(TexEntry e) => System.Numerics.BitOperations.Log2((uint)Math.Max(e.W, e.H)) + 1;
			static int Count(TexEntry e, TextureBlocks b) => b.Levels > 0 ? b.Levels : All(e);
			var info = files[0].E.Packed!;
			int w = files.Min(f => f.E.W), h = files.Min(f => f.E.H);
			while ((w > most || h > most) && w % 8 == 0 && h % 8 == 0 && files.TrueForAll(f => SkipOf(f.E, w / 2, h / 2) is >= 0 and var k && k < Count(f.E, f.B))) { w /= 2; h /= 2; }
			if (w % 4 != 0 || h % 4 != 0) return null;
			int levels = int.MaxValue;
			var skips = new int[files.Count];
			for (int i = 0; i < skips.Length; i++) {
				skips[i] = SkipOf(files[i].E, w, h);
				if (skips[i] < 0 || skips[i] >= Count(files[i].E, files[i].B)) return null;
				levels = Math.Min(levels, Count(files[i].E, files[i].B) - skips[i]);
			}
			bool srgb = kind == GroundMap.Color && info.GlSrgb != 0;
			for (int i = 0; i < 8 && Gl.GetError() != GLEnum.NoError; i++) { }
			var a = new LayerArray { Tex = GroundTexture(), Display = kind == GroundMap.Color && !srgb };
			for (int level = 0, lw = w, lh = h; level < levels; level++, lw = Math.Max(1, lw / 2), lh = Math.Max(1, lh / 2)) {
				int bytes = TextureBlocks.Bytes(files[0].B.Format, lw, lh);
				var data = new byte[bytes * files.Count];
				for (int i = 0; i < files.Count; i++) {
					var (e, b) = files[i];
					int from = 0;
					for (int k = 0, x = e.W, y = e.H; k < skips[i] + level; k++, x = Math.Max(1, x / 2), y = Math.Max(1, y / 2)) from += TextureBlocks.Bytes(b.Format, x, y);
					b.Data.AsSpan(from, bytes).CopyTo(data.AsSpan(i * bytes));
				}
				fixed (byte* p = data) Gl.CompressedTexImage3D(TextureTarget.Texture2DArray, level, (InternalFormat)(srgb ? info.GlSrgb : info.Gl), (uint)lw, (uint)lh, (uint)files.Count, 0, (uint)data.Length, p);
				a.Bytes += data.Length;
			}
			Gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMaxLevel, levels - 1);
			GroundSampling(levels > 1);
			if (Gl.GetError() == GLEnum.NoError) {
				if (!s.NeedsPixels) foreach (var (e, _) in files) if (e.ReadBlocks != null) e.EvictPixels();   // the file has them
				return a;
			}
			Gl.DeleteTexture(a.Tex);
			return null;
		}
		/// <summary>Levels to leave out for w x h, -1: it has no such level.</summary>
		private static int SkipOf(TexEntry e, int w, int h) {
			for (int k = 0; k < 14; k++) if (Math.Max(e.W >> k, 1) == w && Math.Max(e.H >> k, 1) == h) return k;
			return -1;
		}

		private unsafe LayerArray PixelArray(Lua3DScene s, List<(int Id, int Height)> ids, GroundMap kind, int most) {
			var pictures = ids.Select(use => {
				var p = GroundPicture(s, use.Id, use.Id < 0 || kind != GroundMap.Orm);
				return (Of: p, Tall: use.Height >= 0 ? GroundPicture(s, use.Height, true) : default);
			}).ToList();
			int w = Math.Min(pictures.Max(p => Math.Max(p.Of.W, p.Tall.W)), most), h = Math.Min(pictures.Max(p => Math.Max(p.Of.H, p.Tall.H)), most);
			var a = new LayerArray { Tex = GroundTexture(), Bytes = (4L * w * h + MipBytes(w, h, 32)) * ids.Count };
			Gl.TexStorage3D(TextureTarget.Texture2DArray, (uint)System.Numerics.BitOperations.Log2((uint)Math.Max(w, h)) + 1, kind == GroundMap.Color ? SizedInternalFormat.Srgb8Alpha8 : SizedInternalFormat.Rgba8, (uint)w, (uint)h, (uint)ids.Count);
			byte[] Fit((int[] Pix, int W, int H) p) {
				while (p.W >= 2 * w || p.H >= 2 * h) p = Halved(p, w, h);
				return Resized(p.Pix, p.W, p.H, w, h);
			}
			for (int i = 0; i < pictures.Count; i++) {
				var bytes = Fit(pictures[i].Of);
				if (pictures[i].Tall.Pix != null) {
					var tall = Fit(pictures[i].Tall);
					for (int k = 0; k < tall.Length; k += 4) bytes[k + 3] = tall[k];
				}
				fixed (byte* p = bytes) Gl.TexSubImage3D(TextureTarget.Texture2DArray, 0, 0, 0, i, (uint)w, (uint)h, 1, PixelFormat.Rgba, PixelType.UnsignedByte, p);
			}
			Gl.GenerateMipmap(TextureTarget.Texture2DArray);
			GroundSampling(true);
			return a;
		}
		// pixels as in Fmt 1. Without a picture: white
		private static (int[] Pix, int W, int H) GroundPicture(Lua3DScene s, int id, bool solid) {
			bool had = s._tex.TryGetValue(id, out var e) && e.Pix != null;
			if (id >= 0 && e is { Pix: null, FileOnly: false, OnDemand: false }) e.Restore();
			if (id < 0 || !s.TryTex(id, out var t) || t.Pix is not { } px) return (new[] { 0x7FFFFFFF }, 1, 1);
			// the top byte of Fmt 0 is no alpha
			if (t.Fmt == 0) px = Array.ConvertAll(px, p => p & 0xFFFFFF | 127 << 24);
			else if (solid) px = Array.ConvertAll(px, p => p & 0xFFFFFF | 127 << 24);
			if ((t.OnDemand || !had && (t.FileOnly || t.Reloadable)) && !s.NeedsPixels) t.EvictPixels();
			return (px, t.W, t.H);
		}

		// ── Warm ──
		// false while something is missing
		private bool SendGround(Lua3DScene s, SceneObject o) {
			var g = o.Ground!;
			s.GiveGroundLook(o);
			if (o.Look is { } m) {
				if (!SendLayers(s, m)) return false;
				if (m.MapOn(0) && !SendImage(s, m.Maps[0].Tex, true)) return false;
			}
			if (_grounds.TryGetValue(g, out var c) && c.Rev == g.Rev && c.TexRev == s._texRevision) return true;
			long bytes = 2L * g.W * g.H + 4L * g.WeightSize.W * g.WeightSize.H * g.Weights.Length;
			foreach (var l in g.Layers) foreach (int id in new[] { l.Color, l.Normal, l.Orm }) if (s._tex.TryGetValue(id, out var e)) bytes += ImageBytes(e);
			if (!TakeUpload(bytes)) return false;
			GroundFor(s, g);
			return true;
		}

		// ── end of life ──
		private void FreeGround(GroundCache c) {
			if (c.Heights != 0) Gl.DeleteTexture(c.Heights);
			if (c.Block != 0) Gl.DeleteBuffer(c.Block);
			if (c.Weights != null) Gl.DeleteTexture(c.Weights.Tex);
			foreach (var a in c.Maps) if (a != null) DropGroundArray(a);
			FreeUsers(c.Obj);
		}
		private void PruneGrounds(Lua3DScene s) {
			if (_grounds.Count == 0) return;
			var held = new HashSet<Ground>();
			foreach (var o in s.Grounds()) held.Add(o.Ground!);
			foreach (var (g, c) in _grounds) if (!held.Contains(g)) { FreeGround(c); _grounds.Remove(g); }
			if (_grounds.Count == 0) FreeGrounds();
		}
		private void FreeGrounds() {
			foreach (var c in _grounds.Values) FreeGround(c);
			_grounds.Clear(); _groundsSeen.Clear(); _groundCasts.Clear(); _allGrounds.Clear();
			if (_groundVao == 0) return;
			Gl.DeleteVertexArray(_groundVao); Gl.DeleteBuffer(_groundGrid); Gl.DeleteBuffer(_groundIndex); Gl.DeleteBuffer(_groundNodes);
			_groundVao = _groundGrid = _groundIndex = _groundNodes = 0;
		}
		private long GroundTextureBytes() {
			long bytes = 0;
			foreach (var a in _groundArrays.Values) bytes += a.Bytes;
			foreach (var c in _grounds.Values) bytes += c.HeightBytes + (c.Weights?.Bytes ?? 0);
			return bytes;
		}
		private long GroundBufferBytes() => 4L * GROUND_FLOATS * _grounds.Count + (_groundVao == 0 ? 0 : (Ground.NODE + 1) * (Ground.NODE + 1) * 8 + NODE_INDICES * 2);
	}
}
