using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Newtonsoft.Json.Linq;

namespace OpDk.Native;

public enum EngineId : ulong { None }
public enum FontId : ulong { None }

/// <summary>Returns 1 or 0, not only success.</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Parameter)] public sealed class YesNoAttribute : Attribute;
/// <summary>The value of an argument that is left out.</summary>
[AttributeUsage(AttributeTargets.Parameter)] public sealed class UsualAttribute(object? value) : Attribute { public object? Value => value; }
/// <summary>Returns a number.</summary>
[AttributeUsage(AttributeTargets.Method)] public sealed class NumberAttribute : Attribute;
/// <summary>The text is a value as JSON.</summary>
[AttributeUsage(AttributeTargets.Method)] public sealed class JsonTextAttribute : Attribute;
/// <summary>Does the same as this function with other arguments.</summary>
[AttributeUsage(AttributeTargets.Method)] public sealed class VariantOfAttribute(string name) : Attribute { public string Name => name; }

/// <summary>The C functions. They return 0 or a positive number when all went well, a negative one for an error whose text is in opdk_last_error.</summary>
public static unsafe partial class Exports {
	[ThreadStatic] private static string? _error;

	private static int Fail(Exception e) {
		_error = e is ArgumentException or InvalidOperationException or IOException ? e.Message : e.ToString();
		return -1;
	}

	// ---- values from outside

	internal static string? TextOrNull(byte* s) => Marshal.PtrToStringUTF8((nint)s);
	internal static string Text(byte* s) => TextOrNull(s) ?? "";
	internal static T* Need<T>(T* p) where T : unmanaged => p != null ? p : throw new ArgumentNullException(typeof(T).Name, "A place for the result is missing");
	internal static byte[] Bytes(byte* p, int size) => Array(p, size);
	internal static T[] Array<T>(T* p, int count) where T : unmanaged {
		if (count < 0 || p == null && count > 0) throw new ArgumentException("A list with this length is missing");
		return new ReadOnlySpan<T>(p, count).ToArray();
	}
	private static ReadOnlySpan<T> Span<T>(T* p, int count) where T : unmanaged {
		if (count < 0 || p == null && count > 0) throw new ArgumentException("A list with this length is missing");
		return new ReadOnlySpan<T>(p, count);
	}

	/// <summary>Options as JSON. { "opdk": 123 } stands for the object with this number.</summary>
	internal static object? Json(byte* text) {
		if (TextOrNull(text) is not { Length: > 0 } s) return null;
		using var reader = new Newtonsoft.Json.JsonTextReader(new StringReader(s)) { DateParseHandling = Newtonsoft.Json.DateParseHandling.None };
		return Plain(JToken.ReadFrom(reader));
	}
	private static object? Plain(JToken t) {
		switch (t) {
			case JArray list:
				var all = new Options();
				// nothing at a place keeps the later ones where they are
				for (int i = 0; i < list.Count; i++) all[(object)(long)(i + 1)] = Plain(list[i]);
				return all;
			case JObject { Count: 1 } one when one["opdk"] is JValue { Type: JTokenType.Integer } id:
				return Handles.Find((ulong)id) ?? throw new ArgumentException($"No object has the number {id}");
			case JObject rows:
				var o = new Options();
				// a mixed table: names, and places written as text
				foreach (var (key, value) in rows)
					o[long.TryParse(key, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out long n) && n.ToString(System.Globalization.CultureInfo.InvariantCulture) == key ? (object)n : key] = value == null ? null : Plain(value);
				return o;
			default: return ((JValue)t).Value;
		}
	}

	internal static string ToJson(object? value) => value switch {
		ITuple t => $"[{string.Join(",", Enumerable.Range(0, t.Length).Select(i => ToJson(t[i])))}]",
		_ => Newtonsoft.Json.JsonConvert.SerializeObject(value),
	};

	/// <summary>Copies a text with a closing 0 when it fits, and returns its length without the 0.</summary>
	internal static int Copy(string? s, byte* buffer, int size) {
		s ??= "";
		int need = Encoding.UTF8.GetByteCount(s);
		if (buffer == null || size <= 0) return need;
		if (size <= need) {
			buffer[0] = 0;
			return need;
		}
		Encoding.UTF8.GetBytes(s, new Span<byte>(buffer, size));
		buffer[need] = 0;
		return need;
	}
	private static int Copy(byte[] data, byte* buffer, int size) {
		if (buffer != null && size >= data.Length) data.CopyTo(new Span<byte>(buffer, size));
		return data.Length;
	}

	// ---- objects

	private static void OnThread() {
		if (Environment.CurrentManagedThreadId != Game.MainThreadID) throw new InvalidOperationException("The engine belongs to the thread that opened it");
	}
	internal static T Get<T>(ulong handle) where T : class {
		OnThread();
		return Handles.Find(handle) switch {
			T item => item,
			null => throw new ArgumentException(handle == 0 ? $"A {typeof(T).Name} is needed, not 0" : $"The {typeof(T).Name} was freed or never existed"),
			{ } other => throw new ArgumentException($"A {typeof(T).Name} is needed, not a {other.GetType().Name}"),
		};
	}
	internal static T? GetOrNull<T>(ulong handle) where T : class => handle == 0 ? null : Get<T>(handle);
	internal static ulong Add(object? item, ulong owner = 0) => Handles.Add(item, owner);

	// one object of a kind per engine
	private static readonly Dictionary<Type, object> _makers = new();
	private static Assets? _assets;
	private static Engine Open(EngineId engine) => Get<Engine>((ulong)engine);
	private static Assets Files(EngineId engine) { Open(engine); return _assets!; }
	internal static T Of<T>(ulong engine) where T : class {
		var assets = Files((EngineId)engine);
		if (typeof(T) == typeof(Models)) return (T)(object)assets.Models;
		if (_makers.TryGetValue(typeof(T), out var have)) return (T)have;
		object made = typeof(T) == typeof(Physics) ? new Physics() : typeof(T) == typeof(Colliders) ? new Colliders()
			: typeof(T) == typeof(PathFinding) ? new PathFinding() : typeof(T) == typeof(Heightmaps) ? new Heightmaps(assets.Folder)
			: throw new ArgumentException(typeof(T).Name);
		_makers[typeof(T)] = made;
		return (T)made;
	}

	/// <summary>Frees an object: a picture, a sound, a scene and so on. A model that was loaded several times needs as many calls. Its number is invalid afterwards, and so are those of the parts it made, like the meshes of a scene.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_free", CallConvs = [typeof(CallConvCdecl)])]
	public static int free(ulong thing) {
		try {
			if (thing == 0) return 0;
			if (Get<object>(thing) is Engine) throw new ArgumentException("An engine ends with opdk_destroy");
			switch (Handles.Release(thing)) {
				case Texture picture when IsFrame(picture): break;
				case IDisposable item:
					item.Dispose();
					_assets?.Disown(item);
					break;
				case Rooms rooms: rooms.Leave(); break;
				case PhysicsBody body: body.World?.RemoveBody(body); break;
				case VehicleBody vehicle: vehicle.World.RemoveBody(vehicle.Body); break;
			}
			return 0;
		} catch (Exception x) { return Fail(x); }
	}
	/// <summary>1 while the number belongs to an object.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_exists", CallConvs = [typeof(CallConvCdecl)])]
	public static int exists(ulong thing) { try { return Handles.Find(thing) != null ? 1 : 0; } catch (Exception x) { return Fail(x); } }

	private static nint _version;
	/// <summary>Version of the library; the text stays valid.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_version", CallConvs = [typeof(CallConvCdecl)])]
	public static byte* version() {
		if (_version == 0) _version = Marshal.StringToCoTaskMemUTF8(typeof(Engine).Assembly.GetName().Version!.ToString(3));
		return (byte*)_version;
	}
	/// <summary>Text of the last error on this thread.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_last_error", CallConvs = [typeof(CallConvCdecl)])]
	public static int last_error(byte* buffer, int size) { try { return Copy(_error, buffer, size); } catch { return -1; } }
}
