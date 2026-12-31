using SkiaSharp;
using static OpDk.CSkiaSharpTextRenderer;
using Color = System.Drawing.Color;

namespace OpDk;

internal interface ITextRenderer : IDisposable {
	// perCharacter: the text is one cell of vertical text, shaped without kerning or proportional widths
	SKBitmap DrawText(string drawstr, CFontRenderer.DrawMode drawmode, Color fontColor, Color edgeColor, Color? secondEdgeColor, Color gradationTopColor, Color gradationBottomColor, int edge_Ratio, bool keepCenter, bool perCharacter = false);

	// one glyph, white, on a tight bitmap: the ink (or its edge stroke alone) with `margin` px of room on the
	// left, right and bottom and the ascender line at y = 0 — the geometry DrawText gives a single character
	// once its 25 px paddings shrink to `margin`. Straight (unpremultiplied) RGBA, ready to upload as is.
	// strokeWidth > 0 sets the edge stroke's width in px instead of the ratio's.
	SKBitmap DrawGlyph(string glyph, bool edgeOnly, int edge_Ratio, int margin, float strokeWidth = 0);

	string Purify(string input);

	List<SStringToken> Tokenize(string input, Color fontColor, Color edgeColor, Color? secondEdgeColor, Color gradationTopColor, Color gradationBottomColor);

	float MeasureText(string s);

	// the kerning between two neighbouring characters, as DrawText applies it
	float PairKerning(string first, string second);

	float GetLineHeight();

	// the fallback fonts that draw the characters the font lacks
	CFontRenderer.FallbackList Fallbacks { get; set; }
}
