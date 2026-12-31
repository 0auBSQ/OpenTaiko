using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using SkiaSharp;

namespace OpDk {
	// Glyph-composed text: caches textures per unique character and composes strings at draw time, instead
	// of caching one texture per string (Font.GetText) which grows without bound. Post-processing applies
	// per letter: the maxWidth squish scales every glyph individually. Glyph bitmaps share GetText's geometry
	// (25px left/right/bottom padding, ink top at y=0), so a glyph drawn at (x + pen, y) lands exactly where
	// the equivalent string texture drawn at (x, y) would put that character. Neighbouring characters of one style
	// keep the font's kerning, measured once per pair by the string renderer, so the pen moves as it does there.
	//
	// Each character bakes a white fill (tinted with the fore colour at draw) and, on first use with a visible
	// outline, a white edge stroke (tinted with the outline colour), one per outline width a tag asks for
	// (<c.#fore.#outline[3]>). Gradient fills bake their colours in.
	// A draw call places every glyph, then draws all the edges and all the fills on top, like the string
	// renderer does for a token: a letter's outline never bites into its neighbour's ink.
	//
	// Glyphs live in atlas pages (one GL texture per PAGE_SIZE square, shelf-packed) instead of one texture
	// each: a page stamps a new glyph with a single sub-image upload, so a screen full of fresh characters
	// (a language switch, a Japanese list) costs a raster per glyph rather than a texture allocation per
	// glyph. Glyph bitmaps are stored tight (GLYPH_MARGIN around the ink instead of the string renderer's 25
	// px) and drawn shifted by the difference, so the layout geometry documented above is unchanged.
	public class GlyphFont : IDisposable {
		private CCachedFontRenderer? _font;
		internal HashSet<GlyphFont>? _disposeList = null;

		// pages grow with use: a font that shows a handful of characters keeps a small page, a busy one opens
		// full pages (256 -> 512 -> 1024 px squares)
		private const int PAGE_SIZE = 1024;
		private const int EDGE_RATIO = 30;
		private const int GUTTER = 2;             // transparent pixels between slots so linear sampling never bleeds

		// one packed glyph: its page texture and the rectangle holding it (tight box, Margin around the ink)
		private sealed class Slot {
			public CTexture Page = null!;
			public RectangleF Rect;
			public int W, H;
			public int Margin;
		}
		private sealed class Page {
			public CTexture Tex = null!;
			public int Size;
			public int ShelfX, ShelfY, ShelfH;
		}
		private readonly List<Page> _pages = [];
		private int _margin;                      // GLYPH_MARGIN for this size: covers the edge stroke's half width

		private readonly record struct FillKey(int CodePoint, int GradTopArgb, int GradBottomArgb);
		private readonly Dictionary<FillKey, Slot?> _fills = [];   // null = whitespace or a failed bake
		private readonly Dictionary<(int CodePoint, int Width), Slot?> _edges = [];   // Width: quarter px, -1 = the font's own
		private readonly Dictionary<int, double> _advances = [];
		private readonly Dictionary<(int, int), double> _kerns = [];
		private readonly Func<int, double> _advanceOf;
		private readonly Func<int, int, double> _kernOf;
		private int _shapingGeneration = CFontRenderer.ShapingGeneration;   // the font features the caches were made with

		private struct Placement {
			public Slot? Fill, Edge;
			public double X, Y;          // glyph box origin before pixel snapping
			public Color Fore, Outline;
		}
		private readonly List<Placement> _placements = [];

		// the tokens and lines of recently drawn strings, so a string drawn every frame is laid out once
		private const int LAYOUT_CACHE_SIZE = 64;
		private readonly record struct LayoutKey(string Text, double WrapWidth);
		private sealed class CachedLayout {
			public LayoutKey Key;
			public List<GlyphTextLayout.StyledRune> Runes = null!;
			public List<GlyphTextLayout.Style> Styles = null!;
			public List<GlyphTextLayout.Line> Lines = null!;
			public double? Width;   // Measure's unscaled width
			public LinkedListNode<CachedLayout> Node = null!;
		}
		private readonly Dictionary<LayoutKey, CachedLayout> _layouts = [];
		private readonly LinkedList<CachedLayout> _layoutOrder = new();   // most recently used first

		private static readonly Color DefaultFore = Color.White;
		private static readonly Color DefaultOutline = Color.Black;

		public GlyphFont() { _font = null; _advanceOf = AdvanceOf; _kernOf = KernOf; }
		public GlyphFont(int size, params string[] style) : this(null, size, style) { }
		// file: a font file, null for the font of the game
		internal GlyphFont(string? file, int size, string[] style) {
			_advanceOf = AdvanceOf;
			_kernOf = KernOf;
			CFontRenderer.FontStyle fontstyle = CFontRenderer.FontStyle.Regular;
			foreach (string input in style) {
				fontstyle |= input.ToLower() switch {
					"bold" => CFontRenderer.FontStyle.Bold,
					"italic" => CFontRenderer.FontStyle.Italic,
					"underline" => CFontRenderer.FontStyle.Underline,
					"strikeout" => CFontRenderer.FontStyle.Strikeout,
					_ => CFontRenderer.FontStyle.Regular
				};
			}
			_font = file == null ? EngineHost.Current.MainFont(size, fontstyle) : EngineHost.Current.NamedFont(file, size, fontstyle);
			// the edge stroke is TextSize * 8 / EDGE_RATIO wide (TextSize = 1.3 * size); half of it plus the
			// round join can reach past the ink on every side
			_margin = (int)Math.Ceiling(size * 1.3 * 8.0 / EDGE_RATIO / 2) + 3;
		}

		// ink line height (= the line pitch of multi-line text)
		public double LineHeight => _font?.GetLineHeight() ?? 0;
		// height of a 1-line GetText texture (ink + bottom padding) — use for layout compatible with GetText
		public double BoxHeight => Math.Ceiling(LineHeight) + CFontRenderer.TextPadding;

		// ── measurement ─────────────────────────────────────────────────────────────

		private double AdvanceOf(int cp) {
			if (_advances.TryGetValue(cp, out double a)) return a;
			try { a = _font?.MeasureText(char.ConvertFromUtf32(cp)) ?? 0; } catch { a = 0; }
			_advances[cp] = a;
			return a;
		}

		// the font's kerning between two neighbouring characters, from the string renderer (0 when the font has none)
		private double KernOf(int first, int second) {
			if (_kerns.TryGetValue((first, second), out double k)) return k;
			try { k = _font?.MeasureKerning(char.ConvertFromUtf32(first), char.ConvertFromUtf32(second)) ?? 0; } catch { k = 0; }
			_kerns[(first, second)] = k;
			return k;
		}

		// the pen's move after runes[i] on a line ending before `end`: its advance, plus the kerning with the next rune
		private double Step(List<GlyphTextLayout.StyledRune> runes, int i, int end)
			=> AdvanceOf(runes[i].CodePoint) + (i + 1 < end ? GlyphTextLayout.PairKern(runes, i, _kernOf) : 0);

		// the skin changed the font features (kerning, proportional widths): measure and bake again
		private void Revalidate() {
			int generation = CFontRenderer.ShapingGeneration;
			if (generation == _shapingGeneration) return;
			_shapingGeneration = generation;
			_advances.Clear();
			_kerns.Clear();
			ClearLayouts();
			ClearGlyphs();
		}

		// text tokenized and wrapped to wrapWidth (0: '\n' splits only), from the cache when it was laid out lately
		private CachedLayout LayoutOf(string text, double wrapWidth) {
			var key = new LayoutKey(text, wrapWidth);
			if (_layouts.TryGetValue(key, out var hit)) {
				if (hit.Node != _layoutOrder.First) {
					_layoutOrder.Remove(hit.Node);
					_layoutOrder.AddFirst(hit.Node);
				}
				return hit;
			}
			var (runes, styles) = GlyphTextLayout.Tokenize(text);
			var layout = new CachedLayout {
				Key = key, Runes = runes, Styles = styles,
				Lines = GlyphTextLayout.Wrap(runes, wrapWidth, _advanceOf, _kernOf),
			};
			layout.Node = _layoutOrder.AddFirst(layout);
			_layouts[key] = layout;
			if (_layouts.Count > LAYOUT_CACHE_SIZE) {
				var oldest = _layoutOrder.Last!;
				_layoutOrder.RemoveLast();
				_layouts.Remove(oldest.Value.Key);
			}
			return layout;
		}

		private void ClearLayouts() {
			_layouts.Clear();
			_layoutOrder.Clear();
		}

		// ink advance of the widest \n-line, color tags stripped (a GetText texture is this + 50 wide)
		public double Measure(string text, double scale = 1.0) {
			if (string.IsNullOrEmpty(text) || _font == null) return 0;
			Revalidate();
			var layout = LayoutOf(text, 0);
			if (layout.Width is not double width) {
				var runes = layout.Runes;
				double best = 0, w = 0;
				for (int i = 0; i < runes.Count; i++) {
					if (runes[i].CodePoint == '\n') { best = Math.Max(best, w); w = 0; continue; }
					w += Step(runes, i, runes.Count);
				}
				width = Math.Max(best, w);
				layout.Width = width;
			}
			return width * scale;
		}

		// ── glyph cache ─────────────────────────────────────────────────────────────

		// a page with a free shelf spot for a w x h glyph (opening a new page when none has room)
		private Page PageFor(int w, int h, out int x, out int y) {
			foreach (var pg in _pages) {
				if (pg.ShelfX + w + GUTTER <= pg.Size && pg.ShelfY + Math.Max(pg.ShelfH, h) + GUTTER <= pg.Size) {
					x = pg.ShelfX; y = pg.ShelfY;
					pg.ShelfX += w + GUTTER;
					pg.ShelfH = Math.Max(pg.ShelfH, h);
					return pg;
				}
				// this shelf is full: start the next one down
				if (pg.ShelfY + pg.ShelfH + GUTTER + h + GUTTER <= pg.Size) {
					pg.ShelfY += pg.ShelfH + GUTTER;
					pg.ShelfH = h;
					x = 0; y = pg.ShelfY;
					pg.ShelfX = w + GUTTER;
					return pg;
				}
			}
			int size = _pages.Count == 0 ? 256 : (_pages.Count == 1 ? 512 : PAGE_SIZE);
			while (size < PAGE_SIZE && (w + GUTTER > size || h + GUTTER > size)) size *= 2;
			var tex = new CTexture(size, size);
			tex.UpdatePixelBuffer(new byte[size * size * 4], size, size);   // allocate, transparent
			var page = new Page { Tex = tex, Size = size, ShelfX = w + GUTTER, ShelfY = 0, ShelfH = h };
			_pages.Add(page);
			x = 0; y = 0;
			return page;
		}

		// stamp a straight-alpha RGBA glyph bitmap into the atlas; oversized glyphs get a page of their own
		private Slot? Insert(SKBitmap bmp) {
			int w = bmp.Width, h = bmp.Height;
			if (w <= 0 || h <= 0) return null;
			int rowBytes = w * 4;
			var tight = new byte[rowBytes * h];
			unsafe {
				byte* src = (byte*)bmp.GetPixels();
				if (src == null) return null;
				int stride = bmp.RowBytes;
				fixed (byte* dst = tight) {
					for (int row = 0; row < h; row++)
						Buffer.MemoryCopy(src + row * stride, dst + row * rowBytes, rowBytes, rowBytes);
				}
			}
			if (w + GUTTER > PAGE_SIZE || h + GUTTER > PAGE_SIZE) {
				var own = new CTexture(w, h);
				own.UpdatePixelBuffer(tight, w, h);
				return new Slot { Page = own, Rect = new RectangleF(0, 0, w, h), W = w, H = h };
			}
			var page = PageFor(w, h, out int x, out int y);
			page.Tex.UpdateSubRegionTight(tight, x, y, w, h);
			return new Slot { Page = page.Tex, Rect = new RectangleF(x, y, w, h), W = w, H = h };
		}

		// reach > 0: an edge reaching that many px past the ink instead of the font's own width
		private Slot? Bake(string s, bool edgeOnly, bool tagged, float reach = 0) {
			if (_font == null || string.IsNullOrWhiteSpace(s)) return null;
			// base cast: render directly, skipping CCachedFontRenderer's FIFO (it would hold a duplicate copy).
			// A failed bake (e.g. the font resource was swapped by a language change) degrades to an
			// advance-only glyph instead of aborting the caller's whole draw pass.
			try {
				var fr = (CFontRenderer)_font;
				SKBitmap bmp;
				int margin = reach > 0 ? Math.Max(_margin, (int)Math.Ceiling(reach) + 3) : _margin;
				if (tagged) {
					// a gradient glyph goes through the string renderer (the only path that paints <g> tags):
					// its bitmap carries the 25 px paddings, trimmed here to the atlas margin
					using var full = fr.DrawText(s, Color.White, false);
					int trim = CFontRenderer.TextPadding - _margin;
					int w = Math.Max(1, full.Width - 2 * trim), h = Math.Max(1, full.Height - trim);
					bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul));
					using (var pm = full.PeekPixels()) {
						var sub = pm?.ExtractSubset(new SKRectI(trim, 0, trim + w, h));
						if (sub == null || !sub.ReadPixels(bmp.Info, bmp.GetPixels(), bmp.RowBytes)) { bmp.Dispose(); return null; }
					}
				} else {
					bmp = fr.DrawGlyph(s, edgeOnly, EDGE_RATIO, margin, reach * 2);
				}
				using (bmp) {
					var slot = Insert(bmp);
					if (slot != null) {
						slot.Margin = tagged ? _margin : margin;
						Interlocked.Increment(ref LiveGlyphs);
					}
					return slot;
				}
			} catch (Exception e) {
				Trace.TraceWarning($"GlyphFont: glyph bake failed for '{s}': {e.Message}");
				return null;
			}
		}

		private Slot? GetFill(int cp, Color? gradTop, Color? gradBottom) {
			bool grad = gradTop.HasValue && gradBottom.HasValue;
			var key = new FillKey(cp, grad ? gradTop!.Value.ToArgb() : 0, grad ? gradBottom!.Value.ToArgb() : 0);
			if (_fills.TryGetValue(key, out var slot)) return slot;
			string s = char.ConvertFromUtf32(cp);
			// The text renderer only paints a vertical gradient for a token wrapped in a <g.#top.#bottom> tag
			// (the DrawMode.Gradation flag alone is ignored), so a gradient glyph bakes as that tagged token.
			string bake = grad
				? $"<g.#{gradTop!.Value.R:X2}{gradTop.Value.G:X2}{gradTop.Value.B:X2}.#{gradBottom!.Value.R:X2}{gradBottom.Value.G:X2}{gradBottom.Value.B:X2}>{s}</g>"
				: s;
			slot = Bake(bake, false, grad);
			_fills[key] = slot;
			return slot;
		}

		// reach: the tag's outline width, null for the font's own
		private Slot? GetEdge(int cp, float? reach) {
			var key = (cp, reach.HasValue ? (int)Math.Round(reach.Value * 4) : -1);
			if (_edges.TryGetValue(key, out var slot)) return slot;
			slot = Bake(char.ConvertFromUtf32(cp), true, false, reach ?? 0);
			_edges[key] = slot;
			return slot;
		}

		private void Place(int cp, double gx, double gy, Color fore, Color outline, Color? gradTop, Color? gradBottom, float? reach) {
			var fill = GetFill(cp, gradTop, gradBottom);
			var edge = outline.A > 0 && !(reach <= 0) ? GetEdge(cp, reach) : null;
			if (fill == null && edge == null) return;
			_placements.Add(new Placement { Fill = fill, Edge = edge, X = gx, Y = gy, Fore = fore, Outline = outline });
		}

		// ── drawing ─────────────────────────────────────────────────────────────────

		private static (double ax, double ay) AnchorFractions(string anchor) => (anchor ?? "topleft").ToLower() switch {
			"top" => (0.5, 0), "topright" => (1, 0),
			"left" => (0, 0.5), "center" => (0.5, 0.5), "right" => (1, 0.5),
			"bottomleft" => (0, 1), "bottom" => (0.5, 1), "bottomright" => (1, 1),
			_ => (0, 0),
		};

		// Vertical clip band (screen-space y) applied to subsequent Draw calls: glyphs outside are
		// culled, edge glyphs are sliced pixel-exact via a source-rect draw (upright draws; rotated
		// text ignores the band). Scrolling lists (PopUI menus) set this so text clips to the viewport
		// like the row graphics do. Pass y1 <= y0 to clear.
		private double _clipY0 = double.NegativeInfinity, _clipY1 = double.PositiveInfinity;
		public void SetClipY(double y0, double y1) {
			if (y1 <= y0) { _clipY0 = double.NegativeInfinity; _clipY1 = double.PositiveInfinity; } else { _clipY0 = y0; _clipY1 = y1; }
		}

		private static Color FromLua(Rgba? c, Color fallback)
			=> c == null ? fallback : Color.FromArgb(c.A, c.R, c.G, c.B);

		/// <summary>Draws text composed from cached glyphs. maxWidth squishes each letter horizontally so the
		/// full box (ink + 50px padding, like a GetText texture) fits; unlike GetText's squish only the ink
		/// shrinks and the padding stays, so a squished line keeps its ink edges where its neighbours have
		/// theirs. anchor uses the same 9 points as DrawAtAnchor and anchors that box. '\n' stacks lines (left-aligned).
		/// scaleY (when > 0) scales the vertical axis independently — e.g. shrink a tall block into a fixed
		/// box while the squish still makes the width fill it. rotationDeg (when != 0) rotates the whole
		/// composed block rigidly about the anchor point (x,y) — each glyph is repositioned along the rotated
		/// baseline and spun to match. Returns the box's right-edge x.</summary>
		public double Draw(string text, double x, double y, Rgba? forecolor = null, Rgba? backcolor = null,
			double opacity = 1.0, double scale = 1.0, double maxWidth = 0, string anchor = "topleft", double scaleY = 0,
			double rotationDeg = 0) {
			if (string.IsNullOrEmpty(text) || _font == null) return x;
			Revalidate();
			Color fore = FromLua(forecolor, DefaultFore);
			Color outline = FromLua(backcolor, DefaultOutline);
			double sy = scaleY > 0 ? scaleY : scale;

			var layout = LayoutOf(text, 0);   // '\n' splits only
			var runes = layout.Runes;
			var styles = layout.Styles;
			var lines = layout.Lines;

			double inkW = 0;
			foreach (var line in lines) inkW = Math.Max(inkW, line.Width);
			double pad = CFontRenderer.TextPadding;
			double naturalBoxW = (inkW + 2 * pad) * scale;
			// the squish factor applies to the ink alone; the padding keeps its size on both sides (a maxWidth
			// too small for even the padding falls back to squishing the whole box)
			double f = 1.0;
			bool inkSquish = false;
			if (maxWidth > 0 && naturalBoxW > maxWidth) {
				double inkRoom = maxWidth - 2 * pad * scale;
				if (inkRoom > 0 && inkW > 0) { f = Math.Min(1.0, inkRoom / (inkW * scale)); inkSquish = true; }
				else f = GlyphTextLayout.SquishFactor(naturalBoxW, maxWidth);
			}
			double boxW = inkSquish ? maxWidth : naturalBoxW * f;
			double boxH = (lines.Count - 1) * LineHeight * sy + BoxHeight * sy;

			var (ax, ay) = AnchorFractions(anchor);
			double startX = x - ax * boxW;
			double startY = y - ay * boxH;
			// each glyph bitmap carries the padding and is scaled by f with the ink, so the run shifts right by
			// what the first glyph's left padding lost, keeping the ink at startX + pad
			double padShift = inkSquish ? pad * scale * (1 - f) : 0;

			for (int li = 0; li < lines.Count; li++) {
				var line = lines[li];
				double pen = 0;
				double lineY = startY + li * LineHeight * sy;
				for (int i = line.Start; i < line.Start + line.Count; i++) {
					int cp = runes[i].CodePoint;
					int styleId = runes[i].StyleId;
					Color gFore = fore, gOutline = outline;
					Color? gGradTop = null, gGradBottom = null;
					float? gReach = null;
					if (styleId >= 0) {
						var st = styles[styleId];
						if (!st.Fore.IsEmpty) gFore = st.Fore;
						if (st.Outline != null) gOutline = st.Outline.Value;
						gGradTop = st.GradTop; gGradBottom = st.GradBottom;
						gReach = st.OutlineWidth;
					}
					Place(cp, startX + padShift + pen * f * scale, lineY, gFore, gOutline, gGradTop, gGradBottom, gReach);
					pen += Step(runes, i, line.Start + line.Count);
				}
			}
			Compose(opacity, (float)(f * scale), (float)sy, clip: true, rotationDeg, x, y);
			return startX + boxW;
		}

		// Draws the placed glyphs: every edge first, then every fill on top. Every glyph keeps its exact
		// (fractional) pen position, so text that moves a little every frame glides instead of stepping.
		// Rotated text ignores the clip band. Upright text goes out batched (GlyphQuadBatch), most strings in
		// one draw call.
		private void Compose(double opacity, float sx, float sy, bool clip, double rotationDeg, double ox, double oy) {
			bool rot = rotationDeg != 0;
			double rad = rotationDeg * Math.PI / 180.0;
			double cosR = Math.Cos(rad), sinR = Math.Sin(rad);
			bool anyEdge = false;
			foreach (var p in _placements) if (p.Edge != null) { anyEdge = true; break; }
			bool batch = !rot && GlyphQuadBatch.Usable;

			// the slots hold tight boxes (their margin around the ink); the layout positions the string renderer's
			// 25 px box, so every slot draws shifted right by the padding it no longer carries
			for (int pass = anyEdge ? 0 : 1; pass < 2; pass++) {
				foreach (var p in _placements) {
					var slot = pass == 0 ? p.Edge : p.Fill;
					if (slot == null) continue;
					double padShift = CFontRenderer.TextPadding - slot.Margin;
					var page = slot.Page;
					Color tint = pass == 0 ? p.Outline : p.Fore;
					int opacity255 = (int)((pass == 0 ? opacity * tint.A / 255.0 : opacity) * 255);
					if (!batch) {
						page.tSetScale(sx, sy);
						page.tUpdateColor4(new(tint.R / 255f, tint.G / 255f, tint.B / 255f, 1f));
						page.tUpdateOpacity(opacity255);
					}
					double px = p.X + padShift * sx;
					if (rot) {
						// rotate this glyph's centre about the anchor, then spin the glyph to match.
						// SetRotation is CCW on screen, so the position rotation is the matching CCW form
						// (y-down screen); otherwise the glyphs and their placement disagree. The centre is
						// the string renderer's 25 px box (what the layout positions); the tight slot sits
						// padShift/2 above that box's centre, an offset rotated along with it.
						double gw0 = (slot.W + 2 * padShift) * sx;
						double gh0 = (slot.H + padShift) * sy;
						double relx = p.X + gw0 / 2 - ox, rely = p.Y + gh0 / 2 - oy;
						double vcx = ox + relx * cosR + rely * sinR;
						double vcy = oy - relx * sinR + rely * cosR;
						double offy = -padShift / 2 * sy;
						double tcx = vcx + offy * sinR, tcy = vcy + offy * cosR;
						page.fZAxisCenterRotate = (float)(rotationDeg * Math.PI / 180);
						page.t2DDraw((float)(tcx - slot.W * sx / 2), (float)(tcy - slot.H * sy / 2), 1f, slot.Rect);
						page.fZAxisCenterRotate = 0;
					} else {
						double gx = px;
						double top = p.Y;
						double bot = top + slot.H * sy;
						if (clip && (bot <= _clipY0 || top >= _clipY1)) {
							// fully outside the clip band: culled
						} else if (!clip || (top >= _clipY0 && bot <= _clipY1)) {
							Emit(batch, page, (float)gx, (float)top, slot.Rect, sx, sy, tint, opacity255);
						} else {
							// edge glyph: slice the visible band via a source rect (exact at sy=1,
							// the menu/list case; scaled draws slice in source pixels)
							double v0 = Math.Max(top, _clipY0), v1 = Math.Min(bot, _clipY1);
							int srcY = (int)Math.Floor((v0 - top) / sy);
							int srcH = Math.Min(slot.H - srcY, (int)Math.Ceiling((v1 - v0) / sy));
							if (srcH > 0)
								Emit(batch, page, (float)gx, (float)v0, new RectangleF(slot.Rect.X, slot.Rect.Y + srcY, slot.Rect.Width, srcH), sx, sy, tint, opacity255);
						}
					}
					if (!batch) {
						page.tSetScale(1, 1);
						page.tUpdateColor4(new(1f, 1f, 1f, 1f));
						page.tUpdateOpacity(255);
					}
				}
			}
			if (batch) GlyphQuadBatch.Flush();
			_placements.Clear();
		}

		// one upright glyph piece: queued in the batch with the tint and opacity t2DDraw would use, or drawn
		// by the page with the state set above
		private static void Emit(bool batch, CTexture page, float x, float y, RectangleF rect, float sx, float sy, Color tint, int opacity255) {
			if (batch)
				GlyphQuadBatch.Add(page, x, y, rect, sx, sy, tint.R / 255f, tint.G / 255f, tint.B / 255f, Math.Clamp(opacity255, 0, 255) / 255f);
			else
				page.t2DDraw(x, y, 1f, rect);
		}

		// ── word-wrapped block ──────────────────────────────────────────────────────

		/// <summary>The wrapped lines as plain strings (color tags stripped) — for typewriter-style callers.</summary>
		public string[] WrapToLines(string text, double wrapWidth, double scale = 1.0) {
			if (string.IsNullOrEmpty(text) || _font == null) return [];
			Revalidate();
			var layout = LayoutOf(text, scale > 0 ? wrapWidth / scale : wrapWidth);
			var runes = layout.Runes;
			var lines = layout.Lines;
			var result = new string[lines.Count];
			var sb = new System.Text.StringBuilder();
			for (int li = 0; li < lines.Count; li++) {
				sb.Clear();
				for (int i = lines[li].Start; i < lines[li].Start + lines[li].Count; i++)
					sb.Append(char.ConvertFromUtf32(runes[i].CodePoint));
				result[li] = sb.ToString();
			}
			return result;
		}

		/// <summary>Height DrawWrapped would use, without drawing (for layout).</summary>
		public double MeasureWrapped(string text, double wrapWidth, double scale = 1.0, double lineSpacing = 1.0) {
			if (string.IsNullOrEmpty(text) || _font == null) return 0;
			Revalidate();
			var lines = LayoutOf(text, scale > 0 ? wrapWidth / scale : wrapWidth).Lines;
			return (lines.Count - 1) * LineHeight * scale * lineSpacing + BoxHeight * scale;
		}

		/// <summary>Word-wraps text to wrapWidth (ink width) and draws it left-aligned at (x, y).
		/// Returns the drawn height (same value as MeasureWrapped).</summary>
		public double DrawWrapped(string text, double x, double y, double wrapWidth,
			Rgba? forecolor = null, Rgba? backcolor = null,
			double opacity = 1.0, double scale = 1.0, double lineSpacing = 1.0) {
			if (string.IsNullOrEmpty(text) || _font == null) return 0;
			Revalidate();
			Color fore = FromLua(forecolor, DefaultFore);
			Color outline = FromLua(backcolor, DefaultOutline);

			var layout = LayoutOf(text, scale > 0 ? wrapWidth / scale : wrapWidth);
			var runes = layout.Runes;
			var styles = layout.Styles;
			var lines = layout.Lines;
			double pitch = LineHeight * scale * lineSpacing;

			for (int li = 0; li < lines.Count; li++) {
				var line = lines[li];
				double pen = 0;
				double lineY = y + li * pitch;
				for (int i = line.Start; i < line.Start + line.Count; i++) {
					int cp = runes[i].CodePoint;
					int styleId = runes[i].StyleId;
					Color gFore = fore, gOutline = outline;
					Color? gGradTop = null, gGradBottom = null;
					float? gReach = null;
					if (styleId >= 0) {
						var st = styles[styleId];
						if (!st.Fore.IsEmpty) gFore = st.Fore;
						if (st.Outline != null) gOutline = st.Outline.Value;
						gGradTop = st.GradTop; gGradBottom = st.GradBottom;
						gReach = st.OutlineWidth;
					}
					Place(cp, x + pen * scale, lineY, gFore, gOutline, gGradTop, gGradBottom, gReach);
					pen += Step(runes, i, line.Start + line.Count);
				}
			}
			Compose(opacity, (float)scale, (float)scale, clip: false, 0, x, y);
			return (lines.Count - 1) * pitch + BoxHeight * scale;
		}

		#region Dispose
		private bool _disposedValue;
		// Live baked-glyph gauge for the [MEMTRACE] debug line (attributes CTexture growth to glyphs vs images).
		public static int LiveGlyphs;

		// frees every baked glyph and its atlas pages
		private void ClearGlyphs() {
			// glyphs on a shared page free with the page; an oversized glyph owns its texture
			var pageTex = new HashSet<CTexture>();
			foreach (var pg in _pages) pageTex.Add(pg.Tex);
			foreach (var slot in _fills.Values) {
				if (slot != null) {
					if (!pageTex.Contains(slot.Page)) slot.Page.Dispose();
					Interlocked.Decrement(ref LiveGlyphs);
				}
			}
			foreach (var slot in _edges.Values) {
				if (slot != null) {
					if (!pageTex.Contains(slot.Page)) slot.Page.Dispose();
					Interlocked.Decrement(ref LiveGlyphs);
				}
			}
			foreach (var pg in _pages) pg.Tex.Dispose();
			_pages.Clear();
			_fills.Clear();
			_edges.Clear();
		}

		protected virtual void Dispose(bool disposing) {
			if (!_disposedValue) {
				ClearGlyphs();
				ClearLayouts();
				_placements.Clear();
				_advances.Clear();
				_kerns.Clear();
				_font?.Dispose();
				_disposeList?.Remove(this);
				_disposedValue = true;
			}
		}
		public void Dispose() {
			Dispose(disposing: true);
			GC.SuppressFinalize(this);
		}
		#endregion
	}
}
