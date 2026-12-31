namespace OpDk;

/// <summary>What the program around the engine decides. Every value has to be given: a missing one does not
/// compile, and using the engine before <see cref="Current"/> is set is an error.</summary>
public sealed class EngineHost {
	private static EngineHost? _current;
	public static EngineHost Current {
		get => _current ?? throw new InvalidOperationException("EngineHost.Current is not set");
		set => _current = value;
	}

	/// <summary>false: textures from files and text are null (no graphics device yet).</summary>
	public required Func<bool> Running { get; init; }
	/// <summary>0 = auto, 1 low .. 4 ultra.</summary>
	public required Func<int> Quality3D { get; init; }
	/// <summary>Seconds since the last frame.</summary>
	public required Func<double> DeltaTime { get; init; }
	public required Func<int> FramesPerSecond { get; init; }
	public required Func<CInputManager?> Input { get; init; }
	/// <summary>true: keys and mouse read as not pressed.</summary>
	public required Func<bool> InputBlocked { get; init; }
	/// <summary>Time stamp of input events in ms, 0 = none.</summary>
	public required Func<long> InputClock { get; init; }
	public required Func<ISoundPart?> Sound { get; init; }
	public required Func<bool> NetworkAllowed { get; init; }

	public required Func<string> AppFolder { get; init; }
	/// <summary>The writable place of a path.</summary>
	public required Func<string, string> WritePath { get; init; }
	/// <summary>Folder of data shared by all scripts, from a relative path.</summary>
	public required Func<string, string> SharedDataPath { get; init; }

	public required Func<int, CFontRenderer.FontStyle, CCachedFontRenderer> MainFont { get; init; }
	public required Func<int, CFontRenderer.FontStyle, CCachedFontRenderer> BoxFont { get; init; }
	public required Func<string, int, CFontRenderer.FontStyle, CCachedFontRenderer> NamedFont { get; init; }

	public required Action<string> Error { get; init; }
	public required Action<string> Warning { get; init; }
	public required Func<bool> LogAllocations { get; init; }

	/// <summary>true, after telling the author, when the running script may not write.</summary>
	public required Func<string, bool> WriteBlocked { get; init; }
	/// <summary>Keeps a texture under a key for other scripts.</summary>
	public required Action<string, Texture> ShareTexture { get; init; }
	/// <summary>Names of textures for the memory report.</summary>
	public required Func<IEnumerable<(CTexture? texture, string owner)>> TextureOwners { get; init; }
}
