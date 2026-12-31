using System.Diagnostics;
using System.Globalization;
using System.Text;
using NLua;

namespace OpDk;

public record struct NamedLuaFunction(string Name, LuaFunction? Func = null) : IDisposable {
	public void Load(Lua? lua) => Func = lua?[Name] as LuaFunction;
	public void LoadNoop(Lua? lua) => Func = lua?.DoString("return function(...) end")?[0] as LuaFunction;
	public void Dispose() {
		Func?.Dispose();
		Func = null;
	}
}

public abstract class CLuaScript : IDisposable {

	#region [For the new Lua module methods]

	public HashSet<Texture> TextureList = [];
	public HashSet<Texture> CanvasList = []; // Canvas tracked internally as Texture
	public HashSet<Scene3D> Scene3DList = [];
	public HashSet<Sound> SoundList = [];
	public HashSet<Font> TextList = [];
	public HashSet<GlyphFont> GlyphTextList = [];
	public HashSet<GradientMap> GradientList = [];
	//public Dictionary<string, LuaSharedResource<Texture>> SharedTextures = new();
	//public Dictionary<string, LuaSharedResource<Sound>> SharedSounds = new();

	#endregion

	public static List<CLuaScript> listScripts { get; private set; } = new List<CLuaScript>();
	public static void tReloadLanguage(string lang) {
		foreach (var item in listScripts) {
			item.ReloadLanguage(lang);
		}
	}



	public string strDir { get; private set; }
	public string strScriptPath { get; private set; }
	public string strScriptShort { get; private set; }
	public string strTexturesDir { get; private set; }
	public string strSounsdDir { get; private set; }

	public bool bLoadedAssets { get; private set; }
	public bool bDisposed { get; private set; }
	public bool bCrashed { get; protected set; }
	/// <summary>Text of the last error.</summary>
	internal string? LastError { get; private set; }

	// false for read-only modules (ROActivities and backgrounds)
	public bool IsWritable { get; }
	// a shared module
	public bool FromGlobal { get; }

	/// <summary>A global of the script.</summary>
	public object? this[string global] {
		get => LuaScript[global];
		set => LuaScript[global] = value;
	}

	// the script whose Lua code runs now
	[ThreadStatic] private static CLuaScript? _running;

	internal static void BlockWrite(string member) =>
		EngineHost.Current.Error($"[ROActivity] '{member}' is a write operation and is not allowed in a read-only module.");

	/// <summary>True, after logging the read-only error, when the Lua code running now belongs to a read-only module.
	/// For calls on objects that are not per-script globals, such as song nodes.</summary>
	internal static bool BlockedInReadOnly(string member) {
		if (_running == null || _running.IsWritable) return false;
		BlockWrite(member);
		return true;
	}

	protected Lua LuaScript { get; private set; }

	private NamedLuaFunction lfBindload = new("__otk_bindload");
	private NamedLuaFunction lfLoadAssets = new("loadAssets");
	private NamedLuaFunction lfReloadLanguage = new("reloadLanguage");

	private CLuaFps luaFPS = new CLuaFps();

	public List<IDisposable?> listDisposables { get; private set; } = new List<IDisposable?>();

	// objects of add-ons, freed after the script's sounds
	private readonly List<Action> _freed = new();
	private readonly List<object> _owned = new();
	/// <summary>A set of objects freed with the script. An object may leave it earlier.</summary>
	public HashSet<T> Owned<T>() where T : IDisposable {
		var set = new HashSet<T>();
		_owned.Add(set);
		_freed.Add(() => {
			foreach (var item in set.ToArray()) item.Dispose();
			set.Clear();
		});
		return set;
	}
	/// <summary>The objects in the sets made by <see cref="Owned"/>.</summary>
	public IEnumerable<T> All<T>() where T : IDisposable => _owned.OfType<HashSet<T>>().SelectMany(s => s);

	protected bool Available {
		get {
			return bLoadedAssets && !bDisposed && !bCrashed;
		}
	}

	private readonly HashSet<string> _reportedFunctions = new();

	// functions that raised an error are not called again, so a failing update or draw does not throw every frame.
	// A function called with a string first (an animation or voice name) is skipped for that string only, up to
	// MaxFailedNames strings; null = every call is skipped
	private readonly Dictionary<string, HashSet<string>?> _failedCalls = new();
	private const int MaxFailedNames = 16;

	private bool IsFailedCall(string name, string? firstArg)
		=> _failedCalls.TryGetValue(name, out var names) && (names == null || (firstArg != null && names.Contains(firstArg)));

	private void RememberFailedCall(string name, string? firstArg) {
		if (firstArg == null) {
			_failedCalls[name] = null;
			return;
		}
		if (!_failedCalls.TryGetValue(name, out var names))
			_failedCalls[name] = names = new();
		if (names == null) return;
		names.Add(firstArg);
		if (names.Count > MaxFailedNames) _failedCalls[name] = null;
	}

	protected object[]? RunLuaCode(NamedLuaFunction luaFunction, params object?[] args) {
		var outer = _running;
		string? firstArg = args is { Length: > 0 } ? args[0] as string : null;
		try {
			if (luaFunction.Func == null) {
				// To prevent lag
				return null;
			}
			if (_failedCalls.Count > 0 && IsFailedCall(luaFunction.Name, firstArg))
				return null;
			_running = this;
			// Lua's own incremental collector runs as the script allocates and keeps the heap within about twice
			// its live data (Lua's default pause of 200)
#if DEBUG
			long profStart = CFrameProfiler.ExtraBegin();
			long profAlloc = CFrameProfiler.AllocNow();
			try {
				return luaFunction.Func.Call(args);
			} finally {
				if (profStart != 0) CFrameProfiler.ExtraEnd(this.ProfSlot(luaFunction.Name), profStart, profAlloc);
			}
#else
			return luaFunction.Func.Call(args);
#endif
		} catch (Exception exception) {
			RememberFailedCall(luaFunction.Name, firstArg);
			// only a function's first error is shown: a failing update or draw would add an error card and a log entry every frame
			if (_reportedFunctions.Add(luaFunction.Name)) {
				Crash(exception, $"RunLuaCode - {luaFunction.Name}({DescribeArgs(args)})");
			} else {
				bCrashed = true;
			}
		} finally {
			_running = outer;
		}
		return null;
	}

#if DEBUG
	// the profiler's slot of a function of this script, named after the script's last folders
	private readonly Dictionary<string, int> _profSlots = new();
	private int ProfSlot(string function) {
		if (_profSlots.TryGetValue(function, out int slot)) return slot;
		var parts = (strDir ?? "").TrimEnd('/', '\\').Split('/', '\\');
		string label = string.Join("/", parts.Skip(Math.Max(0, parts.Length - 3)));
		return _profSlots[function] = CFrameProfiler.Register($"lua:{label}/{function}");
	}
#endif

	// the arguments of a failed call for its error card: short values as they are, objects by type name
	private static string DescribeArgs(object?[]? args) => args == null ? "" : string.Join(", ", args.Select(DescribeArg));

	private static string DescribeArg(object? v) {
		if (v == null) return "null";
		if (v is string s) return s.Length <= 64 ? $"\"{s}\"" : $"\"{s[..64]}...\"";
		if (v is bool b) return b ? "true" : "false";
		if (v.GetType().IsPrimitive) return Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";
		return v.GetType().Name;
	}

	// fill a reused argument array, keeping a slot's box while its value is unchanged
	internal static void SetArg(object?[] args, int i, float v) {
		if (args[i] is not float old || BitConverter.SingleToInt32Bits(old) != BitConverter.SingleToInt32Bits(v)) args[i] = v;
	}
	internal static void SetArg(object?[] args, int i, float? v) {
		if (v is float f) SetArg(args, i, f);
		else args[i] = null;
	}
	internal static void SetArg(object?[] args, int i, double v) {
		if (args[i] is not double old || BitConverter.DoubleToInt64Bits(old) != BitConverter.DoubleToInt64Bits(v)) args[i] = v;
	}
	internal static void SetArg(object?[] args, int i, int v) {
		if (args[i] is not int old || old != v) args[i] = v;
	}
	internal static void SetArg(object?[] args, int i, long v) {
		if (args[i] is not long old || old != v) args[i] = v;
	}
	internal static void SetArg(object?[] args, int i, bool v) => args[i] = v ? BoxedTrue : BoxedFalse;
	private static readonly object BoxedTrue = true;
	private static readonly object BoxedFalse = false;

	// Run a hook (onStart / activate) as an engine-owned Lua coroutine: a count hook on the thread fires often +
	// cheaply, but only YIELDS once the current resume has run past YieldBudgetMs of wall-clock. So a long load
	// spreads across frames by TIME — not by VM-instruction count, which barely advances during C#-bound scene/
	// texture building (each scene:Obj…/RegisterTexture is ~1 Lua instruction but expensive), the reason a build
	// loop used to run start-to-finish in one resume and freeze the frame. Lua is render-thread-only so it can't
	// move off-thread — but it can yield. Resuming the thread directly (not via NLua's coroutine.resume under a
	// lua_pcall) is what lets the hook's yield propagate back to us.
	public static int YieldCheckInstructions = 2000;    // VM instructions between wall-clock checks (fire often, cheap)
	public static double YieldBudgetMs = 8.0;           // a resume keeps running until this much wall-time elapses
	private static long _resumeStartTs;                 // Stopwatch ts when the current resume began (render-thread only)

	// The skinner LOADING API + the wrapper that runs onStart/activate so queued blocks load + yield around it.
	// LOADING:Add(label?, weight?, fn) records a block; LOADING:Tick(sub) yields a frame inside a heavy loop.
	// All yielding is Lua-side (coroutine.yield) — never from a C# frame (that would cross a C-call boundary).
	private const string LoadingApiLua = """
do
	-- defined in bounded local variables
	local _private = { _queue = {}, _base = 0, _w = 0, _total = 1 }
	local _loading = {}
	function _loading:Add(a, b, c)
	  local label, weight, fn
	  if type(a) == 'function' then fn = a
	  elseif type(b) == 'function' then label = a; fn = b
	  else label = a; weight = b; fn = c end
	  _private._queue[#_private._queue + 1] = { label = label, weight = weight or 1, fn = fn }
	end
	function _loading:Tick(sub)
	  sub = tonumber(sub) or 0
	  if sub < 0 then sub = 0 elseif sub > 1 then sub = 1 end
	  coroutine.yield((_private._base + sub * _private._w) / _private._total)
	end

	function _private.__begin()
	  _private._queue = {}; _private._base = 0; _private._w = 0; _private._total = 1
	end
	function _private.__run()
	  local q = _private._queue
	  local total = 0
	  for i = 1, #q do total = total + (q[i].weight or 1) end
	  if total <= 0 then total = 1 end
	  _private._total = total
	  local done = 0
	  for i = 1, #q do
		local item = q[i]
		_private._base = done; _private._w = item.weight or 1
		if type(item.fn) == 'function' then item.fn() end
		done = done + (item.weight or 1)
		coroutine.yield(done / total)
	  end
	  _private._queue = {}
	end

	function __otk_bindload(func)
	  return function()
		_private.__begin()
		local f = func
		if type(f) == 'function' then f() end
		_private.__run()
	  end
	end

	-- export the API table
	_G.LOADING = _loading
end
""";

	// Static so the native callback isn't GC-collected. The count-event yield defers to hook-return (no longjmp
	// through this managed frame); the IsYieldable guard avoids "yield across a C-call boundary"; exceptions are
	// swallowed so none crosses back into native Lua.
	private static readonly KeraLua.LuaHookFunction _yieldHook = YieldHook;

	[MonoPInvokeCallback(typeof(KeraLua.LuaHookFunction))]
	private static void YieldHook(IntPtr L, IntPtr ar) {
		try {
			if (Stopwatch.GetElapsedTime(_resumeStartTs).TotalMilliseconds < YieldBudgetMs) return;   // under budget — keep running
			var st = KeraLua.Lua.FromIntPtr(L);
			if (st != null && st.IsYieldable) st.Yield(0);
		} catch { /* never let a managed exception cross back into native Lua */ }
	}

	// The coroutine thread we own + drive for the current hook (onStart). One at a time per script instance.
	private KeraLua.Lua? _hookCo;
	private LuaThread? _hookThread = null;
	private bool _hookCollect;

	/// <summary>Begin running a hook function (e.g. onStart) as a coroutine on a dedicated, engine-owned Lua
	/// thread. Call tStepYieldable() repeatedly until it returns false. With <paramref name="collectWhenDone"/>
	/// the script's heap gets one full collection when the hook ends.</summary>
	protected void tBeginYieldable(NamedLuaFunction luaFunction, bool collectWhenDone = true) {
		tEndYieldable();
		_hookCollect = collectWhenDone;
		var L = LuaScript?.State;
		if (LuaScript == null || L == null || luaFunction.Func == null)
			return;   // undefined hook ⇒ no-op (treated as done)
		try {
			var L2 = LuaScript.NewThread(out var thread2);       // new thread pushed on L's stack + wrapper
			_hookThread = thread2;                               // anchor it (pops it off L) so Lua won't GC it
			// Wrap the target in the LOADING runner: __otk_bindload(func) → fn that runs _private.__begin();
			// func(); _private.__run(), so any LOADING:Add blocks load + yield around it.
			if (lfBindload.Func != null) {
				LuaFunction? func;
				try {
					func = lfBindload.Func.Call(luaFunction.Func)[0] as LuaFunction;
				} catch (Exception ex) {
					Trace.TraceError($"{strScriptShort} loader wrap failed: {ex.ToString()}");
					tEndYieldable();
					return;
				}
				LuaScript.XMove(thread2, func);                  // wrapped closure onto co's stack
			} else {                                             // helper missing — run the function directly
				if (luaFunction.Func == null) {
					tEndYieldable();
					return;
				}
				LuaScript.XMove(thread2, luaFunction.Func);
			}
			L2.SetHook(_yieldHook, KeraLua.LuaHookMask.Count, Math.Max(1, YieldCheckInstructions));
			_hookCo = L2;
		} catch (Exception exception) {
			Crash(exception, $"tBeginYieldable({luaFunction.Name})");
			tEndYieldable();
		}
	}

	/// <summary>Resume the hook coroutine one chunk (to the next auto-yield / explicit coroutine.yield, or
	/// completion). Returns true while still running; sets <paramref name="progress"/> (0..1) to the last value
	/// passed to coroutine.yield (0 for an auto-yield).</summary>
	protected bool tStepYieldable(out float progress) {
		progress = 0f;
		var co = _hookCo;
		if (co == null) return false;
		var outer = _running;
		try {
			_resumeStartTs = Stopwatch.GetTimestamp();   // YieldHook yields once this resume runs past YieldBudgetMs
			KeraLua.LuaStatus status;
			int nresults;
			_running = this;
			try {
				status = co.Resume(LuaScript.State, 0, out nresults);
			} finally {
				_running = outer;
			}
			if (status == KeraLua.LuaStatus.Yield) {
				if (nresults > 0) {
					try { progress = (float)co.ToNumber(-nresults); } catch { /* keep 0 */ }
					co.Pop(nresults);   // drop the yielded values so the next Resume passes nothing back
				}
				return true;
			}
			if (status != KeraLua.LuaStatus.OK) {   // runtime/other error in the hook
				bCrashed = true;
				LastError = co.ToString(-1);
				Trace.TraceError($"{this.strScriptShort} hook error: {LastError}");
			}
			tEndYieldable();
			if (_hookCollect) CollectLoadGarbage();
			return false;
		} catch (Exception exception) {
			Crash(exception, $"tStepYieldable({progress})");
			tEndYieldable();
			return false;
		}
	}

	// Lua's collector runs only when the script allocates, so a script that sits idle after loading would keep
	// its loading garbage: one full collection when the script chunk (+ loadAssets) ends and when onStart ends
	private void CollectLoadGarbage() {
		try { LuaScript?.State?.GarbageCollector(KeraLua.LuaGC.Collect, 0); } catch { /* the state is gone */ }
	}

	private void tEndYieldable() {
		try { _hookThread?.Reset(); } catch { /* ignore */ }
		_hookThread = null;
		_hookCo = null;
	}

	private void DebugLog(string message) {
		Trace.TraceInformation("<Lua Log>: " + message);
	}

	public bool IsAvailable { get; private set; }

	// true for transitions, whose sounds are never held back
	protected virtual bool BgmPlaysDuringReveal => false;

	public CLuaScript(string dir, string? texturesDir = null, string? soundsDir = null, bool loadAssets = true, string fallbackScript = "", bool writable = true) {
		strDir = dir;
		strScriptPath = Path.Join(strDir, LuaHost.Current.ScriptFile?.Invoke(strDir) ?? "Script.lua");
		strScriptShort = Path.Join(Path.GetFileName(Path.GetDirectoryName(this.strScriptPath)), Path.GetFileName(this.strScriptPath));
		strTexturesDir = texturesDir ?? $"{dir}/Textures";
		strSounsdDir = soundsDir ?? $"{dir}/Sounds";

		IsAvailable = true;
		IsWritable = writable;

		LuaScript = new Lua();
		LuaScript.State.Encoding = Encoding.UTF8;
		FromGlobal = LuaHost.Current.IsGlobalModule(dir);
		LuaSecurity.Secure(LuaScript, dir, FromGlobal);

		try {
			LuaScript["fps"] = luaFPS;

			LuaScript["debugLog"] = (Delegate)DebugLog;

			// New Lua Module API
			var ltf = new Textures(TextureList, dir);
			var lsf = new Sounds(SoundList, dir) { HoldExempt = BgmPlaysDuringReveal };
			var models = new Models(dir);
			var stores = LuaHost.Current.Stores();

			LuaScript["TEXTURE"] = ltf;
			LuaScript["CANVAS"] = new Canvases(CanvasList);
			LuaScript["GRAPHICS"] = new Graphics();   // true scissor clip for scrolling UI panels
			LuaScript["SCENE3D"] = new Scenes3D(Scene3DList, dir) { Models = models };
			LuaScript["PHYSICS"] = new Physics();
			LuaScript["GLOBALCAMERA"] = new ScreenCamera();
			LuaScript["COLLIDERS"] = new Colliders();   // general collider shapes (raycast / overlap)
			LuaScript["PATHFIND"] = new PathFinding();     // weighted nav graph + A*
			LuaScript["MODEL"] = models;
			LuaScript["SOUND"] = lsf;
			LuaScript["TEXT"] = new Fonts(TextList, GlyphTextList, dir);
			LuaScript["JSONLOADER"] = new JsonFiles(dir);
			LuaScript["INILOADER"] = new IniFiles(dir);
			LuaScript["SIZE"] = new Sizes();
			LuaScript["VECTOR2"] = new Vec2s();
			LuaScript["VECTOR3"] = new Vec3s();
			LuaScript["VECTOR4"] = new Vec4s();
			LuaScript["VECTOR"] = new VecNs();
			LuaScript["MATRIX2"] = new Mat2s();
			LuaScript["MATRIX3"] = new Mat3s();
			LuaScript["MATRIX4"] = new Mat4s();
			LuaScript["MATRIX"] = new MatNs();
			LuaScript["QUATERNION"] = new Quats();
			LuaScript["COLOR"] = new Colors();
			LuaScript["COUNTER"] = new Counters();
			LuaScript["SHARED"] = new LuaSharedResourceFunc(stores.SharedTextures, stores.SharedSounds, stores.SharedStrings, stores.SharedScenes, ltf, lsf, dir);
			LuaScript["HEIGHTMAP"] = new Heightmaps(dir);
			// read-only scripts (ROActivities, backgrounds) get no ACTIVITY (use ROACTIVITY) and their write calls do nothing
			LuaScript["ACTIVITY"] = writable ? new LuaActivityFunc(FromGlobal) : null;
			LuaScript["ROACTIVITY"] = new LuaROActivityFunc(FromGlobal);
			LuaScript["STAGES"] = new LuaStagesFunc(LuaScript, FromGlobal, this as CLuaStageScript);   // stage namespaces
			LuaScript["GRADIENT"] = new GradientMaps(GradientList);
			LuaHost.Current.Globals(this);

			LuaScript.DoString(LoadingApiLua, "LOADING");   // skinner loading-bar API (LOADING:Add/Tick), see tBeginYieldable
			lfBindload.Load(LuaScript);
			LuaScript["__otk_bindload"] = null; // remove from global

			var outer = _running;
			_running = this;
			try {
				if (File.Exists(this.strScriptPath)) {
					LuaScript.DoString(File.ReadAllText(this.strScriptPath), this.strScriptShort);
				} else {
					strScriptPath = strScriptShort = nameof(fallbackScript);
					LuaScript.DoString(fallbackScript, strScriptShort);
				}
			} finally {
				_running = outer;
			}

			lfLoadAssets.Load(LuaScript);
			lfReloadLanguage.Load(LuaScript);

			if (loadAssets) LoadAssets();
			CollectLoadGarbage();

			listScripts.Add(this);
		} catch (Exception e) {
			Crash(e, $"initializing {nameof(CLuaScript)}");
		}
	}

	public void LoadAssets(params object[] args) {
		if (bLoadedAssets) return;

		RunLuaCode(lfLoadAssets, args);

		bLoadedAssets = true;
		bDisposed = false;
	}

	public void ReloadLanguage(params object[] args) {
		RunLuaCode(lfReloadLanguage, args);
	}

	public void Dispose() {
		if (bDisposed) return;

		void freeDisposableList<T>(ICollection<T> list) where T : IDisposable? {
			foreach (var disposable in list)
				disposable?.Dispose();
			list.Clear();
		}
		freeDisposableList(this.listDisposables);
		freeDisposableList(this.TextureList);
		freeDisposableList(this.CanvasList);
		freeDisposableList(this.Scene3DList);
		freeDisposableList(this.SoundList);
		foreach (var free in _freed) free();
		_freed.Clear();
		_owned.Clear();
		freeDisposableList(this.TextList);
		freeDisposableList(this.GlyphTextList);
		freeDisposableList(this.GradientList);

		LuaScript?.Dispose();

		bDisposed = true;
		bLoadedAssets = false;

		listScripts.Remove(this);
	}

	protected void Crash(Exception exception, string? at = null) {
		bCrashed = true;
		LastError = $"{exception.Message}{(exception.InnerException is { } cause ? $"\n{cause.Message}" : "")}\n\n{at}";
		// iOS: surface Lua errors to the device console (os_log), which is easier to read than the on-screen overlay.

		EngineHost.Current.Error($"{this.GetType().Name} Error{(string.IsNullOrWhiteSpace(at) ? "" : $" at {at}")}: {exception.ToString()}{
			((exception.InnerException != null) ? $"\nCause: {exception.InnerException.Message}" : "")
		}");
		if (exception.InnerException != null)
			Trace.TraceError(exception.InnerException.StackTrace);
		Trace.TraceError($"Full script path: {this.strScriptPath}");
		Trace.TraceError(exception.StackTrace);
	}
}
