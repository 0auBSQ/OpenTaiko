using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace OpenTaiko {
	/// <summary>A picture named in a material file. Path: from the stage folder. Wrap, Filter: null = not given, MaxSize 0 too.</summary>
	internal readonly record struct MapFile(string Path, bool Data, string? WrapU, string? WrapV, string? Filter, int MaxSize);

	// materials as JSON: the keys of CreateMaterial, maps and code as file names
	internal static class MaterialFile {
		private static readonly string[] s_mapKeys = { "file", "uv", "scale", "offset", "rotate", "wrap", "filter", "maxSize" };
		private static readonly string[] s_wraps = { "repeat", "clamp", "mirror" }, s_filters = { "nearest", "linear", "mipmap", "aniso", "aniso2", "aniso4", "aniso8", "aniso16" };

		/// <summary>Fills a material from a file, also a second time: what the file no longer names goes back to the default.
		/// False and an error line when the file is missing. An error in the file throws and changes nothing.</summary>
		/// <param name="full">Path on disk.</param>
		/// <param name="shown">Path as the stage gave it: for messages, and where the names in the file start.</param>
		/// <param name="texture">Gives the texture id of a picture, -1 without one.</param>
		/// <param name="code">Text of a shader file, null when missing.</param>
		internal static bool Load(Material material, string full, string shown, Func<MapFile, int> texture, Func<string, string?> code) {
			byte[] json;
			try { json = File.ReadAllBytes(full); }
			catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) {
				Trace.TraceError($"LoadMaterial {shown}: file not found");
				return false;
			}
			Read(material, json, shown, texture, code);
			return true;
		}

		internal static void Read(Material material, byte[] json, string shown, Func<MapFile, int> texture, Func<string, string?> code) {
			var lines = new Dictionary<string, int>();
			string? before = material.File;
			try {
				var values = Parse(json, lines);
				string folder = (Path.GetDirectoryName(shown) ?? "").Replace('\\', '/');
				string Beside(string file) => folder == "" || Path.IsPathRooted(file) ? file : folder.TrimEnd('/') + "/" + file;
				var ready = values.ToDictionary(v => v.Key, v => Replace(v.Key, v.Value, texture, code, Beside));
				material.File = shown;
				material.Apply(ready, true);
			} catch (MaterialError e) {
				material.File = before;
				throw new ArgumentException($"LoadMaterial {shown}{At(lines, e.Key)}: {e.Message}");
			} catch (JsonException e) {
				material.File = before;
				string text = e.Message; int cut = text.IndexOf(" LineNumber:", StringComparison.Ordinal);
				throw new ArgumentException($"LoadMaterial {shown}, line {(e.LineNumber ?? 0) + 1}: {(cut > 0 ? text[..cut] : text)}");
			}
		}

		// the line of a key, or of the key around it
		private static string At(Dictionary<string, int> lines, string key) {
			for (; ; key = key[..key.LastIndexOf('.')]) {
				if (lines.TryGetValue(key, out int line)) return $", line {line}";
				if (!key.Contains('.')) return "";
			}
		}

		// ── files to ids and texts ──
		private static object? Replace(string key, object? value, Func<MapFile, int> texture, Func<string, string?> code, Func<string, string> beside) {
			int k = MaterialKeys.Index(key);
			if (k < 0 || value == null) return value;
			var info = MaterialKeys.All[k];
			switch (info.Kind) {
				case MaterialKeys.Kind.Map: return Map(key, key, value, MaterialKeys.NeedsData(info.Slot), false, texture, beside);
				case MaterialKeys.Kind.Textures when value is Dictionary<string, object?> t:
					return t.ToDictionary(e => e.Key, e => { MaterialKeys.CheckName(key, e.Key); return Map(key + "." + e.Key, e.Key, e.Value, false, true, texture, beside); });
				case MaterialKeys.Kind.Code when value is Dictionary<string, object?> c:
					return c.ToDictionary(e => e.Key, e => (object?)(e.Value is not string file ? e.Value
						: code(beside(file)) ?? throw new MaterialError(key + "." + e.Key, $"shader file '{file}' not found")));
				default: return value;
			}
		}

		// free: a texture for snippets, its file says what it holds
		private static object? Map(string at, string name, object? value, bool data, bool free, Func<MapFile, int> texture, Func<string, string> beside) {
			if (value is null or false) return null;
			if (value is string only) return (double)texture(new MapFile(beside(only), data, null, null, null, 0));
			if (value is not Dictionary<string, object?> t || !(t.GetValueOrDefault("file") is string file))
				throw new MaterialError(at, $"'{name}' needs a file name or {{\"file\": name}}, got {(value is Dictionary<string, object?> ? "no file" : Material.What(value))}");
			string? wrapU = null, wrapV = null, filter = null; int size = 0;
			var map = new Dictionary<string, object?>();
			string One(string key, object? v, string[] words) => v is string s && words.Contains(s) ? s
				: throw new MaterialError($"{at}.{key}", $"'{name}.{key}' needs {string.Join(", ", words)}, got {(v is string x ? $"'{x}'" : Material.What(v))}");
			foreach (var (key, v) in t) {
				switch (key) {
					case "file": break;
					case "uv" or "scale" or "offset" or "rotate": map[key] = v; break;
					case "wrap" when v is object?[] { Length: 2 } both: wrapU = One(key, both[0], s_wraps); wrapV = One(key, both[1], s_wraps); break;
					case "wrap": wrapU = wrapV = One(key, v, s_wraps); break;
					case "filter": filter = One(key, v, s_filters); break;
					case "maxSize":
						if (v is not double n || n != Math.Floor(n) || n < 16 || n > 4096) throw new MaterialError($"{at}.{key}", $"'{name}.{key}' needs 16 to 4096");
						size = (int)n;
						break;
					case "kind" when free: data = One(key, v, new[] { "color", "data" }) == "data"; break;
					default: throw new MaterialError($"{at}.{key}", $"unknown key '{name}.{key}'" + MaterialKeys.Hint(key, free ? s_mapKeys.Append("kind") : s_mapKeys));
				}
			}
			map["tex"] = (double)texture(new MapFile(beside(file), data, wrapU, wrapV, filter, size));
			return map;
		}

		// ── JSON ──
		private static Dictionary<string, object?> Parse(ReadOnlySpan<byte> json, Dictionary<string, int> lines) {
			if (json.StartsWith(Encoding.UTF8.Preamble)) json = json[Encoding.UTF8.Preamble.Length..];
			var reader = new Utf8JsonReader(json);
			int line = 1, seen = 0;
			reader.Read();
			if (reader.TokenType != JsonTokenType.StartObject) throw new MaterialError("", "an object { } expected");
			var values = Object(ref reader, json, "", lines, ref line, ref seen);
			reader.Read();   // text behind the object is an error
			return values;
		}

		private static Dictionary<string, object?> Object(ref Utf8JsonReader reader, ReadOnlySpan<byte> json, string group, Dictionary<string, int> lines, ref int line, ref int seen) {
			var values = new Dictionary<string, object?>();
			while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName) {
				string name = Text(ref reader, group), at = group + name;
				for (; seen < reader.TokenStartIndex; seen++) if (json[seen] == '\n') line++;
				bool twice = values.ContainsKey(name);
				lines[at] = line;
				if (twice) throw new MaterialError(at, $"'{name}' is given twice");
				reader.Read();
				values[name] = Any(ref reader, json, at + ".", lines, ref line, ref seen);
			}
			return values;
		}

		private static object? Any(ref Utf8JsonReader reader, ReadOnlySpan<byte> json, string group, Dictionary<string, int> lines, ref int line, ref int seen) {
			switch (reader.TokenType) {
				case JsonTokenType.StartObject: return Object(ref reader, json, group, lines, ref line, ref seen);
				case JsonTokenType.StartArray:
					var list = new List<object?>();
					while (reader.Read() && reader.TokenType != JsonTokenType.EndArray) list.Add(Any(ref reader, json, group, lines, ref line, ref seen));
					return list.ToArray();
				case JsonTokenType.String: return Text(ref reader, group);
				case JsonTokenType.Number: return reader.GetDouble();
				case JsonTokenType.True: return true;
				case JsonTokenType.False: return false;
				default: return null;
			}
		}

		private static string Text(ref Utf8JsonReader reader, string group) {
			try { return reader.GetString()!; }
			catch (InvalidOperationException) { throw new MaterialError(group.TrimEnd('.'), "the text is not UTF-8"); }
		}
	}
}
