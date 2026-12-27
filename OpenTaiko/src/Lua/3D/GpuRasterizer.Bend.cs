using System;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// shadows of vertices moved by a Bend hook
	internal sealed partial class GpuRasterizer {
		private bool _bent, _depthMade;   // _progDepth and _progDepthSpr hold the hook
		private uint _restDepth;          // depth program without the hook
		private int _uRestLight, _uRestModel;

		private struct BendLoc {
			public FrameLoc Frame; public int Normal, Tag, Time, Wind, Uv, Uv2, Shade;
			public readonly bool SeesCamera => Frame.Cam >= 0 || Frame.R >= 0 || Frame.U >= 0 || Frame.F >= 0 || Frame.Sx >= 0 || Frame.Sy >= 0 || Frame.A >= 0 || Frame.B >= 0;
		}
		private BendLoc _bend, _bendSpr;

		// world.vert, so a hook finds all it has in the picture
		private static string BentVertex => Ascii(VS.Replace("#version 300 es", "#version 300 es\n#define DEPTH_PASS"));

		// after EnsureDepth: the depth programs this scene needs
		private void BendDepth(Lua3DScene s) {
			if (_depthMade || !_shadowOk) return;
			_depthMade = true;
			bool bent = s.BendsShadows;
			if (bent) {
				EnsureExt(s, true);
				bent = _extMade && _customStyles.Contains(_progExtSh);   // else the picture is drawn without the hook
			}
			if (!bent && !_bent) return;
			_bent = false;
			_progDepthSpr = 0; EnsureDepth();
			if (!bent || !_shadowOk) return;
			uint solid = StyleProgram(s, "depth", VSD, FSD), cut = StyleProgram(s, "depth", VSDS, FSDS);
			if (!_customStyles.Contains(solid) || !_customStyles.Contains(cut)) return;
			_bent = true;
			_restDepth = _progDepth; _uRestLight = _uDLightVP; _uRestModel = _uDModel;
			_progDepth = solid; _progDepthSpr = cut;
			_uDLightVP = Gl.GetUniformLocation(solid, "uLightVP"); _uDModel = Gl.GetUniformLocation(solid, "uModel");
			_uDSLightVP = Gl.GetUniformLocation(cut, "uLightVP"); _uDSModel = Gl.GetUniformLocation(cut, "uModel"); _uDSTex = Gl.GetUniformLocation(cut, "uTex");
			_uDUnpack = Gl.GetUniformLocation(solid, "uUnpack"); _uDSUnpack = Gl.GetUniformLocation(cut, "uUnpack"); _uDSUvUnpack = Gl.GetUniformLocation(cut, "uUvUnpack");
			_bend = BendOf(solid); _bendSpr = BendOf(cut);
		}
		private BendLoc BendOf(uint p) => new() {
			Frame = FrameLoc.Of(Gl, p), Normal = Gl.GetUniformLocation(p, "uNormalMat"), Tag = Gl.GetUniformLocation(p, "uTag"),
			Time = Gl.GetUniformLocation(p, "uTime"), Wind = Gl.GetUniformLocation(p, "uWindDir"),
			Uv = Gl.GetUniformLocation(p, "uUvUnpack"), Uv2 = Gl.GetUniformLocation(p, "uUv2Unpack"), Shade = Gl.GetUniformLocation(p, "uShadeL"),
		};

		// everything the hook reads besides the caster
		private ulong BendState(Lua3DScene s) {
			ulong h = (uint)s._styleRevision;
			void Add(double v) => h = Mix(h, (ulong)BitConverter.DoubleToInt64Bits(v));
			if (_bendSpr.Time >= 0) Add((float)s._shaderTime);
			if (_bendSpr.SeesCamera)
				foreach (double v in stackalloc double[] { s._camX, s._camY, s._camZ, s._Rx, s._Ry, s._Rz, s._Fx, s._Fy, s._Fz, s._scale, s._w, s._h, s._near, _far, s._orthoHeight }) Add(v);
			if (_bendSpr.Wind >= 0 && s._fieldWind) { Add(s._gtP[12]); Add(s._gtP[13]); }
			foreach (var (name, v) in s._styleInputs.Values) {
				if (Location(_progDepthSpr, name) < 0) continue;
				Add(v.X); Add(v.Y); Add(v.Z); Add(v.W);
			}
			foreach (var (name, id) in s._styleInputs.Textures) {
				if (Location(_progDepthSpr, name) < 0) continue;
				Add(id);
				Add(_views.ContainsKey(id) || NamedOf(id) != null ? _frame : s._tex.TryGetValue(id, out var e) ? e.Rev : -1);
			}
			return h;
		}

		// once per bound depth program
		private void BendFrame(Lua3DScene s, uint program, in BendLoc l) {
			SetCamera(l.Frame, s);
			Uniform1(l.Time, (float)s._shaderTime);
			if (s._fieldWind) Uniform2(l.Wind, s._gtP[12], s._gtP[13]);
			BindStyle(s, program);
			BendCaster(l, null, 0);
		}
		private void BendCaster(in BendLoc l, double[]? transform, int tag) {
			UniformMatrix3(l.Normal, 1, false, (ReadOnlySpan<float>)(transform == null ? _ident3 : NormalMatrix(transform, _nmtx)));
			Uniform1(l.Tag, tag);
		}
		// a packed caster with all its hook may read
		private void BendMesh(in BendLoc l, int unpack, SceneObject o) {
			SendUnpack(unpack, o);
			ModelPlacement.Light(o.ShadeYaw, out double x, out double y, out double z);
			Uniform4(l.Shade, (float)x, (float)y, (float)z, o.MeshShade ? 1f : 0f);
		}
		private void BendPart(in BendLoc l, in MeshPart p, bool cells) {
			SendUv(l.Uv, p, cells);
			Uniform4(l.Uv2, p.U2o, p.V2o, p.Uv2Step, 0f);
		}
		// the terrain program has no Bend hook
		private void RestDepth(SceneObject o) {
			UseProgram(_restDepth);
			UniformMatrix4(_uRestLight, 1, false, (ReadOnlySpan<float>)_lightVP);
			UniformMatrix4(_uRestModel, 1, false, (ReadOnlySpan<float>)ModelMatrix(o.Transform));
		}
	}
}
