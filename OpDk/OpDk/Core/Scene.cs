namespace OpDk;

/// <summary>One part of a game: a title, a level, a pause menu. What it loads through Assets is freed with it.</summary>
public abstract class Scene {
	private Engine? _engine;
	private Assets? _assets;
	public Engine Engine => _engine ?? throw new InvalidOperationException("The scene has not been started yet");
	/// <summary>Files, pictures and sounds of this scene.</summary>
	public Assets Assets => _assets ?? throw new InvalidOperationException("The scene has not been started yet");
	protected Input Input => Engine.Input;
	protected Painter Painter => Engine.Painter;
	protected SceneStack Scenes => Engine.Scenes;

	/// <summary>The scene below stays visible (a pause menu).</summary>
	public virtual bool ShowsBelow => false;
	/// <summary>The scene below goes on running.</summary>
	public virtual bool RunsBelow => false;

	/// <summary>Once, before the first frame.</summary>
	public virtual void Load() { }
	/// <summary>Every frame. dt: seconds of game time since the last one, 0 while paused.</summary>
	public virtual void Update(float dt) { }
	/// <summary>At a steady rate, <see cref="GameInfo.FixedStep"/> apart: none, one or several times per frame.</summary>
	public virtual void FixedUpdate(float dt) { }
	public virtual void Draw() { }
	/// <summary>Another scene was put on top.</summary>
	public virtual void Covered() { }
	/// <summary>The scene on top is gone.</summary>
	public virtual void Uncovered() { }
	/// <summary>Once, before its assets are freed.</summary>
	public virtual void Unload() { }

	internal bool Loaded;
	internal void Start(Engine engine) {
		_engine = engine;
		_assets = new Assets(engine.AssetFolder);
		Load();
		Loaded = true;
	}
	internal void End() {
		try {
			if (Loaded) Unload();
		} finally {
			Loaded = false;
			_assets?.Dispose();
			_assets = null;
			_engine = null;
		}
	}
}

/// <summary>The running scenes, the last one on top. Changes happen between two frames.</summary>
public sealed class SceneStack {
	private readonly Engine _engine;
	private readonly List<Scene> _all = new();
	private readonly Queue<Action> _changes = new();
	internal SceneStack(Engine engine) { _engine = engine; }

	public Scene? Top => _all.Count > 0 ? _all[^1] : null;
	public int Count => _all.Count;

	/// <summary>Puts a scene on top.</summary>
	public void Push(Scene scene) => _changes.Enqueue(() => {
		Top?.Covered();
		Add(scene);
	});
	/// <summary>Ends the scene on top.</summary>
	public void Pop() => _changes.Enqueue(() => {
		if (_all.Count == 0) return;
		Remove();
		Top?.Uncovered();
	});
	/// <summary>Ends all scenes and starts this one.</summary>
	public void Go(Scene scene) => _changes.Enqueue(() => {
		while (_all.Count > 0) Remove();
		Add(scene);
	});

	private void Add(Scene scene) {
		if (_all.Contains(scene)) throw new InvalidOperationException("The scene is already running");
		_all.Add(scene);
		scene.Start(_engine);
	}
	private void Remove() {
		var scene = _all[^1];
		_all.RemoveAt(_all.Count - 1);
		scene.End();
	}

	internal void Apply() {
		while (_changes.TryDequeue(out var change)) change();
	}
	internal void Clear() {
		_changes.Clear();
		while (_all.Count > 0) {
			try { Remove(); } catch (Exception e) { System.Diagnostics.Trace.TraceError($"A scene failed to end: {e}"); }
		}
	}
	// the scenes that run, or that show, from the lowest to the top
	internal IEnumerable<Scene> From(Func<Scene, bool> below) {
		int first = _all.Count - 1;
		while (first > 0 && below(_all[first])) first--;
		for (int i = Math.Max(0, first); i < _all.Count; i++)
			if (_all[i].Loaded) yield return _all[i];
	}
}
