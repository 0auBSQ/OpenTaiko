using OpDk;
using OpDk.UI;

namespace OpDkTests;

// the UI, used with fed keys and a fed mouse
public class UiTests {
	private static void Tap(Engine e, Ui ui, string key) {
		e.Input.FeedKey(key, true);
		e.Frame(ui.Update);
		e.Input.FeedKey(key, false);
	}
	private static void Rest(Engine e, Ui ui) { e.Input.FeedMouse(0, 0); e.Frame(ui.Update); }
	private static void ClickAt(Engine e, Ui ui, float x, float y) {
		e.Input.FeedMouse(x, y);
		e.Input.FeedMouseButton("left", true);
		e.Frame(ui.Update);
		e.Input.FeedMouseButton("left", false);
	}

	[Fact]
	public void KeysMoveChangeAndChoose() {
		using var e = Shared.Open();
		using var ui = new Ui(e);
		var column = ui.Root.AddPanel("column", 0, 0, 160, 0);
		column.SetStyle("row", "20");
		int clicks = 0;
		var play = column.AddButton("Play");
		play.OnClick = () => clicks++;
		var off = column.AddButton("Off");
		off.Enabled = false;
		var volume = column.AddSlider("Volume", 0, 10, 5, 1);
		var full = column.AddToggle("Full");
		var size = column.AddChoice("Size");
		foreach (string s in new[] { "a", "b", "c" }) size.Add(s);
		e.Frame(ui.Update);
		Assert.Null(ui.Focused);
		Tap(e, ui, "Down");
		Assert.Same(play, ui.Focused);
		e.Frame(ui.Update);
		Tap(e, ui, "Return");
		Assert.True(play.Clicked);
		Assert.Equal(1, clicks);
		e.Frame(ui.Update);
		Assert.False(play.Clicked);
		Tap(e, ui, "Down");
		Assert.Same(volume, ui.Focused);   // the one that is off is left out
		e.Frame(ui.Update);
		Tap(e, ui, "Right");
		Assert.True(volume.Changed);
		Assert.Equal(6, volume.Value);
		e.Frame(ui.Update);
		Tap(e, ui, "Down");
		e.Frame(ui.Update);
		Tap(e, ui, "Space");
		Assert.True(full.On && full.Changed);
		e.Frame(ui.Update);
		Tap(e, ui, "Down");
		e.Frame(ui.Update);
		Tap(e, ui, "Left");
		Assert.Equal((2, "c"), (size.Index, size.Chosen));
		e.Frame(ui.Update);
		Tap(e, ui, "Down");
		Assert.Same(play, ui.Focused);     // round to the first
		size.Remove();
		Assert.Equal(4, column.Count);
	}

	[Fact]
	public void AHeldKeyRepeats() {
		using var e = Shared.Open();
		e.Frame();
		int n = 0;
		e.Input.FeedKey("Right", true);
		for (int i = 0; i < 60; i++) { e.Frame(); if (e.Input.Menu("right")) n++; }
		Assert.InRange(n, 6, 8);   // at once, after 0.4 s, then every 0.09 s
		e.Input.FeedKey("Right", false);
		e.Frame();
		Assert.False(e.Input.Menu("right"));
		e.Input.Bind("ui_right", "key:R");
		Assert.Equal("ui_right", string.Join(' ', e.Input.Actions));
		e.Input.FeedKey("R", true);
		e.Frame();
		Assert.True(e.Input.Menu("right"));
		Assert.Throws<ArgumentException>(() => e.Input.Menu("sideways"));
	}

	[Fact]
	public void TheMouseClicksDragsAndWaitsForWindows() {
		using var e = Shared.Open();
		using var ui = new Ui(e);
		var b = ui.Root.AddButton("B", 10, 10, 60, 20);
		var s = ui.Root.AddSlider("", 0, 1, 0, 0, 0, 40, 160, 20);
		s.SetStyle("font_size", "8");
		ClickAt(e, ui, 30, 20);
		Assert.False(b.Clicked);
		Assert.True(b.Hovered);
		e.Frame(ui.Update);
		Assert.True(b.Clicked);
		ClickAt(e, ui, 30, 20);
		e.Input.FeedMouse(150, 80);    // let go elsewhere
		e.Frame(ui.Update);
		Assert.False(b.Clicked);
		ClickAt(e, ui, 60, 50);
		Assert.InRange(s.Value, 0.1, 0.9);
		e.Frame(ui.Update);

		var w = ui.Window("", 100);
		var ok = w.AddButton("OK");
		w.Open();
		Assert.True(w.IsOpen && ui.Busy);
		Assert.Same(ok, ui.Focused);
		e.Frame(ui.Update);
		ClickAt(e, ui, 15, 12);
		e.Frame(ui.Update);
		Assert.False(b.Clicked || b.Hovered);
		Rest(e, ui);
		Tap(e, ui, "Escape");
		Assert.False(w.IsOpen || ui.Cancelled);
		e.Frame(ui.Update);
		Tap(e, ui, "Escape");
		Assert.True(ui.Cancelled);
		w.Open();
		w.Remove();
		Assert.False(w.IsOpen || ui.Busy);

		// what is hidden gets no keys
		var p = ui.Root.AddPanel("column", 0, 60, 100);
		var inside = p.AddButton("In");
		inside.Focus();
		Assert.True(inside.Focused);
		p.Visible = false;
		e.Frame(ui.Update);
		Assert.Null(ui.Focused);
	}

	[Fact]
	public void WindowsGiveTheFocusBack() {
		using var e = Shared.Open();
		using var ui = new Ui(e);
		var x = ui.Root.AddButton("X", 0, 0, 40, 20);
		x.Focus();
		var (a, b) = (ui.Window("", 100), ui.Window("", 100));
		var (a1, b1) = (a.AddButton("A"), b.AddButton("B"));
		a.Open();
		b.Open();
		a.Close();                        // the one below first
		Assert.Same(b1, ui.Focused);
		x.Focus();
		Assert.Same(b1, ui.Focused);
		b.Close();
		Assert.Same(x, ui.Focused);
		// what is gone or in a closed window gets nothing
		var p = ui.Root.AddPanel("column", 0, 30, 100);
		p.AddButton("In").Focus();
		b.Open();
		p.Remove();
		b.Close();
		Assert.Null(ui.Focused);
		a1.Focus();
		x.Remove();
		x.Focus();
		Assert.Null(ui.Focused);
		e.Frame(ui.Update);
	}

	[Fact]
	public void AClickCountsForOneFrameAndNotThroughAPanel() {
		using var e = Shared.Open();
		using var ui = new Ui(e);
		var below = ui.Root.AddButton("B", 0, 0, 160, 90);
		var panel = ui.Root.AddPanel("free", 0, 0, 100, 60);
		panel.SetStyle("padding", "0");
		var off = panel.AddButton("Off", 0, 0, 40, 20);
		off.Enabled = false;
		var gone = panel.AddButton("Go", 50, 0, 40, 20);
		foreach (var (x, y) in new[] { (20, 10), (20, 50) }) {
			ClickAt(e, ui, x, y);
			Assert.True(ui.Busy);
			e.Frame(ui.Update);
			Assert.False(below.Clicked || off.Clicked);
		}
		ClickAt(e, ui, 130, 50);
		e.Frame(ui.Update);
		Assert.True(below.Clicked);
		gone.OnClick = panel.Remove;
		ClickAt(e, ui, 70, 10);
		e.Frame(ui.Update);
		Assert.True(gone.Clicked);
		e.Frame(ui.Update);
		Assert.False(gone.Clicked);
		below.Remove();
		// a slider keeps the mouse until it is let go
		ui.Root.AddSlider("", 0, 1, 0, 0, 0, 0, 160, 20);
		e.Input.FeedMouse(60, 10);
		e.Input.FeedMouseButton("left", true);
		e.Frame(ui.Update);
		e.Input.FeedMouse(60, 70);
		e.Frame(ui.Update);
		Assert.True(ui.Busy);
		e.Input.FeedMouseButton("left", false);
		e.Frame(ui.Update);
		Assert.False(ui.Busy);
	}

	[Fact]
	public void LabelsGrowAndWindowsStartAtTheTop() {
		using var e = Shared.Open();
		using var ui = new Ui(e);
		var p = ui.Root.AddPanel("column", 0, 0);
		p.SetStyle("padding", "0");
		var l = p.AddLabel("1");
		var after = p.AddButton("B");
		after.SetStyle("row", "20");
		after.SetStyle("padding", "0");
		e.Frame(ui.Update);
		float y = after.Area.Y, w = p.Area.Width;
		l.Text = "1000000 points";
		e.Frame(ui.Update);
		Assert.True(p.Area.Width > w);
		Assert.Equal(y, after.Area.Y);    // still one line
		l.Text = "1";
		e.Frame(ui.Update);
		Assert.Equal(w, p.Area.Width);
		p.Width = 60;
		l.Text = "one two three four";
		e.Frame(ui.Update);
		Assert.True(after.Area.Y > y);

		ui.Root.Clear();
		var window = ui.Window("", 120, 70);
		var all = Enumerable.Range(0, 12).Select(i => { var b = window.AddButton("B" + i); b.Height = 20; return b; }).ToList();
		window.Open();
		all[11].Focus();
		e.Frame(ui.Update);
		Assert.InRange(all[11].Area.Bottom, 0, window.Area.Bottom);
		window.Close();
		window.Open();
		e.Frame(ui.Update);
		Assert.Same(all[0], ui.Focused);
		Assert.InRange(all[0].Area.Y, window.Area.Y, window.Area.Bottom);
		// added and focused in the same frame
		var late = window.AddButton("Late");
		late.Focus();
		e.Frame(ui.Update);
		Assert.InRange(late.Area.Y, window.Area.Y, window.Area.Bottom - 1);
	}

	[Fact]
	public void TheWheelTurnedElsewhereIsNotMeantForAList() {
		using var e = Shared.Open();
		using var ui = new Ui(e);
		var list = ui.Root.AddList(60, 0, 100, 50);
		list.SetStyle("row", "20");
		for (int i = 0; i < 40; i++) list.Add("Row " + i);
		Rest(e, ui);
		for (int i = 0; i < 9; i++) { e.Input.FeedWheel(0, -1); e.Frame(ui.Update); }
		ClickAt(e, ui, 90, 12);
		e.Frame(ui.Update);
		Assert.Equal(0, list.Index);
		for (int i = 0; i < 9; i++) { e.Input.FeedWheel(0, -1); e.Frame(ui.Update); }
		ClickAt(e, ui, 90, 12);
		e.Frame(ui.Update);
		Assert.InRange(list.Index, 8, 10);
	}

	[Fact]
	public void ATextIsLeftWithoutTheKeyboardToo() {
		using var e = Shared.Open();
		using var ui = new Ui(e);
		// a button of the mouse in place of a gamepad
		e.Input.Bind("ui_accept", "key:Return", "mouse:right");
		e.Input.Bind("ui_down", "key:Down", "mouse:middle");
		var box = ui.Root.AddTextBox("a", 0, 0, 150, 20);
		var next = ui.Root.AddButton("N", 0, 40, 150, 20);
		void Tap2(string button) { e.Input.FeedMouseButton(button, true); e.Frame(ui.Update); e.Input.FeedMouseButton(button, false); e.Frame(ui.Update); }
		box.Focus();
		e.Frame(ui.Update);
		Tap2("right");
		Assert.True(box.Writing);
		e.Input.FeedMouseButton("right", true);
		e.Frame(ui.Update);
		Assert.True(box.Clicked && !box.Writing);
		e.Input.FeedMouseButton("right", false);
		e.Frame(ui.Update);
		Tap2("right");
		Assert.True(box.Writing);
		Tap2("middle");
		Assert.False(box.Writing);
		Assert.Same(next, ui.Focused);
		// a letter of two places stays whole behind dots
		box.Secret = true;
		foreach (int x in Enumerable.Range(14, 40)) {
			box.Text = "😀😀";
			ClickAt(e, ui, x, 10);
			e.Frame(ui.Update);
			Tap(e, ui, "Backspace");
			e.Frame(ui.Update);
			Assert.True(box.Text is "😀" or "😀😀", x.ToString());
		}
	}

	[Fact]
	public void WritesTexts() {
		using var e = Shared.Open();
		using var ui = new Ui(e);
		var box = ui.Root.AddTextBox("", 0, 0, 150, 30);
		box.MaxLength = 6;
		ClickAt(e, ui, 20, 15);
		Assert.True(box.Writing && ui.Writing);
		e.Frame(ui.Update);
		e.Input.FeedText("añ😀d");
		e.Frame(ui.Update);
		Assert.Equal(("añ😀d", true), (box.Text, box.Changed));
		Tap(e, ui, "Left");
		e.Frame(ui.Update);
		Tap(e, ui, "Backspace");           // the whole face
		Assert.Equal("añd", box.Text);
		e.Frame(ui.Update);
		e.Input.Clipboard = "xyz123";
		e.Input.FeedKey("LeftControl", true);
		Tap(e, ui, "V");
		e.Input.FeedKey("LeftControl", false);
		Assert.Equal("añxyzd", box.Text);
		e.Frame(ui.Update);
		Tap(e, ui, "Return");
		Assert.True(box.Clicked && !box.Writing);
	}

	[Fact]
	public void ListsAndPanelsScroll() {
		using var e = Shared.Open();
		using var ui = new Ui(e);
		var list = ui.Root.AddList(0, 0, 150, 50);
		list.SetStyle("row", "20");
		for (int i = 0; i < 20; i++) list.Add("Row " + i);
		list.Index = 15;
		e.Frame(ui.Update);
		ClickAt(e, ui, 40, 40);
		e.Frame(ui.Update);
		Assert.InRange(list.Index, 14, 15);   // the marked row was in sight
		list.Index = 0;
		Rest(e, ui);
		list.Focus();
		for (int i = 0; i < 12; i++) { Tap(e, ui, "Down"); e.Frame(ui.Update); }
		Assert.Equal(11, list.Index);      // the first press only shows the focus
		Assert.Throws<ArgumentOutOfRangeException>(() => list.Row(20));
		ClickAt(e, ui, 40, 25);
		e.Frame(ui.Update);
		Assert.True(list.Clicked);
		Assert.InRange(list.Index, 9, 11);
		int was = list.Index;
		for (int i = 0; i < 15; i++) { e.Input.FeedWheel(0, 1); e.Frame(ui.Update); }
		ClickAt(e, ui, 40, 12);
		e.Frame(ui.Update);
		Assert.Equal((0, true), (list.Index, was > 0));

		ui.Root.Clear();
		var p = ui.Root.AddPanel("column", 0, 0, 160, 90);
		p.SetStyle("padding", "5");
		var all = Enumerable.Range(0, 8).Select(i => { var b = p.AddButton("B" + i); b.Height = 20; return b; }).ToList();
		e.Frame(ui.Update);
		Rest(e, ui);
		for (int i = 0; i < 8; i++) { Tap(e, ui, "Down"); e.Frame(ui.Update); }
		Assert.Same(all[7], ui.Focused);
		ClickAt(e, ui, 80, 75);            // the last one was scrolled into view
		e.Frame(ui.Update);
		Assert.True(all[7].Clicked);
	}

	[Theory, MemberData(nameof(EngineTests.Graphics), MemberType = typeof(EngineTests))]
	public void StylesAreDrawn(GraphicsKind graphics) {
		using var e = Shared.Open(graphics);
		using var ui = new Ui(e);
		ui.LoadStyle("""{ "shadow_size": 0, "line_width": 0, "radius": 10, "button": { "fill": "#FF0000", "fill_low": "#FF0000" } }""");
		var b = ui.Root.AddButton("", 10, 10, 60, 40);
		var c = ui.Root.AddButton("", 80, 10, 60, 40);
		c.SetStyle("fill", "#00FF00");
		c.SetStyle("fill_low", "#0000FF");
		var at = e.Picture(() => { ui.Update(); ui.Draw(); });
		Assert.Equal((255, 0, 0), at(40, 30));
		Assert.Equal((0, 0, 0), at(11, 11));       // round corner
		Assert.Equal((255, 0, 0), at(11, 30));
		Assert.True(at(110, 12).g > 200 && at(110, 47).b > 200);
		Assert.Equal("#FF0000FF", ui.GetStyle("button.fill"));
		Assert.Equal("#00000000", ui.GetStyle("label.fill_low"));
		ui.SetStyle("toggle.fill", "#123456");
		Assert.Equal("#123456FF", ui.GetStyle("toggle.fill_low"));
		Assert.Throws<ArgumentException>(() => ui.SetStyle("filling", "#FFFFFF"));
		Assert.Throws<ArgumentException>(() => ui.SetStyle("button.radius", "wide"));
		Assert.Throws<ArgumentException>(() => ui.SetStyle("fill", "red"));
	}

	[Fact]
	public void TextsCurvesColoursAndQuietMusic() {
		string folder = Shared.NewFolder();
		Directory.CreateDirectory(Path.Combine(folder, "lang", "fr"));
		File.WriteAllText(Path.Combine(folder, "lang", "en.json"), """{ "menu": { "start": "Start {0}" }, "tips": ["One", "Two"], "a.b": "flat" }""");
		File.WriteAllText(Path.Combine(folder, "lang", "fr", "menu.json"), """{ "start": "Jouer {0}" }""");
		File.WriteAllText(Path.Combine(folder, "title_fr.png"), "");
		using var e = Shared.Open(assets: folder);
		var l = e.Languages;
		l.Use("en");
		Assert.Equal("en fr", string.Join(' ', l.Ids));
		Assert.Equal(("Start 1", "Two", "flat", "none", 2, 0), (l.Text("menu.start", 1), l.Text("tips.2"), l.Text("a.b"), l.Text("none"), l.Count("tips"), l.Count("none")));
		Assert.True(l.Use("fr"));
		Assert.False(l.Use("de"));
		Assert.Equal(("Jouer 1", "Two", "fr"), (l.Text("menu.start", 1), l.Text("tips.2"), e.Settings.Get("opdk.language", "")));
		using var assets = new Assets(folder);
		Assert.Equal(("title_fr.png", "other.png"), (l.FileFor("title.png", assets.Exists), l.FileFor("other.png", assets.Exists)));

		foreach (string curve in new[] { "linear", "smooth", "out_quad", "inBack", "INOUT_SINE", "out_elastic", "in_bounce", "outin_cubic" })
			Assert.Equal((0, 1), (Math.Round(Ease.At(curve, -1), 6), Math.Round(Ease.At(curve, 2), 6)));
		Assert.Equal(0.75, Ease.At("out_quad", 0.5), 6);
		Assert.Throws<ArgumentException>(() => Ease.At("out", 0.5));
		Assert.Throws<ArgumentException>(() => Ease.At("in_3", 0.5));
		var c = ColorMath.FromText("#3366CC80");
		foreach (var back in new[] { ColorMath.FromHsv(ColorMath.ToHsv(c).h, ColorMath.ToHsv(c).s, ColorMath.ToHsv(c).v, c.Alpha), ColorMath.FromHsl(ColorMath.ToHsl(c).h, ColorMath.ToHsl(c).s, ColorMath.ToHsl(c).l, c.Alpha) })
			Assert.Equal(0x3366CC80u, ColorMath.ToNumber(back));
		Assert.Equal((0xFFFFFF80u, 0x00000080u), (ColorMath.ToNumber(ColorMath.Lighten(c, 1)), ColorMath.ToNumber(ColorMath.Darken(c, 1))));

		e.Volume["music"] = 0.5;
		e.Volume.Duck("music", 0.2, 0.1);
		e.Frame();
		double early = VolumeGroup.Of("music").Total;
		for (int i = 0; i < 10; i++) e.Frame();
		Assert.True(early > 0.1);
		Assert.Equal((0.1, 0.5), (Math.Round(VolumeGroup.Of("music").Total, 6), e.Volume["music"]));
		e.Volume.Duck("music", 1, 0);
		Assert.Equal(0.5, VolumeGroup.Of("music").Total, 6);
		Assert.Equal(("Enter", "Pad A", "Num 5", "3", "Mouse left"), (Input.NameOf("key:Return"), Input.NameOf("pad:A"), Input.NameOf("key:NumberPad5"), Input.NameOf("key:3"), Input.NameOf("mouse:left")));
	}
}
