namespace OpDk;

/// <summary>Sound through BASS.</summary>
public sealed class BassSound : ISoundPart, IDisposable {
	private SoundManager? _own;

	/// <summary>The sound part of a game of its own, for <see cref="GameInfo.Sound"/>.</summary>
	public static BassSound Start(GameInfo info) {
		NativeFiles.Resolve(typeof(ManagedBass.Bass).Assembly);
		NativeFiles.Resolve(typeof(ManagedBass.Mix.BassMix).Assembly);
		NativeFiles.Resolve(typeof(ManagedBass.Fx.BassFx).Assembly);
		NativeFiles.Resolve(typeof(ManagedBass.Opus.BassOpus).Assembly);
		SoundManager? manager = null;
		var part = new BassSound { Manager = () => manager, FullPath = path => path, HoldsNewMusic = () => false };
		manager = new SoundManager(null!, OperatingSystem.IsWindows() ? ESoundDeviceType.SharedWASAPI : ESoundDeviceType.Bass, 15, 0, 0, 0, false);
		part._own = manager;
		if (info.Hidden) SoundManager.MuteMasterOutput();
		return part;
	}
	public void Dispose() => _own?.Dispose();

	private static BassSound? _host;
	internal static BassSound Host => _host ?? throw new InvalidOperationException("BassSound is not set up");

	public required Func<SoundManager?> Manager { get; init; }
	/// <summary>The full path of a sound file.</summary>
	public required Func<string, string> FullPath { get; init; }
	/// <summary>true: music started now waits until <see cref="CSystemSound.ReleaseHeld"/>.</summary>
	public required Func<bool> HoldsNewMusic { get; init; }

	public BassSound() { _host = this; }

	public ILoadedSound Load(string path, ESoundGroup group, bool holdExempt) {
		var s = new CSystemSound(path, false, false, false, group) { HoldExempt = holdExempt };
		s.tLoading();
		return s;
	}
	public IStreamedSound Stream(int frequency, int channels, double seconds, SampleReader read, ESoundGroup group)
		=> Manager()!.tCreateUserSound(frequency, channels, seconds, read, group);

	public int Count => CSound.SoundInstances.Count;
	public IEnumerable<(long queued, long pinned, long decoded, string? file)> Sizes()
		=> CSound.GetAllSoundsSnapshot().Select(s => { var z = s.StreamBytes(); return (z.queued, z.pinned, z.decoded, s.FileName); });
}
