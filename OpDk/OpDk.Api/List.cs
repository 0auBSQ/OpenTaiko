#if LIST
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using OpDk.Native;

namespace OpDk.Api;

// the functions of the library for other languages
internal static class List {
	private enum Role { Value, Handle, Text, Json, Bytes, Numbers, Out, OutHandle, Buffer, Other }
	private sealed record Argument(string Name, Type Type, Role Role, int Count) { public UsualAttribute? Usual; public bool YesNo; }
	private sealed record Function(string Name, string Doc, string Result, List<Argument> Arguments, bool Plain, string? First);

	// written by hand in the parts files
	private static readonly HashSet<string> ByHand = ["opdk_version", "opdk_last_error", "opdk_create", "opdk_create_offscreen", "opdk_create_on", "opdk_create_with", "opdk_destroy",
		"opdk_begin_frame", "opdk_captured", "opdk_draw", "opdk_scene_set_matrices", "opdk_body_positions", "opdk_free", "opdk_exists", "opdk_next_event", "opdk_next_log", "opdk_picture_create", "opdk_file_read"];

	private static readonly Type[] Records = [typeof(Info), typeof(SpriteData)];
	private static string Record(Type t) => t == typeof(SpriteData) ? "opdk_sprite" : "opdk_info";
	private static bool IsId(Type t) => t.IsEnum && t.Name.EndsWith("Id");
	private static string Snake(string s) => Regex.Replace(s, "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant();
	// near and far are macros of windows.h
	private static string ArgumentName(string s) => s.Length == 1 && char.IsUpper(s[0]) ? "big_" + s.ToLowerInvariant() : s is "near" or "far" ? s + "_z" : Snake(s);
	private static string Word(Type id) => Snake(id.Name[..^2]);

	private static List<Function> Functions() => typeof(Exports).GetMethods(BindingFlags.Public | BindingFlags.Static)
		.Select(m => (m, entry: m.GetCustomAttribute<UnmanagedCallersOnlyAttribute>()?.EntryPoint)).Where(p => p.entry != null)
		.OrderBy(p => p.entry, StringComparer.Ordinal).Select(p => {
			var ps = p.m.GetParameters();
			var list = new List<Argument>();
			for (int i = 0; i < ps.Length; i++) {
				var (t, name) = (ps[i].ParameterType, ps[i].Name!);
				string next = i + 1 < ps.Length ? ps[i + 1].Name! : "";
				var usual = ps[i].GetCustomAttribute<UsualAttribute>();
				if (!t.IsPointer) { list.Add(new(name, t, IsId(t) ? Role.Handle : Role.Value, 1) { Usual = usual }); continue; }
				var of = t.GetElementType()!;
				if (ps[i].GetCustomAttribute<OutAttribute>() != null)
					list.Add(new(name, of, IsId(of) ? Role.OutHandle : Role.Out, Regex.Match(name, @"^values(\d+)$") is { Success: true } v ? int.Parse(v.Groups[1].Value) : 1) { YesNo = ps[i].GetCustomAttribute<YesNoAttribute>() != null });
				else if (name == "buffer" && next == "size") { list.Add(new(name, of, Role.Buffer, 1)); i++; }
				else if (next == name + "_size") { list.Add(new(name, of, Role.Bytes, 1)); i++; }
				else if (next == name + "_count") { list.Add(new(name, of, Role.Numbers, 1)); i++; }
				else if (of == typeof(byte)) list.Add(new(name, of, name.EndsWith("_json") ? Role.Json : Role.Text, 1) { Usual = usual });
				else list.Add(new(name, of, Role.Other, 1));
			}
			string result = p.m.GetCustomAttribute<YesNoAttribute>() != null ? "yes_no" : p.m.GetCustomAttribute<NumberAttribute>() != null ? "number" : p.m.GetCustomAttribute<JsonTextAttribute>() != null ? "json" : list.Any(a => a.Role == Role.Buffer) ? "text" : "ok";
			return new Function(p.entry!, Docs.Of(p.m), result, list.ConvertAll(a => a with { Name = ArgumentName(a.Name) }), !ByHand.Contains(p.entry!), p.m.GetCustomAttribute<VariantOfAttribute>()?.Name);
		}).ToList();

	// ---- C

	private static string C(Type t) => t == typeof(int) ? "int32_t" : t == typeof(uint) ? "uint32_t" : t == typeof(long) ? "int64_t" : t == typeof(ulong) ? "uint64_t" : t == typeof(byte) ? "uint8_t"
		: t == typeof(float) ? "float" : t == typeof(double) ? "double" : t == typeof(void) ? "void" : IsId(t) ? "opdk_" + Word(t) : Records.Contains(t) ? Record(t)
		: t.IsPointer ? C(t.GetElementType()!) + "*" : throw new NotSupportedException(t.ToString());

	private static string CParameter(ParameterInfo p, ParameterInfo[] all) {
		var t = p.ParameterType;
		if (t.IsFunctionPointer) return p.Name == "get_address" ? "void* (*get_address)(void* user, const char* name)" : "void (*make_current)(void* user)";
		if (!t.IsPointer || t == typeof(void*)) return $"{C(t)} {ArgumentName(p.Name!)}";
		var of = t.GetElementType()!;
		bool result = p.GetCustomAttribute<OutAttribute>() != null || p.Name is "buffer" or "xyz" || p.Name == "rgba" && all.Any(a => a.Name == "size");
		bool text = of == typeof(byte) && p.Name != "rgba" && !all.Any(a => a.Name == p.Name + "_size");
		string count = Regex.Match(p.Name!, @"^values(\d+)$") is { Success: true } v ? $"[{v.Groups[1].Value}]" : "";
		string name = count != "" ? "values" : ArgumentName(p.Name!);
		string type = text ? "char" : C(of);
		return count != "" ? $"{type} {name}{count}" : $"{(result ? "" : "const ")}{type}* {name}";
	}

	private static string Header(List<Function> all) {
		var s = new StringBuilder("/* OpDk for C and C++. Made from the sources of the library: changes here are lost.\n\n"
			+ "   Functions return 0 or more when all went well and a negative number for an error, see opdk_last_error.\n"
			+ "   Texts are UTF-8. A function that gives a text returns its length without the closing 0; with a buffer too\n"
			+ "   small, or NULL, the text is empty. Arguments ending in _json are options: \"{\\\"quality\\\": 2}\", or NULL.\n"
			+ "   Colours are 0xRRGGBBAA. Objects are numbers, 0 is none; opdk_free frees one, opdk_destroy frees all.\n"
			+ "   All calls come from the thread that made the engine. */\n#ifndef OPDK_H\n#define OPDK_H\n#include <stdint.h>\n\n"
			+ "#if defined(_WIN32)\n#define OPDK_API __declspec(dllimport)\n#define OPDK_CALL __cdecl\n#else\n#define OPDK_API\n#define OPDK_CALL\n#endif\n#ifdef __cplusplus\nextern \"C\" {\n#endif\n\n");
		foreach (var t in typeof(Exports).Assembly.GetTypes().Where(IsId).OrderBy(t => t.Name, StringComparer.Ordinal)) s.Append($"typedef uint64_t {C(t)};\n");
		foreach (var t in Records) {
			s.Append($"\n/* {Docs.Of(t)} */\ntypedef struct {{\n".Replace("/*  */\n", ""));
			foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Instance)) {
				if (Docs.Of(f) is { Length: > 0 } doc) s.Append($"\t/* {doc} */\n");
				s.Append($"\t{(f.FieldType == typeof(byte*) ? "const char*" : C(f.FieldType))} {f.Name};\n");
			}
			s.Append($"}} {Record(t)};\n");
		}
		s.Append('\n');
		var methods = typeof(Exports).GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => m.GetCustomAttribute<UnmanagedCallersOnlyAttribute>() != null).ToDictionary(m => m.GetCustomAttribute<UnmanagedCallersOnlyAttribute>()!.EntryPoint!);
		foreach (var f in all) {
			var m = methods[f.Name];
			var ps = m.GetParameters();
			if (f.Doc != "") s.Append($"/* {f.Doc.Replace("*/", "* /")} */\n");
			s.Append($"OPDK_API {(m.ReturnType == typeof(byte*) ? "const char*" : "int32_t")} OPDK_CALL {f.Name}({(ps.Length == 0 ? "void" : string.Join(", ", ps.Select(p => CParameter(p, ps))))});\n");
		}
		return Ascii(s.Append("\n#ifdef __cplusplus\n}\n#endif\n#endif\n").ToString());
	}

	// some compilers read a header in the code page of the system
	private static string Ascii(string s) {
		foreach (var (from, to) in new[] { ("→", "->"), ("×", "x"), ("≤", "<="), ("≥", ">="), ("°", " degrees"), ("–", "-"), ("…", "..."), ("·", "*"), ("≈", "about ") }) s = s.Replace(from, to);
		return Regex.Replace(s, "[^\\x00-\\x7F]", "?");
	}

	// ---- list for tools and tests

	private static string Json(List<Function> all) {
		var methods = new JObject();
		foreach (var f in all) {
			var arguments = new JArray();
			foreach (var a in f.Arguments) {
				var one = new JObject { ["name"] = a.Name, ["type"] = a.Type.IsFunctionPointer ? "function" : C(a.Type), ["role"] = Snake(a.Role.ToString()), ["count"] = a.Count };
				if (a.YesNo) one["yes_no"] = true;
				if (a.Usual != null) one["default"] = a.Usual.Value is double.NaN or null ? null : JToken.FromObject(a.Usual.Value);
				arguments.Add(one);
			}
			methods[f.Name] = new JObject { ["doc"] = f.Doc, ["result"] = f.Result, ["arguments"] = arguments };
		}
		return new JObject { ["version"] = typeof(Engine).Assembly.GetName().Version!.ToString(3), ["functions"] = methods }.ToString() + "\n";
	}

	// ---- Python

	private static string Ct(Type t) => t == typeof(int) ? "c_int32" : t == typeof(uint) ? "c_uint32" : t == typeof(long) ? "c_int64" : t == typeof(float) ? "c_float" : t == typeof(double) ? "c_double" : t == typeof(byte) ? "c_uint8" : "c_uint64";
	private static readonly HashSet<string> PyWords = ["from", "in", "is", "lambda", "global", "pass", "not", "and", "or", "if", "for", "with", "as", "class", "def", "return", "None", "id", "bytes", "len"];

	private static string Python(List<Function> all, string part) {
		var s = new StringBuilder(part);
		foreach (var f in all.Where(f => f.Plain)) {
			var names = new List<string>();
			var types = new List<string>();
			var given = new List<string>();
			var outs = new List<string>();
			foreach (var a in f.Arguments) {
				string n = PyWords.Contains(a.Name) ? a.Name + "_" : a.Name;
				switch (a.Role) {
					case Role.Value or Role.Handle: names.Add(n + Later(a)); types.Add(Ct(a.Type)); given.Add(n); break;
					case Role.Text: names.Add(n + Later(a)); types.Add("c_char_p"); given.Add($"_text({n})"); break;
					case Role.Json: names.Add(n[..^5] + "=None"); types.Add("c_char_p"); given.Add($"_json({n[..^5]})"); break;
					case Role.Bytes: names.Add(n); types.Add("c_char_p, c_int32"); given.Add($"bytes({n}), len({n})"); break;
					case Role.Numbers: names.Add(n); types.Add($"POINTER({Ct(a.Type)}), c_int32"); given.Add($"({Ct(a.Type)} * len({n}))(*{n}), len({n})"); break;
					case Role.Out or Role.OutHandle:
						string o = $"o{outs.Count}";
						outs.Add(a.Count > 1 ? $"({Ct(a.Type)} * {a.Count})()" : $"{Ct(a.Type)}()");
						types.Add($"POINTER({Ct(a.Type)})");
						given.Add(a.Count > 1 ? o : $"byref({o})");
						break;
					case Role.Buffer: types.Add("c_char_p, c_int32"); given.Add("*to"); break;
					default: throw new NotSupportedException($"{f.Name}: {a.Name}");
				}
			}
			s.Append($"\n_take('{f.Name}', {string.Join(", ", types)})\n");
			// the part has its own
			if (part.Contains($"\ndef {f.Name[5..]}(")) continue;
			s.Append($"def {(PyWords.Contains(f.Name[5..]) ? f.Name[5..] + "_" : f.Name[5..])}({string.Join(", ", Late(names))}):\n");
			if (f.Doc != "") s.Append($"    {Quoted(f.Doc)}\n");
			for (int i = 0; i < outs.Count; i++) s.Append($"    o{i} = {outs[i]}\n");
			string call = $"_lib.{f.Name}({string.Join(", ", given)})";
			string values = string.Join(", ", outs.Select((o, i) => o.StartsWith('(') ? $"tuple(o{i})" : f.Arguments.Where(a => a.Role is Role.Out or Role.OutHandle).ElementAt(i).YesNo ? $"o{i}.value != 0" : $"o{i}.value"));
			s.Append(f.Result == "text" ? $"    return _read(lambda *to: {call})\n"
				: f.Result == "json" ? $"    return json.loads(_read(lambda *to: {call}))\n"
				: f.Result == "yes_no" && outs.Count > 0 ? $"    return ({values}{(outs.Count == 1 ? "" : "")}) if _ok({call}) else None\n"
				: f.Result == "yes_no" ? $"    return _ok({call}) != 0\n"
				: f.Result == "number" ? $"    return _ok({call})\n"
				: outs.Count > 0 ? $"    _ok({call})\n    return {values}\n" : $"    _ok({call})\n");
		}
		return s.ToString();
	}
	private static string Quoted(string s) => "\"\"\"" + s.Replace("\\", "\\\\").Replace("\"\"\"", "'''").TrimEnd('"') + "\"\"\"";
	// arguments that may be left out only at the end
	private static IEnumerable<string> Late(List<string> names) {
		int last = names.FindLastIndex(n => !n.Contains('='));
		return names.Select((n, i) => i < last ? n.Split('=')[0] : n);
	}
	private static string Later(Argument a) => a.Usual == null ? "" : "=" + (a.Usual.Value switch { null => "None", double.NaN => "float(\"nan\")", string s => $"\"{s}\"", var v => Plain(v) });
	private static string Plain(object v) => ((IFormattable)v).ToString(null, System.Globalization.CultureInfo.InvariantCulture);

	// ---- LuaJIT

	private static readonly HashSet<string> LuaWords = ["and", "break", "do", "else", "elseif", "end", "false", "for", "function", "goto", "if", "in", "local", "nil", "not", "or", "repeat", "return", "then", "true", "until", "while", "type", "ok", "self"];

	private static string Lua(List<Function> all, string part) {
		string header = Regex.Replace(Header(all), @"/\*.*?\*/|^#[^\n]*$|^extern ""C"" \{$|^\}$", "", RegexOptions.Singleline | RegexOptions.Multiline).Replace("OPDK_API ", "").Replace("OPDK_CALL ", "");
		header = Regex.Replace(Regex.Replace(header, @"\n\s*\n+", "\n"), @"(?<=[a-z0-9_])\((?=[a-z])(.*)\);", m => "(" + Regex.Replace(m.Groups[1].Value, @" [a-z0-9_]+(?=,|$)", "") + ");").Trim();
		var s = new StringBuilder(part.Replace("{} --PARENTS", $"{{ {string.Join(", ", Bind.Parents().Select(p => $"{p.word} = \"{p.parent}\""))} }}").Replace("--CDEF", "ffi.cdef[[\n" + header + "\n]]"));
		s.Append("-- ---- made\n");
		var plain = all.Where(f => f.Plain).ToList();
		foreach (var f in plain) {
			// the part has its own
			if (part.Contains($"\nfunction M.{f.Name[5..]}(")) continue;
			var names = new List<string>();
			var given = new List<string>();
			var outs = new List<string>();
			var before = new StringBuilder();
			var used = new Dictionary<string, int>();
			foreach (var a in f.Arguments) {
				string n = LuaWords.Contains(a.Name) ? a.Name + "_" : a.Name;
				if (a.Usual?.Value is { } usual) before.Append($"\tif {n} == nil then {n} = {(usual is string text ? $"\"{text}\"" : usual is double.NaN ? "0/0" : Plain(usual))} end\n");
				string store = a.Role == Role.OutHandle ? "U8" : a.Type == typeof(double) ? "D" : a.Type == typeof(float) ? "F" : a.Type == typeof(int) ? "I4" : a.Type == typeof(uint) ? "U4" : a.Type == typeof(long) ? "I8" : a.Type == typeof(ulong) ? "U8" : "C1";
				switch (a.Role) {
					case Role.Value: names.Add(n); given.Add(a.Type == typeof(int) ? $"I({n})" : n); break;
					case Role.Handle: names.Add(n); given.Add($"H({n})"); break;
					case Role.Text: names.Add(n); given.Add($"S({n})"); break;
					case Role.Json: n = n[..^5]; if (LuaWords.Contains(n)) n += "_"; names.Add(n); given.Add($"J({n})"); break;
					case Role.Bytes: names.Add(n); before.Append($"\tlocal {n}, {n}_size = B({n})\n"); given.Add($"{n}, {n}_size"); break;
					case Role.Numbers: names.Add(n); before.Append($"\tlocal {n}, {n}_count = N(\"{C(a.Type)}\", {n})\n"); given.Add($"{n}, {n}_count"); break;
					case Role.Out or Role.OutHandle:
						int at = used.GetValueOrDefault(store);
						used[store] = at + a.Count;
						given.Add(at == 0 ? store : $"{store} + {at}");
						for (int k = 0; k < a.Count; k++) outs.Add(a.Role == Role.OutHandle ? $"wrap(\"{Word(a.Type)}\", U8[{at + k}])" : a.Type == typeof(long) || a.Type == typeof(ulong) ? $"tonumber({store}[{at + k}])" : $"{store}[{at + k}]{(a.YesNo ? " ~= 0" : "")}");
						break;
					case Role.Buffer: given.Add("buffer, room"); break;
					default: throw new NotSupportedException($"{f.Name}: {a.Name}");
				}
			}
			string call = $"C.{f.Name}({string.Join(", ", given)})", values = string.Join(", ", outs), name = f.Name[5..];
			if (f.Doc != "") s.Append($"--- {f.Doc.ReplaceLineEndings(" ")}\n");
			s.Append($"function M.{(LuaWords.Contains(name) ? name + "_" : name)}({string.Join(", ", names)})\n{before}");
			s.Append(f.Result == "text" ? $"\tlocal need = ok({call})\n\tif need >= room then grow(need + 1); need = ok({call}) end\n\treturn ffi.string(buffer, need)\n"
				: f.Result == "json" ? $"\tlocal need = ok({call})\n\tif need >= room then grow(need + 1); need = ok({call}) end\n\treturn unjson(ffi.string(buffer, need))\n"
				: f.Result == "yes_no" && outs.Count > 0 ? $"\tif ok({call}) == 0 then return nil end\n\treturn {values}\n"
				: f.Result == "yes_no" ? $"\treturn ok({call}) ~= 0\n"
				: f.Result == "number" ? $"\treturn ok({call})\n"
				: outs.Count > 0 ? $"\tok({call})\n\treturn {values}\n" : $"\tok({call})\n");
			s.Append("end\n");
		}
		// several functions of the engine with one name
		string Sign(Function f) => string.Join(", ", f.Arguments.Skip(1).Where(a => a.Role is not (Role.Out or Role.OutHandle or Role.Buffer)).Select(a => a.Role switch { Role.Handle => $"\"{Word(a.Type)}\"", Role.Value => "\"number\"", Role.Numbers => "\"list\"", _ => $"\"{Snake(a.Role.ToString())}\"" }));
		// how many must be given when the last ones have defaults
		string Least(Function f) {
			var given = f.Arguments.Skip(1).Where(a => a.Role is not (Role.Out or Role.OutHandle or Role.Buffer)).ToList();
			int least = given.FindLastIndex(a => a.Usual == null) + 1;
			return least == given.Count ? "" : $", least = {least}";
		}
		foreach (var f in plain) {
			var others = plain.Where(o => o.First == f.Name).ToList();
			if (others.Count == 0) continue;
			s.Append($"M.{f.Name[5..]} = choose{{ {string.Join(", ", others.Prepend(f).Select(o => $"{{ call = M.{o.Name[5..]}, sign = {{ {Sign(o)} }}{Least(o)} }}"))} }}\n");
		}
		return s.Append("\nreturn M\n").ToString();
	}

	// ---- Rust

	private static string Rs(Type t) => t == typeof(int) ? "i32" : t == typeof(uint) ? "u32" : t == typeof(long) ? "i64" : t == typeof(ulong) ? "u64" : t == typeof(float) ? "f32" : t == typeof(double) ? "f64" : t == typeof(byte) ? "u8" : t == typeof(void) ? "c_void"
		: IsId(t) ? t.Name[..^2] : t == typeof(Info) ? "RawInfo" : t == typeof(SpriteData) ? "Sprite" : throw new NotSupportedException(t.ToString());
	private static readonly HashSet<string> RsWords = ["type", "move", "loop", "fn", "ref", "in", "box", "mod", "match", "use", "where", "let", "mut", "pub", "for", "if", "impl", "as", "dyn", "static", "const", "enum", "struct", "trait", "yield", "final", "override", "try"];
	private static string RsName(string n) => RsWords.Contains(n) ? "r#" + n : n is "self" ? "self_" : n;

	private static string Rust(List<Function> all, string part) {
		var s = new StringBuilder(part);
		var ids = typeof(Exports).Assembly.GetTypes().Where(IsId).Where(t => t != typeof(EngineId)).OrderBy(t => t.Name, StringComparer.Ordinal).ToList();
		s.Append("\nhandles!(").Append(string.Join(", ", ids.Select(Rs))).Append(");\n\n");
		string Struct(string word) => Rs(ids.First(t => Word(t) == word));
		foreach (var (word, parent) in Bind.Parents()) s.Append($"impl From<{Struct(word)}> for {Struct(parent)} {{\n    fn from(x: {Struct(word)}) -> Self {{\n        {Struct(parent)}(x.0)\n    }}\n}}\n");
		s.Append("\nextern \"C\" {\n");
		foreach (var f in all.Where(f => f.Plain)) {
			s.Append($"    fn {f.Name}(");
			s.Append(string.Join(", ", f.Arguments.SelectMany((a, i) => a.Role switch {
				Role.Value => new[] { $"a{i}: {Rs(a.Type)}" },
				Role.Handle => [$"a{i}: u64"],
				Role.Text or Role.Json => [$"a{i}: *const c_char"],
				Role.Bytes => [$"a{i}: *const u8", $"n{i}: i32"],
				Role.Numbers => [$"a{i}: *const {Rs(a.Type)}", $"n{i}: i32"],
				Role.OutHandle => [$"a{i}: *mut u64"],
				Role.Out => [$"a{i}: *mut {Rs(a.Type)}"],
				_ => [$"a{i}: *mut c_char", $"n{i}: i32"],
			}))).Append(") -> i32;\n");
		}
		s.Append("}\n");
		foreach (var group in all.Where(f => f.Plain && f.Arguments.Count > 0 && f.Arguments[0].Role == Role.Handle).GroupBy(f => f.Arguments[0].Type).OrderBy(g => g.Key.Name, StringComparer.Ordinal)) {
			s.Append($"\nimpl {Rs(group.Key)} {{\n");
			string own = group.Key == typeof(EngineId) ? "opdk_" : $"opdk_{Word(group.Key)}_";
			foreach (var f in group) s.Append(RustFunction(f, own));
			s.Append("}\n");
		}
		foreach (var f in all.Where(f => f.Plain && (f.Arguments.Count == 0 || f.Arguments[0].Role != Role.Handle)))
			if (!part.Contains($"pub fn {f.Name[5..]}(")) s.Append('\n').Append(RustFunction(f, null));
		return s.ToString();
	}

	// own: start of the names of a type, null for a function beside the types
	private static string RustFunction(Function f, string? own) {
		var s = new StringBuilder();
		var takes = new List<string>();
		var before = new StringBuilder();
		var given = new List<string>();
		var results = new List<(string type, string value)>();
		for (int i = 0; i < f.Arguments.Count; i++) {
			var a = f.Arguments[i];
			string n = RsName(a.Name);
			if (i == 0 && own != null) { given.Add("self.id()"); continue; }
			switch (a.Role) {
				case Role.Value: takes.Add($"{n}: {Rs(a.Type)}"); given.Add(n); break;
				case Role.Handle: takes.Add($"{n}: {Rs(a.Type)}"); given.Add($"{n}.id()"); break;
				case Role.Text: takes.Add($"{n}: &str"); before.Append($"        let t{i} = c_text({n})?;\n"); given.Add($"t{i}.as_ptr()"); break;
				case Role.Json: takes.Add($"{a.Name}: &str"); before.Append($"        let t{i} = c_text({a.Name})?;\n"); given.Add($"t{i}.as_ptr()"); break;
				case Role.Bytes: takes.Add($"{n}: &[u8]"); given.Add($"{n}.as_ptr(), {n}.len() as i32"); break;
				case Role.Numbers: takes.Add($"{n}: &[{Rs(a.Type)}]"); given.Add($"{n}.as_ptr(), {n}.len() as i32"); break;
				case Role.OutHandle: before.Append($"        let mut o{i} = 0u64;\n"); given.Add($"&mut o{i}"); results.Add((Rs(a.Type), $"{Rs(a.Type)}(o{i})")); break;
				case Role.Out when a.Count > 1: before.Append($"        let mut o{i} = [0 as {Rs(a.Type)}; {a.Count}];\n"); given.Add($"o{i}.as_mut_ptr()"); results.Add(($"[{Rs(a.Type)}; {a.Count}]", $"o{i}")); break;
				case Role.Out: before.Append($"        let mut o{i} = 0 as {Rs(a.Type)};\n"); given.Add($"&mut o{i}"); results.Add(a.YesNo ? ("bool", $"o{i} != 0") : (Rs(a.Type), $"o{i}")); break;
				case Role.Buffer: given.Add("b, n"); break;
			}
		}
		string call = $"unsafe {{ {f.Name}({string.Join(", ", given)}) }}";
		string type = results.Count == 1 ? results[0].type : "(" + string.Join(", ", results.Select(r => r.type)) + ")", value = results.Count == 1 ? results[0].value : "(" + string.Join(", ", results.Select(r => r.value)) + ")";
		var (gives, end) = f.Result switch {
			"text" or "json" => ("String", $"        read(|b, n| {call})\n"),
			"yes_no" when results.Count > 0 => ($"Option<{type}>", $"        Ok(if check({call})? != 0 {{ Some({value}) }} else {{ None }})\n"),
			"yes_no" => ("bool", $"        Ok(check({call})? != 0)\n"),
			"number" => ("i32", $"        check({call})\n"),
			_ => (type, $"        check({call})?;\n        Ok({value})\n"),
		};
		if (f.Doc != "") s.Append($"    /// {f.Doc.Replace("[", "\\[").Replace("]", "\\]").Replace("<", "\\<")}\n");
		string name = own != null && f.Name.StartsWith(own) ? f.Name[own.Length..] : f.Name[5..];
		if (own != null) takes.Insert(0, "&self");
		s.Append($"    pub fn {RsName(name)}({string.Join(", ", takes)}) -> Result<{gives}> {{\n{before}{end}    }}\n");
		return own != null ? s.ToString() : Regex.Replace(s.ToString(), "^    ", "", RegexOptions.Multiline);
	}

	internal static void Write(string folder) {
		var all = Functions();
		string parts = Path.Combine(folder, "parts");
		void Put(string name, string text) {
			string path = Path.Combine(folder, name);
			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
			File.WriteAllText(path, text.ReplaceLineEndings("\n"));
		}
		Put("opdk_api.json", Json(all));
		Put("c/opdk.h", Header(all));
		Put("python/opdk.py", Python(all, File.ReadAllText(Path.Combine(parts, "opdk.py")).ReplaceLineEndings("\n")));
		Put("luajit/opdk.lua", Lua(all, File.ReadAllText(Path.Combine(parts, "opdk.lua")).ReplaceLineEndings("\n")));
		Put("rust/src/lib.rs", Rust(all, File.ReadAllText(Path.Combine(parts, "lib.rs")).ReplaceLineEndings("\n")));
		Console.WriteLine($"{all.Count} functions");
	}
}
#endif
