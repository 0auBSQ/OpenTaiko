using System.Drawing;
using System.Globalization;

namespace OpDk.UI;

/// <summary>Text to read. With a width it goes on in the next line.</summary>
public sealed class Label : Element {
	internal Label() : base("label") { }
	internal override bool Usable => false;
	/// <summary>left, center or right.</summary>
	public string Side { get => _side; set => _side = value is "left" or "center" or "right" ? value : throw new ArgumentException($"'{value}' is no side"); }
	private string _side = "left";
	private (string text, float width, GlyphFont font) _for;
	private string[] _lines = [];
	private string[] Lines(float width) {
		if (_for != (Text, width, Font)) (_for, _lines) = ((Text, width, Font), width > 0 ? Font.WrapToLines(Text, width + 0.05f) : Text.Split('\n'));
		return _lines;
	}
	internal override SizeF Natural(float width) {
		var lines = Lines(width);
		return new(width > 0 ? width : lines.Max(l => (float)Font.Measure(l)), lines.Length * (float)Font.LineHeight);
	}
	internal override void Draw(Look look, RectangleF r) {
		look.Body(this, r);
		float line = (float)Font.LineHeight, y = r.Y;
		foreach (string l in Lines(Width > 0 || Parent is { Direction: "column" } ? r.Width : 0)) {
			look.Text(this, l, new(r.X, y, r.Width, line), Side);
			y += line;
		}
	}
}

/// <summary>Look at Clicked, or give it an OnClick.</summary>
public sealed class Button : Element {
	internal Button() : base("button") { }
	/// <summary>Left of the text, or in the middle without one.</summary>
	public Texture? Picture { get; set; }
	internal override SizeF Natural(float width) { var n = base.Natural(width); return Picture == null ? n : new(n.Width + n.Height, n.Height); }
	internal override void Draw(Look look, RectangleF r) {
		look.Body(this, r);
		var inside = Inside(r);
		if (Picture is { } p && p.Width > 0 && p.Height > 0) {
			float side = r.Height * 0.7f, scale = Math.Min(side / p.Width, side / p.Height);
			float x = Text == "" ? r.X + r.Width / 2 : inside.X + side / 2;
			Ui.Engine.Painter.Draw(new Sprite(p, x, r.Y + r.Height / 2) { ScaleX = scale, ScaleY = scale, OriginX = 0.5f, OriginY = 0.5f, Tint = new Color4(1, 1, 1, Active ? 1 : 0.4f) });
			inside = new(inside.X + side + 8, inside.Y, inside.Width - side - 8, inside.Height);
		}
		look.Text(this, Text, inside, "center", r.Width / Area.Width);
	}
}

/// <summary>A switch with its text on the left.</summary>
public sealed class Toggle : Element {
	internal Toggle() : base("toggle") { }
	public bool On { get => _on; set => _on = value; }
	private bool _on;
	private float _way = -1;
	internal override void Choose() { _on = !_on; Click(); Change(); }
	internal override SizeF Natural(float width) { var n = base.Natural(width); return new(n.Width + n.Height * 1.2f, n.Height); }
	internal override void Tick(double dt) {
		base.Tick(dt);
		_way = _way < 0 ? _on ? 1 : 0 : _way + Math.Clamp((_on ? 1 : 0) - _way, (float)-dt * 8, (float)dt * 8);
	}
	internal override void Draw(Look look, RectangleF r) {
		look.Body(this, r);
		var inside = Inside(r);
		float h = r.Height * 0.46f, w = h * 1.9f, way = Math.Max(0, _way);
		var track = new RectangleF(inside.Right - w, r.Y + (r.Height - h) / 2, w, h);
		look.Text(this, Text, new(inside.X, inside.Y, inside.Width - w - 8, inside.Height), "left");
		look.Track(this, track, _on ? 1 : 0);
		look.Knob(this, track.X + h / 2 + (w - h) * way, r.Y + r.Height / 2, h * 0.4f);
	}
}

/// <summary>A value between two others, changed with left and right or the mouse.</summary>
public sealed class Slider : Element {
	internal Slider() : base("slider") { }
	public double Minimum { get => _min; set { _min = value; Value = _value; } }
	public double Maximum { get => _max; set { _max = value; Value = _value; } }
	/// <summary>0: any value; the keys then move a twentieth of the way.</summary>
	public double Step { get; set; }
	/// <summary>Written behind the number, such as " %".</summary>
	public string Unit { get; set; } = "";
	private double _min, _max = 1, _value;
	public double Value {
		get => _value;
		set {
			if (Step > 0) value = Math.Round(_min + Math.Round((value - _min) / Step) * Step, 9);
			_value = Math.Min(Math.Max(value, _min), Math.Max(_min, _max));
		}
	}
	private void Move(double to) {
		double was = _value;
		Value = to;
		if (_value != was) Change();
	}
	internal override void Choose() { }
	internal override bool Key(string way) {
		if (way is not ("left" or "right")) return false;
		Move(_value + (way == "left" ? -1 : 1) * (Step > 0 ? Step : (_max - _min) / 20));
		return true;
	}
	private RectangleF Track(RectangleF r) {
		var inside = Inside(r);
		float left = Text == "" ? 0 : inside.Width * 0.42f, right = ValueWidth();
		return new(inside.X + left, r.Y + r.Height * 0.42f, Math.Max(1, inside.Width - left - right), r.Height * 0.16f);
	}
	private string Shown => (Step >= 1 ? Math.Round(_value).ToString(CultureInfo.InvariantCulture) : _value.ToString(Step is > 0 and < 0.1 or 0 ? "0.00" : "0.0", CultureInfo.InvariantCulture)) + Unit;
	private float ValueWidth() => (float)Font.Measure("0000" + Unit) + 8;
	internal override void Drag(float x, float y, bool first) {
		var t = Track(Area);
		Move(_min + Math.Clamp((x - t.X) / t.Width, 0, 1) * (_max - _min));
	}
	internal override SizeF Natural(float width) { var n = base.Natural(width); return new(n.Width + 160 + ValueWidth(), n.Height); }
	internal override void Draw(Look look, RectangleF r) {
		look.Body(this, r);
		var (inside, t) = (Inside(r), Track(r));
		float part = _max > _min ? (float)((_value - _min) / (_max - _min)) : 0;
		look.Text(this, Text, new(inside.X, inside.Y, t.X - inside.X - 12, inside.Height), "left");
		look.Track(this, t, part);
		look.Knob(this, t.X + t.Width * part, r.Y + r.Height / 2, r.Height * 0.2f);
		look.Text(this, Shown, new(t.Right, inside.Y, inside.Right - t.Right, inside.Height), "right");
	}
}

/// <summary>One of several texts, changed with left and right or a click on its arrows.</summary>
public sealed class Choice : Element {
	internal Choice() : base("choice") { }
	private readonly List<string> _options = [];
	private int _index;
	/// <summary>Number of the chosen text, from 0. -1 while there is none.</summary>
	public int Index { get => _options.Count == 0 ? -1 : _index; set => _index = Math.Clamp(value, 0, Math.Max(0, _options.Count - 1)); }
	public int Count => _options.Count;
	/// <summary>The chosen text.</summary>
	public string Chosen => _options.Count == 0 ? "" : _options[_index];
	public void Add(string option) => _options.Add(option);
	public void Clear() { _options.Clear(); _index = 0; }
	private void Turn(int by) {
		if (_options.Count < 2) return;
		_index = (_index + by + _options.Count) % _options.Count;
		Change();
	}
	internal override void Choose() { }
	internal override bool Key(string way) {
		if (way is not ("left" or "right" or "accept")) return false;
		Turn(way == "left" ? -1 : 1);
		return true;
	}
	private RectangleF Right(RectangleF r) { var i = Inside(r); float left = Text == "" ? 0 : i.Width * 0.45f; return new(i.X + left, i.Y, i.Width - left, i.Height); }
	internal override void Drag(float x, float y, bool first) { if (first) Turn(x < Right(Area).X + Right(Area).Width / 2 ? -1 : 1); }
	internal override SizeF Natural(float width) { var n = base.Natural(width); return new(n.Width + (float)_options.Select(o => Font.Measure(o)).DefaultIfEmpty(0).Max() + n.Height, n.Height); }
	internal override void Draw(Look look, RectangleF r) {
		look.Body(this, r);
		var (inside, right) = (Inside(r), Right(r));
		float arrow = r.Height * 0.36f, y = r.Y + r.Height / 2;
		look.Text(this, Text, new(inside.X, inside.Y, right.X - inside.X - 12, inside.Height), "left");
		look.Arrow(this, right.X + arrow / 2, y, arrow, -1, _options.Count > 1);
		look.Arrow(this, right.Right - arrow / 2, y, arrow, 1, _options.Count > 1);
		look.Text(this, Chosen, new(right.X + arrow * 1.5f, right.Y, right.Width - arrow * 3, right.Height), "center");
	}
}

/// <summary>A picture as large as its place allows.</summary>
public sealed class Image : Element {
	internal Image() : base("image") { }
	internal override bool Usable => false;
	public Texture? Picture { get; set; }
	internal override SizeF Natural(float width) => new(Picture?.Width ?? 0, Picture?.Height ?? 0);
	internal override void Draw(Look look, RectangleF r) {
		if (Picture is not { Width: > 0, Height: > 0 } p) return;
		float scale = Math.Min(r.Width / p.Width, r.Height / p.Height);
		Ui.Engine.Painter.Draw(new Sprite(p, r.X + r.Width / 2, r.Y + r.Height / 2) { ScaleX = scale, ScaleY = scale, OriginX = 0.5f, OriginY = 0.5f });
	}
}

/// <summary>A bar that fills up, for loading or health.</summary>
public sealed class Progress : Element {
	internal Progress() : base("progress") { }
	internal override bool Usable => false;
	/// <summary>0 to 1.</summary>
	public double Value { get => _value; set => _value = Math.Clamp(value, 0, 1); }
	private double _value;
	internal override SizeF Natural(float width) => new(240, Size("row") * 0.4f);
	internal override void Draw(Look look, RectangleF r) {
		look.Track(this, r, (float)_value);
		look.Text(this, Text, r, "center");
	}
}
