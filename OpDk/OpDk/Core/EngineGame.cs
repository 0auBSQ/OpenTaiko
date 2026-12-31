using System.Diagnostics;
using Silk.NET.Input.Glfw;
using Silk.NET.Maths;
using Silk.NET.Windowing;
using Silk.NET.Windowing.Glfw;

namespace OpDk;

// the frame loop behind an Engine
internal sealed class EngineGame : Game {
	// set before the constructor of Game asks for it
	private static GameInfo _info = null!;
	private static bool _windowless;
	private readonly Engine _engine;
	private bool _placed;

	private EngineGame(Engine engine) : base(engine.Info.Icon) { _engine = engine; }

	internal static EngineGame Make(Engine engine, bool windowless) {
		(_info, _windowless) = (engine.Info, windowless);
		if (!windowless) {
			GlfwWindowing.RegisterPlatform();
			GlfwInput.RegisterPlatform();
		}
		return new EngineGame(engine);
	}

	protected override bool Windowless => _windowless;

	protected override void Configuration() {
		(GameWindowSize.Width, GameWindowSize.Height) = (_info.Width, _info.Height);
		GraphicsDeviceType_ = Kind(_info.Graphics);
		RenderScale = 1;
		StartHidden = _info.Hidden;
		Text = _info.Title;
		VSync = _info.VSync && !_info.Hidden && _info.FrameStep == 0;
		Framerate = _info.FrameLimit;
		WindowSize = new Vector2D<int>(_info.WindowWidth > 0 ? _info.WindowWidth : _info.Width, _info.WindowHeight > 0 ? _info.WindowHeight : _info.Height);
		WindowPosition = new Vector2D<int>(50, 50);
		WindowMode = (int)_info.Window;
		VirtualClockEnabled = _info.FrameStep > 0;
		VirtualClockMs = 0;
	}

	internal static AnglePlatformType Kind(GraphicsKind kind) => kind switch {
		GraphicsKind.OpenGL => AnglePlatformType.OpenGL,
		GraphicsKind.OpenGLES => AnglePlatformType.OpenGLES,
		GraphicsKind.Direct3D11 => AnglePlatformType.D3D11,
		GraphicsKind.Vulkan => AnglePlatformType.Vulkan,
		GraphicsKind.Metal => AnglePlatformType.Metal,
		_ => OperatingSystem.IsMacOS() ? AnglePlatformType.Metal : OperatingSystem.IsLinux() ? AnglePlatformType.Vulkan : AnglePlatformType.OpenGL,
	};

	// window thread
	protected override void OnWindowReady() {
		if (_placed || Window_!.Monitor is not { } monitor) return;
		_placed = true;
		var room = monitor.Bounds.Size;
		// a game larger than the screen starts in a smaller window
		double fit = Math.Min(1, Math.Min(room.X * 0.95 / WindowSize.X, room.Y * 0.9 / WindowSize.Y));
		if (WindowMode == (int)WindowKind.Window && !StartHidden) {
			if (fit < 1) WindowSize = new Vector2D<int>((int)(WindowSize.X * fit), (int)(WindowSize.Y * fit));
			WindowPosition = monitor.Bounds.Origin + (room - WindowSize) / 2;
		}
		Window_.FocusChanged += on => _engine.Post(() => _engine.SetFocus(on));
		Window_.FileDrop += files => _engine.Post(() => _engine.Drop(files));
	}

	protected override bool AsksBeforeClosing => _engine.AskBeforeClosing;
	protected override void OnCloseAsked() => _engine.Post(_engine.CloseAsked);

	protected override void Initialize() => _engine.Start(this);
	protected override void Update() => _engine.Step();
	protected override void Draw() => _engine.DrawScenes();
	protected override void UnloadContent() => _engine.End();

	internal Silk.NET.Input.IInputContext? Devices => WindowInput;
	internal string Title { get => Text; set => Text = value; }
}
