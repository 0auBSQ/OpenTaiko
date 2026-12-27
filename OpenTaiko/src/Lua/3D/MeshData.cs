using System;

namespace OpenTaiko {
	// one draw range of a mesh
	internal struct MeshPart {
		public int First, Count;          // index range, or vertex range without indices; multiples of 3
		public int Texture;               // slot of the object's texture list, -1 none
		public bool Solid; public int Rgb;   // Solid: colour in the vertices, Rgb for the CPU side
		public float Uo, Vo, UvStep; public bool Wide;
		public float U2o, V2o, Uv2Step;
		public int Material;              // -1 none
		public bool Cull, Flat;           // Flat: one normal per triangle
		public MatBits Lacks;             // of the mesh's Has
		public bool Turned;               // a mirroring node turned the winding
		public float MinX, MinY, MinZ, MaxX, MaxY, MaxZ;

		public readonly (float U, float V, float Step, bool Wide) Uv => (Uo, Vo, UvStep, Wide);
		public readonly (float U, float V, float Step, bool Wide) Uv2 => (U2o, V2o, Uv2Step, false);
	}

	// packed vertices (VertexPack), shared by any number of objects
	internal sealed class MeshGeometry {
		public int Vertices, Version;
		private VertexPack.Grid _grid;
		public VertexPack.Grid Grid { get { CatchUp(); return _grid; } set => _grid = value; }
		internal SkinPose? Skin;           // set: the vertex shader can pose it
		internal bool Behind;             // Packed and the exact boxes wait for a reader
		private void CatchUp() {
			if (!Behind) return;
			lock (this) { if (Behind) { Skin!.Set.Write(this, Skin); Behind = false; } }
		}
		public byte[]? Packed;            // null once uploaded when Restore is set
		public ushort[]? Index16; public uint[]? Index32;   // both null: not indexed
		public MeshPart[] Parts = Array.Empty<MeshPart>();
		public bool Moves;                // new vertices nearly every frame
		internal MatBits Has;             // of Tangents, Uv2, VColor
		public Func<MeshGeometry, byte[]>? Restore;
		private WeakReference<byte[]>? _restored;

		public int Triangles => (Index16?.Length ?? Index32?.Length ?? Vertices) / 3;
		public Array? Indices => (Array?)Index16 ?? Index32;
		public byte[] Bytes() {
			CatchUp();
			if (Packed != null) return Packed;
			if (_restored != null && _restored.TryGetTarget(out var kept)) return kept;
			var bytes = Restore?.Invoke(this) ?? Array.Empty<byte>();
			_restored = new(bytes);
			return bytes;
		}

		public int VertexAt(int position) => Index16 != null ? Index16[position] : Index32 != null ? (int)Index32[position] : position;
		public void Corner(int tri, int k, out double x, out double y, out double z) {
			var p = VertexPack.ReadPosition(Bytes().AsSpan(VertexAt(tri * 3 + k) * VertexPack.PosBytes), Grid);
			x = p.X; y = p.Y; z = p.Z;
		}

		/// <summary>Box of the object's parts in its own space; false without triangles.</summary>
		public bool Box(SceneObject o, out double x0, out double y0, out double z0, out double x1, out double y1, out double z1) {
			x0 = y0 = z0 = double.MaxValue; x1 = y1 = z1 = double.MinValue;
			for (int i = 0; i < (o.MeshParts?.Length ?? Parts.Length); i++) {
				ref var p = ref Parts[o.MeshParts?[i] ?? i];
				if (p.Count <= 0) continue;
				x0 = Math.Min(x0, p.MinX); y0 = Math.Min(y0, p.MinY); z0 = Math.Min(z0, p.MinZ);
				x1 = Math.Max(x1, p.MaxX); y1 = Math.Max(y1, p.MaxY); z1 = Math.Max(z1, p.MaxZ);
			}
			if (x0 > x1) { x0 = y0 = z0 = x1 = y1 = z1 = 0; return false; }
			if (o.MeshMirror) (x0, y0, z0, x1, y1, z1) = (-x1, -y1, -z1, -x0, -y0, -z0);
			return true;
		}

		/// <summary>Writes the object's triangles as doubles, for readers of SceneObject.D and VN.</summary>
		public void Expand(SceneObject o, ReadOnlySpan<int> textures) {
			var bytes = Bytes();
			var d = new double[o.N * PrimLayout.TexTriStride];
			var vn = o.VnOn ? new double[o.N * 12] : null;
			ModelPlacement.Light(o.ShadeYaw, out double lx, out double ly, out double lz);
			double sign = o.MeshMirror ? -1 : 1;
			int k = 0, j = 0;
			for (int i = 0; i < (o.MeshParts?.Length ?? Parts.Length); i++) {
				ref var part = ref Parts[o.MeshParts?[i] ?? i];
				int texture = (uint)part.Texture < (uint)textures.Length ? textures[part.Texture] : -1;
				for (int at = part.First; at < part.First + part.Count; at += 3) {
					double shade = 0;
					for (int c = 0; c < 3; c++, j += 4) {
						int v = VertexAt(at + c), a = VertexPack.AttrAt(Vertices, v), q = k + c * 5;
						var p = VertexPack.ReadPosition(bytes.AsSpan(v * VertexPack.PosBytes), Grid);
						var n = VertexPack.Normal(BitConverter.ToUInt32(bytes, a + 8));
						d[q] = sign * p.X; d[q + 1] = sign * p.Y; d[q + 2] = sign * p.Z;
						if (!part.Solid) (d[q + 3], d[q + 4]) = VertexPack.Uv(part.Uv, BitConverter.ToUInt64(bytes, a));
						double lit = o.MeshShade ? 0.5 + 0.5 * Math.Abs(n.X * lx + n.Y * ly + n.Z * lz) : 1;
						shade += lit;
						if (vn == null) continue;
						vn[j] = lit; vn[j + 1] = n.X; vn[j + 2] = n.Y; vn[j + 3] = n.Z;
					}
					d[k + PrimLayout.TexTriTex] = texture; d[k + PrimLayout.TexTriShade] = shade / 3;
					k += PrimLayout.TexTriStride;
				}
			}
			o.Data = d; o.VN = vn;
		}
	}

	// triangles of an object's parts in draw order
	internal struct MeshReader {
		private readonly SceneObject _o;
		private int _part, _at;
		public int Start, Texture;        // index position, texture slot
		public MeshReader(SceneObject o) { _o = o; _part = -1; _at = 0; Start = Texture = 0; }
		/// <summary>The next triangle's corners into d, laid out as a textured triangle.</summary>
		public bool Next(double[] d) {
			var mesh = _o.Mesh!; var picked = _o.MeshParts;
			int count = picked?.Length ?? mesh.Parts.Length;
			while (_part < 0 || _at >= mesh.Parts[picked?[_part] ?? _part].Count) {
				if (++_part >= count) return false;
				_at = 0;
			}
			ref var part = ref mesh.Parts[picked?[_part] ?? _part];
			Start = part.First + _at; Texture = part.Solid ? int.MinValue : part.Texture;
			_at += 3;
			for (int c = 0; c < 3; c++) {
				mesh.Corner(Start / 3, c, out double x, out double y, out double z);
				if (_o.MeshMirror) { x = -x; y = -y; z = -z; }
				d[c * 5] = x; d[c * 5 + 1] = y; d[c * 5 + 2] = z;
			}
			return true;
		}
	}
}
