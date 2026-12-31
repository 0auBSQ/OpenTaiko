using OpDk;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace OpDkTests;

// an engine without a window, and the picture of a frame
internal static class Shared {
	internal static string NewFolder() => Directory.CreateTempSubdirectory("opdk").FullName;

	// OPDK_GRAPHICS: the only kind this computer has
	internal static readonly string Only = Environment.GetEnvironmentVariable("OPDK_GRAPHICS");
	private static GraphicsKind Usual => Enum.TryParse<GraphicsKind>(Only, true, out var kind) ? kind : GraphicsKind.Default;

	internal static Engine Open(GraphicsKind graphics = GraphicsKind.Default, string user = null, string assets = "", List<string> log = null, bool errorScreen = true)
		=> Engine.OpenOffscreen(new GameInfo("test", 160, 90) {
			Graphics = graphics == GraphicsKind.Default ? Usual : graphics, FrameStep = 1.0 / 60, UserFolder = user ?? NewFolder(), AssetFolder = assets, Hidden = true,
			ErrorScreen = errorScreen, Log = (level, text) => { if (level != "info") log?.Add($"{level}: {text}"); },
		});

	internal static void Frame(this Engine e, Action draw = null) {
		Assert.True(e.BeginFrame());
		draw?.Invoke();
		e.EndFrame();
	}

	internal static Func<int, int, (int r, int g, int b)> Picture(this Engine e, Action draw) {
		byte[] all = null;
		int width = 0;
		e.Capture((rgba, w, h) => (all, width) = (rgba, w));
		e.Frame(draw);
		Assert.NotNull(all);
		return (x, y) => (all[(y * width + x) * 4], all[(y * width + x) * 4 + 1], all[(y * width + x) * 4 + 2]);
	}
}
