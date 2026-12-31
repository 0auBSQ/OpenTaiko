using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NLua;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// what scripts can reach (members.txt) and how it behaves (behaviour.lua, behaviour.txt).
	// LUA_API_OUT=<folder> writes both lists there
	[Collection("lua modules")]
	public sealed class LuaApiTests : IDisposable {
		private const BindingFlags Any = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
		private readonly string _dir = Path.Combine(Path.GetTempPath(), "lua_api_" + Guid.NewGuid().ToString("N"));
		private readonly PropertyInfo _stores = typeof(OpenTaiko.OpenTaiko).GetProperty("GlobalStores", Any)!;
		private readonly object? _oldStores;

		public LuaApiTests() {
			Directory.CreateDirectory(_dir);
			var config = typeof(OpenTaiko.OpenTaiko).GetProperty(nameof(OpenTaiko.OpenTaiko.ConfigIni))!;
			if (config.GetValue(null) == null) config.SetValue(null, new CConfigIni());
			_oldStores = _stores.GetValue(null);
			_stores.SetValue(null, new LuaGlobalStores());
		}
		public void Dispose() {
			_stores.SetValue(null, _oldStores);
			try { Directory.Delete(_dir, true); } catch (IOException) { }
		}

		private sealed class Activity : CLuaActivityScriptBase {
			public Activity(string dir, bool writable) : base(dir, "api", writable: writable) { }
			public Lua State => LuaScript;
		}
		private static Lua StateOf(CLuaScript script) => (Lua)typeof(CLuaScript).GetProperty("LuaScript", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(script)!;

		private string Script(string name, string text) {
			string dir = Path.Combine(_dir, name);
			Directory.CreateDirectory(dir);
			File.WriteAllText(Path.Combine(dir, "Script.lua"), text);
			return dir;
		}

		private static string Expected(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "LuaApi", name)).Replace("\r", "").TrimEnd('\n');
		private static void Same(string name, string got) {
			got = got.Replace("\r", "");
			if (Environment.GetEnvironmentVariable("LUA_API_OUT") is { Length: > 0 } folder) { Directory.CreateDirectory(folder); File.WriteAllText(Path.Combine(folder, name), got + "\n"); return; }
			string[] want = Expected(name).Split('\n'), have = got.Split('\n');
			var gone = want.Except(have).ToArray(); var added = have.Except(want).ToArray();
			Assert.True(gone.Length == 0 && added.Length == 0, $"{name}: {gone.Length} lines gone or changed, {added.Length} new\n- {string.Join("\n- ", gone.Take(40))}\n+ {string.Join("\n+ ", added.Take(40))}");
			Assert.Equal(want, have);
		}

		// ---- members

		// C# names that differ from the ones in members.txt
		private static readonly Dictionary<string, string> Names = new() {
			["Texture"] = "LuaTexture", ["Textures"] = "LuaTextureFunc", ["Canvas"] = "LuaCanvas", ["Canvases"] = "LuaCanvasFunc",
			["Scene3D"] = "Lua3DScene", ["Scenes3D"] = "Lua3DSceneFunc", ["Models"] = "LuaModelFunc", ["Physics"] = "LuaPhysicsFunc",
			["Colliders"] = "LuaCollidersFunc", ["PathFinding"] = "LuaPathfindFunc", ["Heightfield"] = "LuaHeightfield", ["Splatmap"] = "LuaSplatmap",
			["Heightmaps"] = "LuaHeightmapFunc", ["Sound"] = "LuaSound", ["Sounds"] = "LuaSoundFunc", ["Video"] = "LuaVideo",
			["Videos"] = "LuaVideoFunc", ["Font"] = "LuaText", ["Fonts"] = "LuaTextFunc", ["GlyphFont"] = "LuaGlyphText",
			["Rgba"] = "LuaColor", ["Colors"] = "LuaColorFunc", ["PixelSize"] = "LuaSize", ["Sizes"] = "LuaSizeFunc",
			["Counter"] = "LuaCounter", ["Counters"] = "LuaCounterFunc", ["VecN"] = "LuaVector", ["VecNs"] = "LuaVectorFunc",
			["MatN"] = "LuaMatrix", ["MatNs"] = "LuaMatrixFunc", ["Quat"] = "LuaQuaternion", ["Quats"] = "LuaQuaternionFunc",
			["GradientMap"] = "LuaGradientMap", ["GradientMaps"] = "LuaGradientMapFunc", ["ScreenCamera"] = "LuaGlobalCamera", ["Graphics"] = "LuaGraphicsFunc",
			["JsonFiles"] = "LuaJsonLoaderFunc", ["IniFile"] = "LuaIni", ["IniFiles"] = "LuaIniLoaderFunc", ["KeyEvent"] = "LuaInputEvent",
			["TextField"] = "LuaTextInput", ["Rooms"] = "LuaNetworking", ["DataStore"] = "LuaDataStorage", ["DataStores"] = "LuaDataStorageFunc",
			["ReadOnlyDataStore"] = "LuaRODataStorage", ["ReadOnlyDataStores"] = "LuaRODataStorageFunc", ["Sql"] = "LuaSQL", ["SqlDatabases"] = "LuaSQLFunc",
			["AviUtl2Project"] = "LuaAviUtl2Project", ["AviUtl2Projects"] = "LuaAviUtl2Func", ["ISeekable"] = "ILuaSeekable", ["ISeekableInMs"] = "ILuaSeekableInMs",
			["ILoopable"] = "ILuaLoopable", ["Vec2"] = "LuaVector2", ["Vec2s"] = "LuaVector2Func", ["Mat2"] = "LuaMatrix2",
			["Mat2s"] = "LuaMatrix2Func", ["Vec3"] = "LuaVector3", ["Vec3s"] = "LuaVector3Func", ["Mat3"] = "LuaMatrix3",
			["Mat3s"] = "LuaMatrix3Func", ["Vec4"] = "LuaVector4", ["Vec4s"] = "LuaVector4Func", ["Mat4"] = "LuaMatrix4",
			["Mat4s"] = "LuaMatrix4Func",
		};

		// types scripts get from places other than the globals of an activity
		private static readonly Type[] More = { typeof(LuaPuchicharaDatabase), typeof(LuaCharacterDatabase), typeof(LuaResultInfo), typeof(CLuaKeyConfigService), typeof(LuaSaveFile), typeof(LuaROSaveFile) };

		private static readonly Assembly[] Assemblies = { typeof(OpenTaiko.OpenTaiko).Assembly, typeof(Texture).Assembly, typeof(CSound).Assembly, typeof(Video).Assembly, typeof(DataStore).Assembly, typeof(Rooms).Assembly, typeof(CLuaScript).Assembly, typeof(AviUtl2Project).Assembly };
		private static bool Ours(Type t) => Assemblies.Contains(t.Assembly);
		private static string Name(Type t) {
			if (t.IsByRef) return "ref " + Name(t.GetElementType()!);
			if (t.IsArray) return Name(t.GetElementType()!) + "[]";
			if (Nullable.GetUnderlyingType(t) is { } inner) return Name(inner) + "?";
			if (t == typeof(object) || t.FullName is "NLua.LuaTable" or "NLua.LuaFunction" or "OpDk.Table") return "any";
			string own = Names.GetValueOrDefault(t.Name, t.Name);
			return t.IsGenericType ? own.Split('`')[0] + "<" + string.Join(",", t.GetGenericArguments().Select(Name)) + ">" : own;
		}
		private static IEnumerable<Type> Parts(Type t) {
			if (t.HasElementType) return Parts(t.GetElementType()!);
			return t.IsGenericType ? t.GetGenericArguments().SelectMany(Parts).Append(t) : new[] { t };
		}
		private static string Arguments(MethodInfo m) => "(" + string.Join(", ", m.GetParameters().Select(p =>
			(p.IsOut ? "out " : p.IsDefined(typeof(ParamArrayAttribute)) ? "params " : "") + Name(p.ParameterType) + (p.HasDefaultValue ? " = " + (p.DefaultValue ?? "nil") : ""))) + ")";

		private static List<string> Members(IEnumerable<(string Name, Type Type)> roots) {
			var lines = new List<string>(); var seen = new HashSet<Type>(); var open = new Queue<Type>();
			void Reach(Type t) { foreach (var p in Parts(t)) if (Ours(p) && !p.IsEnum && !typeof(Delegate).IsAssignableFrom(p) && seen.Add(p)) open.Enqueue(p); }
			foreach (var (name, type) in roots) {
				if (typeof(Delegate).IsAssignableFrom(type)) {
					var call = type.GetMethod("Invoke")!;
					lines.Add($"{name} {Arguments(call)} {Name(call.ReturnType)}");
					Reach(call.ReturnType); foreach (var p in call.GetParameters()) Reach(p.ParameterType);
				} else { lines.Add($"{name} is {Name(type)}"); Reach(type); }
			}
			var all = Assemblies.SelectMany(a => a.GetTypes()).ToArray();
			while (open.TryDequeue(out var type)) {
				if (!type.IsSealed && !type.ContainsGenericParameters)
					foreach (var other in all) if (other != type && other != typeof(CTextureAf) && type.IsAssignableFrom(other) && !other.IsInterface && other.Name.IndexOf('<') < 0) Reach(other);
				string? hidden = (string?)typeof(LuaSecurity).GetMethod("ComputeHiddenNames", Any)!.Invoke(null, new object[] { type });
				if (hidden == null) continue;
				var no = hidden.Split('\n').ToHashSet();
				foreach (var m in type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy)) {
					if (no.Contains(m.Name) || m.DeclaringType == typeof(object) || m is MethodInfo { IsSpecialName: true } or ConstructorInfo or Type) continue;
					string line = $"{Name(type)}.{m.Name}";
					switch (m) {
						case MethodInfo f:
							if (f.GetBaseDefinition().DeclaringType == typeof(object)) continue;
							line += $"{Arguments(f)} {Name(f.ReturnType)}"; Reach(f.ReturnType); break;
						case PropertyInfo p: line += $" {Name(p.PropertyType)}{(p.GetGetMethod() != null ? " get" : "")}{(p.GetSetMethod() is { } set ? set.ReturnParameter.GetRequiredCustomModifiers().Length > 0 ? " init" : " set" : "")}"; Reach(p.PropertyType); break;
						case FieldInfo f: line += $" {Name(f.FieldType)} field{(f.IsInitOnly ? " fixed" : "")}"; Reach(f.FieldType); break;
						default: line += " " + m.MemberType; break;
					}
					lines.Add(line);
				}
			}
			return lines.Distinct().Order(StringComparer.Ordinal).ToList();
		}

		private IEnumerable<(string, Type)> Globals(CLuaScript script, string kind) {
			var state = StateOf(script);
			using var all = (LuaTable)state["_G"];
			foreach (object key in all.Keys) {
				object? v = state[(string)key];
				if (v != null && v is not (LuaTable or LuaFunction or string or double or long or bool)) yield return ($"{kind} {key}", v.GetType());
				(v as LuaBase)?.Dispose();
			}
		}

		[Fact]
		public void MembersStay() {
			using var rw = new Activity(Script("rw", ""), true);
			using var ro = new Activity(Script("ro", ""), false);
			using var stage = new CLuaStageScript(Script("stage", ""), "api");
			Assert.False(rw.bCrashed || ro.bCrashed || stage.bCrashed);
			var roots = Globals(rw, "writable").Concat(Globals(ro, "readonly")).Concat(Globals(stage, "stage")).Concat(More.Select(t => ("given", t))).ToList();
			Assert.True(roots.Count > 150, roots.Count + " names");
			Same("members.txt", string.Join("\n", Members(roots)));
		}

		// ---- behaviour

		public enum Colour { Red, Blue }
		public sealed class Probe {
			public int Field;
			public string Prop { get; set; } = "";
			public int Fixed => 1;
			public Colour Kind => Colour.Blue;
			public int Int(int x) => x;
			public long Long(long x) => x;
			public float Float(float x) => x;
			public double Double(double x) => x;
			public int Byte(byte x) => x;
			public bool Bool(bool x) => x;
			public string? Text(string? x) => x;
			public string Two(int a, int b) => $"{a} {b}";
			public string Default(int a, int b = 3) => $"{a} {b}";
			public string Many(string a, params object[] rest) => a + rest.Length;
			public string Over() => "none";
			public string Over(double x) => "number";
			public string Over(string x) => "text";
			public string Over(LuaTable x) => "table";
			public string Over(string x, double y) => "both";
			public (int, string, double) Tuple() => (1, "two", 3.5);
			public bool Outs(int x, out int twice, out string text) { twice = x * 2; text = "t"; return true; }
			public void Nothing() { }
			public string? Null() => null;
			public int[] Array() => new[] { 7, 8, 9 };
			public List<string> List() => new() { "a", "b" };
			public Dictionary<string, object> Dict() => new() { ["one"] = 1, ["two"] = "2" };
			public Dictionary<int, string> Rows() => new() { [1] = "row" };
			public Probe Me() => this;
			public void Throw() => throw new InvalidOperationException("no");
			public string Table(LuaTable t) => $"{t[1]} {t[2]} {t["x"]} {t["none"] == null} {t.Keys.Count}";
			public object? Call(LuaFunction f, double x) => f.Call(x).Last();
		}

		private string Behaviour(bool writable) {
			string dir = Script(writable ? "rw" : "ro", File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "LuaApi", "behaviour.lua")));
			string skip = "";
			for (int i = 0; i < 40; i++) {
				var probe = new Probe();
				using var script = new Activity(dir, writable);
				Assert.False(script.bCrashed, script.LastError);
				var result = script.CallFunction("run", probe, dir, skip);
				script.CanvasList.Clear();   // freeing one needs a context
				if (result is { Length: 1 }) return (string)result[0];
				Assert.DoesNotContain("|" + probe.Prop + "|", skip);
				skip += "|" + probe.Prop + "|";
			}
			throw new InvalidOperationException("too many: " + skip);
		}

		[Fact]
		public void BehaviourStays() => Same("behaviour.txt", Behaviour(true));
		[Fact]
		public void BehaviourStaysReadOnly() => Same("behaviour_readonly.txt", Behaviour(false));
	}
}
