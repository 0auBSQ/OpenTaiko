using System;
using System.Collections.Generic;

namespace OpenTaiko {
	public partial class Lua3DScene {
		internal sealed class ShaderInputs {
			internal readonly Dictionary<string, (int Size, float X, float Y, float Z, float W)> Values = new();
			internal readonly Dictionary<string, int> Textures = new();
			internal readonly HashSet<string> Detached = new();

			internal void Set(string name, double x, double y, double z, double w) =>
				Values[name] = (double.IsNaN(y) ? 1 : double.IsNaN(z) ? 2 : double.IsNaN(w) ? 3 : 4, (float)x, (float)y, (float)z, (float)w);

			internal void Texture(string name, int id, int limit) {
				if (id < 0) {
					if (Textures.Remove(name)) Detached.Add(name);
					return;
				}
				if (Textures.Count >= limit && !Textures.ContainsKey(name)) throw new ArgumentException($"At most {limit} extra textures");
				Detached.Remove(name);
				Textures[name] = id;
			}
		}

		internal sealed class PostEffect(string name) {
			internal readonly string Name = name;
			internal string Source = "", Blend = "replace";
			internal double Scale;
			internal bool Enabled = true, Opaque;
			internal readonly ShaderInputs Inputs = new();
		}

		internal readonly List<PostEffect> _effects = new();
		internal readonly ShaderInputs _styleInputs = new();
		internal readonly Dictionary<(string Target, string Hook), string> _hooks = new();
		internal int _styleRevision, _postRevision;

		private PostEffect Effect(string name) => _effects.Find(p => p.Name == name)
			?? throw new ArgumentException($"Unknown post pass '{name}'");

		/// <summary>Add or replace a named full-screen shader at the opaque or final scene boundary.</summary>
		public void SetPostPass(string name, string source, double scale = 1, string blend = "replace", string phase = "final") {
			if (string.IsNullOrWhiteSpace(source)) { RemovePostPass(name); return; }
			if (string.IsNullOrWhiteSpace(name) || phase is not ("opaque" or "final") || blend is not ("replace" or "alpha" or "add" or "multiply")
				|| !double.IsFinite(scale) || scale <= 0 || scale > 1) throw new ArgumentException("Invalid post name, phase, blend or scale");
			var p = _effects.Find(p => p.Name == name);
			if (p == null) _effects.Add(p = new(name));
			p.Source = source;
			p.Scale = scale;
			p.Blend = blend;
			p.Opaque = phase == "opaque";
			_postRevision++;
		}

		/// <summary>Delete a pass and its inputs.</summary>
		public void RemovePostPass(string name) {
			if (_effects.RemoveAll(p => p.Name == name) > 0) _postRevision++;
		}

		/// <summary>Move a post pass to a one-based list position, preserving its phase.</summary>
		public void MovePostPass(string name, int position) {
			var p = Effect(name);
			_effects.Remove(p);
			_effects.Insert(Math.Clamp(position, 1, _effects.Count + 1) - 1, p);
			_postRevision++;
		}

		/// <summary>Bypass or resume a post pass without losing inputs.</summary>
		public void EnablePostPass(string name, bool on) {
			var p = Effect(name);
			if (p.Enabled != on) { p.Enabled = on; _postRevision++; }
		}

		/// <summary>Set a named float or vector on one post pass.</summary>
		public void SetPassUniform(string pass, string name, double x, double y = double.NaN, double z = double.NaN, double w = double.NaN) =>
			Effect(pass).Inputs.Set(name, x, y, z, w);

		/// <summary>Bind a registered texture to one post sampler, negative to detach.</summary>
		public void SetPassTexture(string pass, string name, int texture) => Effect(pass).Inputs.Texture(name, texture, 12);

		/// <summary>Replace a lighting function body or the globals for one shader target, empty to reset.</summary>
		public void SetStyleHook(string target, string hook, string body) {
			var key = (target, hook);
			if (string.IsNullOrWhiteSpace(body)) {
				if (_hooks.Remove(key)) _styleRevision++;
				return;
			}
			if (_hooks.TryGetValue(key, out var before) && before == body) return;
			ShaderSources.CheckHook(target, hook);
			_hooks[key] = body;
			_styleRevision++;
		}

		/// <summary>Set a named float or vector shared by the scene's lighting hooks.</summary>
		public void SetStyleUniform(string name, double x, double y = double.NaN, double z = double.NaN, double w = double.NaN) =>
			_styleInputs.Set(name, x, y, z, w);

		/// <summary>Bind a registered texture to a lighting sampler, negative to detach.</summary>
		public void SetStyleTexture(string name, int texture) => _styleInputs.Texture(name, texture, 2);

		/// <summary>Set the object tag and optional local bounds origin as a fraction of height.</summary>
		public void ObjSetStyleTag(int id, int tag, double anchor = -1) {
			if (Obj(id) is not { } o) return;
			bool was = o.MergeCandidate;
			o.Tag = tag;
			o.StyleAnchor = anchor;
			MergeFlip(o, was);
		}

		/// <summary>Override opaque alpha until the opaque passes consume it, 255 to reset.</summary>
		public void ObjSetPostMask(int id, int value) {
			if (Obj(id) is not { } o) return;
			bool was = o.MergeCandidate;
			o.PostMask = Math.Clamp(value, 0, 255);
			MergeFlip(o, was);
		}

		/// <summary>Defer an opaque object until after the opaque post chain.</summary>
		public void ObjSetAfterOpaque(int id, bool enabled) {
			if (Obj(id) is not { } o) return;
			bool was = o.MergeCandidate;
			o.AfterOpaque = enabled;
			MergeFlip(o, was);
		}
	}
}
