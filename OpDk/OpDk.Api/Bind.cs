using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using OpDk.UI;

namespace OpDk.Api;

// C functions for the public members of the engine's classes
internal static class Bind {
	// class and the word its functions start with; several classes may share one
	private static readonly (Type type, string word)[] Classes = [
		(typeof(Texture), "picture"), (typeof(Canvas), "canvas"), (typeof(Sound), "sound"),
		(typeof(Scene3D), "scene"), (typeof(SceneCaps), "caps"), (typeof(SceneMesh), "mesh"), (typeof(SdfShape), "shape"), (typeof(SceneTarget), "target"),
		(typeof(IModel), "model"), (typeof(GltfModel), "model"), (typeof(ObjModel), "model"), (typeof(ModelAnimator), "animator"), (typeof(ModelMaterial), "model_material"), (typeof(ModelLight), "model_light"),
		(typeof(Material), "material"), (typeof(Light), "light"), (typeof(Decal), "decal"), (typeof(Emitter), "emitter"), (typeof(Impostor), "impostor"),
		(typeof(FogVolume), "fog"), (typeof(Scatter), "scatter"), (typeof(BakeJob), "bake_job"), (typeof(SceneBake), "bake"),
		(typeof(PhysicsWorld), "world"), (typeof(PhysicsBody), "body"), (typeof(BoxCollider), "box"), (typeof(MeshCollider), "mesh_collider"), (typeof(VehicleBody), "vehicle"), (typeof(WheelCollider), "wheel"),
		(typeof(Collider), "collider"), (typeof(SphereCollider), "sphere_collider"), (typeof(AABBCollider), "box_collider"), (typeof(CapsuleCollider), "capsule_collider"), (typeof(Ray), "ray"),
		(typeof(NavGraph), "graph"), (typeof(NavPath), "path"), (typeof(Heightfield), "heightfield"), (typeof(Splatmap), "splatmap"),
		(typeof(Ui), "ui"), (typeof(Element), "element"), (typeof(Panel), "panel"), (typeof(Label), "label"), (typeof(Button), "button"), (typeof(Toggle), "toggle"), (typeof(Slider), "slider"), (typeof(Choice), "choice"),
		(typeof(TextBox), "textbox"), (typeof(ListBox), "list"), (typeof(Image), "image"), (typeof(Progress), "progress"), (typeof(Rooms), "rooms"),
	];
	// one per engine: their functions take the engine
	private static readonly (Type type, string word)[] Makers = [
		(typeof(Models), "models"), (typeof(Physics), "physics"), (typeof(Colliders), "colliders"), (typeof(PathFinding), "pathfinding"), (typeof(Heightmaps), "heightmaps"),
	];
	// the rest of these classes belongs to the matches of OpenTaiko, or is written by hand
	private static readonly Dictionary<Type, HashSet<string>> Only = new() {
		[typeof(Rooms)] = ["SetLocalPlayer", "PeekStageId", "JoinRoom", "Leave", "Broadcast", "SendTo", "IsHost", "HasHostRole", "HostRoleId", "SelfId", "Connected", "PeerCount", "PeersJson", "RotateHost", "SetHostRole", "PortOverride"],
	};
	private static readonly NullabilityInfoContext Nulls = new();
	private static readonly List<string> Skipped = [];

	private sealed record Function(string Name, string Doc, string Parameters, string Body, string? First);

	private static string Snake(string s) => Regex.Replace(Regex.Replace(s, "([A-Z]+)([A-Z][a-z])", "$1_$2"), "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant();
	private static string Handle(Type t) => string.Concat(Classes.First(c => c.type == t).word.Split('_').Select(p => char.ToUpper(p[0]) + p[1..])) + "Id";
	private static bool IsHandle(Type t) => Classes.Any(c => c.type == t);
	private static string Name(Type t) => t.IsNested ? t.DeclaringType!.Name + "." + t.Name : t.Name;
	private static string Safe(string name) => name is "object" or "out" or "in" or "ref" or "base" or "params" or "string" or "event" or "lock" or "fixed" or "default" or "e" ? "@" + name : name;

	// C# type of a plain value that crosses the border as it is
	private static string? Number(Type t) => t == typeof(int) ? "int" : t == typeof(long) ? "long" : t == typeof(double) ? "double" : t == typeof(float) ? "float" : t == typeof(uint) ? "uint" : t == typeof(ulong) ? "ulong" : t == typeof(byte) ? "byte" : t == typeof(bool) ? "bool" : null;

	// [Usual(0.3)] in front of an argument that may be left out
	private static string Usual(ParameterInfo p) => !p.HasDefaultValue ? "" : p.DefaultValue switch {
		null => "[Usual(null)] ",
		bool b => $"[Usual({(b ? 1 : 0)})] ",
		string s => $"[Usual(\"{s}\")] ",
		double.NaN => "[Usual(double.NaN)] ",
		IFormattable n => $"[Usual({n.ToString(null, System.Globalization.CultureInfo.InvariantCulture)})] ",
		_ => "",
	};

	private static bool Take(ParameterInfo p, List<string> outer, List<string> inner) {
		int from = outer.Count;
		if (!TakePlain(p, outer, inner)) return false;
		if (p.ParameterType != typeof(byte[]) && !p.ParameterType.IsArray) outer[from] = Usual(p) + outer[from];
		return true;
	}
	private static bool TakePlain(ParameterInfo p, List<string> outer, List<string> inner) {
		var t = p.ParameterType;
		string n = Safe(p.Name!);
		bool mayBeNull = Nulls.Create(p).WriteState != NullabilityState.NotNull;
		if (t == typeof(bool)) { outer.Add($"int {n}"); inner.Add($"{n} != 0"); }
		else if (Number(t) is { } number) { outer.Add($"{number} {n}"); inner.Add(n); }
		else if (t == typeof(string)) { outer.Add($"byte* {n}"); inner.Add(mayBeNull ? $"TextOrNull({n})" : $"Text({n})"); }
		else if (t == typeof(object)) { outer.Add($"byte* {p.Name}_json"); inner.Add($"Json({p.Name}_json)"); }
		else if (t == typeof(byte[])) { outer.Add($"byte* {n}"); outer.Add($"int {p.Name}_size"); inner.Add($"Bytes({n}, {p.Name}_size)"); }
		else if (t == typeof(float[]) || t == typeof(double[]) || t == typeof(int[])) { string one = Number(t.GetElementType()!)!; outer.Add($"{one}* {n}"); outer.Add($"int {p.Name}_count"); inner.Add($"Array({n}, {p.Name}_count)"); }
		else if (IsHandle(t)) { outer.Add($"{Handle(t)} {n}"); inner.Add(mayBeNull ? $"GetOrNull<{Name(t)}>((ulong){n})" : $"Get<{Name(t)}>((ulong){n})"); }
		else if (t.IsByRef && p.IsOut && Number(t.GetElementType()!) is { } given and not "bool") { outer.Add($"[Out] {given}* {n}"); inner.Add($"out *Need({n})"); }
		else return false;
		return true;
	}

	// the end of a function: what the call gives back
	private static string? Give(Type t, string call, Type owner, List<string> outer) {
		if (t == typeof(object)) {
			if (owner != typeof(Material)) return null;
			outer.Add("byte* buffer"); outer.Add("int size");
			return $"return Copy(ToJson({call}), buffer, size);";
		}
		// a method that gives its own kind back returns the object itself, but a panel can hold panels
		if (t == typeof(void) || !typeof(Element).IsAssignableFrom(owner) && (t == owner || owner.IsSubclassOf(t))) return $"{call}; return 0;";
		if (t == typeof(bool)) return $"return {call} ? 1 : 0;";
		if (t == typeof(string)) { outer.Add("byte* buffer"); outer.Add("int size"); return $"return Copy({call}, buffer, size);"; }
		if (Number(t) is { } number) { outer.Add($"[Out] {number}* value"); return $"*Need(value) = {call}; return 0;"; }
		if (IsHandle(t)) { outer.Add($"[Out] {Handle(t)}* made");
			// parts of an object end with it
			var from = Regex.Match(call, @"^Get<\w+>\(\(ulong\)(\w+)\)");
			return $"*Need(made) = ({Handle(t)})Add({call}{(from.Success ? $", (ulong){from.Groups[1].Value}" : "")}); return 0;";
		}
		// 1 with the value, or 0
		if (Nullable.GetUnderlyingType(t) is { } inside && Number(inside) is { } maybe and not "bool") { outer.Add($"[Out] {maybe}* value"); return $"Need(value); if ({call} is not {{ }} result_) return 0; *value = result_; return 1;"; }
		if (typeof(ITuple).IsAssignableFrom(t)) {
			var parts = Parts(t);
			if (parts.Any(p => Number(p) == null)) return null;
			string first = Number(parts[0])!;
			if (parts.All(p => p == parts[0]) && first != "bool") {
				outer.Add($"[Out] {first}* values{parts.Count}");
				string v = $"values{parts.Count}";
				return $"var result_ = {call}; Need({v}); " + string.Concat(parts.Select((_, i) => $"{v}[{i}] = result_.{Item(i)}; ")) + "return 0;";
			}
			var names = parts.Select((p, i) => { string n = $"value{i + 1}"; outer.Add($"[Out] {(p == typeof(bool) ? "[YesNo] int" : Number(p))}* {n}"); return $"*Need({n}) = result_.{Item(i)}{(p == typeof(bool) ? " ? 1 : 0" : "")}; "; }).ToList();
			return $"var result_ = {call}; {string.Concat(names)}return 0;";
		}
		return null;
	}
	private static List<Type> Parts(Type t) {
		var a = t.GetGenericArguments().ToList();
		if (a.Count == 8) { var rest = Parts(a[7]); a.RemoveAt(7); a.AddRange(rest); }
		return a;
	}
	private static string Item(int i) => "Item" + (i + 1);

	private static void Members(Type type, string word, bool maker, List<Function> all) {
		string self = maker ? $"Of<{Name(type)}>((ulong)engine)" : $"Get<{Name(type)}>((ulong){Safe(word)})";
		string first = maker ? "EngineId engine" : $"{Handle(type)} {Safe(word)}";
		var flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;
		var made = new List<(string name, MemberInfo from, List<string> outer, string body, ParameterInfo[] ps)>();

		var only = Only.GetValueOrDefault(type);
		foreach (var m in type.GetMethods(flags).Where(m => (only?.Contains(m.Name) ?? true) && !m.IsSpecialName && !m.IsGenericMethod && m.Name is not ("Dispose" or "GetHashCode" or "Equals" or "ToString" or "GetType" or "SavePng" or "SavePngBuffered") && !(type == typeof(Models) && m.Name == "Load"))) {
			if (m.GetBaseDefinition().DeclaringType != type && Classes.Any(c => c.type == m.GetBaseDefinition().DeclaringType)) continue;
			List<string> outer = [first], inner = [];
			var ps = m.GetParameters();
			if (ps.FirstOrDefault(p => !Take(p, outer, inner)) is { } odd) { Skipped.Add($"{Name(type)}.{m.Name}: {odd.ParameterType.Name} {odd.Name}"); continue; }
			if (Give(m.ReturnType, $"{self}.{m.Name}({string.Join(", ", inner)})", type, outer) is not { } body) { Skipped.Add($"{Name(type)}.{m.Name}: returns {m.ReturnType.Name}"); continue; }
			made.Add((Snake(m.Name), m, outer, body, ps));
		}
		foreach (var p in type.GetProperties(flags).Where(p => p.GetIndexParameters().Length == 0).Cast<MemberInfo>().Concat(type.GetFields(flags)).Where(p => only?.Contains(p.Name) ?? !(type == typeof(Element) && p.Name == "Parent"))) {
			var (t, read, write) = p is PropertyInfo q ? (q.PropertyType, q.GetMethod?.IsPublic == true, q.SetMethod?.IsPublic == true) : (((FieldInfo)p).FieldType, true, !((FieldInfo)p).IsInitOnly);
			string name = Snake(p.Name);
			bool any = false;
			if (read) {
				List<string> outer = [first];
				if (t != type && !type.IsSubclassOf(t) && Give(t, $"{self}.{p.Name}", typeof(void), outer) is { } body) { made.Add(("get_" + name, p, outer, body, [])); any = true; }
			}
			if (write) {
				string? value = t == typeof(bool) ? "value != 0" : Number(t) != null ? "value" : t == typeof(string) ? "Text(value)" : IsHandle(t) ? $"GetOrNull<{Name(t)}>((ulong)value)!" : null;
				string kind = t == typeof(bool) ? "int" : t == typeof(string) ? "byte*" : IsHandle(t) ? Handle(t) : Number(t) ?? "";
				if (value != null) { made.Add(("set_" + name, p, [first, $"{kind} value"], $"{self}.{p.Name} = {value}; return 0;", [])); any = true; }
			}
			if (!any) Skipped.Add($"{Name(type)}.{p.Name}: {t.Name}");
		}

		// GetX and SetX go before a field or property X
		foreach (var same in made.Where(f => f.from is not MethodInfo).ToList())
			if (made.Any(f => f.from is MethodInfo && f.name == same.name && f.outer.Count == same.outer.Count) || made.First(f => f.name == same.name && f.from is not MethodInfo) != same) made.Remove(same);

		// the shortest of several with one name keeps it, the others say what they add
		foreach (var same in made.GroupBy(f => f.name)) {
			var known = new HashSet<string>();
			ParameterInfo[]? least = null;
			string? firstName = null;
			foreach (var f in same.OrderBy(f => f.ps.Length)) {
				string name = f.name;
				if (least != null) {
					var more = f.ps.Where(p => least.All(l => l.Name != p.Name)).Select(p => Snake(p.Name!)).ToList();
					var other = f.ps.Zip(least).Where(z => z.First.ParameterType != z.Second.ParameterType).Select(z => z.First.ParameterType == typeof(object) ? "json" : IsHandle(z.First.ParameterType) ? Classes.First(c => c.type == z.First.ParameterType).word : Snake(z.First.ParameterType.Name)).ToList();
					name += "_" + string.Join("_", more.Count is > 0 and < 4 ? more : more.Count > 0 ? [$"{f.ps.Length}"] : other);
				}
				least ??= f.ps;
				string whole = $"opdk_{word}_{name}";
				if (known.Contains(whole) && f.ps.Length == least.Length) {
					// more than one kind of argument differs
					foreach (var (mine, theirs) in f.ps.Zip(least)) if (mine.ParameterType != theirs.ParameterType && IsHandle(mine.ParameterType) && !name.EndsWith("_" + Classes.First(c => c.type == mine.ParameterType).word)) name += "_" + Classes.First(c => c.type == mine.ParameterType).word;
					whole = $"opdk_{word}_{name}";
				}
				if (all.Any(a => a.Name == whole)) { if (type != typeof(ObjModel) && type != typeof(GltfModel)) Skipped.Add($"{Name(type)}.{f.from.Name}: a second {whole}"); continue; }
				if (!known.Add(whole)) { Skipped.Add($"{Name(type)}.{f.from.Name}: a second {whole}"); continue; }
				all.Add(new(whole, Docs.Of(f.from), string.Join(", ", f.outer), f.body, firstName));
				firstName ??= whole;
			}
		}
	}

	/// <summary>Words of classes and of the class they come from.</summary>
	internal static IEnumerable<(string word, string parent)> Parents() {
		foreach (var (type, word) in Classes)
			for (var up = type.BaseType; up != null; up = up.BaseType)
				if (Classes.FirstOrDefault(c => c.type == up).word is { } parent) {
					if (parent != word) yield return (word, parent);
					break;
				}
	}

	internal static void Write(string file) {
		var all = new List<Function>();
		foreach (var (type, word) in Classes) Members(type, word, false, all);
		foreach (var (type, word) in Makers) Members(type, word, true, all);
		var s = new StringBuilder("// made from the public members of the engine, changes here are lost\n#nullable enable\nusing System.Runtime.CompilerServices;\nusing System.Runtime.InteropServices;\nusing OpDk.UI;\n\nnamespace OpDk.Native;\n\n");
		foreach (string h in Classes.Select(c => Handle(c.type)).Distinct()) s.Append($"public enum {h} : ulong {{ None }}\n");
		s.Append("\npublic static unsafe partial class Exports {\n");
		foreach (var f in all.OrderBy(f => f.Name, StringComparer.Ordinal)) {
			if (f.Doc != "") s.Append($"\t/// <summary>{System.Security.SecurityElement.Escape(f.Doc)}</summary>\n");
			if (f.Body.StartsWith("Need(value); if") || f.Body.EndsWith("? 1 : 0;")) s.Append("\t[YesNo]\n");
			if (f.Body.StartsWith("return Copy(ToJson(")) s.Append("\t[JsonText]\n");
			if (f.First != null) s.Append($"\t[VariantOf(\"{f.First}\")]\n");
			s.Append($"\t[UnmanagedCallersOnly(EntryPoint = \"{f.Name}\", CallConvs = [typeof(CallConvCdecl)])]\n");
			s.Append($"\tpublic static int {f.Name[5..]}({f.Parameters}) {{ try {{ {f.Body} }} catch (Exception error_) {{ return Fail(error_); }} }}\n");
		}
		s.Append("}\n");
		File.WriteAllText(file, s.ToString());
		Console.WriteLine($"{all.Count} functions, {Skipped.Count} members left out");
		foreach (string k in Skipped) Console.WriteLine("  " + k);
	}
}
