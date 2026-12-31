using System.Drawing;

namespace OpDk.UI;

/// <summary>Draws the pieces of the elements. A game in C# can change it by deriving from it.</summary>
public class Look {
	public Ui Ui { get; internal set; } = null!;
	protected Painter Painter => Ui.Engine.Painter;

	/// <summary>Shadow, border and face of an element.</summary>
	public virtual void Body(Element e, RectangleF r) {
		Color4 fill = e.Colour("fill"), low = e.Colour("fill_low");
		if (!e.Active) (fill, low) = (e.Colour("fill_off"), e.Colour("fill_off"));
		if (fill.Alpha <= 0 && low.Alpha <= 0) return;
		float radius = e.Size("radius"), line = e.Size("line_width"), shadow = e.Size("shadow_size"), focus = e.Size("focus_width") * e.Glow;
		if (shadow > 0 && e.Colour("shadow").Alpha > 0) Painter.Rounded(r.X, r.Y + e.Size("shadow_drop"), r.Width, r.Height, radius, e.Colour("shadow"), null, shadow);
		if (focus > 0.05f) Painter.Rounded(r.X - focus, r.Y - focus, r.Width + focus * 2, r.Height + focus * 2, radius + focus, ColorMath.Fade(e.Colour("focus"), e.Glow));
		if (line > 0) Painter.Rounded(r.X, r.Y, r.Width, r.Height, radius, e.Colour("line"));
		Painter.Rounded(r.X + line, r.Y + line, r.Width - line * 2, r.Height - line * 2, radius - line, fill, low);
	}
	/// <summary>The groove of a slider, a bar or a switch, filled up to part (0 to 1).</summary>
	public virtual void Track(Element e, RectangleF r, float part) {
		Painter.Rounded(r.X, r.Y, r.Width, r.Height, r.Height / 2, e.Colour("track"));
		if (part <= 0) return;
		var full = e.Active ? e.Colour("accent") : e.Colour("text_off");
		Painter.Rounded(r.X, r.Y, Math.Max(r.Height, r.Width * Math.Min(1, part)), r.Height, r.Height / 2, full);
	}
	/// <summary>The handle of a slider or a switch.</summary>
	public virtual void Knob(Element e, float x, float y, float radius) => Painter.Rounded(x - radius, y - radius, radius * 2, radius * 2, radius, e.Active ? e.Colour("knob") : e.Colour("text_off"));
	/// <summary>The row of a list that is chosen (1) or under the mouse (less).</summary>
	public virtual void Row(Element e, RectangleF r, float strength) => Painter.Rounded(r.X, r.Y, r.Width, r.Height, Math.Min(e.Size("radius"), r.Height / 2), ColorMath.Fade(e.Colour("accent"), strength));
	/// <summary>One line of text in the middle of the height of r. side: left, center or right.</summary>
	public virtual void Text(Element e, string text, RectangleF r, string side, float scale = 1, Color4? colour = null) {
		if (text == "" || r.Width <= 0) return;
		float x = side == "left" ? r.X : side == "right" ? r.Right : r.X + r.Width / 2;
		var c = colour ?? (e.Active ? e.Colour("text") : e.Colour("text_off"));
		Painter.Text(e.Font, text, x, r.Y + r.Height / 2, new Rgba(c), Letters(e.Colour("text_outline")), side, scale, r.Width, 0, c.Alpha);
	}
	/// <summary>An arrow to the left (-1) or right (1).</summary>
	public virtual void Arrow(Element e, float x, float y, float size, int way, bool on) {
		var c = on && e.Active ? e.Colour("accent") : e.Colour("text_off");
		float w = size * 0.4f * way, h = size * 0.5f;
		Painter.Polygon([new(x - w, y - h), new(x + w, y), new(x - w, y + h)], c);
	}
	public static Rgba Letters(Color4 c) { uint n = ColorMath.ToNumber(c); return new((byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n); }
}
