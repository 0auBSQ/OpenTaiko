using System.Diagnostics;
using FDK;

namespace OpenTaiko;

class CVisualLogManager {
	class LogCard {
		public LogCard(TraceEventType type, string message) {
			lct = type;
			msg = message;
			InitTimeSinceCreation();
		}

		private void InitTimeSinceCreation()
			=> timeSinceCreation = new CCounter(0, 10000, 1, OpenTaiko.Timer);

		public int Display(int y, LuaGlyphText text) {
			if (timeSinceCreation.IsStopped) {
				// OpenTaiko.Timer was null. Reinitialize.
				InitTimeSinceCreation();
			}
			timeSinceCreation.Tick();

			if (y >= GameWindowSize.Height)
				return y; // exceeded screen; skip drawing

			var accent = lct switch {
				TraceEventType.Error or TraceEventType.Critical => (210, 78, 78),
				TraceEventType.Warning => (210, 153, 55),
				TraceEventType.Verbose => (105, 145, 180),
				_ => (90, 145, 185),
			};
			const int margin = 14;
			const int paddingX = 12;
			const int paddingY = 7;
			const int accentWidth = 3;
			const int trailingInset = CFontRenderer.TextPadding + 8;
			const int maxCardWidth = 960;
			int cardMaxWidth = Math.Min(maxCardWidth, GameWindowSize.Width - margin * 2);
			int wrapWidth = Math.Max(1, cardMaxWidth - accentWidth - paddingX * 2 - trailingInset);
			if (layoutText != text || layoutWrapWidth != wrapWidth) {
				// the message never changes: lay it out again only for another font or screen width
				string[] lines = text.WrapToLines(msg, wrapWidth);
				lineCount = lines.Length;
				textWidth = Math.Min(wrapWidth, (int)Math.Ceiling(lines.Select(line => text.Measure(line)).DefaultIfEmpty(0).Max()));
				(layoutText, layoutWrapWidth) = (text, wrapWidth);
			}
			double lineHeight = text.LineHeight * 1.15;
			int cardWidth = accentWidth + paddingX * 2 + textWidth + trailingInset;
			int x = Math.Max(margin, (GameWindowSize.Width - cardWidth) / 2);
			int cardHeight = Math.Max(28, (int)Math.Ceiling(lineCount * lineHeight) + paddingY * 2);
			CTexture.FillBox(x, y + 4, cardWidth, cardHeight, 18, 22, 28, 220);
			CTexture.FillBox(x, y + 4, accentWidth, cardHeight, accent.Item1, accent.Item2, accent.Item3, 255);
			text.DrawWrapped(msg, x + accentWidth + paddingX, y + 4 + paddingY, wrapWidth,
				new LuaColor(232, 236, 242), new LuaColor(0, 0, 0, 0), 1, 1, 1.15);
			return y + cardHeight + 8;
		}

		public bool IsExpired() {
			return timeSinceCreation.IsEnded;
		}

		private CCounter timeSinceCreation = null!;
		private TraceEventType lct;
		private string msg;

		// the wrapped size of msg, for the font and width it was measured with
		private LuaGlyphText? layoutText;
		private int layoutWrapWidth, lineCount, textWidth;
	}

	public void PushCard(TraceEventType lct, string msg) {
		cards.Enqueue(new LogCard(lct, msg));
	}

	public void Display() {
		if (OpenTaiko.Skin == null) return; // no font yet, or the skin failed to load: the cards wait
		LogCard? firstCard;
		lock (this.cards) { // concurrent with only Display()
			firstCard = this.firstCard;
			if (firstCard == null || firstCard.IsExpired()) {
				while (this.cards.TryDequeue(out firstCard) && (firstCard == null || firstCard.IsExpired()))
					;
			}
			this.firstCard = firstCard;
		}
		int y = 0;
		if (firstCard != null)
			y = firstCard.Display(y, TextRenderer);
		try {
			for (int i = 0; i < this.cards.Count; ++i) { // concurrent with PushCard()
				var card = this.cards.ElementAtOrDefault(i);
				if (card != null)
					y = card.Display(y, TextRenderer);
			}
		} catch (InvalidOperationException) {
			// skip display
		}
	}

	private readonly Queue<LogCard> cards = new();
	private LogCard? firstCard = null;
	private LuaGlyphText? textRenderer;

	private LuaGlyphText TextRenderer => textRenderer ??= new LuaGlyphText(19);

	// also on a skin change: the next card drawn takes the font of the new skin
	public void Dispose() {
		textRenderer?.Dispose();
		textRenderer = null;
	}
}
