using System;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// textures beside the pages: reflection table, environment picture and its cells
	internal sealed partial class GpuRaytracer {
		private const int EnvUnit = 1, CellsUnit = 2, LutUnit = 3;
		private readonly RtEnvironment _env = new();
		private uint _lutTex, _envTex, _cellsTex;
		private int _envRev;

		private void FreeTables() {
			foreach (uint t in new[] { _lutTex, _envTex, _cellsTex }) if (t != 0) Gl.DeleteTexture(t);
			_lutTex = _envTex = _cellsTex = 0;
		}

		private unsafe void UploadTables() {
			if (_lutTex == 0 && _rt.HasRoughMetal) {
				fixed (Half* p = ReflectionTable.Get()) _lutTex = Table(InternalFormat.Rgba16f, ReflectionTable.SIZE, ReflectionTable.SIZE, PixelType.HalfFloat, p, GLEnum.Linear, GLEnum.ClampToEdge);
			}
			if (!_env.On || _envTex != 0 && _envRev == _env.Rev) return;
			if (_envTex != 0) Gl.DeleteTexture(_envTex);
			if (_cellsTex != 0) Gl.DeleteTexture(_cellsTex);
			_envRev = _env.Rev;
			var half = Array.ConvertAll(_env.Pixels, v => (Half)v);
			fixed (Half* p = half) _envTex = Table(InternalFormat.Rgba16f, _env.Width, _env.Height, PixelType.HalfFloat, p, GLEnum.Linear, GLEnum.Repeat);
			fixed (float* p = _env.Cells) _cellsTex = Table(InternalFormat.Rgba32f, RtEnvironment.CellsX, RtEnvironment.CellsY + 1, PixelType.Float, p, GLEnum.Nearest, GLEnum.ClampToEdge);
		}
		private unsafe uint Table(InternalFormat format, int w, int h, PixelType type, void* pixels, GLEnum filter, GLEnum wrap) {
			uint t = Gl.GenTexture();
			Gl.BindTexture(TextureTarget.Texture2D, t);
			Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)format, (uint)w, (uint)h, 0, PixelFormat.Rgba, type, pixels);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)filter);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)filter);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)wrap);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
			return t;
		}

		private void SetTables(uint p) {
			Gl.Uniform1(U(p, "uEnvMap"), EnvUnit); Gl.Uniform1(U(p, "uEnvCells"), CellsUnit); Gl.Uniform1(U(p, "uLut"), LutUnit);
			Gl.Uniform4(U(p, "uEnvP"), (float)_env.Cos, (float)_env.Sin, _env.On ? (float)_env.Strength : -1, (float)_env.Diffuse);
		}
		private void BindTables() {
			Gl.ActiveTexture(TextureUnit.Texture0 + EnvUnit); Gl.BindTexture(TextureTarget.Texture2D, _envTex);
			Gl.ActiveTexture(TextureUnit.Texture0 + CellsUnit); Gl.BindTexture(TextureTarget.Texture2D, _cellsTex);
			Gl.ActiveTexture(TextureUnit.Texture0 + LutUnit); Gl.BindTexture(TextureTarget.Texture2D, _lutTex);
			Gl.ActiveTexture(TextureUnit.Texture0);
		}
	}
}
