using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Silk.NET.OpenGLES;

namespace OpDk {
	// custom code of materials: params, moved shadows, errors
	internal sealed partial class GpuRasterizer {
		private sealed class UserBlock { internal uint Buffer; internal int Code, Rev = -1, ObjRev = -1; }
		private uint _lookUser;            // buffer at BLOCK_USER in this pass

		/// <summary>The snippets the picture shows: the newest, or the last that worked.</summary>
		private MaterialCode? CodeShown(Material m) {
			var code = m.Snippets;
			return code != null && _lookData.TryGetValue(m, out var d) && d.BadCode == code.Id ? d.Good : code;
		}

		// ── User block ──
		private void BindUser(SceneObject o, ObjCache c, Material m, MaterialCode code) {
			if (code.Bytes == 0) return;
			bool own = false;
			if (o.Params != null) foreach (string name in o.Params.Keys) own |= code.Params.ContainsKey(name);
			UserBlock? b;
			if (!own) b = DataFor(m).User ??= new();
			else if (!(c.Users ??= new()).TryGetValue(m, out b)) c.Users[m] = b = new();
			int objRev = own ? o.ParamRev : 0;
			if (b.Buffer == 0) b.Buffer = Gl.GenBuffer();
			if (b.Code != code.Id || b.Rev != m.ParamRev || b.ObjRev != objRev) {
				b.Code = code.Id; b.Rev = m.ParamRev; b.ObjRev = objRev;
				SendBlock(b.Buffer, m.UserBlock(own ? o.Params : null, code));
			}
			if (b.Buffer == _lookUser) return;
			_lookUser = b.Buffer;
			Gl.BindBufferBase(BufferTargetARB.UniformBuffer, BLOCK_USER, b.Buffer);
		}
		private void FreeUsers(ObjCache c) {
			if (c.Users == null) return;
			foreach (var b in c.Users.Values) Gl.DeleteBuffer(b.Buffer);
			c.Users = null;
		}
		private void DropUsers(Material m, LookData? d) {
			if (d?.User != null) Gl.DeleteBuffer(d.User.Buffer);
			foreach (var c in _cache.Values) if (c.Users != null && c.Users.Remove(m, out var b)) Gl.DeleteBuffer(b.Buffer);
			if (_lookErrorOf == m) ForgetLookError();
		}

		// ── errors ──
		private string _lookError = "";
		private Material? _lookErrorOf;
		private int _lookErrorCode;
		private void LookFailed(Material m, string log, string about = "") {
			string text = MaterialKeys.CompileError(m.Name, log) + about;
			if (text != LastShaderError) Trace.TraceError(text);
			LastShaderError = _lookError = text;
			_lookErrorOf = m; _lookErrorCode = m.CodeId;
		}
		// once the code changed
		private void ForgetLookError() {
			if (LastShaderError == _lookError) LastShaderError = "";
			_lookErrorOf = null; _lookError = "";
		}

		// ── shadows of moved vertices ──
		private readonly Dictionary<int, LookDepth> _lookDepths = new(), _lookDepthsSkin = new();   // by ShadowId, its complement with a displacement map
		private static string ShadowVertex(MaterialCode code, bool pushed) {
			string src = pushed ? PushedVertex : LookDepthVertex;
			int at = src.IndexOf('\n') + 1;
			return Ascii(code.Insert(src[..at] + "#define SLOT_POSITION\n" + src[at..], false));
		}
		private static string ShadowFragment => Ascii(ShaderSources.Full("depth_mat.frag"));

		// null: this material casts its unmoved shape
		private LookDepth? MovedDepth(Material? m, out MaterialCode? code, bool skinned = false) {
			code = m?.Snippets == null ? null : CodeShown(m);
			if (code == null || code.ShadowId == 0) return m?.Displaces == true ? PushedDepth(m, skinned) : null;
			if (DepthOf(m!, code, skinned) is { } d) return d;
			code = DataFor(m!).Good;   // the look may still be on its way to the same error
			return code != null && code.ShadowId != 0 ? DepthOf(m!, code, skinned) : m!.Displaces ? PushedDepth(m, skinned) : null;
		}
		private LookDepth? DepthOf(Material m, MaterialCode code, bool skinned) {
			var depths = skinned ? _lookDepthsSkin : _lookDepths;
			bool pushed = m.Displaces; int id = pushed ? ~code.ShadowId : code.ShadowId;
			if (!depths.TryGetValue(id, out var d)) {
				depths[id] = d = new LookDepth();
				try {
					if (code.Error != "") throw new InvalidOperationException(code.Error);
					d.Id = OwnProgram(skinned ? Skinned(ShadowVertex(code, pushed)) : ShadowVertex(code, pushed), ShadowFragment);
					LocateDepth(d);
				} catch (Exception e) { LookFailed(m, e.Message, " (shadow)"); }
			}
			return d.Id == 0 ? null : d;
		}
		private bool Moves(SceneObject o, ObjCache c) {
			foreach (var bt in c.Batches) if (MovedDepth(LookOf(o, bt), out _, c.Mesh is SkinMesh) != null) return true;
			return false;
		}
		// everything the position code reads besides the mesh
		private static ulong MovedHash(Scene3D s, SceneObject o, Material m, MaterialCode? code, LookDepth d, ulong h) {
			ulong at = PushedHash(s, m, h);
			if (code == null || code.ShadowId == 0) return at;
			at = Mix(at, (uint)code.ShadowId);
			void Add(double v) => at = Mix(at, (ulong)BitConverter.DoubleToInt64Bits(v));
			foreach (string name in code.Moving) foreach (float v in m.ParamNow(name, o.Params, code)) Add(v);
			if (d.Time >= 0) Add((float)s._shaderTime);
			if (d.SeesCamera) { Add(s._camX); Add(s._camY); Add(s._camZ); Add(s._Rx); Add(s._Ry); Add(s._Rz); Add(s._Fx); Add(s._Fy); Add(s._Fz); }
			return at;
		}

		// ── start-up and end of life ──
		private void WantCode(MaterialCode? code, bool shadows, bool pushed) {
			if (!_codeAsked.Add((code?.ShadowId ?? 0, pushed))) return;
			if (shadows && pushed && code is not { ShadowId: not 0 } && _pushDepth == null) Want(PushedVertex, ShadowFragment);
			if (shadows && code is { ShadowId: not 0, Error: "" } && !_lookDepths.ContainsKey(pushed ? ~code.ShadowId : code.ShadowId)) Want(ShadowVertex(code, pushed), ShadowFragment, own: true);
		}
		private void DropCode(Func<int, bool> gone) {
			foreach (var key in _lookPrograms.Keys.Where(k => k.Code != 0 && gone(k.Code)).ToList()) {
				_lookPrograms.Remove(key, out var p);
				if (p!.Id == 0) continue;
				Gl.DeleteProgram(p.Id); _lookLinked--;
				if (!key.Has(MatBits.Prepass)) _lookMixes--;
			}
			foreach (var depths in new[] { _lookDepths, _lookDepthsSkin }) foreach (int id in depths.Keys.Where(k => gone(k < 0 ? ~k : k)).ToList()) {
				depths.Remove(id, out var d);
				if (d!.Id != 0) Gl.DeleteProgram(d.Id);
			}
		}
		// programs of snippets no material has any more
		private void PruneCode(Scene3D s) {
			if (_lookDepths.Count + _lookDepthsSkin.Count == 0 && !_lookPrograms.Keys.Any(k => k.Code != 0)) return;
			var used = new HashSet<int>();
			foreach (var m in s._looks) {
				if (m == null) continue;
				if (m.Snippets is { } now) { used.Add(now.Id); used.Add(now.ShadowId); }
				if (_lookData.TryGetValue(m, out var d) && d.Good is { } good) { used.Add(good.Id); used.Add(good.ShadowId); }
			}
			DropCode(id => !used.Contains(id));
		}
	}
}
