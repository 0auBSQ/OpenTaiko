using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	internal sealed partial class GpuRasterizer {
		private readonly Dictionary<(string Vertex, string Fragment), uint> _styles = new();
		private readonly Dictionary<(uint Program, string Name), int> _locations = new();
		private readonly HashSet<uint> _customStyles = new();
		private int _styleRevision = -1;
		private bool _styleInstances;

		private int Location(uint program, string name) {
			if (!_locations.TryGetValue((program, name), out int loc))
				_locations[(program, name)] = loc = Gl.GetUniformLocation(program, name);
			return loc;
		}

		private void BindInputs(Lua3DScene s, uint program, Lua3DScene.ShaderInputs inputs, int unit) {
			foreach (var (name, v) in inputs.Values) {
				int loc = Location(program, name);
				if (loc < 0) continue;
				switch (v.Size) {
					case 1: Uniform1(loc, v.X); break;
					case 2: Uniform2(loc, v.X, v.Y); break;
					case 3: Uniform3(loc, v.X, v.Y, v.Z); break;
					case 4: Uniform4(loc, v.X, v.Y, v.Z, v.W); break;
				}
			}
			if (inputs.Textures.Count == 0 && inputs.Detached.Count == 0) return;
			foreach (var name in inputs.Detached) Uniform1(Location(program, name), 0);
			foreach (var (name, id) in inputs.Textures) {
				int loc = Location(program, name);
				if (loc < 0) continue;
				Gl.ActiveTexture(TextureUnit.Texture0 + unit);
				BindTexture(TexFor(s, id));
				Uniform1(loc, unit++);
			}
			Gl.ActiveTexture(TextureUnit.Texture0);
		}

		private void BindStyle(Lua3DScene s, uint program) {
			if (_customStyles.Contains(program)) BindInputs(s, program, s._styleInputs, 14);
		}

		private void ResetStyles(Lua3DScene? s) {
			if (s != null && _styleRevision == s._styleRevision && _styleInstances == s._instanceProps) return;
			_styleRevision = s?._styleRevision ?? -1;
			_styleInstances = s?._instanceProps ?? false;
			_pre.Clear();
			_extMade = false; _extOk = true;
			_depthMade = false;
			ResetSkins();
			_room = _roomSh = _solidProg = _solidProgSh = _progGrass = 0;
			_roomFailed = _solidProgFailed = _terrFailed = _terrDryFailed = _gtFailed = _gtRootFailed = false;
			_terr = _terrSh = _terrDry = _terrDrySh = null;
			Array.Clear(_cellPrograms);
			_gt = _gtSh = _gtRoot = _gtRootSh = null;
			if (s != null && _styles.Count < 32) return;
			foreach (uint program in _customStyles) {
				_lgLocs.Remove(program);
				Gl.DeleteProgram(program);
			}
			_styles.Clear();
			_customStyles.Clear();
			_locations.Clear();
		}

		// false: no hook changes these sources
		private static bool Styled(Lua3DScene s, string target, string vs, string fs, out string vertex, out string fragment) {
			vertex = vs; fragment = fs;
			if (s._hooks.Count == 0) return false;
			fragment = ShaderSources.Compose(s, target, fs);
			if (target == "world" && TakesGridUnit(s)) fragment = fragment.Replace(VOLUME, "");
			if (target is "card" or "world") vertex = ShaderSources.Compose(s, target + "Vertex", vs);
			if (target == "depth" && s.BendsShadows) vertex = ShaderSources.Compose(s, "worldVertex", BentVertex);
			if (target == "skinDepth" && s.BendsShadows) vertex = ShaderSources.Compose(s, "worldVertex", Skinned(BentVertex));
			return fragment != fs || vertex != vs;
		}

		private uint StyleProgram(Lua3DScene s, string target, string vs, string fs) {
			if (!Styled(s, target, vs, fs, out string vertex, out string fragment)) return CachedProg(vs, fs);
			var key = (vertex, fragment);
			if (_styles.TryGetValue(key, out uint program)) return program;
			try {
				long start = Stopwatch.GetTimestamp();
				program = OwnProgram(Ascii(vertex), Ascii(fragment));
				_customStyles.Add(program);
				Trace.TraceInformation($"style {target} linked in {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F2} ms");
			} catch (Exception e) {
				string hooks = string.Join(", ", s._hooks.Keys.Where(k => k.Target == target || k.Target == target + "Vertex")
					.Select(k => k.Target + "." + k.Hook));
				LastShaderError = $"style {target} (default lighting, {hooks}): {e.Message}";
				Trace.TraceError(LastShaderError);
				program = CachedProg(vs, fs);
			}
			_styles.Add(key, program);
			return program;
		}
	}
}
