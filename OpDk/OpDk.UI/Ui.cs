using System.Drawing;

namespace OpDk.UI;

/// <summary>Makes UIs that end with their owner.</summary>
public sealed class Uis(Engine engine, ICollection<Ui> all) {
	public Ui Create() {
		var ui = new Ui(engine);
		all.Add(ui);
		return ui;
	}
}

/// <summary>Menus and other elements on the screen, for mouse, keys and gamepad. Call Update and Draw once per frame.</summary>
public sealed class Ui : IDisposable {
	public Engine Engine { get; }
	public Style Style { get; } = new();
	/// <summary>Draws the elements.</summary>
	public Look Look { get; }
	/// <summary>The whole screen, without a face. Elements are made in it or in panels inside.</summary>
	public Panel Root { get; }
	private readonly Assets _assets;

	public Ui(Engine engine, Look? look = null) {
		Engine = engine;
		_assets = new Assets(engine.AssetFolder);
		Look = look ?? new Look();
		Look.Ui = this;
		Root = new Panel { Ui = this, Framed = false };
	}

	/// <summary>A panel in the middle of the screen, shown with its Open. Height 0: as high as its content.</summary>
	public Panel Window(string title, float width, float height = 0) {
		var p = new Panel { Ui = this, Text = title, Width = width, Height = height, Direction = "column" };
		_windows.Add(p);
		return p;
	}
	/// <summary>Style values as JSON, see Style.</summary>
	public void LoadStyle(string json) => Style.Load(json);
	/// <summary>"accent", "#FF8800" for all elements, "button.radius", "30" for buttons.</summary>
	public void SetStyle(string name, string value) => Style.Set(name, value);
	public string GetStyle(string name) => Style.Get(name);

	// ---- state

	internal Element? Focus, Hover, Pressed;
	internal TextBox? Writer;
	private bool _mouse;   // the mouse was used last, not the keys
	private bool _known;   // the place of the mouse was seen before
	internal float MouseX, MouseY;
	private readonly List<Panel> _open = [], _windows = [];
	private readonly Dictionary<Panel, Element?> _before = new();
	internal Element? Lit => Pressed ?? (_mouse ? Hover : Focus);
	private Panel Top => _open.Count > 0 ? _open[^1] : Root;
	private static Element Outer(Element e) { while (e.Parent != null) e = e.Parent; return e; }
	private bool Usable(Element? e) => e is { CanFocus: true } && Outer(e) == Top;
	internal int Frame = 1;
	private bool _over;    // the mouse is on something it can't click through
	private bool _turns;   // it was on something that scrolls in the last frame

	/// <summary>The player writes a text: the keys of the game should wait.</summary>
	public bool Writing => Writer != null;
	/// <summary>A window is open, or the mouse is on a panel with a face or on an element to use: a click is not meant for the game.</summary>
	public bool Busy => _open.Count > 0 || _over || Pressed != null || Writer != null;
	/// <summary>true in the frame in which the cancel key was pressed and closed nothing.</summary>
	public bool Cancelled { get; private set; }
	/// <summary>The element the keys go to.</summary>
	public Element? Focused => Focus;
	/// <summary>false: the UI is only shown.</summary>
	public bool Enabled { get; set; } = true;

	internal void Open(Panel p) {
		if (_open.Contains(p)) return;
		if (p.Parent != null) throw new InvalidOperationException("Only a panel of Window can be opened");
		_before[p] = Focus;
		_open.Add(p);
		Write(null);
		(Focus, Hover, Pressed) = (null, null, null);
		p.ToTop();
		Lay();
		SetFocus(p.All().FirstOrDefault(e => e.CanFocus), false);
	}
	internal void Close(Panel p) {
		int at = _open.IndexOf(p);
		if (at < 0) return;
		_open.RemoveAt(at);
		_before.Remove(p, out var was);
		// the window above goes back to where this one would have
		if (at < _open.Count) { _before[_open[at]] = was; return; }
		Write(null);
		(Hover, Pressed) = (null, null);
		Focus = Usable(was) ? was : null;
	}
	internal bool IsOpen(Panel p) => _open.Contains(p);
	// a window for good
	internal void Drop(Element e) {
		if (e is not Panel p || !_windows.Remove(p)) return;
		Close(p);
		Gone(p);
	}
	internal void Gone(Element e) {
		bool Within(Element? one) { for (; one != null; one = one.Parent) if (one == e) return true; return false; }
		if (Within(Focus)) Focus = null;
		if (Within(Hover)) Hover = null;
		if (Within(Pressed)) Pressed = null;
		if (Within(Writer)) Writer = null;
	}
	internal void Write(TextBox? box) { Writer = box; if (box != null) SetFocus(box, false); }
	internal void SetFocus(Element? e, bool sound, bool reveal = true) {
		if (Focus == e) return;
		if (e != null && Outer(e) != Top) {
			// below a window: its turn comes when that is closed
			int at = Outer(e) == Root ? 0 : Outer(e) is Panel p && _open.Contains(p) ? _open.IndexOf(p) + 1 : -1;
			if (at >= 0) _before[_open[at]] = e;
			return;
		}
		Focus = e;
		if (e == null) return;
		if (sound) Play(e, "sound_move");
		if (reveal) _reveal = e;
	}
	private Element? _reveal;
	private void Reveal() {
		if (_reveal is not { } e) return;
		_reveal = null;
		// from the inside, each one moves what is in it
		for (var p = e.Parent; p != null; p = p.Parent) if (p.Reveal(e)) Lay();
	}

	// ---- frame

	private void Lay() {
		float w = GameWindowSize.Width, h = GameWindowSize.Height;
		Root.Layout(new(0, 0, w, h));
		foreach (var p in _open) {
			float pw = Math.Min(p.Width > 0 ? p.Width : p.Natural(0).Width, w - 16), ph = Math.Min(p.Height > 0 ? p.Height : p.Natural(pw).Height, h - 16);
			p.Layout(new((w - pw) / 2, (h - ph) / 2, pw, ph));
		}
	}

	/// <summary>Input and movement. Clicked and Changed of the elements are those of this frame.</summary>
	public void Update() {
		double dt = Engine.RealDelta;
		Frame++;
		Cancelled = false;
		Lay();
		if (!Usable(Focus)) Focus = null;
		if (!Usable(Writer)) Writer = null;
		if (Enabled) {
			Mouse(Engine.Input);
			// what isn't a key of the keyboard can leave a text
			if (Writer != null && Array.Exists(Leaving, Engine.Input.MenuWithoutKeys)) Write(null);
			if (Writer is { } box) { _mouse = false; box.Type(Engine.Input, key => Held(key, dt)); }
			else Keys(Engine.Input);
			// what was changed is in its place before it is drawn
			Lay();
		} else (Hover, Pressed, _over) = (null, null, false);
		Reveal();
		foreach (var p in _open.Append(Root).ToArray()) foreach (var e in p.All().ToArray()) e.Tick(dt);
	}
	private static readonly string[] Leaving = ["up", "down", "next", "previous"];

	private void Mouse(Input input) {
		var (x, y) = input.GetMouseXY();
		if (_known && Math.Abs(x - MouseX) + Math.Abs(y - MouseY) > 0.5) _mouse = true;
		_known = true;
		(MouseX, MouseY) = ((float)x, (float)y);
		bool pressed = input.MousePressed("left");
		if (pressed) _mouse = true;
		Element? on = null, under = null;
		_over = false;
		foreach (var e in Top.All()) {
			if (!e.Area.Contains(MouseX, MouseY) || !Seen(e)) continue;
			under = e;
			if (!e.Usable && e is not Panel { Framed: true }) continue;
			// a face or an element that is off covers what is below
			_over = true;
			on = e.CanFocus ? e : null;
		}
		Hover = on;
		if (pressed) {
			if (Writer != null && Writer != on) Write(null);
			Pressed = on;
			// no scrolling between press and release
			SetFocus(on ?? Focus, false, false);
			on?.Drag(MouseX, MouseY, true);
		} else if (Pressed != null && input.MousePressing("left")) Pressed.Drag(MouseX, MouseY, false);
		// it can go down and up within one frame
		if (Pressed is { } held && !input.MousePressing("left")) {
			Pressed = null;
			if (held.Area.Contains(MouseX, MouseY) && held.CanFocus && held is not TextBox) held.Choose();
		}
		var place = under ?? (Top.Area.Contains(MouseX, MouseY) ? Top : null);
		bool turns = false;
		for (var e = place; e != null; e = e.Parent) turns |= e.CanWheel;
		if (turns) {
			// what was turned elsewhere waits until it is read, it isn't meant for this
			float lines = (float)input.GetScrollDelta().Item2;
			if (_turns && lines != 0) for (var e = place; e != null && !e.Wheel(lines); e = e.Parent) { }
		}
		_turns = turns;
	}
	// not scrolled out of a panel
	private bool Seen(Element e) {
		for (var p = e.Parent; p != null; p = p.Parent) if (p.Scrolls && !p.Inner.Contains(MouseX, MouseY)) return false;
		return true;
	}

	private static readonly string[] Ways = ["up", "down", "left", "right", "next", "previous"];
	private void Keys(Input input) {
		foreach (string key in Ways) {
			if (!input.Menu(key)) continue;
			string way = key == "next" && (input.KeyboardPressing("LeftShift") || input.KeyboardPressing("RightShift")) ? "previous" : key;
			// the first press shows where the keys are
			bool hidden = _mouse || Focus == null;
			_mouse = false;
			if (hidden) { SetFocus(Focus ?? Hover ?? Top.All().FirstOrDefault(e => e.CanFocus), true); continue; }
			if (!Focus!.Key(way)) SetFocus(Neighbour(Focus, way) ?? Focus, true);
		}
		if (input.Menu("accept") && Focus is { } f) {
			_mouse = false;
			if (!f.Key("accept")) f.Choose();
		} else if (input.Menu("cancel")) {
			if (_open.Count > 0) {
				var top = _open[^1];
				if (!top.CancelCloses) { Cancelled = true; return; }
				Play(top, "sound_back");
				top.Close();
			} else Cancelled = true;
		}
	}
	// the next element in a direction; at the end the first one from the other side
	private Element? Neighbour(Element from, string way) {
		var all = Top.All().Where(e => e.CanFocus).ToList();
		if (way is "next" or "previous") {
			int at = all.IndexOf(from);
			return all.Count == 0 ? null : all[(at + (way == "next" ? 1 : all.Count - 1)) % all.Count];
		}
		Element? best = null, far = null;
		float least = float.MaxValue, most = float.MinValue;
		var a = from.Area;
		foreach (var e in all) {
			if (e == from) continue;
			var b = e.Area;
			// ahead: way between the middles. aside: gap between the sides
			bool flat = way is "left" or "right";
			float ahead = flat ? b.X + b.Width / 2 - a.X - a.Width / 2 : b.Y + b.Height / 2 - a.Y - a.Height / 2;
			if (way is "left" or "up") ahead = -ahead;
			float aside = flat ? Math.Max(0, Math.Max(b.Top - a.Bottom, a.Top - b.Bottom)) : Math.Max(0, Math.Max(b.Left - a.Right, a.Left - b.Right));
			bool line = flat ? b.Top < a.Bottom && a.Top < b.Bottom : b.Left < a.Right && a.Left < b.Right;
			// left and right stay in their row
			if (ahead > 1 && (line || !flat)) {
				float cost = ahead + aside * 3 + Math.Abs(flat ? b.Y - a.Y : b.X - a.X) * 0.01f;
				if (cost < least) (best, least) = (e, cost);
			} else if (ahead < -1 && line && -ahead > most) (far, most) = (e, -ahead);
		}
		return best ?? far;
	}
	// a key of a text, again while it is held
	private string _heldKey = "";
	private double _heldLeft;
	private bool Held(string key, double dt) {
		if (Engine.Input.KeyboardPressed(key)) { (_heldKey, _heldLeft) = (key, Engine.Input.RepeatAfter); return true; }
		if (_heldKey != key) return false;
		if (!Engine.Input.KeyboardPressing(key)) { _heldKey = ""; return false; }
		if ((_heldLeft -= dt) > 0) return false;
		_heldLeft += 0.035;
		return true;
	}

	public void Draw() {
		Root.DrawAll(Look);
		foreach (var p in _open) {
			var dim = p.Colour("dim");
			if (dim.Alpha > 0) Engine.Painter.Rectangle(0, 0, GameWindowSize.Width, GameWindowSize.Height, dim);
			p.DrawAll(Look);
		}
	}

	// a clip inside another one shows what both show
	private readonly Stack<RectangleF> _clips = new();
	internal void PushClip(RectangleF r) {
		if (_clips.TryPeek(out var around)) r = RectangleF.Intersect(r, around);
		_clips.Push(r);
		Engine.Painter.Clip(r.X, r.Y, r.Width, r.Height);
	}
	internal void PopClip() {
		_clips.Pop();
		if (_clips.TryPeek(out var r)) Engine.Painter.Clip(r.X, r.Y, r.Width, r.Height);
		else Engine.Painter.ClearClip();
	}

	// ---- fonts and sounds of the style

	private readonly Dictionary<(string, int, string), GlyphFont> _fonts = new();
	internal GlyphFont FontOf(string file, int size, string style) {
		if (!_fonts.TryGetValue((file, size, style), out var f)) _fonts[(file, size, style)] = f = _assets.GlyphFont(file, Math.Clamp(size, 4, 400), style.Split(' ', StringSplitOptions.RemoveEmptyEntries));
		return f;
	}
	private readonly Dictionary<string, Sound> _sounds = new();
	internal void Play(Element e, string name) {
		string file = e.Word(name);
		if (file == "") return;
		if (!_sounds.TryGetValue(file, out var s)) _sounds[file] = s = _assets.Sound(file);
		s.SetVolumePercent(e.Size("sound_volume"));
		s.Play();
	}

	public void Dispose() => _assets.Dispose();
}
