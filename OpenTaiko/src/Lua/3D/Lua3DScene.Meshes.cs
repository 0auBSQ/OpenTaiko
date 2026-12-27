using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using NLua;

namespace OpenTaiko {
	// meshes from byte strings
	public partial class Lua3DScene {
		internal const int WHITE_TEX = int.MaxValue;   // one white texel, for meshes without a texture
		private void NeedWhite() { if (!_disposedValue && !_tex.ContainsKey(WHITE_TEX)) SetTexPixels(WHITE_TEX, new[] { 0xFFFFFF }, 1, 1); }

		/// <summary>An empty mesh. options: attributes (names in byte order), count (vertices), texture (id),
		/// bounds {minX, minY, minZ, maxX, maxY, maxZ}.</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public SceneMesh CreateMesh(object options) =>
			new(this, options as LuaTable ?? throw new ArgumentException("CreateMesh: a table of options expected"));

		/// <summary>Show a mesh in an object, in place of its primitives. nil empties the object.</summary>
		public void ObjSetMesh(int id, SceneMesh? mesh) {
			mesh?.CheckOwner(this);
			var o = Obj(id); if (o == null) return;
			o.Lods = null;
			if (mesh == null) { ObjBegin(id); return; }
			if (o.Mesh == mesh.Geometry && o.MeshTex == mesh.Textures) return;
			if (mesh.Textures[0] == WHITE_TEX) NeedWhite();
			SetMesh(o, mesh.Geometry, mesh.Textures);
		}
		internal void SetMesh(SceneObject o, MeshGeometry? geometry, int[]? textures, int[]? parts = null, bool mirror = false, bool shade = false) {
			if (o.MergeCandidate) _geomRevision++;
			o.Lods = null; Touch(o);
			o.SetMesh(geometry, textures, parts, mirror, shade);
			RtEdit();
		}
		// objects follow their mesh
		internal void MeshChanged(MeshGeometry geometry, bool empty) {
			if (_disposedValue) return;
			if (empty) _gpuRasterizer?.DropMesh(geometry);
			PlantMeshChanged(geometry, empty);
			foreach (var o in _objects.Values) {
				if (empty && o.Lods != null) o.Lods = o.Lods.Without(geometry);
				if (o.Mesh != geometry) continue;
				Touch(o);
				if (empty) o.SetMesh(o.Lods?.Meshes[0].Geometry, o.Lods?.Meshes[0].Textures); else o.MeshChanged();
				RtEdit();
			}
		}
		internal int MeshFrame => _sizeFrame;
		internal readonly Dictionary<string, int[]> _modelMeshTex = new();   // model key to texture id per material
	}

	/// <summary>Triangles sent as raw bytes. Kept packed, 24 bytes per vertex.</summary>
	public sealed class SceneMesh : IDisposable {
		private static readonly (string Name, int Size)[] Known = {
			("position", 12), ("normal", 12), ("tangent", 16), ("uv", 8), ("uv2", 8), ("color", 4), ("joints", 4), ("weights", 4)
		};
		private const int POSITION = 0, NORMAL = 1, TANGENT = 2, UV = 3, UV2 = 4, COLOR = 5, JOINTS = 6, WEIGHTS = 7;

		private readonly Lua3DScene _scene;
		private readonly int[] _at = { -1, -1, -1, -1, -1, -1, -1, -1 };   // first byte in a vertex, -1 missing
		private readonly int _stride;
		private readonly float[]? _bounds;
		private bool _disposed;

		internal readonly MeshGeometry Geometry = new();
		internal readonly int[] Textures;
		internal byte[]? Skin;               // 4 joints and 4 weights per vertex
		internal Impostor? Card;             // the quad of an impostor

		// unpacked vertices, while the mesh is incomplete or packed again
		private sealed class Open {
			internal float[] Pos = Array.Empty<float>(), Uv = Array.Empty<float>(), Uv2 = Array.Empty<float>();
			internal uint[] Normal = Array.Empty<uint>(), Color = Array.Empty<uint>();
			internal ushort[] Tangent = Array.Empty<ushort>();
		}
		private Open? _open;
		private bool[]? _set; private int _missing;   // vertices not set yet
		private int _setFrame = int.MinValue / 2, _setStreak;

		public int count => Geometry.Vertices;
		public int triangles => Geometry.Triangles;

		internal SceneMesh(Lua3DScene scene, LuaTable options) {
			_scene = scene;
			int texture = -1; double count = double.NaN;
			LuaTable? attributes = null;
			foreach (object key in options.Keys) {
				object? value = options[key];
				switch (key as string) {
					case "attributes": attributes = value as LuaTable; break;
					case "count": count = Number(value, "count"); break;
					case "texture": {
						double id = Number(value, "texture");
						texture = id >= int.MinValue && id < Lua3DScene.WHITE_TEX && id == Math.Floor(id) ? (int)id : throw new ArgumentException($"CreateMesh: texture is not an id: {id}");
						break;
					}
					case "bounds": {
						_bounds = new float[6];
						if (value is not LuaTable box || List(box).Count != 6) throw new ArgumentException("CreateMesh: bounds needs 6 numbers");
						for (int i = 0; i < 6; i++) _bounds[i] = (float)Number(box[i + 1], "bounds");
						for (int i = 0; i < 3; i++) if (!(float.IsFinite(_bounds[i]) && float.IsFinite(_bounds[i + 3]) && _bounds[i] <= _bounds[i + 3]))
							throw new ArgumentException("CreateMesh: bounds needs finite minimums before their maximums");
						break;
					}
					default: throw new ArgumentException($"CreateMesh: unknown option '{key}'");
				}
			}
			if (attributes == null) throw new ArgumentException("CreateMesh: attributes is missing");
			foreach (object item in List(attributes)) {
				int i = Array.FindIndex(Known, k => k.Name == item as string);
				if (i < 0) throw new ArgumentException($"CreateMesh: unknown attribute '{item}'");
				if (_at[i] >= 0) throw new ArgumentException($"CreateMesh: attribute '{item}' is there twice");
				_at[i] = _stride;
				_stride += Known[i].Size;
			}
			if (!Has(POSITION)) throw new ArgumentException("CreateMesh: attribute 'position' is missing");
			if (Has(TANGENT) && !Has(NORMAL)) throw new ArgumentException("CreateMesh: attribute 'tangent' needs 'normal'");
			if (Has(JOINTS) != Has(WEIGHTS)) throw new ArgumentException("CreateMesh: 'joints' and 'weights' belong together");
			if (!(count >= 1 && count <= int.MaxValue / Math.Max(_stride, VertexPack.Bytes) && count == Math.Floor(count)))
				throw new ArgumentException(double.IsNaN(count) ? "CreateMesh: count is missing" : $"CreateMesh: count is not a number of vertices: {count}");
			Geometry.Vertices = _missing = (int)count;
			Geometry.Has = (Has(TANGENT) ? MatBits.Tangents : 0) | (Has(UV2) ? MatBits.Uv2 : 0) | (Has(COLOR) ? MatBits.VColor : 0);
			Textures = new[] { texture >= 0 ? texture : Lua3DScene.WHITE_TEX };
			if (Has(JOINTS)) {
				Skin = new byte[8 * Geometry.Vertices];
				System.Diagnostics.Trace.TraceWarning("CreateMesh: joints and weights are kept, the mesh draws in its rest shape");
			}
		}
		private SceneMesh(Lua3DScene scene, int texture) { _scene = scene; Textures = new[] { texture }; }
		/// <summary>The quad of an impostor, corners at -1 and 1.</summary>
		internal static SceneMesh Quad(Lua3DScene scene, Impostor card, int texture) {
			var mesh = new SceneMesh(scene, texture) { Card = card };
			var g = mesh.Geometry; float[] at = { -1, -1, 0, 1, -1, 0, 1, 1, 0, -1, 1, 0 };
			g.Vertices = 4; g.Grid = VertexPack.GridOf(at); g.Index16 = new ushort[] { 0, 1, 2, 0, 2, 3 }; g.Has = MatBits.Impostor;
			var bytes = g.Packed = new byte[4 * VertexPack.Bytes];
			for (int v = 0; v < 4; v++) {
				VertexPack.WritePosition(bytes.AsSpan(v * VertexPack.PosBytes), g.Grid, at[v * 3], at[v * 3 + 1], at[v * 3 + 2], 0);
				VertexPack.WriteAttributes(bytes.AsSpan(VertexPack.AttrAt(4, v)), 0, VertexPack.Normal(0, 0, 1), uint.MaxValue);
			}
			g.Parts = new[] { new MeshPart { Material = -1, Count = 6 } };
			g.Version = 1;
			return mesh;
		}
		/// <summary>The box counts for the ball it shows.</summary>
		internal void Around(float x, float y, float z, float r) {
			ref var p = ref Geometry.Parts[0];
			(p.MinX, p.MinY, p.MinZ, p.MaxX, p.MaxY, p.MaxZ) = (x - r, y - r, z - r, x + r, y + r, z + r);
			Geometry.Version++;
			_scene.MeshChanged(Geometry, false);
		}
		private static double Number(object? value, string name) => value switch {
			double d => d, long l => l, int i => i, _ => throw new ArgumentException($"CreateMesh: {name} is not a number")
		};
		private static List<object> List(LuaTable table) {
			var list = new List<object>();
			for (int i = 1; table[i] is { } item; i++) list.Add(item);
			return list;
		}
		private bool Has(int attribute) => _at[attribute] >= 0;

		internal void CheckOwner(Lua3DScene scene) {
			if (_disposed) throw new ArgumentException("the mesh is disposed");
			if (scene != _scene) throw new ArgumentException("the mesh belongs to another scene");
		}

		/// <summary>Little-endian vertices for the whole mesh.</summary>
		public void SetVertices(byte[] bytes) {
			CheckOwner(_scene);
			long expected = (long)Geometry.Vertices * _stride;
			if ((bytes?.LongLength ?? 0) != expected) throw new ArgumentException($"SetVertices: expected {expected} bytes ({Geometry.Vertices} vertices of {_stride}), got {bytes?.LongLength ?? 0}");
			SetVertices(bytes, 0);
		}
		/// <summary>Little-endian vertices from vertex <paramref name="from"/> on, counted from 0.</summary>
		public void SetVertices(byte[] bytes, double from) {
			CheckOwner(_scene);
			if (bytes == null) throw new ArgumentException("SetVertices: bytes expected, got nil");
			int length = bytes.Length, n = length / _stride, total = Geometry.Vertices;
			if (length % _stride != 0) throw new ArgumentException($"SetVertices: expected a multiple of {_stride} bytes, got {length}");
			if (!(from >= 0 && from <= total - n && from == Math.Floor(from))) throw new ArgumentException($"SetVertices: expected vertices inside 0 to {total - 1}, got {n} from {from} on");
			int first = (int)from;
			for (int i = 0, at = _at[POSITION]; i < n; i++, at += _stride)
				for (int k = 0; k < 12; k += 4)
					if (!float.IsFinite(BitConverter.ToSingle(bytes, at + k)))
						throw new ArgumentException($"SetVertices: expected finite positions, got {BitConverter.ToSingle(bytes, at + k)} at vertex {first + i}");
			if (n == 0 || _scene.IsDisposed) return;
			Moving();
			if (Skin != null) for (int i = 0; i < n; i++) {
				bytes.AsSpan(i * _stride + _at[JOINTS], 4).CopyTo(Skin.AsSpan((first + i) * 8));
				bytes.AsSpan(i * _stride + _at[WEIGHTS], 4).CopyTo(Skin.AsSpan((first + i) * 8 + 4));
			}
			bool all = n == total, whole = Geometry.Packed != null;
			if (whole && !all && WriteInPlace(bytes, first, n)) { _open = null; Changed(); return; }
			var open = _open ??= whole && !all ? Unpacked() : Empty(total);
			Read(open, bytes, first, n);
			if (_missing > 0) {
				if (all) _missing = 0;
				else {
					_set ??= new bool[total];
					for (int i = first; i < first + n; i++) if (!_set[i]) { _set[i] = true; _missing--; }
				}
				if (_missing > 0) return;
				_set = null;
			}
			Pack(open, whole && !all);
		}

		/// <summary>Little-endian 32-bit indices, three per triangle, counted from 0.</summary>
		public void SetIndices(byte[] bytes) {
			CheckOwner(_scene);
			if (bytes == null) throw new ArgumentException("SetIndices: bytes expected, got nil");
			int length = bytes.Length;
			if (length % 12 != 0) throw new ArgumentException($"SetIndices: expected a multiple of 12 bytes, got {length}");
			var index = MemoryMarshal.Cast<byte, uint>(bytes.AsSpan()).ToArray();
			for (int i = 0; i < index.Length; i++)
				if (index[i] >= (uint)Geometry.Vertices) throw new ArgumentException($"SetIndices: expected an index below {Geometry.Vertices}, got {(int)index[i]} at {i}");
			if (_scene.IsDisposed) return;
			if (Geometry.Vertices <= 65535) {
				Geometry.Index16 = Array.ConvertAll(index, i => (ushort)i);
				Geometry.Index32 = null;
			} else { Geometry.Index32 = index; Geometry.Index16 = null; }
			if (Geometry.Packed == null) return;
			if (Has(NORMAL)) Changed(); else Pack(_open ?? Unpacked(), true);
		}

		// set in three frames in a row
		private void Moving() {
			int frame = _scene.MeshFrame;
			if (frame == _setFrame) return;
			_setStreak = frame - _setFrame == 1 ? _setStreak + 1 : 0;
			_setFrame = frame;
			Geometry.Moves = _setStreak >= 2;
		}

		private Open Empty(int n) => new() {
			Pos = new float[3 * n], Normal = new uint[n],
			Uv = Has(UV) ? new float[2 * n] : Array.Empty<float>(), Uv2 = Has(UV2) ? new float[2 * n] : Array.Empty<float>(),
			Color = Has(COLOR) ? new uint[n] : Array.Empty<uint>(), Tangent = Has(TANGENT) ? new ushort[n] : Array.Empty<ushort>(),
		};

		private uint NormalOf(byte[] b, int at) => VertexPack.Normal(BitConverter.ToSingle(b, at), BitConverter.ToSingle(b, at + 4), BitConverter.ToSingle(b, at + 8));
		private ushort TangentOf(byte[] b, int at, uint normal) =>
			VertexPack.Tangent(normal, BitConverter.ToSingle(b, at), BitConverter.ToSingle(b, at + 4), BitConverter.ToSingle(b, at + 8), BitConverter.ToSingle(b, at + 12));

		private void Read(Open o, byte[] b, int first, int n) {
			for (int i = 0, at = 0; i < n; i++, at += _stride) {
				int v = first + i;
				for (int k = 0; k < 3; k++) o.Pos[v * 3 + k] = BitConverter.ToSingle(b, at + _at[POSITION] + k * 4);
				if (Has(NORMAL)) o.Normal[v] = NormalOf(b, at + _at[NORMAL]);
				if (Has(TANGENT)) o.Tangent[v] = TangentOf(b, at + _at[TANGENT], o.Normal[v]);
				if (Has(COLOR)) o.Color[v] = BitConverter.ToUInt32(b, at + _at[COLOR]);
				for (int k = 0; k < 2; k++) {
					if (Has(UV)) o.Uv[v * 2 + k] = BitConverter.ToSingle(b, at + _at[UV] + k * 4);
					if (Has(UV2)) o.Uv2[v * 2 + k] = BitConverter.ToSingle(b, at + _at[UV2] + k * 4);
				}
			}
		}

		private Open Unpacked() {
			int n = Geometry.Vertices;
			var o = Empty(n); var bytes = Geometry.Packed!; var part = Geometry.Parts[0];
			for (int v = 0; v < n; v++) {
				int a = VertexPack.AttrAt(n, v);
				(o.Pos[v * 3], o.Pos[v * 3 + 1], o.Pos[v * 3 + 2]) = VertexPack.ReadPosition(bytes.AsSpan(v * VertexPack.PosBytes), Geometry.Grid);
				if (Has(TANGENT)) o.Tangent[v] = BitConverter.ToUInt16(bytes, v * VertexPack.PosBytes + 6);
				ulong uvs = BitConverter.ToUInt64(bytes, a);
				if (Has(UV)) (o.Uv[v * 2], o.Uv[v * 2 + 1]) = VertexPack.Uv(part.Uv, uvs);
				if (Has(UV2)) (o.Uv2[v * 2], o.Uv2[v * 2 + 1]) = VertexPack.Uv(part.Uv2, uvs >> 32);
				o.Normal[v] = BitConverter.ToUInt32(bytes, a + 8);
				if (Has(COLOR)) o.Color[v] = BitConverter.ToUInt32(bytes, a + 12);
			}
			return o;
		}

		private static bool Fits(float v, float offset, double span) => v >= offset && v - (double)offset <= span;
		private static bool Fits(ReadOnlySpan<float> pos, in VertexPack.Grid g) {
			double span = 65535.0 * g.Step;
			for (int i = 0; i < pos.Length; i += 3)
				if (!Fits(pos[i], g.X, span) || !Fits(pos[i + 1], g.Y, span) || !Fits(pos[i + 2], g.Z, span)) return false;
			return true;
		}
		private static double Span(in (float U, float V, float Step, bool Wide) g) => (g.Wide ? uint.MaxValue : 65535.0) * g.Step;
		private static bool Fits(ReadOnlySpan<float> uv, in (float U, float V, float Step, bool Wide) g) {
			for (int i = 0; i < uv.Length; i += 2)
				if (!Fits(uv[i], g.U, Span(g)) || !Fits(uv[i + 1], g.V, Span(g))) return false;
			return true;
		}

		private static ulong Uvs(in MeshPart p, bool uv, bool uv2, float u, float v, float u2, float v2) =>
			(uv ? VertexPack.Uv(p.Uv, u, v) : 0) | (uv2 ? VertexPack.Uv(p.Uv2, u2, v2) << 32 : 0);

		// a range that fits the grids; false when the mesh must be packed again
		private bool WriteInPlace(byte[] b, int first, int n) {
			if (!Has(NORMAL)) return false;
			var grid = Geometry.Grid; ref var part = ref Geometry.Parts[0];
			float F(int i, int attribute, int k) => BitConverter.ToSingle(b, i * _stride + _at[attribute] + k * 4);
			double span = 65535.0 * grid.Step;
			for (int i = 0; i < n; i++) {
				if (!Fits(F(i, POSITION, 0), grid.X, span) || !Fits(F(i, POSITION, 1), grid.Y, span) || !Fits(F(i, POSITION, 2), grid.Z, span)) return false;
				if (Has(UV) && !(Fits(F(i, UV, 0), part.Uo, Span(part.Uv)) && Fits(F(i, UV, 1), part.Vo, Span(part.Uv)))) return false;
				if (Has(UV2) && !(Fits(F(i, UV2, 0), part.U2o, Span(part.Uv2)) && Fits(F(i, UV2, 1), part.V2o, Span(part.Uv2)))) return false;
			}
			var bytes = Geometry.Packed!;
			for (int i = 0, at = 0; i < n; i++, at += _stride) {
				int v = first + i;
				uint normal = NormalOf(b, at + _at[NORMAL]);
				VertexPack.WritePosition(bytes.AsSpan(v * VertexPack.PosBytes), grid, F(i, POSITION, 0), F(i, POSITION, 1), F(i, POSITION, 2), Has(TANGENT) ? TangentOf(b, at + _at[TANGENT], normal) : (ushort)0);
				ulong uvs = Uvs(part, Has(UV), Has(UV2), Has(UV) ? F(i, UV, 0) : 0, Has(UV) ? F(i, UV, 1) : 0, Has(UV2) ? F(i, UV2, 0) : 0, Has(UV2) ? F(i, UV2, 1) : 0);
				VertexPack.WriteAttributes(bytes.AsSpan(VertexPack.AttrAt(Geometry.Vertices, v)), uvs, normal, Has(COLOR) ? BitConverter.ToUInt32(b, at + _at[COLOR]) : uint.MaxValue);
			}
			return true;
		}

		// keep: stay on the old grid, or on one with a step at least as large
		private void Pack(Open o, bool keep) {
			int n = Geometry.Vertices;
			var old = Geometry.Grid; var part = keep ? Geometry.Parts[0] : new MeshPart { Material = -1 };
			if (!keep || !Fits(o.Pos, old)) {
				var pos = o.Pos;
				if (_bounds != null) { pos = new float[o.Pos.Length + 6]; o.Pos.CopyTo(pos, 0); _bounds.CopyTo(pos, o.Pos.Length); }
				var g = VertexPack.GridOf(pos);
				if (keep && g.Step < old.Step) {
					float Down(float v) => (float)(Math.Floor(v / (double)old.Step) * old.Step);
					g = new(Down(g.X), Down(g.Y), Down(g.Z), old.Step);
				}
				Geometry.Grid = g;
			}
			if (Has(UV) && (!keep || !Fits(o.Uv, part.Uv))) (part.Uo, part.Vo, part.UvStep, part.Wide) = VertexPack.UvGrid(o.Uv, !Has(UV2));
			if (Has(UV2) && (!keep || !Fits(o.Uv2, part.Uv2))) (part.U2o, part.V2o, part.Uv2Step, _) = VertexPack.UvGrid(o.Uv2, false);
			if (!Has(NORMAL)) MakeNormals(o);
			// a solid part shows the vertex colour in place of the uv, so a mesh with colours or uv takes the white texture
			part.Solid = Textures[0] == Lua3DScene.WHITE_TEX && !Has(COLOR) && !Has(UV);
			part.Rgb = 0xFFFFFF;
			var bytes = Geometry.Packed ??= new byte[n * VertexPack.Bytes];
			for (int v = 0; v < n; v++) {
				VertexPack.WritePosition(bytes.AsSpan(v * VertexPack.PosBytes), Geometry.Grid, o.Pos[v * 3], o.Pos[v * 3 + 1], o.Pos[v * 3 + 2], Has(TANGENT) ? o.Tangent[v] : (ushort)0);
				ulong uvs = Uvs(part, Has(UV), Has(UV2), Has(UV) ? o.Uv[v * 2] : 0, Has(UV) ? o.Uv[v * 2 + 1] : 0, Has(UV2) ? o.Uv2[v * 2] : 0, Has(UV2) ? o.Uv2[v * 2 + 1] : 0);
				VertexPack.WriteAttributes(bytes.AsSpan(VertexPack.AttrAt(n, v)), uvs, o.Normal[v], Has(COLOR) ? o.Color[v] : uint.MaxValue);
			}
			if (Geometry.Parts.Length == 0) Geometry.Parts = new MeshPart[1];
			Geometry.Parts[0] = part;
			_open = Geometry.Moves ? o : null;   // the arrays serve again
			Changed();
		}

		// smooth over shared vertices, weighted by area; one per face without indices
		private void MakeNormals(Open o) {
			var sum = new double[3 * Geometry.Vertices];
			for (int t = 0; t < Geometry.Triangles; t++) {
				int a = Geometry.VertexAt(t * 3) * 3, b = Geometry.VertexAt(t * 3 + 1) * 3, c = Geometry.VertexAt(t * 3 + 2) * 3;
				var p = o.Pos;
				double ux = (double)p[b] - p[a], uy = (double)p[b + 1] - p[a + 1], uz = (double)p[b + 2] - p[a + 2];
				double vx = (double)p[c] - p[a], vy = (double)p[c + 1] - p[a + 1], vz = (double)p[c + 2] - p[a + 2];
				double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
				for (int k = 0; k < 3; k++) { int v = k == 0 ? a : k == 1 ? b : c; sum[v] += nx; sum[v + 1] += ny; sum[v + 2] += nz; }
			}
			for (int v = 0; v < Geometry.Vertices; v++) {
				double x = sum[v * 3], y = sum[v * 3 + 1], z = sum[v * 3 + 2], l = Math.Sqrt(x * x + y * y + z * z);
				o.Normal[v] = l > 0 ? VertexPack.Normal((float)(x / l), (float)(y / l), (float)(z / l)) : VertexPack.Normal(0, 1, 0);
			}
		}

		private void Changed() {
			ref var part = ref Geometry.Parts[0];
			part.Count = Geometry.Triangles * 3;
			Box(ref part);
			Geometry.Version++;
			_scene.MeshChanged(Geometry, false);
		}
		private void Box(ref MeshPart part) {
			var q = MemoryMarshal.Cast<byte, ushort>(Geometry.Packed.AsSpan(0, Geometry.Vertices * VertexPack.PosBytes));
			ushort x0 = 65535, y0 = 65535, z0 = 65535, x1 = 0, y1 = 0, z1 = 0;
			for (int i = 0; i < q.Length; i += 4) {
				x0 = Math.Min(x0, q[i]); y0 = Math.Min(y0, q[i + 1]); z0 = Math.Min(z0, q[i + 2]);
				x1 = Math.Max(x1, q[i]); y1 = Math.Max(y1, q[i + 1]); z1 = Math.Max(z1, q[i + 2]);
			}
			var g = Geometry.Grid;
			static float At(float offset, int number, float step) => (float)(offset + number * (double)step);
			(part.MinX, part.MinY, part.MinZ) = (At(g.X, x0, g.Step), At(g.Y, y0, g.Step), At(g.Z, z0, g.Step));
			(part.MaxX, part.MaxY, part.MaxZ) = (At(g.X, x1, g.Step), At(g.Y, y1, g.Step), At(g.Z, z1, g.Step));
			if (_bounds == null) return;
			part.MinX = Math.Min(part.MinX, _bounds[0]); part.MinY = Math.Min(part.MinY, _bounds[1]); part.MinZ = Math.Min(part.MinZ, _bounds[2]);
			part.MaxX = Math.Max(part.MaxX, _bounds[3]); part.MaxY = Math.Max(part.MaxY, _bounds[4]); part.MaxZ = Math.Max(part.MaxZ, _bounds[5]);
		}

		/// <summary>Add the triangles, placed as a model, to a collider.</summary>
		public void BuildCollider(MeshCollider mc, double x, double y, double z, double yawDeg, double scale) {
			if (mc == null || _disposed || Geometry.Packed == null) return;
			if (scale < 0) {
				System.Diagnostics.Trace.TraceWarning("SceneMesh.BuildCollider: negative scale is not supported; using its magnitude.");
				scale = -scale;
			}
			var m = new double[16];
			ModelPlacement.Matrix(x, y, z, yawDeg, scale, m);
			Span<double> w = stackalloc double[9];
			for (int t = 0; t < Geometry.Triangles; t++) {
				for (int k = 0; k < 3; k++) {
					Geometry.Corner(t, k, out double px, out double py, out double pz);
					for (int i = 0; i < 3; i++) w[k * 3 + i] = m[i * 4] * px + m[i * 4 + 1] * py + m[i * 4 + 2] * pz + m[i * 4 + 3];
				}
				mc.AddTri(w[0], w[1], w[2], w[3], w[4], w[5], w[6], w[7], w[8]);
			}
		}

		/// <summary>minX, minY, minZ, maxX, maxY, maxZ; zeros before the mesh is complete.</summary>
		public (double, double, double, double, double, double) GetBounds() {
			if (Geometry.Parts.Length == 0) return default;
			ref var p = ref Geometry.Parts[0];
			return (p.MinX, p.MinY, p.MinZ, p.MaxX, p.MaxY, p.MaxZ);
		}

		/// <summary>Free the mesh and empty the objects that show it.</summary>
		public void Dispose() {
			if (_disposed) return;
			_disposed = true;
			_scene.MeshChanged(Geometry, true);
			Geometry.Packed = null; Geometry.Index16 = null; Geometry.Index32 = null; Geometry.Parts = Array.Empty<MeshPart>();
			_open = null; _set = null; Skin = null;
		}
	}
}
