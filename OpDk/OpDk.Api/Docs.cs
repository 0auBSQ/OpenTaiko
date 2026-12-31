using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace OpDk.Api;

// first sentence of the comments in the C# sources, by member
internal static class Docs {
	private static readonly Dictionary<string, string> _all = new();

	internal static void Read(string folder) {
		foreach (string file in Directory.GetFiles(folder, "*.xml"))
			foreach (var m in XDocument.Load(file).Descendants("member"))
				if (m.Attribute("name")?.Value is { } name && m.Element("summary") is { } text) _all.TryAdd(name, Plain(text));
	}

	private static string Plain(XElement e) {
		string s = string.Concat(e.Nodes().Select(n => n switch {
			XText t => t.Value,
			XElement { Name.LocalName: "see" } see => (see.Attribute("cref")?.Value ?? "").Split('.', ':', '(').LastOrDefault(p => p != "" && !p.Contains(')')) ?? "",
			XElement other => other.Attribute("name")?.Value ?? other.Value,
			_ => "",
		}));
		s = Regex.Replace(Regex.Replace(s, @"\bnil\b", "none"), @"\s+", " ").Trim();
		int end = s.Length < 240 ? -1 : s.IndexOf(". ", StringComparison.Ordinal);
		return end > 0 ? s[..(end + 1)] : s;
	}

	private static string Type(Type t) {
		if (t.IsByRef) return Type(t.GetElementType()!) + "@";
		if (t.IsPointer) return Type(t.GetElementType()!) + "*";
		if (t.IsArray) return Type(t.GetElementType()!) + "[]";
		if (t.IsGenericType) return t.Namespace + "." + t.Name.Split('`')[0] + "{" + string.Join(",", t.GetGenericArguments().Select(Type)) + "}";
		return t.IsFunctionPointer ? "?" : t.FullName!.Replace('+', '.');
	}
	internal static string Of(MemberInfo m) {
		if (m is Type t) return _all.GetValueOrDefault("T:" + t.FullName, "");
		string at = m.DeclaringType!.FullName!.Replace('+', '.') + "." + m.Name;
		string key = m switch {
			MethodInfo f => "M:" + at + (f.GetParameters().Length == 0 ? "" : "(" + string.Join(",", f.GetParameters().Select(p => Type(p.ParameterType))) + ")"),
			PropertyInfo => "P:" + at,
			_ => "F:" + at,
		};
		// function pointers have no short name in the file
		if (key.Contains('?')) return _all.FirstOrDefault(p => p.Key.StartsWith("M:" + at + "(")).Value ?? "";
		return _all.GetValueOrDefault(key, "");
	}
}
