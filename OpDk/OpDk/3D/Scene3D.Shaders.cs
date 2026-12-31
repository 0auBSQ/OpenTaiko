using System;
using System.Collections.Generic;

namespace OpDk {
	public partial class Scene3D {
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
			internal string Output = "";   // target, "" = the scene
			internal bool Linear;
			internal readonly List<PassRead> Reads = new();
			internal readonly ShaderInputs Inputs = new();
		}

		internal readonly List<PostEffect> _effects = new();
		internal readonly ShaderInputs _styleInputs = new();
		internal readonly Dictionary<(string Target, string Hook), string> _hooks = new();
		internal int _styleRevision, _postRevision;
		internal bool _linearPass;   // one is enabled
		private const int MaxPassInputs = 12;
		private void PassesChanged() { _postRevision++; _linearPass = _effects.Exists(p => p.Enabled && p.Linear); }
		private bool _bendShadow = true;
		internal bool BendsShadows => _bendShadow && _hooks.ContainsKey(("worldVertex", "Bend"));

		private PostEffect Effect(string name) => _effects.Find(p => p.Name == name)
			?? throw new ArgumentException($"Unknown post pass '{name}'");

		/// <summary>Start building the scene's shaders; returns the number still pending. Call until 0.</summary>
		public int Warm() => !_disposedValue && _renderer is GpuRasterizer g ? g.Warm(this) : 0;
		/// <summary>Done share of the last Warm, 0..1. Also moves the work on: call every frame.</summary>
		public double WarmProgress() => WarmShare(!_disposedValue && _renderer is GpuRasterizer g ? g.WarmProgress() : 1);

		/// <summary>Add or replace a named full-screen shader at the opaque or final scene boundary.</summary>
		public void SetPostPass(string name, string source, double scale = 1, string blend = "replace", string phase = "final") {
			if (string.IsNullOrWhiteSpace(source)) { RemovePostPass(name); return; }
			if (string.IsNullOrWhiteSpace(name) || phase is not ("opaque" or "final") || blend is not ("replace" or "alpha" or "add" or "multiply")
				|| !double.IsFinite(scale) || scale <= 0 || scale > 1) throw new ArgumentException("Invalid post name, phase, blend or scale");
			PutPass(name, source, scale, blend, phase, "", false, Array.Empty<PassRead>());
		}
		private PostEffect PutPass(string name, string source, double scale, string blend, string phase, string output, bool linear, IReadOnlyCollection<PassRead> reads) {
			var p = _effects.Find(p => p.Name == name);
			if (p == null) _effects.Add(p = new(name));
			p.Source = source;
			p.Scale = scale;
			p.Blend = blend;
			p.Opaque = phase == "opaque";
			p.Output = output; p.Linear = linear;
			p.Reads.Clear(); p.Reads.AddRange(reads);
			PassesChanged();
			return p;
		}

		/// <summary>The same from a table: source, phase, blend, scale, output (a target), inputs {sampler = target},
		/// space ("display" or "linear"), uniforms {name = number or table}.</summary>
		public void SetPostPass(string name, object? options) {
			if (options is string glsl) { SetPostPass(name, glsl, 1); return; }
			var t = Table.Expect(options, "SetPostPass");
			const string call = "SetPostPass";
			if (t == null) { RemovePostPass(name); return; }
			var o = new OptionReader(call, t, "source", "phase", "blend", "scale", "output", "inputs", "space", "uniforms");
			if (t["source"] == null) throw new ArgumentException($"{call}: 'source' is missing");
			if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException($"{call}: a name expected");
			string source = o.Text("source", ""), phase = o.Text("phase", "final"), blend = o.Text("blend", "replace"), output = o.Text("output", "");
			if (phase is not ("opaque" or "final")) throw o.Wrong("phase", "'opaque' or 'final'");
			if (blend is not ("replace" or "alpha" or "add" or "multiply")) throw o.Wrong("blend", "'replace', 'alpha', 'add' or 'multiply'");
			double scale = o.Number("scale", 1, 0.001, 1);
			bool linear = o.Linear();
			if (output != "" && !_targets.ContainsKey(output)) throw new ArgumentException($"{call}: unknown target '{output}'");
			var reads = new List<PassRead>();
			if (t["inputs"] is { } given) {
				var inputs = Table.Of(given) ?? throw o.Wrong("inputs", "a table");
				foreach (object key in inputs.Keys)
					reads.Add(key is string sampler && inputs[key] is string from ? ReadOf(call, sampler, from, output) : throw o.Wrong("inputs", "a table of sampler = target name"));
			}
			var values = new List<(string Name, double[] V)>();
			if (t["uniforms"] is { } set) {
				var uniforms = Table.Of(set) ?? throw o.Wrong("uniforms", "a table");
				foreach (object key in uniforms.Keys)
					values.Add((key as string ?? throw o.Wrong("uniforms", "a table of name = value"), UniformValue(uniforms[key]) ?? throw new ArgumentException($"{call}: uniform '{key}' must be a number or a table of 1 to 4 numbers")));
			}
			var before = _effects.Find(p => p.Name == name)?.Inputs.Textures;
			if (reads.Count + (before?.Count ?? 0) > MaxPassInputs) throw new ArgumentException($"{call}: at most {MaxPassInputs} inputs");
			if (before != null) foreach (int id in before.Values) if (IsTexture(id, output)) throw new ArgumentException($"{call}: the pass reads and writes '{output}'");
			if (string.IsNullOrWhiteSpace(source)) { RemovePostPass(name); return; }
			var pass = PutPass(name, source, scale, blend, phase, output, linear, reads);
			foreach (var (uniform, v) in values) pass.Inputs.Set(uniform, v[0], v[1], v[2], v[3]);
		}
		// missing numbers are NaN, null: neither a number nor a table of them
		private static double[]? UniformValue(object? value) {
			var v = new[] { double.NaN, double.NaN, double.NaN, double.NaN };
			static bool Number(object? o, out double d) { d = o is double or long ? Convert.ToDouble(o) : double.NaN; return o is double or long; }
			if (Table.Of(value) is not Table t) return Number(value, out v[0]) ? v : null;
			int n = t.Count;
			if (n is < 1 or > 4) return null;
			for (int i = 0; i < n; i++) if (!Number(t[(object)(long)(i + 1)], out v[i])) return null;
			return v;
		}

		/// <summary>Delete a pass and its inputs.</summary>
		public void RemovePostPass(string name) {
			if (_effects.RemoveAll(p => p.Name == name) > 0) PassesChanged();
		}

		/// <summary>Move a post pass to a one-based list position, preserving its phase.</summary>
		public void MovePostPass(string name, int position) {
			var p = Effect(name);
			_effects.Remove(p);
			_effects.Insert(Math.Clamp(position, 1, _effects.Count + 1) - 1, p);
			PassesChanged();
		}

		/// <summary>Bypass or resume a post pass without losing inputs.</summary>
		public void EnablePostPass(string name, bool on) {
			var p = Effect(name);
			if (p.Enabled != on) { p.Enabled = on; PassesChanged(); }
		}

		/// <summary>Set a named float or vector on one post pass.</summary>
		public void SetPassUniform(string pass, string name, double x, double y = double.NaN, double z = double.NaN, double w = double.NaN) =>
			Effect(pass).Inputs.Set(name, x, y, z, w);

		/// <summary>Bind a registered texture to one post sampler, negative to detach.</summary>
		public void SetPassTexture(string pass, string name, int texture) {
			var p = Effect(pass);
			if (IsTexture(texture, p.Output)) throw new ArgumentException($"SetPassTexture: the pass reads and writes '{p.Output}'");
			p.Inputs.Texture(name, texture, MaxPassInputs - p.Reads.Count);
		}

		/// <summary>Replace a lighting function body or the globals for one shader target, empty to reset.
		/// shadow false: a Bend hook leaves the shadows where they are.</summary>
		public void SetStyleHook(string target, string hook, string body, bool shadow = true) {
			var key = (target, hook);
			if (string.IsNullOrWhiteSpace(body)) {
				if (_hooks.Remove(key)) _styleRevision++;
				return;
			}
			bool bend = key == ("worldVertex", "Bend");
			if (_hooks.TryGetValue(key, out var before) && before == body && (!bend || shadow == _bendShadow)) return;
			ShaderSources.CheckHook(target, hook);
			if (bend) _bendShadow = shadow;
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
