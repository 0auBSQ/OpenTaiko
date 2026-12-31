namespace OpDk;

/// <summary>Keyboard, mouse and text. Named inputs come from the class that names them.</summary>
public class DeviceInput {
	private Dictionary<string, Counter> _repeatCounters = new Dictionary<string, Counter>();
	private Dictionary<string, Counter> _repeatKbCounters = new Dictionary<string, Counter>();

	protected static bool Blocked => EngineHost.Current.InputBlocked();
	protected static CInputManager? Devices => EngineHost.Current.Input();

	// Named inputs: none without a program that names them
	public virtual bool Pressed(string input) => false;
	public virtual bool Pressing(string input) => false;
	public virtual bool Released(string input) => false;
	public virtual bool Releasing(string input) => false;
	public virtual KeyEvent[] GetEvents(string? part = null) => [];
	public virtual int GetBindingCount(string input) => 0;
	public virtual string GetBindingDevice(string input, int index) => "";
	public virtual string GetBindingName(string input, int index) => "";

	public void RepeatWhilePressing(string input, double interval_seconds, object predicate) {
		bool isPressing = Pressing(input);

		if (isPressing) {
			if (!_repeatCounters.ContainsKey(input)) {
				Counter counter = new Counter(0, 1, interval_seconds, predicate);
				counter.SetLoop(true);
				counter.Start();
				_repeatCounters[input] = counter;
			}

			_repeatCounters[input].Tick();
		} else {
			if (_repeatCounters.ContainsKey(input)) {
				_repeatCounters[input].Stop();
				_repeatCounters.Remove(input);
			}
		}
	}

	// Timed events

	private static double ClockMs() => System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

	// oldest first (ties in device order); each stamp moved onto fps.ms's clock by its age
	protected static KeyEvent[] Timed(List<(STInputEvent ev, string name, int player)>? found) {
		if (found == null)
			return [];
		double now = ClockMs();
		// play timer ms (whole); no stamp before the sound device: the call time
		long stampNow = EngineHost.Current.InputClock();
		return found.OrderBy(f => f.ev.nTimeStamp)
			.Select(f => new KeyEvent(f.name, f.player, f.ev.Pressed,
				(stampNow > 0 && f.ev.nTimeStamp > 0) ? now - Math.Max(0, stampNow - f.ev.nTimeStamp) : now))
			.ToArray();
	}

	// Keyboard inputs
	public bool KeyboardPressed(string key) {
		if (Blocked) return false;
		if (Enum.TryParse(typeof(SlimDXKeys.Key), key, true, out var result)) {
			return Devices!.Keyboard.KeyPressed((int)result);
		}
		return false;
	}
	public bool KeyboardPressing(string key) {
		if (Blocked) return false;
		if (Enum.TryParse(typeof(SlimDXKeys.Key), key, true, out var result)) {
			return Devices!.Keyboard.KeyPressing((int)result);
		}
		return false;
	}

	public void KeyboardRepeatWhilePressing(string input, double interval_seconds, object predicate) {
		bool isPressing = KeyboardPressing(input);

		if (isPressing) {
			if (!_repeatKbCounters.ContainsKey(input)) {
				Counter counter = new Counter(0, 1, interval_seconds, predicate);
				counter.SetLoop(true);
				counter.Start();
				_repeatKbCounters[input] = counter;
			}

			_repeatKbCounters[input].Tick();
		} else {
			if (_repeatKbCounters.ContainsKey(input)) {
				_repeatKbCounters[input].Stop();
				_repeatKbCounters.Remove(input);
			}
		}
	}

	public bool KeyboardReleasing(string key) {
		if (Enum.TryParse(typeof(SlimDXKeys.Key), key, true, out var result)) {
			return Devices!.Keyboard.KeyReleasing((int)result);
		}
		return false;
	}
	public bool KeyboardReleased(string key) {
		if (Blocked) return false;
		if (Enum.TryParse(typeof(SlimDXKeys.Key), key, true, out var result)) {
			return Devices!.Keyboard.KeyReleased((int)result);
		}
		return false;
	}

	// a key as KeyboardPressed takes it
	protected static string KeyName(int code)
		=> Enum.IsDefined(typeof(SlimDXKeys.Key), code) ? ((SlimDXKeys.Key)code).ToString() : code.ToString();

	// this frame's key presses and releases
	public KeyEvent[] GetKeyboardEvents() {
		var events = Devices?.Keyboard.InputEvents;
		if (Blocked || events is not { Count: > 0 })
			return [];
		return Timed(events.Select(ev => (ev, KeyName(ev.nKey), -1)).ToList());
	}

	// Text input
	/// <summary>
	/// Creates a text-input widget pre-filled with <paramref name="initialText"/>.
	/// Call <see cref="TextField.Update"/> each frame inside <c>update()</c>; it returns
	/// <c>true</c> when the user presses Enter to confirm.
	/// Draw <see cref="TextField.DisplayText"/> in your Lua UI to show the live text.
	/// </summary>
	public TextField CreateTextInput(string initialText, int maxLength = 64) {
		return new TextField(initialText ?? "", maxLength);
	}

	// Mouse inputs
	//
	// The rendered surface is aspect-fit inside the window (letterbox borders when
	// the window and game resolutions differ). These helpers convert the raw window
	// mouse position into game-surface coordinates (the same space scripts draw in,
	// i.e. 0..GameWindowSize), so they are correct at any window size/resolution.

	private CInputMouse? MouseDevice => Devices?.Mouse as CInputMouse;

	private (double x, double y) MouseSurfacePosition() {
		var m = MouseDevice;
		if (m == null || Blocked) return (-1, -1);
		int vw = Game.ViewPortSize.X, vh = Game.ViewPortSize.Y;
		if (vw <= 0 || vh <= 0) return (-1, -1);
		double sx = (m.Position.x - Game.ViewPortOffset.X) / (double)vw * GameWindowSize.Width;
		double sy = (m.Position.y - Game.ViewPortOffset.Y) / (double)vh * GameWindowSize.Height;
		return (sx, sy);
	}

	/// <summary>Mouse X in game-surface coordinates (0..surface width). -1 if no mouse.</summary>
	public double GetMouseX() => MouseSurfacePosition().x;
	/// <summary>Mouse Y in game-surface coordinates (0..surface height). -1 if no mouse.</summary>
	public double GetMouseY() => MouseSurfacePosition().y;
	/// <summary>Mouse position as two values: local x, y = INPUT:GetMouseXY()</summary>
	public (double, double) GetMouseXY() => MouseSurfacePosition();

	// ── Free-look helpers ────────────────────────────────────────────────────────
	private int _pmx, _pmy;
	private bool _havePrev;

	/// <summary>Lock+hide the cursor for free-look (or restore it). Resets the delta baseline.</summary>
	public void SetMouseLocked(bool locked) {
		var m = MouseDevice; if (m == null) return;
		m.SetCursorLocked(locked);
		_pmx = m.Position.x; _pmy = m.Position.y; _havePrev = true;
	}

	/// <summary>Raw mouse movement since the last call (window pixels): local dx, dy = INPUT:GetMouseDelta()</summary>
	public (double, double) GetMouseDelta() {
		var m = MouseDevice; if (m == null) return (0, 0);
		int cx = m.Position.x, cy = m.Position.y;
		if (!_havePrev) { _pmx = cx; _pmy = cy; _havePrev = true; return (0, 0); }
		double dx = cx - _pmx, dy = cy - _pmy;
		_pmx = cx; _pmy = cy;
		return Blocked ? (0, 0) : (dx, dy);
	}

	/// <summary>Wheel movement since the last call: local dx, dy = INPUT:GetScrollDelta().
	/// dy is positive when scrolling up/away. Reading resets the accumulator.</summary>
	public (double, double) GetScrollDelta() {
		var m = MouseDevice; if (m == null) return (0, 0);
		var (x, y) = m.TakeScroll();
		return Blocked ? (0, 0) : (x, y);
	}

	/// <summary>True when the mouse is within the rendered surface (not on a letterbox border).</summary>
	public bool IsMouseInside() {
		var (x, y) = MouseSurfacePosition();
		return x >= 0 && y >= 0 && x < GameWindowSize.Width && y < GameWindowSize.Height;
	}

	/// <summary>Size of the game surface (the coordinate space scripts draw in).</summary>
	public int GetSurfaceWidth() => GameWindowSize.Width;
	public int GetSurfaceHeight() => GameWindowSize.Height;

	// Button names: "left", "right", "middle", "button4", "button5", or a numeric index.
	protected static int MouseButtonIndex(string button) {
		switch ((button ?? "").ToLower()) {
			case "left": return 0;
			case "right": return 1;
			case "middle": return 2;
			case "button4": return 3;
			case "button5": return 4;
			default: return int.TryParse(button, out var i) ? i : -1;
		}
	}

	public bool MousePressing(string button) {
		var m = MouseDevice; if (m == null || Blocked) return false;
		int idx = MouseButtonIndex(button);
		return idx >= 0 && idx < m.ButtonStates.Length && m.KeyPressing(idx);
	}
	public bool MousePressed(string button) {
		var m = MouseDevice; if (m == null || Blocked) return false;
		int idx = MouseButtonIndex(button);
		return idx >= 0 && idx < m.ButtonStates.Length && m.KeyPressed(idx);
	}
	public bool MouseReleased(string button) {
		var m = MouseDevice; if (m == null || Blocked) return false;
		int idx = MouseButtonIndex(button);
		return idx >= 0 && idx < m.ButtonStates.Length && m.KeyReleased(idx);
	}
}

// a press or release; Ms on fps.ms's clock
public sealed class KeyEvent {
	public string Name { get; }
	public int Player { get; }
	public bool Pressed { get; }
	public double Ms { get; }

	internal KeyEvent(string name, int player, bool pressed, double ms) {
		Name = name;
		Player = player;
		Pressed = pressed;
		Ms = ms;
	}
}
