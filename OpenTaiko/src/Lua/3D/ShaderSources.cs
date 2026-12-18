using System;
using System.Collections.Generic;
using System.IO;

namespace OpenTaiko {
	/// <summary>
	/// The GLSL sources of the 3D renderers: the files of src/Lua/3D/Shaders, embedded in the assembly as
	/// "OpenTaiko.Shaders." followed by the file name. They hold pure ASCII: ANGLE rejects any other byte, comments
	/// included. Each source is read once and kept.
	/// </summary>
	internal static class ShaderSources {
		/// <summary>The resource name of a shader file is this prefix followed by the file name.</summary>
		public const string Prefix = "OpenTaiko.Shaders.";
		private static readonly Dictionary<string, string> s_loaded = new();

		/// <summary>The source of shader file <paramref name="name"/>, e.g. "world.vert".</summary>
		public static string Get(string name) {
			lock (s_loaded) {
				if (s_loaded.TryGetValue(name, out var src)) return src;
				using var stream = typeof(ShaderSources).Assembly.GetManifestResourceStream(Prefix + name)
					?? throw new InvalidOperationException($"The shader source {name} is not embedded in the assembly.");
				using var reader = new StreamReader(stream);
				src = reader.ReadToEnd();
				if (name is "world.frag" or "terrain.frag" or "grasstile.frag")
					src += "\n" + Get("lighting.frag");
				s_loaded[name] = src;
				return src;
			}
		}

		internal static void CheckHook(string target, string name) {
			string file = target switch {
				"world" => "world.frag", "worldVertex" => "world.vert", "terrain" => "terrain.frag", "blade" => "grass.frag",
				"card" => "grasstile.frag", "cardVertex" => "grasstile.vert",
				_ => throw new ArgumentException($"Unknown shader target '{target}'")
			};
			if (name != "globals" && !Get(file).Contains($"void style{name}("))
				throw new ArgumentException($"Unknown {target} hook '{name}'");
		}

		// only scan the template, never the supplied bodies
		internal static string Compose(Lua3DScene scene, string target, string source) {
			var edits = new List<(int At, int Length, string Body)>();
			foreach (var (key, body) in scene._hooks) {
				if (key.Target != target) continue;
				if (key.Hook == "globals") {
					const string marker = "// style globals";
					edits.Add((source.IndexOf(marker, StringComparison.Ordinal), marker.Length, body));
					continue;
				}
				int fn = source.IndexOf($"void style{key.Hook}(", StringComparison.Ordinal);
				int at = source.IndexOf('{', fn) + 1;
				int end = source.IndexOf("\n}", at, StringComparison.Ordinal);
				edits.Add((at, end - at, "\n" + body));
			}
			edits.Sort((a, b) => b.At.CompareTo(a.At));
			foreach (var e in edits) source = source.Remove(e.At, e.Length).Insert(e.At, e.Body);
			return source;
		}
	}
}
