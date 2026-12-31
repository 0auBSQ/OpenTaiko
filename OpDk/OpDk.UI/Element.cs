using System.Drawing;

namespace OpDk.UI;

/// <summary>A piece of a UI. Its place counts from the inside of its panel.</summary>
public abstract class Element : IDisposable {
	internal Element(string kind) => Kind = kind;
	/// <summary>label, button, toggle ...: the name its style values have.</summary>
	public string Kind { get; }
	public Panel? Parent { get; internal set; }
	internal Ui Ui = null!;

	public float X { get; set; }
	public float Y { get; set; }
	/// <summary>0: as wide as its content, or as its panel in a column.</summary>
	public float Width { get; set; }
	/// <summary>0: the height of a row.</summary>
	public float Height { get; set; }
	public string Text { get; set; } = "";
	/// <summary>For the game, not shown.</summary>
	public string Name { get; set; } = "";
	/// <summary>false: shown weaker and can't be used.</summary>
	public bool Enabled { get; set; } = true;
	public bool Visible { get; set; } = true;

	/// <summary>true in the frame in which it was chosen by mouse, key or gamepad.</summary>
	public bool Clicked => Ui != null && _clicked == Ui.Frame;
	/// <summary>true in the frame in which the player changed its value.</summary>
	public bool Changed => Ui != null && _changed == Ui.Frame;
	private int _clicked, _changed;   // number of the frame
	public Action? OnClick { get; set; }
	public Action? OnChange { get; set; }
	/// <summary>The keys go to this element.</summary>
	public bool Focused => Ui.Focus == this;
	/// <summary>The mouse is on it.</summary>
	public bool Hovered => Ui.Hover == this;
	/// <summary>Sends the keys to this element. In a window only while it is open.</summary>
	public void Focus() { if (CanFocus) Ui.SetFocus(this, false); }
	/// <summary>Takes it out of its panel for good.</summary>
	public void Remove() {
		if (Parent == null) { Ui.Drop(this); return; }
		Ui.Gone(this);
		Parent.Items.Remove(this);
		Parent = null;
	}
	public void Dispose() { Remove(); GC.SuppressFinalize(this); }

	// ---- style

	private Style? _own;
	/// <summary>A style value of this element alone, such as "fill", "#AA3344".</summary>
	public void SetStyle(string name, string value) => (_own ??= new()).Set(name, value);
	private object Value(string name) => _own?.Own(name) ?? Ui.Style.Find(Kind, name);
	/// <summary>A colour of its style.</summary>
	public Color4 Colour(string name) => (Color4)Value(name);
	/// <summary>A number of its style.</summary>
	public float Size(string name) => (float)(double)Value(name);
	/// <summary>A text of its style.</summary>
	public string Word(string name) => (string)Value(name);
	public GlyphFont Font => Ui.FontOf(Word("font"), (int)Size("font_size"), Word("font_style"));

	// ---- for the kinds

	/// <summary>It and all panels around it are enabled.</summary>
	public bool Active => Enabled && (Parent == null || Parent.Active);
	internal virtual bool Usable => true;
	internal bool CanFocus => Usable && Shown && Active;
	private bool Shown => Visible && (Parent == null || Parent.Shown);
	/// <summary>0 to 1: how far it is lit up by mouse or keys.</summary>
	public float Glow { get; private set; }
	private float _scale = 1;
	/// <summary>Its place on the screen, set when it is laid out.</summary>
	internal RectangleF Area;
	/// <summary>width: what it gets, 0 when that depends on it.</summary>
	internal virtual SizeF Natural(float width) => new((float)Font.Measure(Text) + Size("padding") * 2, Size("row"));

	/// <summary>A menu key, true when it was used here.</summary>
	internal virtual bool Key(string way) => false;
	/// <summary>The mouse button went down on it, or moved while it is down.</summary>
	internal virtual void Drag(float x, float y, bool first) { }
	internal virtual bool CanWheel => false;
	internal virtual bool Wheel(float lines) => false;
	/// <summary>It was chosen.</summary>
	internal virtual void Choose() => Click();
	internal void Click() {
		_clicked = Ui.Frame;
		Ui.Play(this, "sound_click");
		OnClick?.Invoke();
	}
	internal void Change() {
		_changed = Ui.Frame;
		Ui.Play(this, "sound_change");
		OnChange?.Invoke();
	}
	internal virtual void Tick(double dt) {
		bool lit = Active && Usable && Ui.Lit == this;
		float way = dt <= 0 ? 0 : Size("time") <= 0 ? 1 : (float)Math.Min(1, dt / Size("time"));
		Glow += Math.Clamp((lit ? 1 : 0) - Glow, -way, way);
		float to = !Usable ? 1 : Ui.Pressed == this ? Size("press") : lit ? Size("hover") : 1;
		// at most 8 pixels, a wide one would jump out of its place
		float most = Math.Max(Area.Width, Area.Height);
		if (most > 0) to = Math.Clamp(to, 1 - 8 / most, 1 + 8 / most);
		_scale += (to - _scale) * Math.Min(1, way * 1.5f);
	}
	internal void DrawAll(Look look) {
		var r = Area;
		float w = r.Width * _scale, h = r.Height * _scale;
		Draw(look, new(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h));
	}
	internal abstract void Draw(Look look, RectangleF r);
	internal RectangleF Inside(RectangleF r) { float p = Size("padding"); return new(r.X + p, r.Y, r.Width - p * 2, r.Height); }
}
