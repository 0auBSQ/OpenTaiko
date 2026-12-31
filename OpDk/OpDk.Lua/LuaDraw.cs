namespace OpDk;

/// <summary>DRAW: shapes and pictures in one call. Colours: red, green, blue and cover from 0 to 255.</summary>
public sealed class LuaDraw(Painter painter) {
	private static Color4 Of(double r, double g, double b, double a) => new((float)r / 255, (float)g / 255, (float)b / 255, (float)a / 255);

	public void Rect(double x, double y, double w, double h, double r, double g, double b, double a = 255) => painter.Rectangle((float)x, (float)y, (float)w, (float)h, Of(r, g, b, a));
	/// <summary>Round corners, and a soft border: 1 for a clean edge, more for a shadow.</summary>
	public void Round(double x, double y, double w, double h, double radius, double r, double g, double b, double a = 255, double soft = 1) => painter.Rounded((float)x, (float)y, (float)w, (float)h, (float)radius, Of(r, g, b, a), null, (float)soft);
	public void Frame(double x, double y, double w, double h, double thickness, double r, double g, double b, double a = 255) => painter.Frame((float)x, (float)y, (float)w, (float)h, (float)thickness, Of(r, g, b, a));
	public void Line(double x0, double y0, double x1, double y1, double thickness, double r, double g, double b, double a = 255) => painter.Line((float)x0, (float)y0, (float)x1, (float)y1, (float)thickness, Of(r, g, b, a));
	public void Circle(double x, double y, double radius, double r, double g, double b, double a = 255) => painter.Circle((float)x, (float)y, (float)radius, Of(r, g, b, a));
	public void Ring(double x, double y, double radius, double thickness, double r, double g, double b, double a = 255) => painter.Ring((float)x, (float)y, (float)radius, (float)thickness, Of(r, g, b, a));
	/// <summary>A picture turned by angle (degrees) around its centre, which lies on x, y.</summary>
	public void Picture(Texture picture, double x, double y, double scale = 1, double angle = 0, double a = 255) => painter.Draw(new Sprite(picture, (float)x, (float)y) {
		OriginX = 0.5f, OriginY = 0.5f, ScaleX = (float)scale, ScaleY = (float)scale, Angle = (float)angle, Tint = new Color4(1, 1, 1, (float)a / 255),
	});
	/// <summary>Moves, zooms and turns what DRAW draws from now on: x, y come to the middle of the screen.</summary>
	public void View(double x, double y, double zoom = 1, double angle = 0) => painter.View((float)x, (float)y, (float)zoom, (float)angle);
	public void ClearView() => painter.ClearView();
}
