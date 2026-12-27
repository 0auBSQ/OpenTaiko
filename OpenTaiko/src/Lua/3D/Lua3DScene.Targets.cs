using System;
using System.Collections.Generic;
using System.Linq;
using NLua;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// render targets from Lua, filled by post passes
	public partial class Lua3DScene {
		internal const int TargetTextureFirst = 1 << 29;   // texture ids of targets, above the models' range
		internal readonly Dictionary<string, SceneTarget> _targets = new(StringComparer.Ordinal);
		private readonly Dictionary<string, int> _targetIds = new(StringComparer.Ordinal);   // a name keeps its id
		internal int _historyRev;

		private static readonly string[] PassInputs = { "color", "depth", "sunShadow", "normal", "objectId", "motion" };
		private static readonly Dictionary<string, InternalFormat> TargetFormats = new() {
			["rgba8"] = InternalFormat.Rgba8, ["r8"] = InternalFormat.R8, ["r16f"] = InternalFormat.R16f,
			["rg16f"] = InternalFormat.RG16f, ["r11f"] = InternalFormat.R11fG11fB10f, ["rgba16f"] = InternalFormat.Rgba16f,
		};

		/// <summary>A picture that passes write to. options: format, scale (of the 3D view) or width and height, history,
		/// filter. A name used before is replaced.</summary>
		public SceneTarget CreateTarget(string name, object? options = null) {
			const string call = "CreateTarget";
			if (string.IsNullOrWhiteSpace(name) || name.Contains('.')) throw new ArgumentException($"{call}: a name without a point expected");
			if (PassInputs.Contains(name)) throw new ArgumentException($"{call}: the name '{name}' is taken by the engine");
			var t = new SceneTarget(this, name);
			if (options != null) {
				var o = new Options(call, options as LuaTable ?? throw new ArgumentException($"{call}: a table of options expected"),
					"format", "scale", "width", "height", "history", "filter");
				string format = o.Text("format", "rgba16f");
				if (!TargetFormats.TryGetValue(format, out t.Format)) throw new ArgumentException($"{call}: unknown format '{format}'");
				t.Scale = o.Number("scale", 1, 0.01, 1);
				t.W = (int)o.Number("width", 0, 0, 4096); t.H = (int)o.Number("height", 0, 0, 4096);
				if (t.W == 0 != (t.H == 0)) throw new ArgumentException($"{call}: 'width' and 'height' go together");
				t.History = o.Flag("history", false);
				t.Smooth = o.Text("filter", "linear") switch { "linear" => true, "nearest" => false, var f => throw new ArgumentException($"{call}: unknown filter '{f}'") };
			}
			if (!_targetIds.TryGetValue(name, out int id)) _targetIds[name] = id = TargetTextureFirst + _targetIds.Count;
			t.texture = id;
			_targets[name] = t;
			if (!_disposedValue) SetTexPixels(id, new[] { 0, 1 }, 2, 1);   // stands for the picture; two colours, one would be folded into the palette
			return t;
		}
		internal void DropTarget(SceneTarget t) {
			if (_disposedValue || !_targets.TryGetValue(t.name, out var now) || now != t) return;
			_targets.Remove(t.name);
			_gpuRasterizer?.DropTarget(t);
			UnregisterTexture(t.texture);
		}

		/// <summary>Next frame: targets are empty, automatic exposure starts at its goal.</summary>
		internal void ResetHistory() => _historyRev++;

		// what a pass reads: an engine picture, a target, or the target's last frame
		private PassRead ReadOf(string call, string sampler, string from, string output) {
			if (sampler is "uTex" or "uScene" or "uDepth" or "uShadow") throw new ArgumentException($"{call}: '{sampler}' is set by the engine");
			switch (from) {
				case "color" or "depth" or "sunShadow" or "normal" or "objectId" or "motion": return new(sampler, from, false);
			}
			bool last = from.EndsWith(".last", StringComparison.Ordinal);
			string name = last ? from[..^5] : from;
			if (!_targets.TryGetValue(name, out var target)) throw new ArgumentException($"{call}: unknown input '{from}'");
			if (last && !target.History) throw new ArgumentException($"{call}: target '{name}' has no history");
			if (!last && name == output) throw new ArgumentException($"{call}: the pass reads and writes '{name}'");
			return new(sampler, name, last);
		}
		private bool IsTexture(int id, string target) => target != "" && _targetIds.TryGetValue(target, out int own) && own == id;
	}

	/// <summary>One input of a pass. Last: the frame before.</summary>
	internal readonly record struct PassRead(string Sampler, string From, bool Last);

	/// <summary>A picture that passes write to and passes or objects read.</summary>
	public sealed class SceneTarget : IDisposable {
		private readonly Lua3DScene _scene;
		internal InternalFormat Format = InternalFormat.Rgba16f;
		internal double Scale = 1;
		internal int W, H;   // pixels, 0 = Scale of the view
		internal bool History, Smooth = true;

		public string name { get; }
		/// <summary>Texture id for objects, surface shaders and SetPassTexture.</summary>
		public int texture { get; internal set; }

		internal SceneTarget(Lua3DScene scene, string name) { _scene = scene; this.name = name; }
		internal (int W, int H) Size(int w, int h) => W > 0 ? (W, H) : (Math.Max(1, (int)Math.Round(w * Scale)), Math.Max(1, (int)Math.Round(h * Scale)));

		/// <summary>Free the target. Passes that write it are skipped, its texture is gone.</summary>
		public void Dispose() => _scene.DropTarget(this);
	}
}
