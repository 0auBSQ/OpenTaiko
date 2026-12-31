namespace OpDk;

public enum GraphicsKind { Default, OpenGL, OpenGLES, Direct3D11, Vulkan, Metal }
public enum WindowKind { Window, Fullscreen, Borderless }

/// <summary>What a program tells the engine at the start.</summary>
public sealed class GameInfo {
	/// <param name="id">Short name without spaces; also the name of the user folder.</param>
	/// <param name="width">Size the game draws in; the window may have another one.</param>
	public GameInfo(string id, int width = 1280, int height = 720) {
		if (string.IsNullOrWhiteSpace(id) || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || id.Trim('.', ' ') != id)
			throw new ArgumentException($"'{id}' can't be the id of a game", nameof(id));
		if (width is < 1 or > 16384 || height is < 1 or > 16384) throw new ArgumentOutOfRangeException(nameof(width), $"{width} x {height} is no size for a game");
		(Id, Width, Height, Title) = (id, width, height, id);
	}

	public string Id { get; }
	public int Width { get; }
	public int Height { get; }
	public string Title { get; init; }
	public string Version { get; init; } = "1.0.0";
	public string Icon { get; init; } = "";

	/// <summary>Folder of the game's own files; "assets" beside the program when empty.</summary>
	public string AssetFolder { get; init; } = "";
	/// <summary>Folder for settings and saves; the system's place for this id when empty.</summary>
	public string UserFolder { get; init; } = "";
	/// <summary>Folder of the native libraries; the program's own when empty.</summary>
	public string NativeFolder { get; init; } = "";

	/// <summary>Size of the window at the start, 0 for the game's own.</summary>
	public int WindowWidth { get; init; }
	public int WindowHeight { get; init; }
	public WindowKind Window { get; init; }
	/// <summary>The window is never shown and nothing is heard.</summary>
	public bool Hidden { get; init; }
	public bool VSync { get; init; } = true;
	/// <summary>Highest frame rate without vsync, 0 for no limit.</summary>
	public int FrameLimit { get; init; }
	public GraphicsKind Graphics { get; init; }

	/// <summary>Seconds between two FixedUpdate calls.</summary>
	public double FixedStep { get; init; } = 1.0 / 60;
	/// <summary>Every frame takes this many seconds whatever the clock says, for tests and recordings; 0 = real time.</summary>
	public double FrameStep { get; init; }

	/// <summary>Makes the sound part (BassSound.Start); null for a game without sound.</summary>
	public Func<GameInfo, ISoundPart?>? Sound { get; init; }
	/// <summary>false: online rooms refuse to open.</summary>
	public bool Network { get; init; } = true;
	/// <summary>Shows an error of a scene on the screen; false throws it out of the loop.</summary>
	public bool ErrorScreen { get; init; } = true;
	/// <summary>Log lines with their level: "error", "warning" or "info".</summary>
	public Action<string, string>? Log { get; init; }
}
