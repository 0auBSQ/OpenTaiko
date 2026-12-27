using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenTaiko {
	// snippets of a material with the names they use. Never changes: a material makes a new one
	internal sealed class MaterialCode {
		internal const int POSITION = 0, OUTPUT = 3, GLOBALS = 4;   // numbers of MaterialKeys.Slots

		internal readonly int Id;
		/// <summary>Same number = same moved shape. 0: the shape stays.</summary>
		internal readonly int ShadowId;
		internal readonly string[] Slots;
		internal readonly SortedDictionary<string, MatParam> Params;
		internal readonly int Bytes;            // User block
		internal readonly string[] Textures;    // units 15 and 14
		internal readonly string[] Moving;      // params of the moved shape
		/// <summary>Calls functions of scenecopy.glsl or flow.glsl.</summary>
		internal readonly bool ReadsScene;
		/// <summary>Found without the driver, written like a line of its log. "" = none.</summary>
		internal readonly string Error;
		private readonly string _params, _textures;

		internal MaterialCode(Material m) {
			Id = m.CodeId;
			Slots = (string[])m.Code.Clone();
			Params = new(m.Params, StringComparer.Ordinal); Bytes = m.UserBytes;
			Textures = m.TexNames;
			_params = m.ParamGlsl(); _textures = m.TextureGlsl();
			string shape = Slots[POSITION] + "\n" + Slots[GLOBALS];
			bool moves = Slots[POSITION] != "";
			ShadowId = moves ? MaterialKeys.CodeId("shadow\0" + shape + "\0" + _params) : 0;
			Moving = moves ? Params.Keys.Where(n => Regex.IsMatch(shape, $@"\b{n}\b")).ToArray() : Array.Empty<string>();
			string all = string.Join("\n", Slots);
			ReadsScene = s_scene.IsMatch(all) && !s_ownScene.IsMatch(all);
			Error = Slots.Select(Braces).FirstOrDefault(e => e != "") ?? "";
		}

		private const string SCENE = "(?:screenUv|projectUv|sceneColor|sceneDepth|sceneBehind|seeThrough|waterDepth|mirrorColor|flowAt|flowTexture)";
		private static readonly Regex s_scene = new($@"\b{SCENE}\s*\("), s_ownScene = new($@"\b(?:void|float|vec[234])\s+{SCENE}\s*\(");

		/// <summary>A material shader with the snippets at its "// slot" lines. The vertex stage takes them only when vertices move.</summary>
		internal string Insert(string shader, bool fragment) {
			if (!fragment && ShadowId == 0) return shader;
			var edits = new SortedDictionary<int, (int Length, string Text)>();
			void Put(string name, string text, int slot = -1) {
				string line = "// slot " + name;
				int at = shader.IndexOf(line, StringComparison.Ordinal);
				if (at < 0 || text == "") return;
				if (slot < 0) { edits[at] = (line.Length, text); return; }
				edits[at] = (line.Length, $"#line 1 {slot + 1}\n{text}");
				// up to the end of the function errors belong to the snippet
				int end = shader.IndexOf('\n', shader.IndexOf("\n}", at, StringComparison.Ordinal) + 1) + 1;
				edits[end] = (0, $"#line {shader.AsSpan(0, end).Count('\n') + 1} 0\n");
			}
			Put("params", fragment ? (ReadsScene ? "#define SLOT_SCENE\n" : "") + _params + _textures : _params);
			for (int i = 0; i < Slots.Length; i++) Put(MaterialKeys.Slots[i], Slots[i], i);
			var full = new StringBuilder(shader.Length + 4096);
			int from = 0;
			foreach (var (at, (length, text)) in edits) {
				full.Append(shader, from, at - from).Append(text);
				from = at + length;
			}
			return full.Append(shader, from, shader.Length - from).ToString();
		}

		// a missing brace would be reported far behind the snippet
		private static string Braces(string code, int slot) {
			if (Regex.IsMatch(code, @"(?m)^\s*#\s*(?:if|el)")) return "";   // each branch may hold one
			string text = Regex.Replace(code, @"//[^\n]*|/\*[\s\S]*?\*/", c => new string('\n', c.Value.Count(x => x == '\n')));
			var open = new Stack<string>();
			int source = slot + 1, line = 0;
			foreach (string row in text.Split('\n')) {
				line++;
				if (Regex.Match(row, @"^#line (\d+) (\d+)") is { Success: true } m) { line = int.Parse(m.Groups[1].Value) - 1; source = int.Parse(m.Groups[2].Value); continue; }
				foreach (char c in row) {
					if (c == '{') open.Push($"{source}:{line}");
					else if (c == '}' && !open.TryPop(out _)) return $"ERROR: {source}:{line}: '}}' without '{{'";
				}
			}
			return open.Count == 0 ? "" : $"ERROR: {open.Peek()}: '{{' is not closed";
		}

		// ── files ──
		private const int FILE_FIRST = 10;   // source numbers of files, behind the slots
		private static readonly List<string> s_files = new();
		private static int SourceOf(string file) {
			lock (s_files) {
				int i = s_files.IndexOf(file);
				if (i < 0) { i = s_files.Count; s_files.Add(file); }
				return FILE_FIRST + i;
			}
		}
		/// <summary>Slot or file behind a source number of a log, else null.</summary>
		internal static string? SourceName(int source) {
			if (source > 0 && source <= MaterialKeys.Slots.Length) return MaterialKeys.Slots[source - 1];
			lock (s_files) return source >= FILE_FIRST && source < FILE_FIRST + s_files.Count ? s_files[source - FILE_FIRST] : null;
		}

		private static readonly Regex s_include = new(@"^[ \t]*#[ \t]*include[ \t]+""([^""]+)""[ \t]*\r?$", RegexOptions.CultureInvariant);
		/// <summary>Replaces lines #include "file" by that file of the stage folder, once each, nested.</summary>
		internal static string Include(string code, int slot, string dir) {
			if (!code.Contains("include", StringComparison.Ordinal)) return code;
			var seen = new HashSet<string>();
			var full = new StringBuilder();
			void Add(string text, int source) {
				string[] rows = text.Split('\n');
				for (int i = 0; i < rows.Length; i++) {
					if (i > 0) full.Append('\n');
					if (s_include.Match(rows[i]) is not { Success: true } m) { full.Append(rows[i]); continue; }
					string file = m.Groups[1].Value.Replace('\\', '/');
					if (!seen.Add(file)) continue;
					MaterialError Wrong(string what) => new("code." + MaterialKeys.Slots[slot], $"{SourceName(source)}, line {i + 1}: {what}");
					string? body;
					try { body = StageFiles.Text(dir, file); }
					catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException) { throw Wrong(e.Message); }
					int number = SourceOf(file);
					full.Append("#line 1 ").Append(number).Append('\n');
					Add(body ?? throw Wrong($"shader file '{file}' not found"), number);
					full.Append("\n#line ").Append(i + 2).Append(' ').Append(source);
				}
			}
			Add(code, slot + 1);
			return full.ToString();
		}
	}
}
