using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using SkiaSharp;
using static OpDk.CSkiaSharpTextRenderer;
using Color = System.Drawing.Color;

namespace OpDk;

public class CFontRenderer : IDisposable {
	#region[static系]
	public static void SetTextCorrectionX_Chara_List_Vertical(string[] list) {
		if (list != null)
			CorrectionX_Chara_List_Vertical = list.Where(c => c != null).ToArray();
	}
	public static void SetTextCorrectionX_Chara_List_Value_Vertical(int[] list) {
		if (list != null)
			CorrectionX_Chara_List_Value_Vertical = list;
	}
	public static void SetTextCorrectionY_Chara_List_Vertical(string[] list) {
		if (list != null)
			CorrectionY_Chara_List_Vertical = list.Where(c => c != null).ToArray();
	}
	public static void SetTextCorrectionY_Chara_List_Value_Vertical(int[] list) {
		if (list != null)
			CorrectionY_Chara_List_Value_Vertical = list;
	}
	public static void SetRotate_Chara_List_Vertical(string[] list) {
		if (list != null)
			Rotate_Chara_List_Vertical = list.Where(c => c != null).ToArray();
	}

	private static string[] CorrectionX_Chara_List_Vertical = new string[0];
	private static int[] CorrectionX_Chara_List_Value_Vertical = new int[0];
	private static string[] CorrectionY_Chara_List_Vertical = new string[0];
	private static int[] CorrectionY_Chara_List_Value_Vertical = new int[0];
	private static string[] Rotate_Chara_List_Vertical = new string[0];
	#endregion



	[Flags]
	public enum DrawMode {
		Normal = 0,
		Edge = 1,
		Gradation = 2,
		NoFill = 4   // stroke the edge but skip the fill (glyph-composed text draws outlines in their own pass)
	}

	[Flags]
	public enum FontStyle {
		Regular = 0,
		Bold = 1,
		Italic = 2,
		Underline = 4,
		Strikeout = 8
	}

	public static string DefaultFontName {
		get {
			//if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
			//	return "MS UI Gothic";
			//else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
			//	return "ヒラギノ角ゴ Std W8";//OSX搭載PC未所持のため暫定
			//else
			//	return "Droid Sans Fallback";
			return "";
		}
	}

	public static bool FontExists(string fontpath) {
		return SKFontManager.Default.FontFamilies.Contains(fontpath) || File.Exists(fontpath);
	}

	/// <summary>The fallback font lists: Main for the text in the main fonts, Sub for the text in the box fonts.</summary>
	public enum FallbackList {
		Main,
		Sub
	}

	/// <summary>Fonts (font files or installed family names) that draw, in order, the characters a renderer's own font
	/// lacks, for the renderers using this list; after them comes the font the system offers for each character. Set by
	/// the game from its skin.</summary>
	public static void SetFallbackFonts(FallbackList list, IEnumerable<string> fonts) => CSkiaSharpTextRenderer.SetFallbackFonts(list, fonts);

	/// <summary>The typeface that draws this character for a text in <paramref name="typeface"/>: the typeface itself when
	/// it has the character, else the fallback font or the system font that has it.</summary>
	public static SKTypeface TypefaceFor(SKTypeface typeface, int codepoint, FallbackList list = FallbackList.Main)
		=> CSkiaSharpTextRenderer.TypefaceFor(typeface, codepoint, list);

	/// <summary>The font features text is shaped with, from the skin: the font's kerning, and its proportional widths for
	/// Japanese (the OpenType feature palt). Text drawn or measured afterwards uses them.</summary>
	public static void SetShapingFeatures(bool kerning, bool proportionalJapanese) => CTextShaper.SetFeatures(kerning, proportionalJapanese);

	/// <summary>Changes whenever the shaping features change: text measured or drawn under another value is out of date.</summary>
	public static int ShapingGeneration => CTextShaper.Generation;

	/// <summary>The fallback list this renderer uses (Main unless set); set it before drawing.</summary>
	public FallbackList Fallbacks {
		get => this.textRenderer.Fallbacks;
		set => this.textRenderer.Fallbacks = value;
	}

	#region [ コンストラクタ ]
	public CFontRenderer(string fontpath, int pt, FontStyle style) {
		Initialize(fontpath, pt, style);
	}
	public CFontRenderer(string fontpath, int pt) {
		Initialize(fontpath, pt, FontStyle.Regular);
	}
	public CFontRenderer() {
		//throw new ArgumentException("CFontRenderer: 引数があるコンストラクタを使用してください。");
	}
	#endregion

	protected void Initialize(string fontpath, int pt, FontStyle style) {
		try {
			if (fontpath != null && FontExists(fontpath)) {
				this.textRenderer = new CSkiaSharpTextRenderer(fontpath, pt, style);
			}
			else {
				this.textRenderer = new CSkiaSharpTextRenderer(Assembly.GetExecutingAssembly().GetManifestResourceStream(@"OpDk.mplus-1p-medium.ttf")!, "OpDk.mplus-1p-medium.ttf", pt, style);
			}
			return;
		} catch (Exception e) {
			Trace.TraceWarning("Failed to create the font with SkiaSharp. " + e.ToString());
			this.textRenderer?.Dispose();
			throw;
		}
	}

	public SKBitmap DrawText(string drawstr, Color fontColor, bool keepCenter = false) {
		return DrawText(drawstr, CFontRenderer.DrawMode.Normal, fontColor, Color.White, null, Color.White, Color.White, 0, keepCenter);
	}

	public SKBitmap DrawText(string drawstr, Color fontColor, Color edgeColor, Color? secondEdgeColor, int edge_Ratio, bool keepCenter = false) {
		return DrawText(drawstr, CFontRenderer.DrawMode.Edge, fontColor, edgeColor, secondEdgeColor, Color.White, Color.White, edge_Ratio, keepCenter);
	}

	public SKBitmap DrawText(string drawstr, Color fontColor, Color gradationTopColor, Color gradataionBottomColor, int edge_Ratio, bool keepCenter = false) {
		return DrawText(drawstr, CFontRenderer.DrawMode.Gradation, fontColor, Color.White, null, gradationTopColor, gradataionBottomColor, edge_Ratio, keepCenter);
	}

	public SKBitmap DrawText(string drawstr, Color fontColor, Color edgeColor, Color? secondEdgeColor, Color gradationTopColor, Color gradataionBottomColor, int edge_Ratio, bool keepCenter = false) {
		return DrawText(drawstr, CFontRenderer.DrawMode.Edge | CFontRenderer.DrawMode.Gradation, fontColor, edgeColor, secondEdgeColor, gradationTopColor, gradataionBottomColor, edge_Ratio, keepCenter);
	}

	// the edge stroke alone, on the same bitmap geometry as DrawText
	public SKBitmap DrawTextEdgeOnly(string drawstr, Color edgeColor, int edge_Ratio) {
		return DrawText(drawstr, CFontRenderer.DrawMode.Edge | CFontRenderer.DrawMode.NoFill, Color.White, edgeColor, null, Color.White, Color.White, edge_Ratio, false);
	}

	// a single white glyph (or its edge stroke) on a tight straight-alpha bitmap: `margin` px left/right/bottom,
	// ascender line at y = 0. The fast path for glyph caches: no tokenizing, no compositing pass, one raster.
	// strokeWidth > 0 sets the edge stroke's width in px instead of the ratio's.
	public SKBitmap DrawGlyph(string glyph, bool edgeOnly, int edge_Ratio, int margin, float strokeWidth = 0) {
		return this.textRenderer.DrawGlyph(glyph, edgeOnly, edge_Ratio, margin, strokeWidth);
	}
	protected SKBitmap DrawText(string drawstr, CFontRenderer.DrawMode drawmode, Color fontColor, Color edgeColor, Color? secondEdgeColor, Color gradationTopColor, Color gradationBottomColor, int edge_Ratio, bool keepCenter = false) {
		//横書きに対してのCorrectionは廃止
		return this.textRenderer.DrawText(drawstr, drawmode, fontColor, edgeColor, secondEdgeColor, gradationTopColor, gradationBottomColor, edge_Ratio, keepCenter);
	}

	// Per-side bitmap padding the text renderer bakes around the ink (the +50/+25 constants in its DrawText):
	// 25px left/right/bottom; the ink top sits at y=0 of the returned bitmap.
	public const int TextPadding = 25;

	// advance width of s in px (no padding; includes trailing spaces) — for glyph-composed layout
	public float MeasureText(string s) => this.textRenderer?.MeasureText(s) ?? 0f;

	// how far the font's kerning moves `second` when it follows `first` in DrawText (negative tucks it in)
	public float MeasureKerning(string first, string second) => this.textRenderer?.PairKerning(first, second) ?? 0f;

	// ink line height (ascent + descent); a 1-line DrawText bitmap is this + TextPadding tall
	public float GetLineHeight() => this.textRenderer?.GetLineHeight() ?? 0f;


	public SKBitmap DrawText_V(string drawstr, Color fontColor, bool keepCenter = false) {
		return DrawText_V(drawstr, CFontRenderer.DrawMode.Normal, fontColor, Color.White, null, Color.White, Color.White, 0, keepCenter);
	}

	public SKBitmap DrawText_V(string drawstr, Color fontColor, Color edgeColor, Color? secondEdgeColor, int edge_Ratio, bool keepCenter = false) {
		return DrawText_V(drawstr, CFontRenderer.DrawMode.Edge, fontColor, edgeColor, secondEdgeColor, Color.White, Color.White, edge_Ratio, keepCenter);
	}

	public SKBitmap DrawText_V(string drawstr, Color fontColor, Color gradationTopColor, Color gradataionBottomColor, int edge_Ratio, bool keepCenter = false) {
		return DrawText_V(drawstr, CFontRenderer.DrawMode.Gradation, fontColor, Color.White, null, gradationTopColor, gradataionBottomColor, edge_Ratio, keepCenter);
	}

	public SKBitmap DrawText_V(string drawstr, Color fontColor, Color edgeColor, Color? secondEdgeColor, Color gradationTopColor, Color gradataionBottomColor, int edge_Ratio, bool keepCenter = false) {
		return DrawText_V(drawstr, CFontRenderer.DrawMode.Edge | CFontRenderer.DrawMode.Gradation, fontColor, edgeColor, secondEdgeColor, gradationTopColor, gradataionBottomColor, edge_Ratio, keepCenter);
	}
	protected SKBitmap DrawText_V(string drawstr, CFontRenderer.DrawMode drawmode, Color fontColor, Color edgeColor, Color? secondEdgeColor, Color gradationTopColor, Color gradationBottomColor, int edge_Ratio, bool keepCenter = false) {
		if (string.IsNullOrEmpty(drawstr)) {
			//nullか""だったら、1x1を返す
			return new SKBitmap(1, 1);
		}

		//グラデ(全体)にも対応したいですね？

		List<CSkiaSharpTextRenderer.SStringToken> tokens = new List<CSkiaSharpTextRenderer.SStringToken>();
		tokens = this.textRenderer.Tokenize(drawstr, fontColor, edgeColor, secondEdgeColor, gradationTopColor, gradationBottomColor);

		// one cell per character, with its marks and both halves of a surrogate pair
		string[] strList = tokens.SelectMany(tok => TextElements(tok.s)).ToArray();
		SKBitmap[] strImageList = new SKBitmap[strList.Length];

		int nWidth = 0;
		int nHeight = 0;
		int _idx = 0;
		foreach (SStringToken tok in tokens) {
			string[] splitted = TextElements(tok.s);

			for (int i = 0; i < splitted.Length; i++) {
				strImageList[_idx] = this.textRenderer.DrawText(splitted[i], drawmode, tok.TextColor, tok.OutlineColor, secondEdgeColor, tok.GradiantTop, tok.GradiantBottom, edge_Ratio, false, perCharacter: true);

				//回転する文字
				if (Rotate_Chara_List_Vertical.Contains(splitted[i])) {
					using (var surface = new SKCanvas(strImageList[_idx])) {
						surface.RotateDegrees(90, strImageList[_idx].Width / 2, strImageList[_idx].Height / 2);
						surface.DrawBitmap(strImageList[_idx], 0, 0);
					}
				}

				nWidth = Math.Max(nWidth, strImageList[_idx].Width);
				nHeight += strImageList[_idx].Height - 25;
				_idx++;
			}
		}


		/*
		string[] strList = new string[drawstr.Length];
		for (int i = 0; i < drawstr.Length; i++)
			strList[i] = drawstr.Substring(i, 1);
		SKBitmap[] strImageList = new SKBitmap[drawstr.Length];

		//レンダリング,大きさ計測
		int nWidth = 0;
		int nHeight = 0;
		for (int i = 0; i < strImageList.Length; i++) {
			strImageList[i] = this.textRenderer.DrawText(strList[i], drawmode, fontColor, edgeColor, secondEdgeColor, gradationTopColor, gradationBottomColor, edge_Ratio, false);

			//回転する文字
			if (Rotate_Chara_List_Vertical.Contains(strList[i])) {
				using (var surface = new SKCanvas(strImageList[i])) {
					surface.RotateDegrees(90, strImageList[i].Width / 2, strImageList[i].Height / 2);
					surface.DrawBitmap(strImageList[i], 0, 0);
				}
			}

			nWidth = Math.Max(nWidth, strImageList[i].Width);
			nHeight += strImageList[i].Height - 25;
		}
		*/

		SKImageInfo skImageInfo = new SKImageInfo(nWidth, nHeight);

		using var skSurface = SKSurface.Create(skImageInfo);
		using var skCanvas = skSurface.Canvas;

		//1文字ずつ描画したやつを全体キャンバスに描画していく
		int nowHeightPos = 0;
		for (int i = 0; i < strImageList.Length; i++) {
			int Correction_X = 0, Correction_Y = 0;
			if (CorrectionX_Chara_List_Vertical != null && CorrectionX_Chara_List_Value_Vertical != null) {
				int Xindex = Array.IndexOf(CorrectionX_Chara_List_Vertical, strList[i]);
				if (-1 < Xindex && Xindex < CorrectionX_Chara_List_Value_Vertical.Length && CorrectionX_Chara_List_Vertical.Contains(strList[i])) {
					Correction_X = CorrectionX_Chara_List_Value_Vertical[Xindex];
				} else {
					if (-1 < Xindex && CorrectionX_Chara_List_Value_Vertical.Length <= Xindex && CorrectionX_Chara_List_Vertical.Contains(strList[i])) {
						Correction_X = CorrectionX_Chara_List_Value_Vertical[0];
					} else {
						Correction_X = 0;
					}
				}
			}

			if (CorrectionY_Chara_List_Vertical != null && CorrectionY_Chara_List_Value_Vertical != null) {
				int Yindex = Array.IndexOf(CorrectionY_Chara_List_Vertical, strList[i]);
				if (-1 < Yindex && Yindex < CorrectionY_Chara_List_Value_Vertical.Length && CorrectionY_Chara_List_Vertical.Contains(strList[i])) {
					Correction_Y = CorrectionY_Chara_List_Value_Vertical[Yindex];
				} else {
					if (-1 < Yindex && CorrectionY_Chara_List_Value_Vertical.Length <= Yindex && CorrectionY_Chara_List_Vertical.Contains(strList[i])) {
						Correction_Y = CorrectionY_Chara_List_Value_Vertical[0];
					} else {
						Correction_Y = 0;
					}
				}
			}
			skCanvas.DrawBitmap(strImageList[i], new SKPoint((nWidth - strImageList[i].Width) / 2 + Correction_X, nowHeightPos + Correction_Y));
			nowHeightPos += strImageList[i].Height - 25;
		}

		//1文字ずつ描画したやつの解放
		for (int i = 0; i < strImageList.Length; i++) {
			strImageList[i].Dispose();
		}


		// Snapshot the surface, then copy into the returned bitmap; the SKImage is native, so dispose it via using.
		using SKImage image = skSurface.Snapshot();
		//返します
		return SKBitmap.FromImage(image);
	}

	private static string[] TextElements(string s) {
		var elements = new List<string>();
		var enumerator = System.Globalization.StringInfo.GetTextElementEnumerator(s);
		while (enumerator.MoveNext())
			elements.Add(enumerator.GetTextElement());
		return elements.ToArray();
	}

	public virtual void Dispose() {
		this.textRenderer.Dispose();
	}

	private ITextRenderer textRenderer = null!;
}
