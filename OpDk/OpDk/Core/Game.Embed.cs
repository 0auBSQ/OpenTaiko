using System.Diagnostics;
using Silk.NET.Core.Contexts;
using Silk.NET.Input;
using Silk.NET.Maths;

namespace OpDk;

// a frame loop driven from outside, on the calling thread
public abstract partial class Game {
	private bool _presents = true;
	private bool _here;

	/// <summary>Opens the window of the constructor on this thread.</summary>
	internal void OpenHere() {
		Gl = null!;
		Window_!.Initialize();
		if (OperatingSystem.IsMacOS()) Window_.GLContext?.Clear();
		WindowInput = Window_.CreateInput();
		MainThreadID = Environment.CurrentManagedThreadId;
		_here = true;
		InitializeGraphics();
		Initialize();
		LoadContent();
	}

	/// <summary>Draws with a context made elsewhere. presents: the engine shows the finished picture itself.</summary>
	internal void OpenHere(IGLContext context, int width, int height, bool presents, uint target) {
		Gl = null!;
		var clock = Stopwatch.StartNew();
		dbGetTimeMsReal = () => VirtualClockEnabled ? VirtualClockMs : clock.Elapsed.TotalMilliseconds;
		MainThreadID = Environment.CurrentManagedThreadId;
		(Context, _presents, HostRenderTargetFbo) = (context, presents, target);
		WindowBorderSize = new Vector2D<int>(width, height);
		_here = true;
		Context.MakeCurrent();
		PrepareGraphics();
		Initialize();
		LoadContent();
	}

	internal void ResizeHere(int width, int height) {
		if (width < 1 || height < 1) return;
		if (!_presents) Context.MakeCurrent();
		(Context as AngleContext)?.Resize(width, height);
		ApplyViewport(new Vector2D<int>(width, height));
	}

	/// <summary>Window events, updates and the start of a picture; false once the program should end.</summary>
	internal bool StepBegin(double delta) {
		CFrameProfiler.FrameBegin();
		if (Window_ != null) {
			OnEvents();
			CheckClosing();
			ApplyPendingResize();
		} else if (!_presents) {
			Context.MakeCurrent();
			ApplyViewport(WindowBorderSize);   // the host may have changed it
		}
		if (_quitRequested) return false;
		Window_Update(Math.Max(delta, 1e-6));
		if (_quitRequested) return false;
		BeginRender();
		return true;
	}
	internal void StepEnd() => EndRender();

	internal void CloseHere() {
		if (!_here) return;
		_here = false;
		try {
			// the program may have another one active
			if (!_presents) Context?.MakeCurrent();
			if (Gl != null) ShutdownGame();
			else Context?.Dispose();
		} finally {
			WindowInput?.Dispose();
			WindowInput = null;
			if (Window_ != null) {
				Window_.Reset();
				Window_.Dispose();
			}
		}
	}
}
