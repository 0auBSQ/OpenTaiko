using System.Numerics;
using Silk.NET.Input;

namespace OpDk;

// keyboard and mouse of a program that has its own window, or none

internal sealed class FedKeyboard : IKeyboard {
	private readonly HashSet<Key> _down = [];
	internal void Set(Key key, bool down) {
		if (down ? !_down.Add(key) : !_down.Remove(key)) return;
		if (down) KeyDown?.Invoke(this, key, 0);
		else KeyUp?.Invoke(this, key, 0);
	}
	internal void Type(char c) => KeyChar?.Invoke(this, c);

	public event Action<IKeyboard, Key, int>? KeyDown;
	public event Action<IKeyboard, Key, int>? KeyUp;
	public event Action<IKeyboard, char>? KeyChar;
	public string Name => "Keyboard";
	public int Index => 0;
	public bool IsConnected => true;
	public IReadOnlyList<Key> SupportedKeys { get; } = Enum.GetValues<Key>();
	public string ClipboardText { get; set; } = "";
	public bool IsKeyPressed(Key key) => _down.Contains(key);
	public bool IsScancodePressed(int scancode) => false;
	public void BeginInput() { }
	public void EndInput() { }
}

internal sealed class FedMouse : IMouse {
	private readonly HashSet<MouseButton> _down = [];
	internal void Move(float x, float y) {
		Position = new(x, y);
		MouseMove?.Invoke(this, Position);
	}
	internal void Set(MouseButton button, bool down) {
		if (down ? !_down.Add(button) : !_down.Remove(button)) return;
		if (down) MouseDown?.Invoke(this, button);
		else MouseUp?.Invoke(this, button);
	}
	internal void Turn(float x, float y) => Scroll?.Invoke(this, new ScrollWheel(x, y));

	public event Action<IMouse, MouseButton>? MouseDown;
	public event Action<IMouse, MouseButton>? MouseUp;
	public event Action<IMouse, Vector2>? MouseMove;
	public event Action<IMouse, ScrollWheel>? Scroll;
#pragma warning disable CS0067
	public event Action<IMouse, MouseButton, Vector2>? Click;
	public event Action<IMouse, MouseButton, Vector2>? DoubleClick;
#pragma warning restore CS0067
	public string Name => "Mouse";
	public int Index => 0;
	public bool IsConnected => true;
	public IReadOnlyList<MouseButton> SupportedButtons { get; } = Enum.GetValues<MouseButton>();
	public IReadOnlyList<ScrollWheel> ScrollWheels { get; } = [];
	public Vector2 Position { get; set; }
	public ICursor Cursor => null!;
	public int DoubleClickTime { get; set; }
	public int DoubleClickRange { get; set; }
	public bool IsButtonPressed(MouseButton button) => _down.Contains(button);
}
