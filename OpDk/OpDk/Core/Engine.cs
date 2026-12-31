using System.Collections.Concurrent;
using System.Diagnostics;
using Silk.NET.Core.Contexts;

namespace OpDk;

/// <summary>A running game: its window, scenes, input, settings and saves. One per program at a time.</summary>
public sealed class Engine : IDisposable {
	public static Engine? Current { get; private set; }

	public GameInfo Info { get; }
	public string AssetFolder { get; }
	public string UserFolder { get; }
	public Settings Settings { get; }
	public Saves Saves { get; }
	/// <summary>Texts of the folder lang inside the asset folder.</summary>
	public Languages Languages { get; }
	public Input Input { get; } = new();
	public Painter Painter { get; } = new();
	public SceneStack Scenes { get; }
	public Volume Volume { get; } = new();
	public ISoundPart? Sound { get; private set; }

	private readonly EngineGame _game;
	private readonly EngineLog _log;
	private readonly Stopwatch _clock = Stopwatch.StartNew();
	private readonly ConcurrentQueue<Action> _posted = new();
	private CInputManager? _devices;
	private readonly bool _ownsLoop;

	private Engine(GameInfo info, bool ownsLoop, bool windowless) {
		if (Current != null) throw new InvalidOperationException("Another game is still running in this program");
		Info = info;
		_ownsLoop = ownsLoop;
		AssetFolder = Path.GetFullPath(info.AssetFolder != "" ? info.AssetFolder : Path.Combine(AppContext.BaseDirectory, "assets"));
		UserFolder = Path.GetFullPath(info.UserFolder != "" ? info.UserFolder : UserFiles.Folder(info.Id));
		_log = new EngineLog(info.Log);
		Trace.Listeners.Add(_log);
		Current = this;
		try {
			if (info.NativeFolder != "") NativeFiles.Use(info.NativeFolder);
			EngineHost.Current = Host();
			Settings = new Settings(Path.Combine(UserFolder, "settings.json"));
			Saves = new Saves(Path.Combine(UserFolder, "saves"));
			Languages = new Languages(Path.Combine(AssetFolder, "lang"), Settings);
			Scenes = new SceneStack(this);
			VolumeGroup.Reset();
			_game = EngineGame.Make(this, windowless);
		} catch {
			Release();
			throw;
		}
	}

	private EngineHost Host() => new() {
		Running = () => _started,
		Quality3D = () => Quality3D,
		DeltaTime = () => RealDelta,
		FramesPerSecond = () => FramesPerSecond,
		Input = () => _devices,
		InputBlocked = () => false,
		InputClock = () => 1 + _clock.ElapsedMilliseconds,
		Sound = () => Sound,
		NetworkAllowed = () => Info.Network,
		AppFolder = () => UserFolder,
		WritePath = path => Path.Combine(UserFolder, path),
		SharedDataPath = path => Path.Combine(UserFolder, "shared", path),
		MainFont = (size, style) => new CCachedFontRenderer("", size, style),
		BoxFont = (size, style) => new CCachedFontRenderer("", size, style),
		NamedFont = (name, size, style) => new CCachedFontRenderer(name, size, style),
		Error = text => Trace.TraceError(text),
		Warning = text => Trace.TraceWarning(text),
		LogAllocations = () => false,
		WriteBlocked = _ => false,
		ShareTexture = (_, _) => { },
		TextureOwners = () => [],
	};

	// ---- ways to run

	/// <summary>Opens the window, runs the scene and returns when the game ends.</summary>
	/// <returns>false after an error in a hidden run.</returns>
	public static bool Run(GameInfo info, Scene first) {
		using var engine = new Engine(info, true, false);
		engine.Scenes.Push(first);
		engine._game.Run();
		return !info.Hidden || engine.Failure == null;
	}

	/// <summary>Opens the window for a loop of your own: while (engine.BeginFrame()) { ...; engine.EndFrame(); }</summary>
	public static Engine Open(GameInfo info) => Open(info, false, e => e._game.OpenHere());

	/// <summary>Draws into a window of the program. window: HWND, X11 window or wl_surface; display: HDC or wl_display, 0 for X11.</summary>
	public static Engine OpenOn(GameInfo info, nint window, nint display, int width, int height, bool wayland = false) {
		if (window == 0) throw new ArgumentException("No window", nameof(window));
		return Open(info, true, e => e._game.OpenHere(new AngleContext(EngineGame.Kind(info.Graphics), window, display, wayland, width, height), width, height, true, 0));
	}

	/// <summary>No window at all: pictures come from <see cref="Capture"/>.</summary>
	public static Engine OpenOffscreen(GameInfo info)
		=> Open(info, true, e => e._game.OpenHere(new AngleContext(EngineGame.Kind(info.Graphics), 0, 0, false, info.Width, info.Height), info.Width, info.Height, true, 0));

	/// <summary>Draws with an OpenGL ES 3 context of the program into one of its framebuffers.</summary>
	/// <param name="address">Finds a GL function by name.</param>
	/// <param name="makeCurrent">Makes the context current on this thread.</param>
	public static Engine OpenWith(GameInfo info, Func<string, nint> address, Action makeCurrent, int width, int height, uint framebuffer)
		=> Open(info, true, e => e._game.OpenHere(new GivenContext(address, makeCurrent), width, height, false, framebuffer));

	private static Engine Open(GameInfo info, bool windowless, Action<Engine> open) {
		var engine = new Engine(info, false, windowless);
		try {
			open(engine);
			return engine;
		} catch {
			try { engine.Dispose(); } catch (Exception e) { Trace.TraceWarning($"Closing after an error: {e.Message}"); }
			throw;
		}
	}

	private double _last;
	private bool _inFrame;
	/// <summary>Events, input, updates of the scenes and their drawing. false: the game wants to end.</summary>
	public bool BeginFrame() {
		OwnLoop();
		if (_inFrame) throw new InvalidOperationException("BeginFrame needs EndFrame first");
		double now = _clock.Elapsed.TotalSeconds, delta = now - _last;
		_last = now;
		if (!_game.StepBegin(delta)) return false;
		_inFrame = true;
		DrawScenes();
		return true;
	}
	/// <summary>Shows what was drawn.</summary>
	public void EndFrame() {
		OwnLoop();
		if (!_inFrame) throw new InvalidOperationException("EndFrame needs BeginFrame first");
		_inFrame = false;
		Painter.EndFrame();
		_game.StepEnd();
		AfterFrame();
	}
	private void OwnLoop() {
		if (_ownsLoop || _closed) throw new InvalidOperationException(_closed ? "The game has ended" : "Engine.Run has its own loop");
		if (Environment.CurrentManagedThreadId != Game.MainThreadID) throw new InvalidOperationException("The engine belongs to the thread that opened it");
	}

	/// <summary>New size of the window given to <see cref="OpenOn"/> or <see cref="OpenWith"/>.</summary>
	public void Resize(int width, int height) => _game.ResizeHere(width, height);

	// ---- time

	/// <summary>Seconds of game time in this frame: 0 while paused.</summary>
	public float Delta { get; private set; }
	/// <summary>Seconds since the last frame whatever the speed, a quarter second at most.</summary>
	public double RealDelta { get; private set; }
	/// <summary>Game time since the start.</summary>
	public double Time { get; private set; }
	public float Speed { get; set; } = 1;
	public bool Paused { get; set; }
	public int FramesPerSecond { get; private set; }
	public long Frame { get; private set; }
	private double _left, _second, _then = double.NaN;
	private int _count;

	/// <summary>0 = by the graphics card, 1 low to 4 ultra.</summary>
	public int Quality3D { get; set; }

	// ---- window

	public bool Focused { get; private set; } = true;
	public event Action<bool>? FocusChanged;
	public event Action<string[]>? FilesDropped;
	/// <summary>true: closing the window only raises <see cref="CloseRequested"/>.</summary>
	public volatile bool AskBeforeClosing;
	public event Action? CloseRequested;
	internal void SetFocus(bool on) { Focused = on; FocusChanged?.Invoke(on); }
	internal void Drop(string[] files) => FilesDropped?.Invoke(files);
	internal void CloseAsked() => CloseRequested?.Invoke();

	public string Title { get => _game.Title; set => _game.Title = value; }
	public WindowKind Window { get => (WindowKind)_game.WindowMode; set => _game.WindowMode = (int)value; }
	public bool VSync { get => _game.VSync; set => _game.VSync = value; }
	/// <summary>Most frames per second without VSync, 0 = no limit.</summary>
	public int FrameLimit { get => _limit ?? Info.FrameLimit; set => _limit = Math.Max(0, value); }
	private int? _limit;
	/// <summary>Colour of the empty screen and of the bars beside the picture.</summary>
	public Color4 Background { get => Game.BorderColor; set => Game.BorderColor = value; }

	/// <summary>Ends the game after this frame.</summary>
	public void Quit() => _game.Exit();
	/// <summary>Runs on the thread of the game, at its next frame.</summary>
	public void Post(Action action) => _posted.Enqueue(action);

	/// <summary>The next finished frame: RGBA bytes from the top left, width, height.</summary>
	public void Capture(Action<byte[], int, int> taken) => Game.FrameGrab = taken;
	/// <summary>Writes the next finished frame as a new PNG file.</summary>
	public void Capture(string path) => Capture((rgba, w, h) => {
		if (File.Exists(path)) Trace.TraceWarning($"Not captured, the file exists: {path}");
		else Graphics.WritePng(Path.GetFullPath(path), rgba, w, h);
	});

	// ---- frame

	private bool _started;
	internal void Start(EngineGame game) {
		ShaderCache.Open(Path.Combine(UserFolder, "shaders"));
		if (game.Devices is { } context) {
			_devices = new CInputManager(game.Window_!, context, true, false, Input.Deadzone);
			if (context.Keyboards.Count > 0) Input.Listen(context.Keyboards[0]);
		} else {
			Input.FedKeyboard = new FedKeyboard();
			Input.FedMouse = new FedMouse();
			Input.Listen(Input.FedKeyboard);
			_devices = new CInputManager([new CInputKeyboard(Input.FedKeyboard), new CInputMouse(Input.FedMouse)]);
		}
		_started = true;
		// no imgui.ini in the current folder
		if (Game.ImGuiController != null) unsafe { ImGuiNET.ImGui.GetIO().NativePtr->IniFilename = null; }
		CTexture.ActiveGradientMapId = 0;
		GradientCache.Reset();
		Game.AsyncActions.Clear();
		Background = new Color4(0, 0, 0, 1);
		try {
			Sound = Info.Sound?.Invoke(Info);
		} catch (Exception e) {
			Trace.TraceError($"No sound: {e}");
		}
	}

	internal void Step() {
		double now = Game.dbTimeMs / 1000;
		RealDelta = double.IsNaN(_then) ? 0 : Math.Clamp(now - _then, 0, 0.25);
		_then = now;
		Delta = Paused || Failure != null ? 0 : (float)(RealDelta * Speed);
		Time += Delta;
		Frame++;
		_count++;
		if (now - _second >= 1) (FramesPerSecond, _count, _second) = (_count, 0, now);

		_devices!.Polling();
		Guard(() => {
			Volume.Step(RealDelta);
			Input.NextFrame(RealDelta);
			while (_posted.TryDequeue(out var action)) action();
			Scenes.Apply();
		});
		if (Failure != null) {
			if (Input.KeyboardPressed("Escape") || _ownsLoop && Info.Hidden) Quit();   // nobody sees the error
			return;
		}
		Guard(() => {
			double step = Info.FixedStep;
			_left = Math.Min(_left + Delta, step * 8);
			// a hair of tolerance: 60 steps of a sixtieth make one second
			for (; _left >= step * 0.999999; _left = Math.Max(0, _left - step))
				foreach (var scene in Scenes.From(s => s.RunsBelow).ToArray()) scene.FixedUpdate((float)step);
			foreach (var scene in Scenes.From(s => s.RunsBelow).ToArray()) scene.Update(Delta);
			Scenes.Apply();
		});
		if (_ownsLoop && Failure == null && Scenes.Count == 0) Quit();
	}
	/// <summary>How far the frame lies between two FixedUpdate calls, 0 to 1.</summary>
	public float BetweenSteps => (float)Math.Clamp(_left / Info.FixedStep, 0, 1);

	internal void DrawScenes() {
		if (!_ownsLoop && !_inFrame) return;
		if (Failure == null) Guard(() => {
			foreach (var scene in Scenes.From(s => s.ShowsBelow).ToArray()) {
				scene.Draw();
				Painter.ClearView();
				Painter.ClearClip();
			}
		});
		if (Failure != null) DrawFailure();
		if (!_ownsLoop) return;
		Painter.EndFrame();
		AfterFrame();
	}

	/// <summary>A frame is finished, also while an error is shown.</summary>
	public event Action? FrameEnded;
	private double _due;
	private void AfterFrame() {
		FrameEnded?.Invoke();
		if (Info.FrameStep > 0) Game.VirtualClockMs += Info.FrameStep * 1000;
		else if (!VSync && FrameLimit > 0) {
			_due = Math.Max(_due + 1.0 / FrameLimit, _clock.Elapsed.TotalSeconds - 1.0 / FrameLimit);
			double wait;
			while ((wait = _due - _clock.Elapsed.TotalSeconds) > 0)
				if (wait > 0.002) Thread.Sleep(1);
				else Thread.SpinWait(50);
		}
	}

	// ---- errors

	/// <summary>The error that stopped the scenes, shown on the screen.</summary>
	public Exception? Failure { get; private set; }
	/// <summary>Goes on after an error.</summary>
	public void ClearFailure() { Failure = null; _failureText = null; }
	/// <summary>Stops the scenes and shows this error.</summary>
	public void Fail(Exception e) {
		Trace.TraceError(e.ToString());
		Failure = e;
		_failureText = null;
	}
	private void Guard(Action action) {
		try {
			action();
		} catch (Exception e) when (Info.ErrorScreen) {
			Fail(e);
		}
	}

	private string[]? _failureText;
	private GlyphFont? _failureFont;
	private void DrawFailure() {
		float w = Info.Width, h = Info.Height, margin = h / 18;
		_failureFont ??= new GlyphFont(Math.Max(8, Info.Height / 45));
		if (_failureText == null) {
			var lines = new List<string>();
			foreach (string line in Failure!.ToString().ReplaceLineEndings("\n").Split('\n'))
				lines.AddRange(_failureFont.WrapToLines(line, w - 2 * margin));
			_failureText = lines.ToArray();
		}
		Painter.ClearView();
		Painter.ClearClip();
		Painter.Rectangle(0, 0, w, h, new Color4(0.12f, 0.05f, 0.07f, 1));
		float y = margin, pitch = (float)_failureFont.LineHeight;
		foreach (string line in _failureText) {
			if (y + pitch > h - margin) break;
			Painter.Text(_failureFont, line, margin, y);
			y += pitch;
		}
	}

	// ---- end

	/// <summary>All scenes are gone, the graphics still work.</summary>
	internal event Action? Ending;
	internal void End() {
		_failureFont?.Dispose();
		_failureFont = null;
		Scenes.Clear();
		Ending?.Invoke();
		Painter.Dispose();
		Game.ReleaseImGui();
		_devices?.Dispose();
		(Sound as IDisposable)?.Dispose();
		Sound = null;
		CTexture.LeaveContext();
		_started = false;
		try {
			Settings.Save();
		} catch (Exception e) {
			Trace.TraceError($"Settings not saved: {e.Message}");
		}
	}

	private bool _closed;
	public void Dispose() {
		if (_closed) return;
		_closed = true;
		try {
			if (_ownsLoop) _game.Dispose();
			else _game.CloseHere();
		} finally {
			Release();
		}
	}
	private void Release() {
		Trace.Listeners.Remove(_log);
		Game.VirtualClockEnabled = false;
		Game.FrameGrab = null;
		ShaderCache.Close();
		if (Current == this) Current = null;
	}

	// a context made by the program
	private sealed class GivenContext(Func<string, nint> address, Action makeCurrent) : IGLContext {
		public nint Handle => 0;
		public IGLContextSource? Source => null;
		public bool IsCurrent => true;
		public nint GetProcAddress(string proc, int? slot = null) => address(proc);
		public bool TryGetProcAddress(string proc, out nint addr, int? slot = null) => (addr = address(proc)) != 0;
		public void MakeCurrent() => makeCurrent();
		public void SwapInterval(int interval) { }
		public void SwapBuffers() { }
		public void Clear() { }
		public void Dispose() { }
	}

	// the engine writes its messages through Trace
	private sealed class EngineLog(Action<string, string>? to) : TraceListener {
		private void Send(TraceEventType type, string text) {
			string level = type <= TraceEventType.Error ? "error" : type == TraceEventType.Warning ? "warning" : "info";
			if (to != null) to(level, text);
			else if (level != "info") Console.Error.WriteLine($"{level}: {text}");
		}
		public override void TraceEvent(TraceEventCache? cache, string source, TraceEventType type, int id, string? message) => Send(type, message ?? "");
		public override void TraceEvent(TraceEventCache? cache, string source, TraceEventType type, int id, string? format, params object?[]? args)
			=> Send(type, args == null || format == null ? format ?? "" : string.Format(format, args));
		public override void Write(string? message) => WriteLine(message);
		public override void WriteLine(string? message) => Send(TraceEventType.Information, message ?? "");
	}
}
