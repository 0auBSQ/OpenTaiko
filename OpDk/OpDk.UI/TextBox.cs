using System.Drawing;

namespace OpDk.UI;

/// <summary>One line the player writes. A click or accept starts, Enter ends and counts as Clicked, Esc ends too. So do accept and cancel of a gamepad.</summary>
public sealed class TextBox : Element {
	internal TextBox() : base("textbox") { }
	/// <summary>Shown while it is empty.</summary>
	public string Hint { get; set; } = "";
	/// <summary>Most letters.</summary>
	public int MaxLength { get; set; } = 64;
	/// <summary>Shows dots.</summary>
	public bool Secret { get; set; }
	/// <summary>The keyboard writes into it.</summary>
	public bool Writing => Ui.Writer == this;
	private int _at;
	private double _blink;

	internal override void Choose() {
		_at = Text.Length;
		Ui.Write(this);
		Ui.Play(this, "sound_click");
	}
	internal override void Drag(float x, float y, bool first) {
		if (!first) return;
		Ui.Write(this);
		string shown = Shown;
		x -= Inside(Area).X - _shift;
		_at = 0;
		while (_at < shown.Length && Font.Measure(shown[..Next(shown, _at)]) - Font.Measure(shown[_at..Next(shown, _at)]) / 2 < x) _at = Next(shown, _at);
		_at = Whole(Text, _at);
	}
	private string Shown => Secret ? new string('•', Text.Length) : Text;
	// a letter outside the usual range takes two places
	private static int Next(string s, int at) => Math.Min(s.Length, at + (at + 1 < s.Length && char.IsSurrogatePair(s, at) ? 2 : 1));
	private static int Before(string s, int at) => Math.Max(0, at - (at > 1 && char.IsSurrogatePair(s, at - 2) ? 2 : 1));

	// never between the two places of one letter
	private static int Whole(string s, int at) => at > 0 && at < s.Length && char.IsSurrogatePair(s, at - 1) ? at - 1 : at;

	internal void Type(Input input, Func<string, bool> key) {
		_at = Whole(Text, Math.Clamp(_at, 0, Text.Length));
		string was = Text;
		string typed = input.Typed;
		bool ctrl = input.KeyboardPressing("LeftControl") || input.KeyboardPressing("RightControl");
		// AltGr counts as Ctrl and Alt on some systems and does write
		if (ctrl && !input.KeyboardPressing("RightAlt")) typed = "";
		if (ctrl && input.KeyboardPressed("V")) typed += input.Clipboard;
		if (ctrl && input.KeyboardPressed("C") && !Secret) input.Clipboard = Text;
		typed = new string(typed.Where(c => !char.IsControl(c)).ToArray());
		int room = Math.Max(0, MaxLength - Text.Length);
		if (typed.Length > room) typed = typed[..(room > 0 && char.IsHighSurrogate(typed[room - 1]) ? room - 1 : room)];
		if (typed != "") { Text = Text.Insert(_at, typed); _at += typed.Length; _blink = 0; }
		if (key("Backspace") && _at > 0) { int to = Before(Text, _at); Text = Text.Remove(to, _at - to); _at = to; _blink = 0; }
		if (key("Delete") && _at < Text.Length) Text = Text.Remove(_at, Next(Text, _at) - _at);
		if (key("LeftArrow") || input.MenuWithoutKeys("left")) { _at = Before(Text, _at); _blink = 0; }
		if (key("RightArrow") || input.MenuWithoutKeys("right")) { _at = Next(Text, _at); _blink = 0; }
		if (key("Home")) _at = 0;
		if (key("End")) _at = Text.Length;
		if (Text != was) Change();
		bool enter = input.KeyboardPressed("Return") || input.KeyboardPressed("NumberPadEnter") || input.MenuWithoutKeys("accept");
		if (!enter && !input.KeyboardPressed("Escape") && !input.MenuWithoutKeys("cancel")) return;
		Ui.Write(null);
		if (enter) Click();
	}
	internal override void Tick(double dt) { base.Tick(dt); _blink += dt; }
	internal override SizeF Natural(float width) => new(Math.Max(260, base.Natural(width).Width), Size("row"));
	private float _shift;
	internal override void Draw(Look look, RectangleF r) {
		look.Body(this, r);
		var inside = Inside(r);
		string shown = Shown;
		if (shown == "" && !Writing) {
			look.Text(this, Hint, inside, "left", 1, Colour("text_off"));
			return;
		}
		float at = (float)Font.Measure(shown[..Math.Min(_at, shown.Length)]), all = (float)Font.Measure(shown);
		if (!Writing) _shift = 0;
		else _shift = Math.Clamp(_shift, Math.Max(0, at - Math.Max(2, inside.Width) + 2), Math.Max(0, at));
		Ui.PushClip(new(inside.X - 2, r.Y, inside.Width + 4, r.Height));
		look.Text(this, shown, new(inside.X - _shift, inside.Y, all + 8, inside.Height), "left");
		if (Writing && _blink % 1 < 0.6) Ui.Engine.Painter.Rectangle(inside.X - _shift + at, r.Y + r.Height * 0.22f, 2, r.Height * 0.56f, Colour("text"));
		Ui.PopClip();
	}
}
