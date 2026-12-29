using System.Diagnostics;
using ManagedBass;
using ManagedBass.Mix;

namespace FDK;

public partial class CSoundDeviceBASS : ISoundDevice {
	private MasterOutputLimiter? _outputLimiter;
	// Properties

	public ESoundDeviceType SoundDeviceType {
		get;
		protected set;
	}
	public long OutputDelay {
		get;
		protected set;
	}
	public long BufferSize {
		get;
		protected set;
	}

	// CSoundTimer 用に公開しているプロパティ

	public long ElapsedTimeMs {
		get {
			this.tReadClock();
			return (long)this.msPlayed;
		}
	}
	public double dbElapsedTimeMs {
		get {
			this.tReadClock();
			return this.msPlayed;
		}
	}
	public long UpdateSystemTimeMs {
		get {
			this.tReadClock();
			return this.msUpdateSystemTime;
		}
		protected set => this.msUpdateSystemTime = value;
	}
	public double dbUpdateSystemTimeMs {
		get {
			this.tReadClock();
			return this.dbmsUpdateSystemTime;
		}
	}
	public CTimer SystemTimer {
		get;
		protected set;
	}

	public long nBytesPerSec { get; protected set; }

	public float CPUUsage => (float)Bass.CPUUsage;

	// マスターボリュームの制御コードは、WASAPI/ASIOで全く同じ。
	public int nMasterVolume {
		get {
			// Direct playback (mobile) has no master mixer stream — the global stream volume is
			// the master control there.
			if (this.MixerHandle == CSound.NoMixerHandle)
				return Bass.GlobalStreamVolume / 100;
			float fVolume = 0.0f;
			bool b = Bass.ChannelGetAttribute(this.MixerHandle, ChannelAttribute.Volume, out fVolume);
			if (!b) {
				Errors be = Bass.LastError;
				Trace.TraceInformation("BASS Master Volume Get Error: " + be.ToString());
			}
			return (int)(fVolume * 100);
		}
		set {
			if (this.MixerHandle == CSound.NoMixerHandle) {
				Bass.GlobalStreamVolume = Math.Clamp(value, 0, 100) * 100;   // 0..10000
				return;
			}
			bool b = Bass.ChannelSetAttribute(this.MixerHandle, ChannelAttribute.Volume, (float)(value / 100.0));
			if (!b) {
				Errors be = Bass.LastError;
				Trace.TraceInformation("BASS Master Volume Set Error: " + be.ToString());
			}
		}
	}

	// device: -1 the system's default output; 0 BASS's silent device (the mixer runs, nothing is heard)
	public CSoundDeviceBASS(int updatePeriod, int bufferSize, int device = -1) {
		Trace.TraceInformation("Start initialization of BASS");
		this.SoundDeviceType = ESoundDeviceType.Unknown;
		this.OutputDelay = 0;
		this.UpdateSystemTimeMs = CTimer.UnusedNum;
		this.SystemTimer = new CTimer(CTimer.TimerType.GameTimeAtDraw);

		this.IsBASSSoundFree = true;

		// BASS の初期化。

		int freq = 44100;

		// Android: burst-aligned AAudio output at the device's native rate (see
		// CSoundDeviceBASS.Android.cs) — the configs must be applied BEFORE Bass.Init.
		if (OperatingSystem.IsAndroid())
			freq = ConfigureAndroidLowLatency();
		// Linux: PipeWire and PulseAudio run at 48 kHz, so asking for it saves them a resampling step
		else if (OperatingSystem.IsLinux())
			freq = 48000;

		// Desktop: configured before Bass.Init, since the device buffer (Linux) only applies to devices
		// opened afterwards; the other options are global and unchanged by the order
		bool isMobile = OperatingSystem.IsIOS() || OperatingSystem.IsAndroid();
		if (!isMobile) {
			if (!Bass.Configure(Configuration.UpdatePeriod, updatePeriod)) {
				Trace.TraceWarning($"BASS_SetConfig({nameof(Configuration.UpdatePeriod)}) failed. [{Bass.LastError}]");
			}
			if (!Bass.Configure(Configuration.UpdateThreads, 1)) {
				Trace.TraceWarning($"BASS_SetConfig({nameof(Configuration.UpdateThreads)}) failed. [{Bass.LastError}]");
			}

			Bass.Configure(Configuration.PlaybackBufferLength, bufferSize);
			if (OperatingSystem.IsLinux())
				Bass.Configure(Configuration.DeviceBufferLength, bufferSize);
			Bass.Configure(Configuration.LogarithmicVolumeCurve, true);
		}

		if (!Bass.Init(device, freq, DeviceInitFlags.Latency)) {
			// The tuned Android config can be rejected by some devices/HALs — fall back to safe
			// defaults before giving up (audio at default latency beats no audio).
			if (!(OperatingSystem.IsAndroid() && RetryAndroidDefaultInit(out freq)))
				throw new Exception(string.Format("BASS の初期化に失敗しました。(BASS_Init)[{0}]", Bass.LastError.ToString()));
			Trace.TraceWarning("BASS_Init failed with the tuned Android config; using defaults.");
		}

		// Mobile plays each sound straight through Bass.ChannelPlay: BassMix's manual
		// StreamProc→device pump produces no audio on iOS or Android (verified — the mixer runs but
		// emits pure silence and is pulled well below realtime). Desktop keeps the mixer pipeline.
		if (isMobile) {
			InitializeDirectPlayback();
			return;
		}

		// macOS outputs at the device's own rate whatever was asked: the mixers run at it too
		if (OperatingSystem.IsMacOS() && Bass.GetInfo(out var deviceInfo) && deviceInfo.SampleRate > 0)
			freq = deviceInfo.SampleRate;

		// float: 16-bit mixers cut the sum of loud sounds off before the master volume turns it down
		var flag = BassFlags.MixerNonStop | BassFlags.Decode | BassFlags.Float;   // デコードのみ＝発声しない。
		this.MixerHandle = BassMix.CreateMixerStream(freq, 2, flag);

		if (this.MixerHandle == 0) {
			Errors err = Bass.LastError;
			Bass.Free();
			this.IsBASSSoundFree = true;
			throw new Exception(string.Format("BASSミキサ(mixing)の作成に失敗しました。[{0}]", err));
		}

		// BASS ミキサーの1秒あたりのバイト数を算出。

		this.IsBASSSoundFree = false;

		var mixerInfo = Bass.ChannelGetInfo(this.MixerHandle);
		int bytesPerSample = sizeof(float);
		long mixer_BlockAlign = mixerInfo.Channels * bytesPerSample;
		this.Mixer_BytesPerSec = mixer_BlockAlign * mixerInfo.Frequency;

		// The master volume is MixerHandle's, so a second mixer plays it on the device. BASS's update thread feeds the
		// device from it, so no C# runs on the audio thread and a .NET garbage collection does not stop the sound.
		Mixer_DeviceOut = BassMix.CreateMixerStream(
			freq, 2, BassFlags.MixerNonStop | BassFlags.Float);   // float up to the device, so the limiter sees the peaks unclipped
		if (this.Mixer_DeviceOut == 0) {
			Errors errcode = Bass.LastError;
			Bass.Free();
			this.IsBASSSoundFree = true;
			throw new Exception(string.Format("BASSミキサ(最終段)の作成に失敗しました。[{0}]", errcode));
		}
		{
			bool b1 = BassMix.MixerAddChannel(this.Mixer_DeviceOut, this.MixerHandle, BassFlags.Default);
			if (!b1) {
				Errors errcode = Bass.LastError;
				Bass.Free();
				this.IsBASSSoundFree = true;
				throw new Exception(string.Format("BASSミキサ(最終段とmixing)の接続に失敗しました。[{0}]", errcode));
			};
		}
		this._outputLimiter = new MasterOutputLimiter(this.Mixer_DeviceOut);

		this.SoundDeviceType = ESoundDeviceType.Bass;

		// 出力を開始。

		if (!Bass.Start())     // 範囲外の値を指定した場合は自動的にデフォルト値に設定される。
		{
			Errors err = Bass.LastError;
			Bass.Free();
			this.IsBASSSoundFree = true;
			throw new Exception("BASS デバイス出力開始に失敗しました。" + err.ToString());
		} else {
			Bass.GetInfo(out var info);

			this.BufferSize = this.OutputDelay = info.Latency + bufferSize;//求め方があっているのだろうか…
			this.msDeviceLatency = info.Latency;

			Trace.TraceInformation("BASS デバイス出力開始:[{0}ms]", this.OutputDelay);
			Trace.TraceInformation($"BASS device: mixer {freq} Hz, device rate {info.SampleRate} Hz, latency {info.Latency} ms, minimum buffer {info.MinBufferLength} ms, buffer setting {bufferSize} ms");
		}

		if (!Bass.ChannelPlay(this.Mixer_DeviceOut, false)) {
			Errors err = Bass.LastError;
			Bass.Free();
			this.IsBASSSoundFree = true;
			throw new Exception("BASS デバイス出力開始に失敗しました。" + err.ToString());
		}
		lock (this.clockLock) this.bStarted = true;

	}

	public void tCreateSound(string strFilename, CSound sound)
		=> sound.CreateBassSound(strFilename, this.MixerHandle, deviceType: ESoundDeviceType.Bass);
	public void tCreateUserSound(int frequency, int channels, double durationSeconds, StreamProcedure proc, CSound sound)
		=> sound.CreateBassUserSound(frequency, channels, durationSeconds, this.MixerHandle, proc, ESoundDeviceType.Bass, SoundManager.bIsTimeStretch);

	#region [ Dispose-Finallizeパターン実装 ]
	//-----------------
	public void Dispose() {
		this.Dispose(true);
		GC.SuppressFinalize(this);
	}
	protected void Dispose(bool bManagedDispose) {
		this.SoundDeviceType = ESoundDeviceType.Unknown;      // まず出力停止する(Dispose中にクラス内にアクセスされることを防ぐ)
		_outputLimiter?.Dispose();
		_outputLimiter = null;
		lock (this.clockLock) this.bStarted = false;    // the clock reads no more of the mixer or of the system timer
		if (Mixer_DeviceOut != -1) {
			Bass.StreamFree(this.Mixer_DeviceOut);
		}
		if (MixerHandle != -1) {
			Bass.StreamFree(this.MixerHandle);
		}
		if (!this.IsBASSSoundFree) {
			Bass.Stop();
			Bass.Free();
		}

		if (bManagedDispose) {
			SystemTimer.Dispose();
			this.SystemTimer = null!;
		}
	}
	~CSoundDeviceBASS() {
		this.Dispose(false);
	}
	//-----------------
	#endregion

	// The clock is read when asked: the position BASS plays on the device, less the device's latency. The stamp
	// moves only with the position, so once the output stops, it tells since when it is silent.
	private void tReadClock() {
		lock (this.clockLock) {
			if (!this.bStarted) return;
			long nPlayedBytes = Bass.ChannelGetPosition(this.Mixer_DeviceOut);
			if (nPlayedBytes <= 0) return;   // not playing yet (or an error)
			double played = nPlayedBytes * 1000.0 / this.Mixer_BytesPerSec - this.msDeviceLatency;
			if (this.msUpdateSystemTime == CTimer.UnusedNum || played > this.msPlayed) {
				this.msPlayed = played;
				this.msUpdateSystemTime = this.SystemTimer.SystemTimeMs;
				this.dbmsUpdateSystemTime = this.SystemTimer.SystemTimeMs_Double;
			}
		}
	}
	private readonly object clockLock = new();
	private bool bStarted = false;
	private double msPlayed = 0;
	private long msUpdateSystemTime = CTimer.UnusedNum;
	private double dbmsUpdateSystemTime = 0;
	private int msDeviceLatency = 0;
	private long Mixer_BytesPerSec = 0;

	protected int MixerHandle = -1;
	protected int Mixer_DeviceOut = -1;
	private bool IsBASSSoundFree = true;

	//WASAPIとASIOはLinuxでは使えないので、ここだけで良し
}
