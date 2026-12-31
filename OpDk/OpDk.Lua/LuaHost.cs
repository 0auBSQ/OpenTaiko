namespace OpDk;

/// <summary>What the program gives its Lua scripts, next to <see cref="EngineHost"/>.</summary>
public sealed class LuaHost {
	private static LuaHost? _current;
	public static LuaHost Current {
		get => _current ?? throw new InvalidOperationException("LuaHost.Current is not set");
		set {
			_current = value;
			LuaValues.Install();
		}
	}

	/// <summary>Globals of the program and of add-ons, set before Script.lua runs.</summary>
	public required Action<CLuaScript> Globals { get; init; }
	/// <summary>Globals that change after a script was made, set again before it is activated.</summary>
	public required Action<CLuaScript> Refresh { get; init; }

	/// <summary>The full path of a module folder ("Modules/Activities/name").</summary>
	public required Func<string, string> ModulePath { get; init; }
	/// <summary>The folder of a shared module, from its kind and name.</summary>
	public required Func<string, string, string> GlobalModulePath { get; init; }
	public required Func<string, bool> IsGlobalModule { get; init; }
	/// <summary>Search pattern of the program's own Lua library.</summary>
	public required Func<string> Library { get; init; }
	/// <summary>Search patterns of the shared Lua library.</summary>
	public required Func<IEnumerable<string>> GlobalLibrary { get; init; }

	public required Func<LuaGlobalStores> Stores { get; init; }
	/// <summary>File name of the script in a folder; Script.lua when not given.</summary>
	public Func<string, string>? ScriptFile { get; init; }
	/// <summary>Stages of a namespace as a module sees them; true for a shared module.</summary>
	public required Func<string, bool, IEnumerable<(string name, bool isGlobal, Dictionary<object, object>? info)>> Stages { get; init; }
}
