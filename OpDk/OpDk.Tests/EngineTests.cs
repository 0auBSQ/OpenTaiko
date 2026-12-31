using System.Drawing;
using System.Numerics;
using OpDk;
using SkiaSharp;

namespace OpDkTests;

public class EngineTests {
	private static readonly Color4 Red = new(1, 0, 0, 1), Green = new(0, 1, 0, 1);

	public static IEnumerable<object[]> Graphics() {
		if (Shared.Only == null) yield return [GraphicsKind.OpenGL];
		if (OperatingSystem.IsWindows()) yield return [GraphicsKind.Direct3D11];
	}

	[Theory, MemberData(nameof(Graphics))]
	public void ShapesClipsAndView(GraphicsKind graphics) {
		using var e = Shared.Open(graphics);
		var at = e.Picture(() => {
			e.Painter.Rectangle(10, 20, 30, 10, Red);
			e.Painter.Circle(100, 45, 10, Green);
			e.Painter.Clip(0, 0, 20, 90);
			e.Painter.Rectangle(0, 60, 160, 10, Red);
			e.Painter.ClearClip();
			e.Painter.View(1000, 1000, 2);
			e.Painter.Rectangle(999, 990, 2, 2, Red);
		});
		Assert.Equal((255, 0, 0), at(11, 21));
		Assert.Equal((255, 0, 0), at(38, 28));
		Assert.Equal((0, 0, 0), at(42, 25));
		Assert.Equal((0, 255, 0), at(100, 45));
		Assert.Equal((0, 0, 0), at(92, 37));
		Assert.Equal((255, 0, 0), at(5, 65));
		Assert.Equal((0, 0, 0), at(25, 65));
		Assert.Equal((255, 0, 0), at(80, 27));
	}

	[Fact]
	public void SpritesKeepTheOrderOfTheCalls() {
		string folder = Shared.NewFolder();
		using (var bmp = new SKBitmap(4, 2)) {
			bmp.Erase(SKColors.Red);
			for (int y = 0; y < 2; y++) for (int x = 2; x < 4; x++) bmp.SetPixel(x, y, SKColors.Blue);
			using var file = File.Create(Path.Combine(folder, "two.png"));
			bmp.Encode(file, SKEncodedImageFormat.Png, 100);
		}
		using var e = Shared.Open(assets: folder);
		using var assets = new Assets(folder);
		var two = assets.Texture("two.png");
		for (int i = 0; i < 50 && !two.Ready; i++) { Thread.Sleep(5); e.Frame(() => two.Draw(0, 0)); }
		Assert.True(two.Ready);
		var sheet = new SpriteSheet(two, 2, 2);
		Assert.Equal(2, sheet.Count);
		var at = e.Picture(() => {
			var p = e.Painter;
			p.Draw(new Sprite(two, 10, 10) { ScaleX = 5, ScaleY = 5 });
			p.Draw(new Sprite(two, 40, 10) { ScaleX = 5, ScaleY = 5, FlipX = true });
			p.Draw(new Sprite(two, 80, 20) { ScaleX = 5, ScaleY = 5, Part = sheet[1], OriginX = 0.5f, OriginY = 0.5f });
			p.Draw(new Sprite(two, 120, 40) { ScaleX = 5, ScaleY = 5, Angle = 90 });
			// an old draw between two new ones
			p.Rectangle(0, 60, 40, 20, Red);
			two.SetColor(0, 0, 1);
			two.SetScale(5, 5);
			two.Draw(20, 60);
			p.Rectangle(30, 60, 5, 5, Green);
		});
		Assert.Equal((255, 0, 0), at(12, 12));
		Assert.Equal((0, 0, 255), at(27, 12));
		Assert.Equal((0, 0, 255), at(42, 12));
		Assert.Equal((255, 0, 0), at(57, 12));
		Assert.Equal((0, 0, 255), at(76, 16));
		Assert.Equal((0, 0, 0), at(74, 16));
		Assert.Equal((255, 0, 0), at(122, 38));    // turned to the left: the first half lies below
		Assert.Equal((0, 0, 255), at(122, 22));
		Assert.Equal((255, 0, 0), at(5, 65));
		Assert.Equal((0, 0, 0), at(22, 65));       // red times blue
		Assert.Equal((0, 255, 0), at(32, 62));
	}

	[Fact]
	public void ShapesAreDrawnTogether() {
		using var e = Shared.Open();
		e.Frame(() => { for (int i = 0; i < 1000; i++) e.Painter.Rectangle(i % 160, i / 20, 1, 1, Red); });
		Assert.Equal(1, e.Painter.DrawCalls);
	}

	private sealed class Steps : Scene {
		public readonly List<string> Log = [];
		public bool Below, Fails;
		public int Fixed;
		public double Time;
		public override bool RunsBelow => Below;
		public override bool ShowsBelow => true;
		public override void Load() => Log.Add("load");
		public override void FixedUpdate(float dt) => Fixed++;
		public override void Update(float dt) { Time += dt; if (Fails) throw new InvalidOperationException("broken"); }
		public override void Draw() => Log.Add("draw");
		public override void Covered() => Log.Add("covered");
		public override void Uncovered() => Log.Add("uncovered");
		public override void Unload() => Log.Add("unload");
	}

	[Fact]
	public void ScenesRunInSteps() {
		using var e = Shared.Open();
		Steps game = new(), menu = new();
		e.Scenes.Push(game);
		for (int i = 0; i < 61; i++) e.Frame();
		Assert.Equal(60, game.Fixed);
		Assert.Equal(1, game.Time, 3);
		e.Speed = 0.5f;
		for (int i = 0; i < 60; i++) e.Frame();
		Assert.Equal(90, game.Fixed);
		e.Speed = 1;
		game.Log.Clear();
		e.Scenes.Push(menu);
		e.Frame();
		Assert.Equal(90, game.Fixed);
		Assert.Equal(["covered", "draw"], game.Log);
		e.Scenes.Pop();
		e.Frame();
		Assert.Equal(["load", "draw", "unload"], menu.Log);
		Assert.Equal(["covered", "draw", "uncovered", "draw"], game.Log);
		e.Paused = true;
		int before = game.Fixed;
		for (int i = 0; i < 10; i++) e.Frame();
		Assert.Equal(before, game.Fixed);
		e.Dispose();
		Assert.Equal("unload", game.Log[^1]);
	}

	[Fact]
	public void ErrorsStopTheScenesOnly() {
		var log = new List<string>();
		using (var e = Shared.Open(log: log)) {
			var scene = new Steps { Fails = true };
			e.Scenes.Push(scene);
			var at = e.Picture(null);
			Assert.IsType<InvalidOperationException>(e.Failure);
			Assert.NotEqual((0, 0, 0), at(1, 1));
			Assert.Contains(log, l => l.Contains("broken"));
			scene.Fails = false;
			e.ClearFailure();
			e.Frame();
			Assert.Null(e.Failure);
		}
		using var plain = Shared.Open(errorScreen: false);
		plain.Scenes.Push(new Steps { Fails = true });
		Assert.Throws<InvalidOperationException>(() => plain.BeginFrame());
	}

	[Fact]
	public void OneEngineAtATime() {
		using (Shared.Open()) Assert.Throws<InvalidOperationException>(() => Shared.Open());
		using var next = Shared.Open();
		next.Frame();
		next.Quit();
		Assert.False(next.BeginFrame());
	}

	[Fact]
	public void ActionsFromKeysAndMouse() {
		using var e = Shared.Open();
		var i = e.Input;
		i.LoadActions("""{ "jump": ["key:Space", "mouse:left"], "move": ["-key:Left", "key:Right", "pad:LeftX"] }""");
		Assert.Throws<ArgumentException>(() => i.Bind("bad", "key:NoSuchKey"));
		Assert.Throws<ArgumentException>(() => i.Pressed("nothing"));
		i.FeedKey("Space", true);
		i.FeedKey("Left", true);
		i.FeedText("hé");
		e.Frame();
		Assert.True(i.Pressed("jump") && i.Pressing("jump"));
		Assert.Equal(-1f, i.Axis("move"));
		Assert.Equal("hé", i.Typed);
		Assert.Equal("key:Space", i.AnyPressed());
		e.Frame();
		Assert.False(i.Pressed("jump"));
		Assert.True(i.Pressing("jump"));
		i.FeedKey("Space", false);
		i.FeedKey("Right", true);
		e.Frame();
		Assert.True(i.Released("jump"));
		Assert.Equal(0f, i.Axis("move"));
		// down and up within one frame
		i.FeedMouseButton("left", true);
		i.FeedMouseButton("left", false);
		i.FeedMouse(80, 45);
		e.Frame();
		Assert.True(i.Pressed("jump"));
		Assert.Equal((80.0, 45.0), i.GetMouseXY());
		e.Frame();
		Assert.False(i.Pressing("jump"));
	}

	[Fact]
	public void SettingsAndSavesSurviveDamage() {
		string user = Shared.NewFolder();
		using (var e = Shared.Open(user: user)) {
			e.Input.Bind("jump", "key:Space");
			e.Input.Bind("jump", "key:W", "pad:B");
			e.Input.WriteTo(e.Settings, "jump");
			e.Volume["music"] = 0.25;
			e.Volume.WriteTo(e.Settings);
			e.Settings.Set("name", "Ann");
			e.Saves.Write("one", "first");
			e.Saves.Write("one", "second");
			Assert.Throws<ArgumentException>(() => e.Saves.Write("../out", ""));
		}
		File.AppendAllText(Path.Combine(user, "saves", "one.save"), "x");
		var log = new List<string>();
		using (var e = Shared.Open(user: user, log: log)) {
			e.Input.Bind("jump", "key:Space");
			e.Input.ReadFrom(e.Settings);
			Assert.Equal("key:W pad:B", string.Join(" ", e.Input.Bindings("jump")));
			e.Volume.ReadFrom(e.Settings, "music");
			Assert.Equal(0.25, e.Volume["music"]);
			Assert.Equal("Ann", e.Settings.Get("name", ""));
			Assert.Equal(5, e.Settings.Get("name", 5));
			Assert.Equal("first", e.Saves.Read("one"));
			Assert.Contains(log, l => l.Contains("damaged"));
			e.Saves.Version = 3;
			e.Saves.AddStep(1, t => t + "+2");
			e.Saves.AddStep(2, t => t + "+3");
			Assert.Equal("first+2+3", e.Saves.Read("one"));
			Assert.Equal(["one"], e.Saves.Slots);
			e.Saves.Version = 2;
			Assert.Throws<InvalidDataException>(() => e.Saves.Read("one"));
		}
	}

	[Fact]
	public void FilesOfTheGameOnly() {
		string folder = Shared.NewFolder();
		File.WriteAllText(Path.Combine(folder, "Text.txt"), "hello");
		using var e = Shared.Open(assets: folder);
		using var assets = new Assets(folder);
		Assert.Equal("hello", assets.Text("Text.txt"));
		Assert.Throws<ArgumentException>(() => assets.Text("../x.txt"));
		Assert.Throws<ArgumentException>(() => assets.Path(Path.GetTempPath()));
		Assert.Throws<FileNotFoundException>(() => assets.Texture("none.png"));
	}

	[Fact]
	public void TextAndA3DScene() {
		var log = new List<string>();
		using var e = Shared.Open(log: log);
		using var assets = new Assets(e.AssetFolder);
		var font = assets.GlyphFont(20);
		var scene = assets.Scene3D(80, 80);
		int thing = scene.NewObject();
		scene.ObjAddQuadFlat(thing, -1, -1, 4, 1, -1, 4, 1, 1, 4, -1, 1, 4);
		scene.ObjSetColor(thing, 1, 0.1, 0.1);
		scene.ObjSetLit(thing, false);
		var at = e.Picture(() => {
			e.Painter.Rectangle(80, 0, 80, 80, Green);
			scene.Render();
			e.Painter.Draw(scene, 0, 0);
			e.Painter.Text(font, "MMM", 84, 20);
		});
		Assert.Empty(log);
		Assert.Equal((0, 255, 0), at(158, 5));
		Assert.NotEqual(at(2, 2), at(40, 40));
		bool ink = false;
		for (int x = 84; x < 150; x++) for (int y = 20; y < 70; y++) ink |= at(x, y) != (0, 255, 0);
		Assert.True(ink);
	}

	// the context of a closed engine must leave its thread
	[Fact]
	public void EnginesOnOtherThreads() {
		var seen = new List<(int, int, int)>();
		for (int i = 0; i < 6; i++) {
			var thread = new Thread(() => {
				using var e = Shared.Open();
				seen.Add(e.Picture(() => e.Painter.Rectangle(0, 0, 80, 90, Red))(10, 10));
			});
			thread.Start();
			thread.Join();
		}
		Assert.Equal(Enumerable.Repeat((255, 0, 0), 6), seen);
	}

	[Fact]
	public void ShapesTouch() {
		RectangleF a = new(0, 0, 10, 10), b = new(8, 2, 10, 10);
		Assert.True(Overlap.Rectangles(a, b));
		Assert.False(Overlap.Rectangles(a, new(10, 0, 5, 5)));
		Assert.Equal(new Vector2(-2, 0), Overlap.PushOut(a, b));
		Assert.True(Overlap.CircleRectangle(new(12, 5), 3, a));
		Assert.False(Overlap.CircleRectangle(new(13, 13), 4, a));
		Assert.True(Overlap.PointPolygon(new(1, 1), [new(0, 0), new(5, 0), new(0, 5)]));
		Assert.False(Overlap.PointPolygon(new(4, 4), [new(0, 0), new(5, 0), new(0, 5)]));
		Assert.Equal(new Vector2(5, 5), Overlap.Lines(new(0, 0), new(10, 10), new(0, 10), new(10, 0)));
		var walk = Animation.Of(2, 4, 10);
		Assert.Equal(new[] { 2, 3, 4, 2 }, new[] { 0f, 0.11f, 0.25f, 0.31f }.Select(walk.At).ToArray());
	}

	private sealed class Short(int frames) : Scene {
		public int Drawn;
		public bool Moved;
		public override void Load() => Moved = Environment.CurrentManagedThreadId == Game.MainThreadID;
		public override void Draw() { if (++Drawn == frames) Engine.Quit(); }
	}

	[Fact]
	public void AWindowWithItsOwnLoop() {
		var scene = new Short(5);
		Assert.True(Engine.Run(new GameInfo("test", 160, 90) { Hidden = true, UserFolder = Shared.NewFolder() }, scene));
		Assert.Equal(5, scene.Drawn);
		Assert.True(scene.Moved);
		Assert.Null(Engine.Current);
	}

	private sealed class Failing : Scene {
		public override void Load() => throw new InvalidOperationException("no");
	}
	[Fact]
	public void AHiddenRunEndsWithTheFirstError() {
		Assert.False(Engine.Run(new GameInfo("test", 160, 90) { Hidden = true, UserFolder = Shared.NewFolder(), Log = (_, _) => { } }, new Failing()));
		Assert.Null(Engine.Current);
	}

	[Fact]
	public void SettingsKeepTextsThatLookLikeDates() {
		string user = Shared.NewFolder();
		using (var e = Shared.Open(user: user)) e.Settings.Set("last", "2026-12-31T10:00:00");
		using (var e = Shared.Open(user: user)) Assert.Equal("2026-12-31T10:00:00", e.Settings.Get("last", ""));
	}

	[Fact]
	public void ShadersAreKeptForTheNextStart() {
		const string vertex = "#version 300 es\nvoid main() { gl_Position = vec4(0.0, 0.0, 0.0, 1.0); }";
		const string fragment = "#version 300 es\nprecision mediump float; out vec4 c; void main() { c = vec4(0.25); }";
		string user = Shared.NewFolder(), folder = Path.Combine(user, "shaders");
		using (Shared.Open(user: user)) {
			if (!GraphicsInfo.ProgramBinary) return;
			ShaderHelper.CreateShaderProgramFromSource(vertex, fragment);
			for (int i = 0; i < 200 && Directory.GetFiles(folder, "*.bin").Length == 0; i++) Thread.Sleep(10);
		}
		Assert.False(ShaderCache.Enabled);
		using (Shared.Open(user: user)) {
			int hits = ShaderCache.Hits;
			ShaderHelper.CreateShaderProgramFromSource(vertex, fragment);
			Assert.Equal(hits + 1, ShaderCache.Hits);
		}
	}

	[Fact]
	public void ACaptureEndsWithItsEngine() {
		bool taken = false;
		using (var e = Shared.Open()) { e.Frame(); e.Capture((_, _, _) => taken = true); }
		using (var e = Shared.Open()) { e.Frame(); e.Frame(); }
		Assert.False(taken);
	}

	[Fact]
	public void AWindowWithALoopFromOutside() {
		using var e = Engine.Open(new GameInfo("test", 160, 90) { Hidden = true, UserFolder = Shared.NewFolder() });
		var at = e.Picture(() => e.Painter.Rectangle(0, 0, 80, 90, Red));
		Assert.Equal((255, 0, 0), at(10, 10));
		Assert.Equal((0, 0, 0), at(100, 10));
	}

	[Theory]
	[InlineData(false, 100)]
	[InlineData(true, 0)]
	public void OnlyHiddenGamesAreSilent(bool hidden, int volume) {
		using var e = Engine.OpenOffscreen(new GameInfo("test", 160, 90) { Hidden = hidden, UserFolder = Shared.NewFolder(), Sound = BassSound.Start });
		if (e.Sound is not BassSound sound) return;   // a computer without sound
		Assert.Equal(volume, sound.Manager()!.nMasterVolume);
	}

	[Fact]
	public void SoundsInGroups() {
		string folder = Shared.NewFolder();
		using (var w = new BinaryWriter(File.Create(Path.Combine(folder, "beep.wav")))) {
			int n = 8000;
			w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
			w.Write(8000); w.Write(16000); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(n * 2);
			for (int i = 0; i < n; i++) w.Write((short)(Math.Sin(i * 0.3) * 8000));
		}
		using var e = Engine.OpenOffscreen(new GameInfo("test", 160, 90) { Hidden = true, UserFolder = Shared.NewFolder(), AssetFolder = folder, Sound = BassSound.Start });
		if (e.Sound == null) return;   // a computer without sound
		using var assets = new Assets(folder);
		var beep = assets.Sound("beep.wav", "noise");
		beep.SetVolume(80);
		e.Volume["noise"] = 0.5;
		beep.Play();
		for (int i = 0; i < 100 && !beep.IsPlaying; i++) { Thread.Sleep(5); e.Frame(); }
		Assert.True(beep.IsPlaying);
		Assert.Equal(1000, beep.GetDurationMs(), 1.0);
		beep.Stop();
	}
}
