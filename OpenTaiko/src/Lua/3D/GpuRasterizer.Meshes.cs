using System;
using System.Collections.Generic;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// buffers of packed meshes, one set per mesh
	internal sealed partial class GpuRasterizer {
		private const int SOLID = 6;   // uMode of colours in the vertices

		private class MeshCache : BufferRing {
			public uint Ebo;
			public int Version = int.MinValue, Vertices, Bytes, IndexBytes, IndexSize;
			public Array? Indices;     // what Ebo holds
			public bool Idle;          // no object showed it at the last prune
			public bool Hooked, Cells; // uploaded for a scene with hooks; Cells: solid parts hold the uv of their palette cell
			public bool Keep;          // loaded ahead: stays until the mesh goes
			public (float U, float V)[]? Sizes;   // SetTextureMemory
		}
		private readonly Dictionary<MeshGeometry, MeshCache> _meshes = new();

		private MeshCache EnsureMesh(MeshGeometry g) {
			if (!_meshes.TryGetValue(g, out var m)) { _meshes[g] = m = new MeshCache { Vbo = Gl.GenBuffer() }; NewUpload(); }
			m.Idle = false;
			bool hooked = _scene is { _hooks.Count: > 0 };
			if (m.Version == g.Version && m.Hooked == hooked) return m;
			m.Version = g.Version; m.Vertices = g.Vertices; m.Hooked = hooked;
			NextBuffer(m);
			UseVao(_vaoMesh);   // the index buffer binds into it
			var bytes = g.Bytes();
			Gl.BindBuffer(BufferTargetARB.ArrayBuffer, m.Vbo);
			m.Cells = hooked && Array.Exists(g.Parts, p => p.Solid && p.Count > 0) && PaletteCells(g, bytes);
			UploadBuffer<byte>(BufferTargetARB.ArrayBuffer, m.Cells ? _cellBytes.AsSpan(0, bytes.Length) : bytes, g.Moves || m.Ring != null ? BufferUsageARB.StreamDraw : BufferUsageARB.StaticDraw);
			m.Bytes = bytes.Length;
			m.Sizes = SizeParts(g, bytes);
			if (m.Indices != g.Indices) {
				m.Indices = g.Indices;
				m.IndexSize = g.Index16 != null ? 2 : g.Index32 != null ? 4 : 0;
				m.IndexBytes = m.IndexSize * (g.Indices?.Length ?? 0);
				if (m.IndexBytes > 0) {
					if (m.Ebo == 0) m.Ebo = Gl.GenBuffer();
					Gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, m.Ebo);
					if (g.Index16 != null) UploadBuffer<ushort>(BufferTargetARB.ElementArrayBuffer, g.Index16, BufferUsageARB.StaticDraw);
					else UploadBuffer<uint>(BufferTargetARB.ElementArrayBuffer, g.Index32, BufferUsageARB.StaticDraw);
				}
			}
			_stUploads++; _stUploadVerts += g.Vertices;
			if (g.Restore != null) g.Packed = null;
			return m;
		}

		// hooks read the uv and the texture of solid parts: a copy of the vertices for the palette, as float objects have it.
		// false when the palette is full
		private byte[] _cellBytes = Array.Empty<byte>();
		private bool PaletteCells(MeshGeometry g, byte[] bytes) {
			if (_cellBytes.Length < bytes.Length) _cellBytes = new byte[bytes.Length];
			bytes.CopyTo(_cellBytes, 0);
			foreach (var p in g.Parts) {
				if (!p.Solid || p.Count <= 0) continue;
				if (!_palette.UvOf(p.Rgb, out float u, out float v)) return false;
				int cell = (int)(u * ColorPalette.Side) | (int)(v * ColorPalette.Side) << 16;
				for (int i = p.First; i < p.First + p.Count; i++)
					System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(_cellBytes.AsSpan(VertexPack.AttrAt(g.Vertices, g.VertexAt(i))), cell);
			}
			return true;
		}

		// an object that shows a mesh: its batches, no vertices of its own
		private ObjCache EnsureMeshObj(SceneObject o, ObjCache c) {
			var g = o.Mesh!;
			var m = Skins(o) && EnsureSkin(g) is { } skin ? skin : EnsureMesh(g);
			if (c.Mesh == m && c.Version == o.GeomVersion && c.MeshCells == m.Cells) return c;
			if (c.Vbo != 0) { FreeBuffers(c); c.Vbo = 0; c.Ring = null; }
			if (c.Mesh == null) c.PieceVersion = int.MinValue;
			c.Mesh = m; c.MeshCells = m.Cells; c.Version = o.GeomVersion; c.Serial++;
			c.Bytes = 0; c.Regions = null; c.Cells = false;
			c.Folded.Clear(); c.Batches.Clear();
			for (int i = 0; i < (o.MeshParts?.Length ?? g.Parts.Length); i++) {
				int at = o.MeshParts?[i] ?? i;
				ref var p = ref g.Parts[at];
				if (p.Count <= 0) continue;
				if (p.Solid && c.Batches.Count > 0 && o.PartLooks == null && m is not SkinMesh) {
					var last = c.Batches[^1];
					if ((last.Mode == SOLID || last.Pal) && last.Start + last.Count == p.First && last.Cull == p.Cull && g.Parts[last.Part].Turned == p.Turned && g.Parts[last.Part].Material == p.Material) {
						last.Count += p.Count;
						c.Batches[^1] = last;
						continue;
					}
				}
				int texture = o.MeshTex != null && (uint)p.Texture < (uint)o.MeshTex.Length ? o.MeshTex[p.Texture] : -1;
				c.Batches.Add(new OBatch { Mode = p.Solid && !m.Cells ? SOLID : 1, TexId = !p.Solid ? texture : m.Cells ? PAL_TEX : 0, Pal = p.Solid && m.Cells, Start = p.First, Count = p.Count, Part = at, Cull = p.Cull, Su = m.Sizes?[at].U ?? 0, Sv = m.Sizes?[at].V ?? 0 });
			}
			return c;
		}

		private void SendUnpack(int unpack, SceneObject o) {
			if (_skinBound != null) return;   // by part, SendSkin
			var g = o.Mesh!.Grid; float sign = o.MeshMirror ? -1 : 1;
			Uniform4(unpack, sign * g.X, sign * g.Y, sign * g.Z, sign * g.Step);
		}
		// cells: the part holds the uv of its palette cell
		private void SendUv(int unpack, in MeshPart p, bool cells = false) {
			const float half = 0.5f / ColorPalette.Side, step = 1f / ColorPalette.Side;
			if (cells) Uniform4(unpack, half, half, step, 0f);
			else Uniform4(unpack, p.Uo, p.Vo, p.UvStep, p.Solid ? 1f : p.Wide ? 2f : 0f);
		}

		// back faces of parts loaded with cull; off again after each object
		private bool _culls, _cullTurned;
		private void Cull(Lua3DScene s, SceneObject o, bool on, bool turned = false) {
			if (on == _culls && turned == _cullTurned) return;
			_culls = on; _cullTurned = turned;
			if (!on) { Gl.Disable(EnableCap.CullFace); Gl.FrontFace(FrontFaceDirection.Ccw); return; }
			// uSy is negative: a glTF front face is counter-clockwise on screen while nothing mirrors
			double camera = s._Rx * (s._Uy * s._Fz - s._Uz * s._Fy) + s._Ry * (s._Uz * s._Fx - s._Ux * s._Fz) + s._Rz * (s._Ux * s._Fy - s._Uy * s._Fx);
			bool flip = camera < 0 ^ Mirrors(o.Transform) ^ o.MeshMirror ^ turned;
			Gl.Enable(EnableCap.CullFace); Gl.CullFace(TriangleFace.Back);
			Gl.FrontFace(flip ? FrontFaceDirection.CW : FrontFaceDirection.Ccw);
		}
		internal static bool Mirrors(double[]? t) => t != null
			&& t[0] * (t[5] * t[10] - t[6] * t[9]) - t[1] * (t[4] * t[10] - t[6] * t[8]) + t[2] * (t[4] * t[9] - t[5] * t[8]) < 0;

		private unsafe void MeshTriangles(ref DrawCount category, MeshCache m, int start, int count, int instances = 1) {
			CountDraw(ref category, count * instances);
			if (m.IndexBytes == 0) {
				if (instances == 1) Gl.DrawArrays(PrimitiveType.Triangles, start, (uint)count);
				else Gl.DrawArraysInstanced(PrimitiveType.Triangles, start, (uint)count, (uint)instances);
				return;
			}
			var type = m.IndexSize == 2 ? DrawElementsType.UnsignedShort : DrawElementsType.UnsignedInt;
			void* at = (void*)((nint)start * m.IndexSize);
			if (instances == 1) Gl.DrawElements(PrimitiveType.Triangles, (uint)count, type, at);
			else Gl.DrawElementsInstanced(PrimitiveType.Triangles, (uint)count, type, at, (uint)instances);
		}

		private void FreeMesh(MeshCache m) {
			FreeBuffers(m);
			if (m.Ebo != 0) Gl.DeleteBuffer(m.Ebo);
		}
		internal void DropMesh(MeshGeometry g) { if (_meshes.Remove(g, out var m)) FreeMesh(m); }
		private void FreeMeshes() {
			foreach (var m in _meshes.Values) FreeMesh(m);
			_meshes.Clear();
			FreeSkins();
		}
		// free what no object showed at two prunes in a row
		private void PruneMeshes(Lua3DScene s) {
			PruneSkins(s);
			if (_meshes.Count == 0) return;
			var shown = new HashSet<MeshGeometry>();
			foreach (var o in s._objects.Values) {
				if (o.Mesh != null) shown.Add(o.Mesh);
				if (o.Lods != null) foreach (var level in o.Lods.Meshes) shown.Add(level.Geometry);
			}
			foreach (var o in PlantStands(s)) if (o.Mesh != null) shown.Add(o.Mesh);
			foreach (var (g, m) in _meshes) {
				if (m.Keep || shown.Contains(g)) m.Idle = false;
				else if (!m.Idle) m.Idle = true;
				else { FreeMesh(m); _meshes.Remove(g); }
			}
		}
		private long MeshStorage() {
			long bytes = SkinStorage();
			foreach (var m in _meshes.Values) bytes += (long)m.Bytes * (m.Ring?.Length ?? 1) + m.IndexBytes;
			return bytes;
		}
	}
}
