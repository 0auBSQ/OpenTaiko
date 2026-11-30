using System.Diagnostics;
using System.Drawing;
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

			var color = lct switch {
				TraceEventType.Error or TraceEventType.Critical => new LuaColor(255, 128, 128),
				TraceEventType.Warning => new LuaColor(255, 220, 128),
				TraceEventType.Verbose => new LuaColor(180, 220, 255),
				_ => new LuaColor(245, 248, 255),
			};
			int x = 20;
			int wrapWidth = Math.Max(1, GameWindowSize.Width - x * 2);
			string[] lines = text.WrapToLines(msg, wrapWidth);
			text.DrawWrapped(msg, x, y + 12, wrapWidth, color, new LuaColor(0, 0, 0), 1, 1, 1.1);
			return y + (int)Math.Ceiling(lines.Length * text.LineHeight * 1.1) + 24;
		}

		public bool IsExpired() {
			return timeSinceCreation.IsEnded;
		}

		private CCounter timeSinceCreation = null!;
		private TraceEventType lct;
		private string msg;
	}

	public void PushCard(TraceEventType lct, string msg) {
		cards.Enqueue(new LogCard(lct, msg));
	}

	public void Display() {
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

	private LuaGlyphText TextRenderer => textRenderer ??= new LuaGlyphText(26, "bold");

	public void Dispose() {
		textRenderer?.Dispose();
		textRenderer = null;
	}
}
