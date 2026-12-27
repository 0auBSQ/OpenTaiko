using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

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
				try { Expand(src, null, name); }   // an unknown include fails here, with the file's own line
				catch { s_loaded.Remove(name); throw; }
				return src;
			}
		}

		/// <summary>Shader file <paramref name="name"/> with its includes.</summary>
		internal static string Full(string name) => Expand(Get(name), null, name);

		private static bool Has(string name) => typeof(ShaderSources).Assembly.GetManifestResourceInfo(Prefix + name) != null;

		/// <summary>Replaces each line "//#name" by name.glsl, or by the stage's text of that name. Once per source, nested.
		/// <paramref name="file"/> is named in errors.</summary>
		internal static string Expand(string src, Func<string, string?>? stageFile = null, string file = "shader") {
			if (!src.StartsWith("//#", StringComparison.Ordinal) && !src.Contains("\n//#", StringComparison.Ordinal)) return src;
			var seen = new HashSet<string>();
			var full = new StringBuilder(src.Length + 4096);
			void Add(string text, string from) {
				int number = 0;
				for (int at = 0, next; at < text.Length; at = next) {
					next = text.IndexOf('\n', at) + 1;
					if (next == 0) next = text.Length;
					number++;
					var line = text.AsSpan(at, next - at);
					string name = line.StartsWith("//#") ? line[3..].TrimEnd().ToString() : "";
					if (name == "" || !name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')) { full.Append(line); continue; }
					if (!seen.Add(name)) continue;
					string body = Has(name + ".glsl") ? Get(name + ".glsl") : stageFile?.Invoke(name)
						?? throw new InvalidOperationException($"{from}:{number}: unknown shader include '{name}'");
					Add(body, Has(name + ".glsl") ? name + ".glsl" : name);
					if (!body.EndsWith('\n')) full.Append('\n');
				}
			}
			Add(src, file);
			return full.ToString();
		}

		private static readonly Regex s_comment = new(@"//[^\n]*|/\*[\s\S]*?\*/", RegexOptions.CultureInvariant);
		private static readonly Regex s_output = new(@"\bout\s+(?:(?:highp|mediump|lowp)\s+)?vec4\s+(\w+)\s*;", RegexOptions.CultureInvariant);

		/// <summary>Ends main with outColor (color.glsl). <paramref name="color"/>: bit 0 on, bits 2-4 tone curve + 1.
		/// linear: the source yields linear colours. userCode: stage text, never scanned for includes.
		/// Call before <see cref="Expand"/>. Without bit 0 or a vec4 output the source comes back as it is.</summary>
		internal static string ColorOut(string fragment, int color, bool linear, bool userCode = false) {
			if ((color & 1) == 0 || !Output(fragment, out string frag, out int at)) return fragment;
			int tone = (color >> 2 & 7) - 1;
			string defines = "#define COLOR_OUT\n" + (linear ? "#define LINEAR_LIGHT\n" : "") + (tone < 0 ? "" : $"#define TONE {tone}\n");
			const string calls = "//#color\n//#light\n#define main mainBody\n";
			string end = $"\n#undef main\nvoid main(){{ mainBody(); {frag} = vec4(outColor({frag}.rgb), clamp({frag}.a, 0.0, 1.0)); }}\n";
			if (userCode) return fragment[..at] + "\n" + defines + Expand(calls) + Line(fragment, at) + fragment[at..] + end;
			int top = fragment.IndexOf('\n') + 1;   // after #version
			return fragment[..top] + defines + fragment[top..at] + "\n" + calls + fragment[at..] + end;
		}

		/// <summary>A vertex source that adds up light, for linear light. The source starts with #version.</summary>
		internal static string LinearVertex(string vertex) {
			int top = vertex.IndexOf('\n') + 1;
			return vertex[..top] + "#define LINEAR_LIGHT\n" + Expand("//#curve\n//#light\n") + vertex[top..];
		}

		/// <summary>Limits a stage pass's output as an 8-bit target does, but keeps colours above 1.</summary>
		internal static string Limited(string fragment) => !Output(fragment, out string frag, out int at) ? fragment
			: fragment[..at] + "\n#define main mainBody\n" + Line(fragment, at) + fragment[at..]
				+ $"\n#undef main\nvoid main(){{ mainBody(); {frag} = vec4(max({frag}.rgb, vec3(0.0)), clamp({frag}.a, 0.0, 1.0)); }}\n";

		// name of the vec4 output, and the place after its declaration
		private static bool Output(string fragment, out string name, out int at) {
			var m = s_output.Match(s_comment.Replace(fragment, c => new string(' ', c.Length)));
			name = m.Groups[1].Value; at = m.Index + m.Length;
			return m.Success;
		}
		// keeps the line numbers of errors after an insert
		private static string Line(string fragment, int at) => $"#line {fragment.AsSpan(0, at).Count('\n') + 1}\n";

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
