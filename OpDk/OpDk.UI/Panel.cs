using System.Drawing;

namespace OpDk.UI;

/// <summary>Holds other elements, in a column, a row or where they say. One that is too long for its place scrolls.</summary>
public sealed class Panel : Element {
	internal Panel() : base("panel") { }
	internal readonly List<Element> Items = [];
	/// <summary>"free": every element says its place. "column", "row": one after the other.</summary>
	public string Direction { get => _direction; set => _direction = value is "free" or "column" or "row" ? value : throw new ArgumentException($"'{value}' is no direction"); }
	private string _direction = "free";
	/// <summary>false: no face and no border around the elements.</summary>
	public bool Framed { get; set; } = true;
	/// <summary>The cancel key closes it, when it was opened with <see cref="Open"/>.</summary>
	public bool CancelCloses { get; set; } = true;
	public int Count => Items.Count;
	public Element Item(int index) => Items[index];
	public void Clear() { foreach (var e in Items.ToArray()) e.Remove(); }

	private T Put<T>(T e, string text, float x, float y, float width, float height) where T : Element {
		(e.Ui, e.Parent, e.Text, e.X, e.Y, e.Width, e.Height) = (Ui, this, text, x, y, width, height);
		Items.Add(e);
		return e;
	}
	public Label AddLabel(string text, float x = 0, float y = 0, float width = 0, float height = 0) => Put(new Label(), text, x, y, width, height);
	public Button AddButton(string text, float x = 0, float y = 0, float width = 0, float height = 0) => Put(new Button(), text, x, y, width, height);
	public Toggle AddToggle(string text, bool on = false, float x = 0, float y = 0, float width = 0, float height = 0) { var t = Put(new Toggle(), text, x, y, width, height); t.On = on; return t; }
	public Slider AddSlider(string text, double minimum, double maximum, double value, double step = 0, float x = 0, float y = 0, float width = 0, float height = 0) {
		var s = Put(new Slider(), text, x, y, width, height);
		(s.Step, s.Maximum, s.Minimum, s.Value) = (step, maximum, minimum, value);
		return s;
	}
	public Choice AddChoice(string text, float x = 0, float y = 0, float width = 0, float height = 0) => Put(new Choice(), text, x, y, width, height);
	public TextBox AddTextBox(string text = "", float x = 0, float y = 0, float width = 0, float height = 0) => Put(new TextBox(), text, x, y, width, height);
	public ListBox AddList(float x = 0, float y = 0, float width = 0, float height = 0) => Put(new ListBox(), "", x, y, width, height);
	public Image AddImage(Texture? picture, float x = 0, float y = 0, float width = 0, float height = 0) { var i = Put(new Image(), "", x, y, width, height); i.Picture = picture; return i; }
	public Progress AddProgress(string text = "", float x = 0, float y = 0, float width = 0, float height = 0) => Put(new Progress(), text, x, y, width, height);
	public Panel AddPanel(string direction = "column", float x = 0, float y = 0, float width = 0, float height = 0) { var p = Put(new Panel { Direction = direction }, "", x, y, width, height); return p; }

	// ---- on top of the others

	/// <summary>Shows it on top. Everything below waits until it is closed.</summary>
	public void Open() => Ui.Open(this);
	public void Close() => Ui.Close(this);
	public bool IsOpen => Ui.IsOpen(this);

	// ---- layout

	internal override bool Usable => false;
	private float Edge => Framed ? Size("padding") : 0;
	private float Title => Text != "" ? (float)Font.LineHeight + Size("gap") : 0;
	internal float InnerWidth => Math.Max(0, (Area.Width > 0 ? Area.Width : Width) - Edge * 2);
	internal RectangleF Inner => new(Area.X + Edge, Area.Y + Edge + Title, InnerWidth, Math.Max(0, Area.Height - Edge * 2 - Title));
	private float _scroll, _content;
	private float Most => Math.Max(0, _content - Inner.Height);
	internal bool Scrolls => Most > 0.5f;

	internal override SizeF Natural(float width) {
		float w = 0, h = 0, gap = Size("gap"), inner = Math.Max(0, width - Edge * 2);
		var shown = Items.Where(e => e.Visible).ToList();
		foreach (var e in shown) {
			var n = SizeOf(e, _direction == "column" ? inner : 0);
			if (_direction == "column") (w, h) = (Math.Max(w, n.Width), h + n.Height + gap);
			else if (_direction == "row") (w, h) = (w + n.Width + gap, Math.Max(h, n.Height));
			else (w, h) = (Math.Max(w, e.X + n.Width), Math.Max(h, e.Y + n.Height));
		}
		if (shown.Count > 0 && _direction == "column") h -= gap;
		if (shown.Count > 0 && _direction == "row") w -= gap;
		return new(w + Edge * 2, h + Edge * 2 + Title);
	}
	private static SizeF SizeOf(Element e, float width) {
		if (e.Width > 0 && e.Height > 0) return new(e.Width, e.Height);
		var n = e.Natural(e.Width > 0 ? e.Width : width);
		return new(e.Width > 0 ? e.Width : n.Width, e.Height > 0 ? e.Height : n.Height);
	}
	internal void Layout(RectangleF area) {
		Area = area;
		var inner = Inner;
		float gap = Size("gap"), at = 0;
		var shown = Items.Where(e => e.Visible).ToList();
		var sizes = shown.ConvertAll(e => SizeOf(e, _direction == "column" ? inner.Width : 0));
		// what is left of a row goes to the elements without a width
		float free = 0;
		if (_direction == "row" && shown.Count(e => e.Width <= 0) is > 0 and var open)
			free = Math.Max(0, inner.Width - shown.Sum(e => Math.Max(0, e.Width)) - gap * (shown.Count - 1)) / open;
		_content = _direction == "column" ? sizes.Sum(s => s.Height) + gap * Math.Max(0, shown.Count - 1) : _direction == "row" ? 0 : shown.Zip(sizes).Select(p => p.First.Y + p.Second.Height).DefaultIfEmpty(0).Max();
		_scroll = Math.Clamp(_scroll, 0, Most);
		for (int i = 0; i < shown.Count; i++) {
			var (e, s) = (shown[i], sizes[i]);
			RectangleF r = _direction switch {
				"column" => new(inner.X, inner.Y + at - _scroll, e.Width > 0 ? e.Width : inner.Width, s.Height),
				"row" => new(inner.X + at, inner.Y + (e.Height > 0 ? (inner.Height - s.Height) / 2 : 0), e.Width > 0 ? e.Width : free, e.Height > 0 ? s.Height : inner.Height),
				_ => new(inner.X + e.X, inner.Y + e.Y - _scroll, s.Width, s.Height),
			};
			at += (_direction == "column" ? r.Height : r.Width) + gap;
			if (e is Panel p) p.Layout(r); else e.Area = r;
		}
	}
	internal override bool CanWheel => Scrolls;
	internal void ToTop() => _scroll = 0;
	internal override bool Wheel(float lines) {
		if (!Scrolls) return false;
		_scroll = Math.Clamp(_scroll - lines * Size("row"), 0, Most);
		return true;
	}
	/// <summary>Scrolls so that an element inside can be seen, false when it didn't move.</summary>
	internal bool Reveal(Element e) {
		if (!Scrolls) return false;
		float was = _scroll;
		var inner = Inner;
		if (e.Area.Bottom > inner.Bottom) _scroll += e.Area.Bottom - inner.Bottom;
		if (e.Area.Top < inner.Top) _scroll -= inner.Top - e.Area.Top;
		_scroll = Math.Clamp(_scroll, 0, Most);
		return _scroll != was;
	}

	/// <summary>Everything inside that can be seen, panels too.</summary>
	internal IEnumerable<Element> All() {
		foreach (var e in Items) {
			if (!e.Visible) continue;
			yield return e;
			if (e is Panel p) foreach (var inside in p.All()) yield return inside;
		}
	}
	internal override void Draw(Look look, RectangleF r) {
		r = Area;
		if (Framed) look.Body(this, r);
		if (Text != "") look.Text(this, Text, new(r.X + Edge, r.Y + Edge, InnerWidth, (float)Font.LineHeight), "center");
		var inner = Inner;
		// the light around an element may leave the inside by a little
		float room = Math.Max(4, Math.Min(Edge, 12));
		bool cut = Scrolls;
		if (cut) Ui.PushClip(new(inner.X - room, inner.Y - 4, inner.Width + room * 2, inner.Height + 8));
		foreach (var e in Items) if (e.Visible && (!cut || e.Area.Bottom > inner.Y - 4 && e.Area.Y < inner.Bottom + 4)) e.DrawAll(look);
		if (!cut) return;
		Ui.PopClip();
		float bar = Math.Max(24, inner.Height * inner.Height / _content);
		Ui.Engine.Painter.Rounded(r.Right - 8, inner.Y + (inner.Height - bar) * (_scroll / Most), 5, bar, 2.5f, Colour("line"));
	}
}
