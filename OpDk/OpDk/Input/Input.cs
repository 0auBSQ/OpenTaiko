using Newtonsoft.Json.Linq;
using Silk.NET.Input;

namespace OpDk;

/// <summary>Keyboard, mouse, gamepads and the game's named actions.
/// A binding is "key:Space", "mouse:left", "pad:A" (any gamepad) or "pad2:A" (the second one).
/// Sticks and triggers are "pad:LeftX", "pad:RightTrigger"; a minus in front turns a binding round ("-key:Left").</summary>
public sealed class Input : DeviceInput {
	private sealed class Named {
		public List<Binding> Bindings = new();
		public float Value;
		public bool Down, Was;
		public bool Menu;      // one of the engine's own, one side of a stick only
		public double Held;    // seconds until the next repeat
		public bool Again;
		public bool Beside;    // down by something else than the keyboard
	}
	private readonly record struct Binding(string Text, float Sign, string Kind, int Pad, string Name) {
		public static Binding Read(string text) {
			string t = text.Trim();
			float sign = 1;
			if (t.StartsWith('-') || t.StartsWith('+')) { sign = t[0] == '-' ? -1 : 1; t = t[1..]; }
			int colon = t.IndexOf(':');
			string kind = colon < 0 ? "key" : t[..colon].ToLowerInvariant(), name = t[(colon + 1)..].Trim();
			int pad = -1;
			if (kind.StartsWith("pad", StringComparison.Ordinal) && kind.Length > 3) {
				if (!int.TryParse(kind[3..], out pad) || pad < 1) throw new ArgumentException($"'{text}' is no binding");
				(kind, pad) = ("pad", pad - 1);
			}
			bool known = kind switch {
				"key" => Key(name) >= 0,
				"mouse" => MouseButtonIndex(name) >= 0,
				"pad" => Axes.Contains(name) || Enum.TryParse<ButtonName>(name, true, out var b) && b != ButtonName.Unknown,
				_ => false,
			};
			return known ? new Binding(text, sign, kind, pad, name) : throw new ArgumentException($"'{text}' is no binding");
		}
	}
	private static readonly HashSet<string> Axes = new(StringComparer.OrdinalIgnoreCase) { "LeftX", "LeftY", "RightX", "RightY", "LeftTrigger", "RightTrigger" };
	private static int Key(string name) {
		name = name.ToLowerInvariant() switch {
			"enter" => "Return",
			"left" or "right" or "up" or "down" => name + "Arrow",
			[>= '0' and <= '9'] => "D" + name,
			_ => name,
		};
		return Enum.TryParse<SlimDXKeys.Key>(name, true, out var k) && !int.TryParse(name, out _) ? (int)k : -1;
	}

	private readonly Dictionary<string, Named> _actions = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Part of a stick's way that counts as centre, 0 to 1.</summary>
	public float Deadzone { get; set; } = 0.2f;

	// ---- actions

	/// <summary>Gives an action these bindings, in place of its old ones.</summary>
	public void Bind(string action, params string[] bindings) {
		var list = bindings.Select(Binding.Read).ToList();
		if (!_actions.TryGetValue(action, out var a)) _actions[action] = a = new Named { Menu = MenuKeys.ContainsKey(action) };
		_own.Add(action);
		a.Bindings = list;
	}
	/// <summary>The actions the game has bound.</summary>
	public IReadOnlyCollection<string> Actions => _own;
	private readonly HashSet<string> _own = new(StringComparer.OrdinalIgnoreCase);
	public string[] Bindings(string action) => _actions.TryGetValue(action, out var a) ? a.Bindings.Select(b => b.Text).ToArray() : [];

	/// <summary>Reads actions from JSON: { "jump": ["key:Space", "pad:A"], ... }.</summary>
	public void LoadActions(string json) {
		foreach (var (name, value) in JObject.Parse(json))
			Bind(name, value is JArray list ? list.Select(v => (string)v!).ToArray() : [(string)value!]);
	}
	/// <summary>Takes the player's own bindings from the settings, kept there as opdk.input.name.</summary>
	public void ReadFrom(Settings settings) {
		foreach (string name in _actions.Keys.ToArray()) {
			string text = settings.Get("opdk.input." + name, "\n");
			if (text == "\n") continue;
			try { Bind(name, text.Split(' ', StringSplitOptions.RemoveEmptyEntries)); } catch (ArgumentException e) { EngineHost.Current.Warning(e.Message); }
		}
	}
	public void WriteTo(Settings settings, string action) => settings.Set("opdk.input." + action, string.Join(' ', Bindings(action)));

	/// <summary>The key or button pressed this frame as a binding, null for none; for a screen where the player picks keys.</summary>
	public string? AnyPressed() {
		if (Blocked || Devices == null) return null;
		foreach (var ev in Devices.Keyboard.InputEvents)
			if (ev.Pressed) return "key:" + KeyName(ev.nKey);
		for (int i = 0; i < 5; i++)
			if (MousePressed(MouseNames[i])) return "mouse:" + MouseNames[i];
		foreach (var pad in Pads())
			foreach (var name in Enum.GetValues<ButtonName>())
				if (name >= 0 && Has(pad, name) && pad.KeyPressed((int)name)) return "pad:" + name;
		return null;
	}
	/// <summary>1 the key is down, 2 it went down this frame, 4 it was let go.</summary>
	internal int KeyBits(string name) {
		int k = Key(name);
		if (k < 0) throw new ArgumentException($"No key is called '{name}'");
		if (Blocked || Devices == null) return 0;
		var d = Devices.Keyboard;
		return (d.KeyPressing(k) ? 1 : 0) | (d.KeyPressed(k) ? 2 : 0) | (d.KeyReleased(k) ? 4 : 0);
	}
	private static readonly string[] MouseNames = ["left", "right", "middle", "button4", "button5"];

	private Named Action(string name) => _actions.TryGetValue(name, out var a) ? a : throw new ArgumentException($"No action is called '{name}'");
	/// <summary>The action went down this frame.</summary>
	public override bool Pressed(string input) { var a = Action(input); return a.Down && !a.Was; }
	public override bool Pressing(string input) => Action(input).Down;
	public override bool Released(string input) { var a = Action(input); return !a.Down && a.Was; }
	public override bool Releasing(string input) => !Action(input).Down;
	/// <summary>-1 to 1, from sticks and triggers as well as from keys.</summary>
	public float Axis(string action) => Action(action).Value;
	public double GetAxis(string action) => Axis(action);

	public override int GetBindingCount(string input) => Bindings(input).Length;
	private Binding? At(string input, int index) => _actions.TryGetValue(input, out var a) && index >= 0 && index < a.Bindings.Count ? a.Bindings[index] : null;
	public override string GetBindingDevice(string input, int index) => At(input, index)?.Kind switch { "key" => "Keyboard", "mouse" => "Mouse", "pad" => "Gamepad", _ => "" };
	public override string GetBindingName(string input, int index) => At(input, index)?.Name ?? "";

	// ---- menus

	private static readonly Dictionary<string, string[]> MenuKeys = new(StringComparer.OrdinalIgnoreCase) {
		["ui_left"] = ["key:Left", "pad:DPadLeft", "-pad:LeftX"], ["ui_right"] = ["key:Right", "pad:DPadRight", "pad:LeftX"],
		["ui_up"] = ["key:Up", "pad:DPadUp", "-pad:LeftY"], ["ui_down"] = ["key:Down", "pad:DPadDown", "pad:LeftY"],
		["ui_accept"] = ["key:Return", "key:Space", "pad:A"], ["ui_cancel"] = ["key:Escape", "pad:B"],
		["ui_next"] = ["key:Tab", "key:PageDown", "pad:RightBumper"], ["ui_previous"] = ["key:PageUp", "pad:LeftBumper"],
	};
	public Input() {
		foreach (var (name, keys) in MenuKeys) _actions[name] = new Named { Menu = true, Bindings = keys.Select(Binding.Read).ToList() };
	}
	/// <summary>Seconds until a held menu key counts again, and between the times after that.</summary>
	public double RepeatAfter { get; set; } = 0.4;
	public double RepeatEvery { get; set; } = 0.09;
	/// <summary>A key for menus was pressed, or is held long enough to count again: left, right, up, down, accept, cancel, next or previous.
	/// They are the actions "ui_left" and so on, which <see cref="Bind"/> gives other keys.</summary>
	public bool Menu(string way) {
		var a = Action("ui_" + way);
		// one press, one answer
		return a.Again && (!a.Was || way.ToLowerInvariant() is not ("accept" or "cancel"));
	}

	/// <summary>The same, by something else than the keyboard.</summary>
	internal bool MenuWithoutKeys(string way) => Menu(way) && Action("ui_" + way).Beside;

	private static readonly Dictionary<string, string> KeyWords = new(StringComparer.OrdinalIgnoreCase) {
		["Return"] = "Enter", ["Escape"] = "Esc", ["LeftArrow"] = "Left", ["RightArrow"] = "Right", ["UpArrow"] = "Up", ["DownArrow"] = "Down",
		["LeftControl"] = "Left Ctrl", ["RightControl"] = "Right Ctrl", ["LeftShift"] = "Left Shift", ["RightShift"] = "Right Shift", ["LeftAlt"] = "Left Alt", ["RightAlt"] = "Right Alt",
		["PageUp"] = "Page Up", ["PageDown"] = "Page Down", ["Grave"] = "`", ["Minus"] = "-", ["Equals"] = "=", ["LeftBracket"] = "[", ["RightBracket"] = "]", ["Semicolon"] = ";",
		["Apostrophe"] = "'", ["Backslash"] = "\\", ["Comma"] = ",", ["Period"] = ".", ["Slash"] = "/",
		["NumberPadEnter"] = "Num Enter", ["NumberPadPlus"] = "Num +", ["NumberPadMinus"] = "Num -", ["NumberPadStar"] = "Num *", ["NumberPadSlash"] = "Num /", ["NumberPadPeriod"] = "Num .",
	};
	/// <summary>A binding as the player reads it: "Enter" for "key:Return", "Pad A" for "pad:A".</summary>
	public static string NameOf(string binding) {
		var b = Binding.Read(binding);
		if (b.Kind != "key") return (b.Kind == "mouse" ? "Mouse " : b.Pad < 0 ? "Pad " : $"Pad {b.Pad + 1} ") + b.Name;
		string key = Enum.GetName((SlimDXKeys.Key)Key(b.Name)) ?? b.Name;
		if (KeyWords.TryGetValue(key, out string? word)) return word;
		if (key.Length == 2 && key[0] == 'D' && char.IsDigit(key[1])) return key[1..];
		return key.StartsWith("NumberPad", StringComparison.Ordinal) ? "Num " + key[9..] : key;
	}

	// ---- gamepads

	private static List<CInputGamepad> Pads() => Devices?.InputDevices.OfType<CInputGamepad>().OrderBy(p => p.ID).ToList() ?? [];
	public int PadCount => Pads().Count;
	private static bool Has(CInputGamepad pad, ButtonName name) => (int)name < pad.ButtonStates.Length;
	/// <summary>A button of a gamepad (0 = the first) by name: A, B, X, Y, Start, DPadUp ...</summary>
	public bool PadPressing(int pad, string button) => Button(pad, button, (p, b) => p.KeyPressing(b));
	public bool PadPressed(int pad, string button) => Button(pad, button, (p, b) => p.KeyPressed(b));
	private bool Button(int pad, string name, Func<CInputGamepad, int, bool> test) {
		if (!Enum.TryParse<ButtonName>(name, true, out var b) || b == ButtonName.Unknown) throw new ArgumentException($"No gamepad button is called '{name}'");
		var pads = Pads();
		return !Blocked && pad >= 0 && pad < pads.Count && Has(pads[pad], b) && test(pads[pad], (int)b);
	}
	/// <summary>A stick or trigger of a gamepad: LeftX, LeftY, RightX, RightY from -1 to 1, LeftTrigger, RightTrigger from 0 to 1.</summary>
	public float PadAxis(int pad, string axis) {
		if (!Axes.Contains(axis)) throw new ArgumentException($"No gamepad axis is called '{axis}'");
		var pads = Pads();
		return Blocked || pad < 0 || pad >= pads.Count ? 0 : pads[pad].Axis(axis, Deadzone);
	}

	// ---- text and input from outside

	private readonly System.Collections.Concurrent.ConcurrentQueue<char> _typed = new();
	/// <summary>What the player typed since the last frame.</summary>
	public string Typed { get; private set; } = "";
	internal void Listen(IKeyboard keyboard) {
		_keyboard = keyboard;
		keyboard.KeyChar += (_, c) => _typed.Enqueue(c);
	}
	private IKeyboard? _keyboard;
	/// <summary>Text of the clipboard, "" when it has none.</summary>
	public string Clipboard {
		get { try { return _keyboard?.ClipboardText ?? ""; } catch (Exception) { return ""; } }
		set { if (_keyboard != null) _keyboard.ClipboardText = value; }
	}

	internal FedKeyboard? FedKeyboard;
	internal FedMouse? FedMouse;
	private static readonly Dictionary<int, Key> _outside = Enum.GetValues<Key>().Distinct()
		.Select(k => ((int)DeviceConstantConverter.DIKtoKey(k), k)).Where(p => p.Item1 != (int)SlimDXKeys.Key.Unknown).DistinctBy(p => p.Item1).ToDictionary(p => p.Item1, p => p.k);
	private static T Fed<T>(T? device) where T : class => device ?? throw new InvalidOperationException("The window of the engine has its own input");
	/// <summary>A key of a program with its own window, by the names bindings use.</summary>
	public void FeedKey(string key, bool down) {
		if (!_outside.TryGetValue(Key(key), out var k)) throw new ArgumentException($"No key is called '{key}'");
		Fed(FedKeyboard).Set(k, down);
	}
	public void FeedText(string text) { foreach (char c in text) Fed(FedKeyboard).Type(c); }
	/// <summary>The mouse, in pixels of the window.</summary>
	public void FeedMouse(float x, float y) => Fed(FedMouse).Move(x, y);
	public void FeedMouseButton(string button, bool down) {
		int i = MouseButtonIndex(button);
		if (i is < 0 or > 11) throw new ArgumentException($"No mouse button is called '{button}'");
		Fed(FedMouse).Set((MouseButton)i, down);
	}
	public void FeedWheel(float x, float y) => Fed(FedMouse).Turn(x, y);

	// ---- frame

	private float Read(Binding b, List<CInputGamepad> pads, out bool tapped) {
		tapped = false;
		var devices = Devices;
		if (Blocked || devices == null) return 0;
		IInputDevice? device = b.Kind switch { "key" => devices.Keyboard, "mouse" => devices.Mouse, _ => null };
		if (device != null) {
			int code = b.Kind == "key" ? Key(b.Name) : MouseButtonIndex(b.Name);
			tapped = device.KeyPressed(code);
			return device.KeyPressing(code) || tapped ? 1 : 0;
		}
		float most = 0;
		for (int i = 0; i < pads.Count; i++) {
			if (b.Pad >= 0 && b.Pad != i) continue;
			float v;
			if (Axes.Contains(b.Name)) v = pads[i].Axis(b.Name, Deadzone);
			else {
				var button = Enum.Parse<ButtonName>(b.Name, true);
				if (!Has(pads[i], button)) continue;
				bool tap = pads[i].KeyPressed((int)button);
				tapped |= tap;
				v = pads[i].KeyPressing((int)button) || tap ? 1 : 0;
			}
			if (Math.Abs(v) > Math.Abs(most)) most = v;
		}
		return most;
	}

	internal void NextFrame(double dt) {
		Typed = "";
		while (_typed.TryDequeue(out char c)) Typed += c;
		var pads = Pads();
		foreach (var a in _actions.Values) {
			float plus = 0, minus = 0, down = 0;
			bool again = false;
			a.Beside = false;
			foreach (var b in a.Bindings) {
				float v = Read(b, pads, out bool tapped) * b.Sign;
				if (a.Menu) v = Math.Max(0, v);
				plus = Math.Max(plus, v);
				minus = Math.Min(minus, v);
				down = Math.Max(down, Math.Abs(v));
				a.Beside |= b.Kind != "key" && Math.Abs(v) >= 0.5f;
				again |= tapped;
			}
			a.Value = Math.Clamp(plus + minus, -1, 1);
			// a key let go and pressed again within one frame is a new press
			a.Was = a.Down && !again;
			a.Down = down >= 0.5f;
			if (!a.Menu) continue;
			a.Again = a.Down && !a.Was;
			if (a.Again) a.Held = RepeatAfter;
			else if (a.Down && (a.Held -= dt) <= 0) (a.Again, a.Held) = (true, Math.Max(a.Held + RepeatEvery, 0));
		}
	}
}
