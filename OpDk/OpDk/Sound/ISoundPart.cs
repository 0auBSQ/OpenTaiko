namespace OpDk;

/// <summary>The part that plays sound, chosen at the start.</summary>
public interface ISoundPart {
	/// <summary>holdExempt: plays at once even while new music is held back.</summary>
	ILoadedSound Load(string path, ESoundGroup group, bool holdExempt);
	/// <summary>A sound fed by samples from code.</summary>
	IStreamedSound Stream(int frequency, int channels, double seconds, SampleReader read, ESoundGroup group);
	int Count { get; }
	/// <summary>Bytes held by each open sound.</summary>
	IEnumerable<(long queued, long pinned, long decoded, string? file)> Sizes();
}

/// <summary>A sound loaded from a file. Times in ms, volume in percent, pan from -100 to 100.</summary>
public interface ILoadedSound : IDisposable {
	void Play();
	void Resume();
	void Pause();
	void Stop();
	bool Playing { get; }
	bool Finished { get; }
	bool Loop { get; set; }
	float Pan { get; set; }
	double Volume { get; set; }
	double Speed { get; set; }
	double Length { get; }
	double Position { get; set; }
}

/// <summary>Fills a buffer with interleaved floats and returns the bytes written; runs on the sound thread.</summary>
public delegate int SampleReader(IntPtr buffer, int bytes);

public interface IStreamedSound : IDisposable {
	void Start();
	void Pause();
	void Resume();
	void Stop();
	/// <summary>Drops the samples taken but not heard yet.</summary>
	void Flush();
	/// <summary>Bytes taken but not heard yet.</summary>
	long BufferedBytes { get; }
	double Speed { set; }
	double Volume { get; set; }
}

/// <summary>The clock of an output device.</summary>
internal interface ISoundClock {
	ESoundDeviceType SoundDeviceType { get; }
	long ElapsedTimeMs { get; }
	double dbElapsedTimeMs { get; }
	long UpdateSystemTimeMs { get; }
	double dbUpdateSystemTimeMs { get; }
	CTimer SystemTimer { get; }
}
