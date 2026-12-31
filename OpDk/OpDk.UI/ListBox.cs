using System.Drawing;

namespace OpDk.UI;

/// <summary>Rows to choose from, with a bar when they don't all fit. Changed: another row, Clicked: the row was chosen.</summary>
public sealed class ListBox : Element {
	internal ListBox() : base("list") { }
	private readonly List<string> _rows = [];
	private int _index = -1;
	private float _top;   // first pixel shown
	private int _over = -1;
	/// <summary>Number of the marked row from 0, -1 for none.</summary>
	public int Index { get => _index; set { _index = Math.Clamp(value, -1, _rows.Count - 1); Show(); } }
	public int Count => _rows.Count;
	public void Add(string row) { _wide = 0; _rows.Add(row); if (_index < 0) _index = 0; }
	public string Row(int index) => _rows[index];
	public void SetRow(int index, string text) { _wide = 0; _rows[index] = text; }
	public void RemoveRow(int index) { _wide = 0; _rows.RemoveAt(index); if (index < _index) _index--; _index = Math.Min(_index, _rows.Count - 1); }
	public void Clear() { _wide = 0; _rows.Clear(); _index = -1; _top = 0; }

	private float RowHeight => Size("row") * 0.85f;
	private float Border => Size("line_width") + 6;
	private float Shown => Math.Max(1, Area.Height - Border * 2);
	private float Most => Math.Max(0, _rows.Count * RowHeight - Shown);
	private void Show() {
		if (Area.Height <= 0) return;   // no layout yet
		if (_index >= 0) _top = Math.Min(Math.Max(_top, (_index + 1) * RowHeight - Shown), _index * RowHeight);
		_top = Math.Clamp(_top, 0, Most);
	}
	private void Mark(int to) {
		to = Math.Clamp(to, 0, _rows.Count - 1);
		if (to == _index) return;
		_index = to;
		Show();
		Change();
	}
	internal override bool Key(string way) {
		if (_rows.Count == 0) return false;
		int page = Math.Max(1, (int)(Shown / RowHeight) - 1);
		switch (way) {
			// at the end the focus goes on to the next element
			case "up" when _index > 0: Mark(_index - 1); return true;
			case "down" when _index < _rows.Count - 1: Mark(_index + 1); return true;
			case "previous" when _index > 0: Mark(_index - page); return true;
			case "next" when _index < _rows.Count - 1: Mark(_index + page); return true;
			case "accept": if (_index >= 0) Click(); return true;
			default: return false;
		}
	}
	private int At(float x, float y) {
		int row = (int)MathF.Floor((y - Area.Y - Border + _top) / RowHeight);
		return row >= 0 && row < _rows.Count && y >= Area.Y + Border && y < Area.Bottom - Border && x >= Area.X && x < Area.Right ? row : -1;
	}
	private bool _bar, _good;
	internal override void Drag(float x, float y, bool first) {
		if (first) _bar = Most > 0 && x > Area.Right - 24;
		if (_bar) { _top = Math.Clamp((y - Area.Y - Border) / Shown, 0, 1) * Most; _good = false; return; }
		if (!first) return;
		_good = At(x, y) >= 0;
		if (_good) Mark(At(x, y));
	}
	// after a press on a row
	internal override void Choose() { if (_good) Click(); }
	internal override bool CanWheel => Most > 0;
	internal override bool Wheel(float lines) {
		if (Most <= 0) return false;
		_top = Math.Clamp(_top - lines * RowHeight, 0, Most);
		return true;
	}
	private bool _laid;
	internal override void Tick(double dt) {
		base.Tick(dt);
		if (!_laid && Area.Height > 0) { Show(); _laid = true; }
		_top = Math.Clamp(_top, 0, Most);
		_over = Hovered ? At(Ui.MouseX, Ui.MouseY) : -1;
	}
	// the widest row, measured again after a change
	private float _wide;
	private GlyphFont? _wideIn;
	private float Widest() {
		if (_wide > 0 && _wideIn == Font) return _wide;
		_wideIn = Font;
		return _wide = Math.Max(1, _rows.Select(r => (float)Font.Measure(r)).DefaultIfEmpty(200).Max());
	}
	internal override SizeF Natural(float width) => new(width > 0 ? width : Widest() + Size("padding") * 2 + 24, Math.Clamp(_rows.Count, 3, 6) * RowHeight + Border * 2);
	internal override void Draw(Look look, RectangleF r) {
		r = Area;   // rows keep their place
		look.Body(this, r);
		float bar = Most > 0 ? 14 : 0;
		Ui.PushClip(new(r.X, r.Y + Border, r.Width, Shown));
		for (int i = Math.Max(0, (int)(_top / RowHeight)); i < _rows.Count && i * RowHeight - _top < Shown; i++) {
			var row = new RectangleF(r.X + Border, r.Y + Border + i * RowHeight - _top, r.Width - Border * 2 - bar, RowHeight);
			if (i == _index) look.Row(this, row, Focused || Hovered ? 0.75f : 0.4f);
			else if (i == _over) look.Row(this, row, 0.18f);
			look.Text(this, _rows[i], Inside(row), "left");
		}
		Ui.PopClip();
		if (bar == 0) return;
		float part = Shown / (Shown + Most), long_ = Math.Max(24, Shown * part);
		Ui.Engine.Painter.Rounded(r.Right - Border - 8, r.Y + Border + (Shown - long_) * (_top / Most), 6, long_, 3, Colour("line"));
	}
}
