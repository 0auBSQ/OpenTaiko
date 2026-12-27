using System;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// vertex layouts
	internal sealed partial class GpuRasterizer {
		// floats per attribute, packed in this order
		private static readonly int[] MeshFormat = { 3, 2, 1, 3 }, BladeFormat = { 3, 2, 1 }, CellFormat = { 3, 3, 3, 3, 3 }, CardFormat = { 4 };

		// ES 3.1: one call per buffer change; ES 3.0: every attribute again
		private bool _splitFormat;

		// divisor 1 = one step per instance
		private uint MakeVao(int[] format, uint divisor) {
			uint vao = Gl.GenVertexArray();
			Gl.BindVertexArray(vao);
			uint at = 0;
			for (uint i = 0; i < format.Length; i++) {
				Gl.EnableVertexAttribArray(i);
				if (_splitFormat) {
					Gl.VertexAttribFormat(i, format[i], VertexAttribType.Float, false, at * sizeof(float));
					Gl.VertexAttribBinding(i, 0);
				} else Gl.VertexAttribDivisor(i, divisor);
				at += (uint)format[i];
			}
			// unread in this layout, but slower per draw when left off (gl)
			if (_splitFormat && format == MeshFormat) { Gl.EnableVertexAttribArray(4); Gl.VertexAttribFormat(4, 4, VertexAttribType.UnsignedByte, true, 0); Gl.VertexAttribBinding(4, 0); }
			if (_splitFormat) Gl.VertexBindingDivisor(0, divisor);
			Gl.BindVertexArray(0);
			_boundVao = 0;
			return vao;
		}

		// positions from binding 0, the other attributes from binding 1
		private uint MakePackedVao(bool all) {
			uint vao = Gl.GenVertexArray();
			Gl.BindVertexArray(vao);
			for (uint i = 0; i < (all ? 5u : 1u); i++) {
				Gl.EnableVertexAttribArray(i);
				if (!_splitFormat) continue;
				var (size, type, at) = PackedFormat[i];
				Gl.VertexAttribFormat(i, size, (VertexAttribType)type, true, at);
				Gl.VertexAttribBinding(i, i == 0 ? 0u : 1u);
			}
			Gl.BindVertexArray(0);
			_boundVao = 0;
			return vao;
		}
		// VertexPack: position and tangent; uv, uv2, normal, colour
		private static readonly (int Size, GLEnum Type, uint At)[] PackedFormat = {
			(4, GLEnum.UnsignedShort, 0), (2, GLEnum.UnsignedShort, 0), (2, GLEnum.UnsignedShort, 4), (2, GLEnum.Short, 8), (4, GLEnum.UnsignedByte, 12)
		};
		private uint _vaoMesh, _vaoMeshPos;

		// bind the buffers of a packed mesh; depth: positions only. vao: another one of the same layout
		private unsafe void BindMesh(MeshCache m, bool depth, uint vao = 0) {
			_skinBound = vao != 0 ? null : m as SkinMesh;
			if (_skinBound != null) { depth = false; BindSkin(_skinBound); } else UseVao(vao != 0 ? vao : depth ? _vaoMeshPos : _vaoMesh);
			nint attributes = VertexPack.AttrAt(m.Vertices, 0);
			if (_splitFormat) {
				Gl.BindVertexBuffer(0, m.Vbo, 0, VertexPack.PosBytes);
				if (!depth) Gl.BindVertexBuffer(1, m.Vbo, attributes, VertexPack.AttrBytes);
			} else {
				Gl.BindBuffer(BufferTargetARB.ArrayBuffer, m.Vbo);
				for (uint i = 0; i < (depth ? 1u : 5u); i++) {
					var (size, type, at) = PackedFormat[i];
					Gl.VertexAttribPointer(i, size, (VertexAttribPointerType)type, true, i == 0 ? VertexPack.PosBytes : (uint)VertexPack.AttrBytes, (void*)(i == 0 ? 0 : attributes + (nint)at));
				}
			}
			if (m.IndexBytes > 0) Gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, m.Ebo);   // kept by the vertex array
		}

		private const uint UNKNOWN_VAO = uint.MaxValue;
		private uint _boundVao = UNKNOWN_VAO;
		internal static bool CheckVao;   // tests: throw when another vertex array is bound
		private void ForgetVao() => _boundVao = UNKNOWN_VAO;
		private void UseVao(uint vao) {
			if (CheckVao && _boundVao != UNKNOWN_VAO && (uint)Gl.GetInteger(GLEnum.VertexArrayBinding) is var bound && bound != _boundVao)
				throw new InvalidOperationException($"vertex array {bound} is bound, expected {_boundVao}");
			if (vao == _boundVao) return;
			_boundVao = vao;
			Gl.BindVertexArray(vao);
		}

		// point the bound vertex array at a buffer, from vertex (or instance) `first` on
		private unsafe void BindVertices(int[] format, uint vbo, int first, int stride) {
			nint offset = (nint)first * stride * sizeof(float);
			uint bytes = (uint)(stride * sizeof(float));
			if (_splitFormat) { Gl.BindVertexBuffer(0, vbo, offset, bytes); return; }
			Gl.BindBuffer(BufferTargetARB.ArrayBuffer, vbo);
			for (uint i = 0; i < format.Length; i++) {
				Gl.VertexAttribPointer(i, format[i], VertexAttribPointerType.Float, false, bytes, (void*)offset);
				offset += format[i] * sizeof(float);
			}
		}
		private void Bind3D(uint vbo) { UseVao(_vao); BindVertices(MeshFormat, vbo, 0, STRIDE); }
	}
}
