using ManagedBass;

namespace OpDk;

internal interface ISoundDevice : ISoundClock, IDisposable {
	int nMasterVolume { get; set; }
	long OutputDelay { get; }
	long BufferSize { get; }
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
