using System.Diagnostics;

namespace OpDk;

/// <summary>Runs the Lua scripts of a game folder without OpenTaiko.</summary>
public sealed class LuaGame : IDisposable {
	private readonly GameProject _project;
	private readonly LuaGlobalStores _stores = new();
	private LuaLanguages? _languages;
	private FileSystemWatcher? _watcher;
	private Timer? _wait;
	private Engine? _engine;

	public LuaGame(GameProject project) {
		_project = project;
		LuaHost.Current = new LuaHost {
			Globals = Globals,
			Refresh = _ => { },
			ModulePath = path => Path.Combine(project.Folder, path),
			GlobalModulePath = (kind, name) => Path.Combine(project.Folder, "Modules", kind, name),
			IsGlobalModule = _ => false,
			Library = () => Pattern(Path.Combine(project.Folder, "Modules", "Lib")),
			GlobalLibrary = () => [],
			Stores = () => _stores,
			Stages = (_, _) => [],
			ScriptFile = folder => Same(folder, project.Folder) ? project.Start : "Script.lua",
		};
	}
	private static string Pattern(string folder) => folder.Replace('\\', '/') + "/?.lua";
	private static bool Same(string a, string b) => string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), b, StringComparison.OrdinalIgnoreCase);

	/// <summary>Globals of add-ons. The text is the folder where the script may keep files.</summary>
	public Action<CLuaScript, string>? AddOns { get; init; }
	/// <summary>Starts the game again when one of its files changes.</summary>
	public bool ReloadOnSave { get; init; }

	/// <summary>The scene of the first script.</summary>
	public Scene First() => new LuaScene(this, _project.Folder);

	internal void Begin(Engine engine) {
		if (_engine != engine) First(engine);
		if (_modules) return;
		EndModules();
		LoadModules("Activities", name => new LuaActivityWrapper(name));
		LoadModules("ROActivities", name => new LuaROActivityWrapper(name));
		_modules = true;
	}
	private bool _modules;
	private void EndModules() {
		_modules = false;
		LuaActivityWrapper.PropagateOnDestroy();
		LuaActivityWrapper.ResetLuaActivityDictionary();
	}
	private void LoadModules(string kind, Func<string, LuaROActivityWrapper> make) {
		string folder = Path.Combine(_project.Folder, "Modules", kind);
		if (!Directory.Exists(folder)) return;
		var all = Directory.GetDirectories(folder).Where(d => File.Exists(Path.Combine(d, "Script.lua"))).Order(StringComparer.Ordinal).Select(d => make(Path.GetFileName(d))).ToList();
		foreach (var one in all) {
			one.BeginOnStart();
			while (one.StepOnStart(out _)) { }
			if (one.IsCrashed) throw new LuaGameException(one.LastError ?? "A module stopped after an error");
		}
	}

	private void First(Engine engine) {
		_engine = engine;
		engine.Ending += EndModules;
		VolumeGroup.ForScripts = true;
		engine.Volume.ReadFrom(engine.Settings, "sound", "voice", "music");
		_languages = new LuaLanguages(engine.Languages);
		// before the files are read: a mistake in one can be mended while the game runs
		if (ReloadOnSave) Watch(engine);
		foreach (var (action, keys) in Usual) engine.Input.Bind(action, keys);
		string input = Path.Combine(_project.Folder, "input.json");
		if (File.Exists(input)) engine.Input.LoadActions(File.ReadAllText(input));
		engine.Input.ReadFrom(engine.Settings);
	}
	private void Watch(Engine engine) {
		_watcher?.Dispose();
		_wait?.Dispose();
		_wait = new Timer(_ => engine.Post(Reload));
		_watcher = new FileSystemWatcher(_project.Folder) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName };
		FileSystemEventHandler changed = (_, e) => {
			// editors write a file in several steps
			if (!Path.GetFileName(e.Name ?? "").StartsWith('.')) _wait.Change(200, Timeout.Infinite);
		};
		_watcher.Changed += changed;
		_watcher.Created += changed;
		_watcher.Renamed += (s, e) => changed(s, e);
		_watcher.EnableRaisingEvents = true;
	}

	// names of OpenTaiko's menus, for scripts that run in both
	private static readonly Dictionary<string, string[]> Usual = new() {
		["Decide"] = ["key:Return", "key:Space", "pad:A"], ["Cancel"] = ["key:Escape", "pad:B"],
		["LeftChange"] = ["key:Left", "key:D", "pad:DPadLeft"], ["RightChange"] = ["key:Right", "key:K", "pad:DPadRight"],
		["LRed"] = ["key:F"], ["RRed"] = ["key:J"], ["LBlue"] = ["key:D"], ["RBlue"] = ["key:K"],
	};

	private void Reload() {
		Trace.TraceInformation("A file changed, the game starts again");
		CTexture.ClearFileListCache();
		new Models(_project.Folder).PurgeCache();
		_engine!.Languages.Reload();
		_engine.ClearFailure();
		_engine.Volume.EndDucks();
		string input = Path.Combine(_project.Folder, "input.json");
		EndModules();
		_engine.Scenes.Go(First());
		if (File.Exists(input)) _engine.Input.LoadActions(File.ReadAllText(input));
		_engine.Input.ReadFrom(_engine.Settings);
	}

	private void Globals(CLuaScript script) {
		string files = FilesOf(script.strDir);
		script["info"] = new LuaGameValues(_project, script.strDir, _languages!);
		script["INPUT"] = _engine!.Input;
		script["STORAGE"] = new UserStorage(script.strDir, files, script.IsWritable);
		script["LANG"] = _languages;
		script["EASE"] = new LuaEase();
		script["SETTINGS"] = new LuaSettings(_engine.Settings);
		script["SAVES"] = _engine.Saves;
		script["GAME"] = new LuaWindow(_engine);
		script["DRAW"] = new LuaDraw(_engine.Painter);
		AddOns?.Invoke(script, files);
	}
	// the player's folder for files of a script
	private string FilesOf(string folder) {
		string within = Path.GetRelativePath(_project.Folder, folder);
		return Path.GetFullPath(Path.Combine(_engine!.UserFolder, "files", within == "." ? "" : within));
	}

	// a call of Exit
	internal void Leave(LuaScene from, string target, string? name) {
		string folder = Path.Combine(_project.Folder, "Modules", "Stages", name ?? "");
		if (target == "stage" && !string.IsNullOrEmpty(name) && name.IndexOfAny(['/', '\\']) < 0 && name != ".." && File.Exists(Path.Combine(folder, "Script.lua")))
			_engine!.Scenes.Go(new LuaScene(this, folder));
		else if (!Same(from.Folder, _project.Folder)) _engine!.Scenes.Go(First());
		else _engine!.Quit();
	}

	public void Dispose() {
		_watcher?.Dispose();
		_wait?.Dispose();
		foreach (var scene in _stores.SharedScenes.Values) scene.Dispose();
	}
}

/// <summary>An error of a script, shown without the engine's own calls.</summary>
public sealed class LuaGameException(string message) : Exception(message) {
	public override string ToString() => Message;
}

// one script with its own Lua state
internal sealed class LuaScene(LuaGame game, string folder) : Scene {
	internal string Folder => folder;
	private CLuaStageScript? _script;
	private enum Phase { Start, Activate, Run }
	private Phase _phase;
	private float _progress;
	private bool _leaving;

	public override void Load() {
		game.Begin(Engine);
		_script = new CLuaStageScript(folder, Path.GetFileName(folder));
		try {
			Check();
		} catch {
			_script.Dispose();
			_script = null;
			throw;
		}
		_script.AttachExitCallBack((target, name, _) => {
			if (!_leaving) game.Leave(this, target, name);
			_leaving = true;
			return 0;
		});
		_script.BeginOnStart();
	}

	// everything the script runs is pushed in the resolution it declared
	private void Run(Action action) {
		int w = _script!.ResolutionWidth, h = _script.ResolutionHeight;
		if (w > 0) Game.PushLogicalResolution(w, h);
		try {
			action();
		} finally {
			if (w > 0) Game.PopLogicalResolution();
		}
		Check();
	}
	private void Check() {
		if (_script!.bCrashed) throw new LuaGameException(_script.LastError ?? "The script stopped after an error");
	}

	public override void FixedUpdate(float dt) {
		if (_phase == Phase.Run && !_leaving) Run(() => _script!.FixedUpdate(dt));
	}

	public override void Update(float dt) => Run(() => {
		if (_phase == Phase.Start && !_script!.StepOnStart(out _progress)) {
			_script.BeginActivate();
			_phase = Phase.Activate;
		} else if (_phase == Phase.Activate && !_script!.StepActivate(out _progress)) _phase = Phase.Run;
		if (_phase == Phase.Run && !_leaving) _script!.Update(Game.TimeMs);
	});

	public override void Draw() {
		if (_phase == Phase.Run) Run(() => {
			Game.Camera = ScreenCamera.View(Game.ScreenAspect);
			_script!.Draw();
		});
		// loading
		else if (_progress > 0) Painter.Rectangle(0, Engine.Info.Height - 4, Engine.Info.Width * _progress, 4, Color4.White);
	}

	public override void Unload() {
		new ScreenCamera().Reset();
		if (_script == null) return;
		if (_phase == Phase.Run && !_script.bCrashed) _script.Deactivate();
		if (!_script.bCrashed) _script.OnDestroy();
		_script.Dispose();
	}
}
