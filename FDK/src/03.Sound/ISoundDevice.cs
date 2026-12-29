using ManagedBass;

namespace FDK;

internal interface ISoundDevice : IDisposable {
	ESoundDeviceType SoundDeviceType { get; }
	int nMasterVolume { get; set; }
	long OutputDelay { get; }
	long BufferSize { get; }
	/// <summary>The sample rate the output runs at (0: not known); the window title shows it.</summary>
	int SampleRate => 0;
	/// <summary>The frames the output asks for at a time (0: not known); the window title shows it.</summary>
	int BufferFrames => 0;
	/// <summary>The delay the window title shows, in ms.</summary>
	double TitleDelayMs => BufferSize;
	long ElapsedTimeMs { get; }
	double dbElapsedTimeMs { get; }
	long UpdateSystemTimeMs { get; }
	double dbUpdateSystemTimeMs { get; }
	CTimer SystemTimer { get; }
	long nBytesPerSec { get; }

	CSound tCreateSound(string strFileName, ESoundGroup soundGroup) {
		var sound = new CSound(soundGroup);
		this.tCreateSound(strFileName, sound);
		return sound;
	}
	void tCreateSound(string strFileName, CSound sound);
	// a stream fed from code through a stream procedure (a video's audio track)
	CSound tCreateUserSound(int frequency, int channels, double durationSeconds, StreamProcedure proc, ESoundGroup soundGroup) {
		var sound = new CSound(soundGroup);
		this.tCreateUserSound(frequency, channels, durationSeconds, proc, sound);
		return sound;
	}
	// the same, made again on an existing sound (the device was rebuilt)
	void tCreateUserSound(int frequency, int channels, double durationSeconds, StreamProcedure proc, CSound sound);
}
