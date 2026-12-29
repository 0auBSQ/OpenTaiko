using System.Diagnostics;
using ManagedBass;
using ManagedBass.Asio;
using ManagedBass.Mix;

namespace FDK;

/// <summary>
/// 全ASIOデバイスを列挙する静的クラス。
/// BASS_Init()やBASS_ASIO_Init()の状態とは無関係に使用可能。
/// </summary>
public static class CEnumerateAllAsioDevices {
	public static string[] GetAllASIODevices() {
		try {
			string[] bassAsioDevName = new string[BassAsio.DeviceCount];
			for (int i = 0; i < bassAsioDevName.Length; i++)
				bassAsioDevName[i] = BassAsio.GetDeviceInfo(i).Name;

			if (bassAsioDevName.Length != 0)
				return bassAsioDevName;
		} catch (Exception e) {
			Trace.TraceWarning($"Exception occured in GetAllASIODevices ({e})");
		}

		return new string[] { "None" };
	}
}

/// <summary>What an ASIO driver reports it can do: the sample rates it takes and its buffer lengths, in frames.</summary>
/// <param name="Granularity">The step between buffer lengths; -1: they go up in powers of two.</param>
public sealed record AsioDriverCaps(int[] Rates, int CurrentRate, int MinFrames, int MaxFrames, int PreferredFrames, int Granularity) {
	/// <summary>The rates the settings offer, checked against the driver when it is open.</summary>
	public static readonly int[] CommonRates = { 44100, 48000, 88200, 96000, 176400, 192000, 352800, 384000 };

	/// <summary>The driver's abilities while the game plays through it on <paramref name="device"/>; null when ASIO is
	/// not open there (opening a driver only to ask could take it from the program using it).</summary>
	public static AsioDriverCaps? OfOpenDevice(int device) {
		try {
			BassAsio.CurrentDevice = device;   // throws when this device is not open
			if (!BassAsio.GetInfo(out AsioInfo info)) return null;
			int[] rates = CommonRates.Where(rate => BassAsio.CheckRate(rate)).ToArray();
			return new AsioDriverCaps(rates, (int)BassAsio.Rate, info.MinBufferLength, info.MaxBufferLength,
				info.PreferredBufferLength, info.BufferLengthGranularity);
		} catch {
			return null;
		}
	}
}

internal class CSoundDeviceASIO : ISoundDevice {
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
	public int SampleRate => (int)this.dbFrequency;
	/// <summary>The buffer the driver plays with: the one chosen, or the driver's own when it took no other.</summary>
	public int BufferFrames => this.nBytesPerFrame > 0 ? (int)(this.nBufferBytes / this.nBytesPerFrame) : 0;
	/// <summary>The output delay the driver reports (buffer, transfer and converter), to the frame.</summary>
	public double TitleDelayMs => this.dbFrequency > 0 ? this.nOutputLatencyFrames * 1000.0 / this.dbFrequency : this.OutputDelay;
	public int ASIODevice {
		get;
		set;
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


	// マスターボリュームの制御コードは、WASAPI/ASIOで全く同じ。
	public int nMasterVolume {
		get {
			float fVolume = 0.0f;
			bool b = Bass.ChannelGetAttribute(this.hMixer, ChannelAttribute.Volume, out fVolume);
			if (!b) {
				Errors be = Bass.LastError;
				Trace.TraceInformation("ASIO Master Volume Get Error: " + be.ToString());
			} else {
				//Trace.TraceInformation( "ASIO Master Volume Get Success: " + (f音量 * 100) );

			}
			return (int)(fVolume * 100);
		}
		set {
			bool b = Bass.ChannelSetAttribute(this.hMixer, ChannelAttribute.Volume, (float)(value / 100.0));
			if (!b) {
				Errors be = Bass.LastError;
				Trace.TraceInformation("ASIO Master Volume Set Error: " + be.ToString());
			} else {
				// int n = this.nMasterVolume;
				// Trace.TraceInformation( "ASIO Master Volume Set Success: " + value );
			}
		}
	}

	// メソッド

	/// <param name="bufferSize">The buffer in ms; 0 keeps the driver's own. Not used when <paramref name="bufferFrames"/> is set.</param>
	/// <param name="sampleRate">The rate to open the driver at, in Hz; 0, or one it doesn't take, keeps its own.</param>
	/// <param name="bufferFrames">The buffer in frames; 0 uses <paramref name="bufferSize"/>.</param>
	public CSoundDeviceASIO(long bufferSize, int deviceIndex, int sampleRate = 0, int bufferFrames = 0) {
		// 初期化。

		Trace.TraceInformation("BASS (ASIO) の初期化を開始します。");
		if (DriverAbandoned)
			throw new Exception("The ASIO driver crashed or stopped answering earlier; ASIO opens again after a restart.");
		this.SoundDeviceType = ESoundDeviceType.Unknown;
		this.OutputDelay = 0;
		this.SystemTimer = new CTimer(CTimer.TimerType.GameTimeAtDraw);
		this.ASIODevice = deviceIndex;

		// BASS の設定。

		this.bIsBASSFree = true;

		if (!Bass.Configure(Configuration.UpdatePeriod, 0)) // 0:BASSストリームの自動更新を行わない。
		{
			Trace.TraceWarning($"BASS_SetConfig({nameof(Configuration.UpdatePeriod)}) failed. [{Bass.LastError.ToString()}]");
		}
		if (!Bass.Configure(Configuration.UpdateThreads, 0)) // 0:BASSストリームの自動更新を行わない。
		{
			Trace.TraceWarning($"BASS_SetConfig({nameof(Configuration.UpdateThreads)}) failed. [{Bass.LastError.ToString()}]");
		}

		// BASS の初期化。

		int nDevice = 0;      // 0:"no device" … BASS からはデバイスへアクセスさせない。アクセスは BASSASIO アドオンから行う。
		int nFrequency = 44100;   // 仮決め。最終的な周波数はデバイス（≠ドライバ）が決める。
		if (!Bass.Init(nDevice, nFrequency, DeviceInitFlags.Latency, IntPtr.Zero))
			throw new Exception(string.Format("BASS の初期化に失敗しました。(BASS_Init)[{0}]", Bass.LastError.ToString()));

		Bass.Configure(Configuration.LogarithmicVolumeCurve, true);

		//Debug.WriteLine( "BASS_Init()完了。" );
		#region [ デバッグ用: ASIOデバイスのenumerateと、ログ出力 ]
		//			CEnumerateAllAsioDevices.GetAllASIODevices();
		//Debug.WriteLine( "BassAsio.BASS_ASIO_GetDeviceInfo():" );
		//            int a, count = 0;
		//            BASS_ASIO_DEVICEINFO asioDevInfo;
		//            for ( a = 0; ( asioDevInfo = BassAsio.BASS_ASIO_GetDeviceInfo( a ) ) != null; a++ )
		//            {
		//                Trace.TraceInformation( "ASIO Device {0}: {1}, driver={2}", a, asioDevInfo.name, asioDevInfo.driver );
		//                count++; // count it
		//            }
		#endregion

		// BASS ASIO の初期化。
		AsioInfo asioInfo;
		if (BassAsio.Init(ASIODevice, AsioInitFlags.Thread))    // 専用スレッドにて起動
		{
			#region [ ASIO の初期化に成功。]
			//-----------------
			this.SoundDeviceType = ESoundDeviceType.ASIO;
			BassAsio.GetInfo(out asioInfo);
			this.nOutputChannelCount = asioInfo.Outputs;
			if (sampleRate > 0 && sampleRate != (int)BassAsio.Rate) {
				try {
					if (!BassAsio.CheckRate(sampleRate)) throw new Exception(BassAsio.LastError.ToString());
					BassAsio.Rate = sampleRate;
				} catch (Exception e) {
					Trace.TraceWarning($"The ASIO driver does not take {sampleRate} Hz ({e.Message}); it stays at {BassAsio.Rate} Hz.");
				}
			}
			this.dbFrequency = BassAsio.Rate;
			this.fmtASIODeviceFormat = BassAsio.ChannelGetFormat(false, 0);

			Trace.TraceInformation("BASS を初期化しました。(ASIO, デバイス:\"{0}\", 入力{1}, 出力{2}, {3}Hz, バッファ{4}～{6}sample ({5:0.###}～{7:0.###}ms), デバイスフォーマット:{8})",
				asioInfo.Name,
				asioInfo.Inputs,
				asioInfo.Outputs,
				this.dbFrequency.ToString("0.###"),
				asioInfo.MinBufferLength, asioInfo.MinBufferLength * 1000 / this.dbFrequency,
				asioInfo.MaxBufferLength, asioInfo.MaxBufferLength * 1000 / this.dbFrequency,
				this.fmtASIODeviceFormat.ToString()
			);
			this.bIsBASSFree = false;
			// the driver asks to be reset when its device goes away or changes: the game then reopens it
			BassAsio.SetNotify(SoundManager.AsioNotify, IntPtr.Zero);
			// a crash on one of the driver's own threads ends that thread, not the game
			if (BassAsio.GetDeviceInfo(ASIODevice, out AsioDeviceInfo driverInfo))
				AsioCrashGuard.Watch(driverInfo.Driver);
			#region [ debug: channel format ]
			//BASS_ASIO_CHANNELINFO chinfo = new BASS_ASIO_CHANNELINFO();
			//int chan = 0;
			//while ( true )
			//{
			//    if ( !BassAsio.BASS_ASIO_ChannelGetInfo( false, chan, chinfo ) )
			//        break;
			//    Debug.WriteLine( "Ch=" + chan + ": " + chinfo.name.ToString() + ", " + chinfo.group.ToString() + ", " + chinfo.format.ToString() );
			//    chan++;
			//}
			#endregion
			//-----------------
			#endregion
		} else {
			#region [ ASIO の初期化に失敗。]
			//-----------------
			Errors errcode = Bass.LastError;
			string errmes = errcode.ToString();
			if (errcode == Errors.OK) {
				errmes = "BASS_OK; The device may be dissconnected";
			}
			Bass.Free();
			this.bIsBASSFree = true;
			throw new Exception(string.Format("BASS (ASIO) の初期化に失敗しました。(BASS_ASIO_Init)[{0}]", errmes));
			//-----------------
			#endregion
		}


		// ASIO 出力と同じフォーマットを持つ BASS ミキサーを作成。

		var flag = BassFlags.MixerNonStop | BassFlags.Decode;   // デコードのみ＝発声しない。ASIO に出力されるだけ。
		if (this.fmtASIODeviceFormat == AsioSampleFormat.Float)
			flag |= BassFlags.Float;
		this.hMixer = BassMix.CreateMixerStream((int)this.dbFrequency, this.nOutputChannelCount, flag);

		if (this.hMixer == 0) {
			Errors err = Bass.LastError;
			BassAsio.Free();
			Bass.Free();
			this.bIsBASSFree = true;
			throw new Exception(string.Format("BASSミキサ(mixing)の作成に失敗しました。[{0}]", err));
		}

		// BASS ミキサーの1秒あたりのバイト数を算出。

		var mixerInfo = Bass.ChannelGetInfo(this.hMixer);
		int nSampleSizebyte = (flag & BassFlags.Float) != 0 ? 4 : 2;   // the mixer's own samples: the clock counts what it gives
		this.nBytesPerFrame = mixerInfo.Channels * nSampleSizebyte;
		this.nBytesPerSec = this.nBytesPerFrame * mixerInfo.Frequency;


		// 単純に、hMixerの音量をMasterVolumeとして制御しても、
		// ChannelGetData()の内容には反映されない。
		// そのため、もう一段mixerを噛ませて、一段先のmixerからChannelGetData()することで、
		// hMixerの音量制御を反映させる。
		this.hMixer_DeviceOut = BassMix.CreateMixerStream(
			(int)this.dbFrequency, this.nOutputChannelCount, flag);
		if (this.hMixer_DeviceOut == 0) {
			Errors errcode = Bass.LastError;
			BassAsio.Free();
			Bass.Free();
			this.bIsBASSFree = true;
			throw new Exception(string.Format("BASSミキサ(最終段)の作成に失敗しました。[{0}]", errcode));
		}
		{
			bool b1 = BassMix.MixerAddChannel(this.hMixer_DeviceOut, this.hMixer, BassFlags.Default);
			if (!b1) {
				Errors errcode = Bass.LastError;
				BassAsio.Free();
				Bass.Free();
				this.bIsBASSFree = true;
				throw new Exception(string.Format("BASSミキサ(最終段とmixing)の接続に失敗しました。[{0}]", errcode));
			};
		}
		_outputLimiter = new MasterOutputLimiter(this.hMixer_DeviceOut);


		// ASIO 出力チャンネルの初期化。
		// BASSASIO reads hMixer_DeviceOut itself (it calls BASS_ChannelGetData on the driver's thread), so no C# runs
		// on the audio thread and a .NET garbage collection does not stop the sound. It joins every output channel to
		// channel 0 to take the mixer's channels, and gives the channels the mixer's sample format.
		if (!BassAsio.ChannelEnableBass(false, 0, this.hMixer_DeviceOut, true)) {
			#region [ ASIO 出力チャンネルの初期化に失敗。]
			//-----------------
			Errors err = BassAsio.LastError;
			BassAsio.Free();
			Bass.Free();
			this.bIsBASSFree = true;
			throw new Exception(string.Format("Failed BASS_ASIO_ChannelEnableBass() [{0}]", err));
			//-----------------
			#endregion
		}


		// 出力を開始。

		BassAsio.GetInfo(out asioInfo);
		int nBufferSizesample = bufferFrames > 0 ? bufferFrames : (int)(bufferSize * this.dbFrequency / 1000.0);
		int nStartedLength = this.tStart(nBufferSizesample, asioInfo);
		if (nStartedLength < 0) {
			Errors err = BassAsio.LastError;
			BassAsio.Free();
			Bass.Free();
			this.bIsBASSFree = true;
			throw new Exception("ASIO デバイス出力開始に失敗しました。" + err.ToString());
		} else {
			this.OpenedTick = Environment.TickCount64;
			Volatile.Write(ref this.lastPullTick, this.OpenedTick);
			// each pull takes one buffer: the clock counts from before the last one, as when the game pulled it itself
			this.nBufferBytes = (long)(nStartedLength > 0 ? nStartedLength : asioInfo.PreferredBufferLength) * this.nBytesPerFrame;
			int nDelaysample = BassAsio.GetLatency(false); // この関数は BASS_ASIO_Start() 後にしか呼び出せない。
			this.nOutputLatencyFrames = nDelaysample;
			this.BufferSize = this.OutputDelay = (long)(nDelaysample * 1000.0f / this.dbFrequency);
			lock (this.clockLock) this.bStarted = true;
			Trace.TraceInformation("ASIO デバイス出力開始：バッファ{0}sample(希望{1}), 遅延{2}sample [{3}ms(希望{4}ms)], フォーマット:{5} {6}",
				this.nBufferBytes / this.nBytesPerFrame, nBufferSizesample, nDelaysample, this.OutputDelay, bufferSize, BassAsio.ChannelGetFormat(false, 0),
				SoundManager.FormatSoundTitle("ASIO", this.SampleRate, this.BufferFrames, this.TitleDelayMs));
		}
	}

	// Starts the output at the buffer length asked for; a driver that does not take it (many take only powers of two)
	// starts at the next power of two, else at its preferred length. Returns the length started at (0: the
	// preferred one), or -1.
	private int tStart(int length, AsioInfo info) {
		if (length > 0) {
			if (BassAsio.Start(length)) return length;
			int powerOfTwo = (int)Math.Min(System.Numerics.BitOperations.RoundUpToPowerOf2((uint)length), int.MaxValue);
			if (powerOfTwo != length && BassAsio.Start(powerOfTwo)) {
				Trace.TraceInformation($"The ASIO driver did not take a {length}-sample buffer; it plays with {powerOfTwo}.");
				return powerOfTwo;
			}
			Trace.TraceInformation($"The ASIO driver did not take a {length}-sample buffer; it plays with its preferred {info.PreferredBufferLength}.");
		}
		return BassAsio.Start(0) ? 0 : -1;
	}


	public void tCreateSound(string strFileName, CSound sound)
		=> sound.CreateBassSound(strFileName, this.hMixer, deviceType: ESoundDeviceType.ASIO);
	public void tCreateUserSound(int frequency, int channels, double durationSeconds, StreamProcedure proc, CSound sound)
		=> sound.CreateBassUserSound(frequency, channels, durationSeconds, this.hMixer, proc, ESoundDeviceType.ASIO, SoundManager.bIsTimeStretch);

	/// <summary>The driver stops asking for sound (BASSASIO no longer reads the mixers); Dispose closes it. A driver
	/// that does not answer in time or crashes meanwhile is left alone (<see cref="Abandon"/>).</summary>
	public void StopOutput() {
		if (bIsBASSFree || abandoned) return;
		Trace.TraceInformation("Stopping the ASIO output.");
		if (CallDriver(BassAsio.Stop))
			Trace.TraceInformation("ASIO output stopped.");
		else
			Abandon();
	}

	/// <summary>True once an ASIO driver crashed or stopped answering in this run: it is never called again, and
	/// no ASIO device opens until the game restarts.</summary>
	public static bool DriverAbandoned { get; private set; }
	private bool abandoned;

	/// <summary>Leaves the driver alone from now on: it is neither stopped nor closed (it may hold its own locks).</summary>
	public void Abandon() {
		if (abandoned) return;
		abandoned = true;
		DriverAbandoned = true;
		Trace.TraceWarning("The ASIO driver is left alone until the game restarts: it crashed or stopped answering.");
	}

	// a call into a driver that may have crashed, on a thread of its own: a driver that hangs, or whose thread
	// AsioCrashGuard ended, cannot stop the game. False when it did not return in time or the driver crashed.
	private bool CallDriver(Func<bool> call) {
		int device = ASIODevice;
		var returned = new ManualResetEventSlim();
		var thread = new Thread(() => {
			try {
				BassAsio.CurrentDevice = device;   // the current device is per thread
				call();
			} catch (Exception e) {
				Trace.TraceWarning("ASIO driver call failed: " + e.Message);
			} finally {
				returned.Set();
			}
		}) { IsBackground = true, Name = "ASIO driver call" };
		thread.Start();
		return returned.Wait(DriverAnswerMs) && !AsioCrashGuard.CrashPending;
	}
	private const int DriverAnswerMs = 2000;

	#region [ Dispose-Finallizeパターン実装 ]
	//-----------------
	public void Dispose() {
		this.Dispose(true);
		GC.SuppressFinalize(this);
	}
	protected void Dispose(bool bManagedDispose) {
		SoundDeviceType = ESoundDeviceType.Unknown;     // まず出力停止する(Dispose中にクラス内にアクセスされることを防ぐ)
		lock (this.clockLock) this.bStarted = false;    // the clock reads no more of the mixers or of the system timer
		// the driver stops first: BASSASIO reads both mixers on its thread
		if (!bIsBASSFree) {
			if (!abandoned) {
				Trace.TraceInformation("Closing the ASIO driver.");
				if (CallDriver(BassAsio.Free))
					Trace.TraceInformation("ASIO driver closed.");
				else
					Abandon();
			}
		}
		if (hMixer_DeviceOut != -1) {
			_outputLimiter?.Dispose();
			_outputLimiter = null;
			Bass.StreamFree(hMixer_DeviceOut);
		}
		if (hMixer != -1) {
			Bass.StreamFree(hMixer);
		}
		if (!bIsBASSFree) {
			Bass.Free();
			bIsBASSFree = true;
		}

		if (bManagedDispose) {
			SystemTimer.Dispose();
			SystemTimer = null!;
		}
	}
	~CSoundDeviceASIO() {
		this.Dispose(false);
	}
	//-----------------
	#endregion


	protected int hMixer = -1;
	protected int hMixer_DeviceOut = -1;
	protected int nOutputChannelCount = 0;
	protected double dbFrequency = 0.0;
	protected AsioSampleFormat fmtASIODeviceFormat = AsioSampleFormat.Unknown;
	private int nOutputLatencyFrames = 0;   // the output delay the driver reports, in frames

	// The clock is read when asked, from what BASSASIO took from the mixer: as when the game gave the driver each
	// buffer itself, it counts up to the start of the last buffer taken, less the driver's latency, from the time the
	// count is first seen to have moved. The same count tells whether the driver still asks for sound.
	private void tReadClock() {
		lock (this.clockLock) {
			if (!this.bStarted) return;
			long nPulledBytes = Bass.ChannelGetPosition(this.hMixer_DeviceOut);
			if (nPulledBytes <= this.nPulledBytes) return;   // nothing taken since the last look (or an error)
			this.nPulledBytes = nPulledBytes;
			Volatile.Write(ref this.lastPullTick, Environment.TickCount64);
			this.pulled = true;
			// the output delay to the frame, not cut to whole ms (3.5 ms counted as 3)
			double played = (nPulledBytes - this.nBufferBytes) * 1000.0 / this.nBytesPerSec - this.nOutputLatencyFrames * 1000.0 / this.dbFrequency;
			if (this.msUpdateSystemTime == CTimer.UnusedNum || played > this.msPlayed) {
				this.msPlayed = played;
				this.msUpdateSystemTime = this.SystemTimer.SystemTimeMs;
				this.dbmsUpdateSystemTime = this.SystemTimer.SystemTimeMs_Double;
			}
		}
	}
	private readonly object clockLock = new();
	private bool bStarted = false;
	private long nPulledBytes = 0;
	private long nBufferBytes = 0;
	private long nBytesPerFrame = 0;
	private double msPlayed = 0;
	private long msUpdateSystemTime = CTimer.UnusedNum;
	private double dbmsUpdateSystemTime = CTimer.UnusedNum;

	/// <summary>Environment.TickCount64 of the driver's last request for sound seen (or of the start).</summary>
	public long LastCallbackTick {
		get {
			this.tReadClock();
			return Volatile.Read(ref this.lastPullTick);
		}
	}
	private long lastPullTick;
	/// <summary>Whether the driver asked for sound since the start: some take half a second to begin.</summary>
	public bool HasCalledBack {
		get {
			this.tReadClock();
			return this.pulled;
		}
	}
	private volatile bool pulled;
	/// <summary>Environment.TickCount64 of the start.</summary>
	public long OpenedTick { get; private set; }

	private bool bIsBASSFree = true;
}
