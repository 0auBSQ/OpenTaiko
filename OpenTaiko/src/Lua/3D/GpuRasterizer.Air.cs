using System;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// height fog: a switch in every scene program, a block for materials
	internal sealed partial class GpuRasterizer {
		private const uint BLOCK_AIR = 7;
		private bool _airOn;              // the programs have AIR_FOG
		private uint _airBlock, _progAirSky;
		private readonly float[] _airRows = new float[24];
		private FrameLoc _airFrame; private int _airRes, _airR, _airU;

		// after #version
		private string WithAir(string src) => _airOn ? src.Insert(src.IndexOf('\n') + 1, _volOn ? "#define AIR_FOG\n" + VOLUME : "#define AIR_FOG\n") : src;
		private string ParticleVertex => WithAir(VSP);
		private string SurfacePrelude => _airOn ? SURF_PRELUDE + "#define AIR_FOG\n" + (_volOn ? VOLUME : "") + Ascii(ShaderSources.Get("airfog.glsl")) : SURF_PRELUDE;
		private string AirSkySource => Colored(ShaderSources.Get("airsky.frag"));

		private void SendAir(int at, Lua3DScene s, bool linear) {
			if (at < 0 || !s.HasAir) return;
			FillAir(s, linear);
			Uniform4(at, 6u, (ReadOnlySpan<float>)_airRows);
		}
		// with the other blocks of a pass
		private void WriteAirBlock(Lua3DScene s) {
			if (!_airOn || !s.HasAir) return;
			FillAir(s, LitLinear);
			if (_airBlock == 0) _airBlock = Gl.GenBuffer();
			if (_volOn) { FillGridRows(s, LitLinear); SendBlock(_airBlock, _airWide); } else SendBlock(_airBlock, _airRows);
		}
		private void BindAirBlock() { if (_airOn && _airBlock != 0) Gl.BindBufferBase(BufferTargetARB.UniformBuffer, BLOCK_AIR, _airBlock); }

		// over the sky shader's picture, on the pixels it filled
		private void DrawAirSky(Lua3DScene s, int w, int h) {
			if (!_airOn || s.Air is not { Sky: > 0, Density: > 0, Amount: > 0 }) return;
			if (_progAirSky == 0) {
				_progAirSky = CachedProg(Ascii(VSSKY), AirSkySource);
				_airFrame = FrameLoc.Of(Gl, _progAirSky);
				_airRes = Gl.GetUniformLocation(_progAirSky, "uRes"); _airR = Gl.GetUniformLocation(_progAirSky, "uSkyR"); _airU = Gl.GetUniformLocation(_progAirSky, "uSkyU");
			}
			GlPass.Backdrop(Gl);
			Gl.Enable(EnableCap.Blend); GlPass.BlendOver(Gl);
			UseProgram(_progAirSky); UseVao(_vaoPost);
			SetOut(_airFrame.Out, _out);
			SendAir(_airFrame.Air, s, LitLinear);
			Uniform2(_airRes, (float)w, (float)h);
			double x = s._w / (2.0 * s._scale), y = -s._h / (2.0 * s._scale);
			Uniform3(_airR, (float)(s._Rx * x), (float)(s._Ry * x), (float)(s._Rz * x));
			Uniform3(_airU, (float)(s._Ux * y), (float)(s._Uy * y), (float)(s._Uz * y));
			Triangles(ref _counts.Sky, 0, 3);
			Gl.Disable(EnableCap.Blend);
		}

		private void FreeAir() {
			if (_airBlock != 0) { Gl.DeleteBuffer(_airBlock); _airBlock = 0; }
			_progAirSky = 0;   // shared
		}
	}
}
