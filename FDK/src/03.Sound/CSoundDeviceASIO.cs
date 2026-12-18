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
	/// <summary>The buffer the driver asks for: the one chosen, else the size of its first request.</summary>
	public int BufferFrames => this.nBufferSizesample > 0 ? this.nBufferSizesample : Volatile.Read(ref this.nCallbackFrames);
	/// <summary>The output delay the driver reports (buffer, transfer and converter), to the frame.</summary>
	public double TitleDelayMs => this.dbFrequency > 0 ? this.nOutputLatencyFrames * 1000.0 / this.dbFrequency : this.OutputDelay;
	public int ASIODevice {
		get;
		set;
	}

	// CSoundTimer 用に公開しているプロパティ

	public long ElapsedTimeMs {
		get;
		protected set;
	}
	public double dbElapsedTimeMs {
		get;
		protected set;
	}
	public long UpdateSystemTimeMs {
		get;
		protected set;
	}
	public double dbUpdateSystemTimeMs {
		get;
		protected set;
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
		this.ElapsedTimeMs = 0;
		this.UpdateSystemTimeMs = CTimer.UnusedNum;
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


		// ASIO 出力チャンネルの初期化。

		this.tAsioProc = new AsioProcedure(this.tAsioProcess);       // アンマネージに渡す delegate は、フィールドとして保持しておかないとGCでアドレスが変わってしまう。
		if (!BassAsio.ChannelEnable(false, 0, this.tAsioProc, IntPtr.Zero))     // 出力チャンネル0 の有効化。
		{
			#region [ ASIO 出力チャンネルの初期化に失敗。]
			//-----------------
			BassAsio.Free();
			Bass.Free();
			this.bIsBASSFree = true;
			throw new Exception(string.Format("Failed BASS_ASIO_ChannelEnable() [{0}]", BassAsio.LastError.ToString()));
			//-----------------
			#endregion
		}
		for (int i = 1; i < this.nOutputChannelCount; i++)        // 出力チャネルを全てチャネル0とグループ化する。
		{                                                       // チャネル1だけを0とグループ化すると、3ch以上の出力をサポートしたカードでの動作がおかしくなる
			if (!BassAsio.ChannelJoin(false, i, 0)) {
				#region [ 初期化に失敗。]
				//-----------------
				BassAsio.Free();
				Bass.Free();
				this.bIsBASSFree = true;
				throw new Exception(string.Format("Failed BASS_ASIO_ChannelJoin({1}) [{0}]", BassAsio.LastError, i));
				//-----------------
				#endregion
			}
		}
		if (!BassAsio.ChannelSetFormat(false, 0, this.fmtASIOChannelFormat))  // 出力チャンネル0のフォーマット
		{
			#region [ ASIO 出力チャンネルの初期化に失敗。]
			//-----------------
			BassAsio.Free();
			Bass.Free();
			this.bIsBASSFree = true;
			throw new Exception(string.Format("Failed BASS_ASIO_ChannelSetFormat() [{0}]", BassAsio.LastError.ToString()));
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
		int nSampleSizebyte = 0;
		switch (this.fmtASIOChannelFormat) {
			case AsioSampleFormat.Bit16: nSampleSizebyte = 2; break;
			case AsioSampleFormat.Bit24: nSampleSizebyte = 3; break;
			case AsioSampleFormat.Bit32: nSampleSizebyte = 4; break;
			case AsioSampleFormat.Float: nSampleSizebyte = 4; break;
		}
		//long nミキサーの1サンプルあたりのバイト数 = /*mixerInfo.chans*/ 2 * nサンプルサイズbyte;
		long nMixer1SamplePerByteCount = mixerInfo.Channels * nSampleSizebyte;
		this.nBytesPerFrame = (int)nMixer1SamplePerByteCount;
		this.nBytesPerSec = nMixer1SamplePerByteCount * mixerInfo.Frequency;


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


		// 出力を開始。

		this.nBufferSizesample = bufferFrames > 0 ? bufferFrames : (int)(bufferSize * this.dbFrequency / 1000.0);
		//this.nバッファサイズsample = (int)  nバッファサイズbyte;
		bool started = BassAsio.Start(this.nBufferSizesample);
		if (!started && this.nBufferSizesample > 0) {   // a size the driver turns down (some list one size but take others): its own
			Trace.TraceWarning($"The ASIO driver does not take a buffer of {this.nBufferSizesample} frames ({BassAsio.LastError}); it uses its own.");
			this.nBufferSizesample = 0;
			started = BassAsio.Start(0);
		}
		if (!started)
		{
			Errors err = BassAsio.LastError;
			BassAsio.Free();
			Bass.Free();
			this.bIsBASSFree = true;
			throw new Exception("ASIO デバイス出力開始に失敗しました。" + err.ToString());
		} else {
			this.OpenedTick = Environment.TickCount64;
			Volatile.Write(ref this.lastCallbackTick, this.OpenedTick);
			int nDelaysample = BassAsio.GetLatency(false); // この関数は BASS_ASIO_Start() 後にしか呼び出せない。
			this.nOutputLatencyFrames = nDelaysample;
			// the driver's own buffer is known once it asks for sound
			for (int waited = 0; this.nBufferSizesample == 0 && Volatile.Read(ref this.nCallbackFrames) == 0 && waited < 500; waited += 5)
				Thread.Sleep(5);
			int nDesiredDelaysample = this.nBufferSizesample;
			this.BufferSize = this.OutputDelay = (long)(nDelaysample * 1000.0f / this.dbFrequency);
			Trace.TraceInformation("ASIO デバイス出力開始：バッファ{0}sample(希望{1}) [{2}ms(希望{3}ms)] {4}", nDelaysample, nDesiredDelaysample, this.OutputDelay, bufferSize, SoundManager.FormatSoundTitle("ASIO", this.SampleRate, this.BufferFrames, this.TitleDelayMs));
		}
	}

	public void tCreateSound(string strFileName, CSound sound)
		=> sound.CreateBassSound(strFileName, this.hMixer, deviceType: ESoundDeviceType.ASIO);
	public void tCreateUserSound(int frequency, int channels, double durationSeconds, StreamProcedure proc, CSound sound)
		=> sound.CreateBassUserSound(frequency, channels, durationSeconds, this.hMixer, proc, ESoundDeviceType.ASIO, SoundManager.bIsTimeStretch);

	/// <summary>The driver stops asking for sound (tAsioProcess is no longer called); Dispose closes it. A driver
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
	private static readonly List<CSoundDeviceASIO> abandonedDevices = new();   // their procedures stay callable
	private bool abandoned;

	/// <summary>Leaves the driver alone from now on: it is neither stopped nor closed (it may hold its own locks).</summary>
	public void Abandon() {
		if (abandoned) return;
		abandoned = true;
		DriverAbandoned = true;
		lock (abandonedDevices) abandonedDevices.Add(this);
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
		// the driver stops calling tAsioProcess first: it reads both mixers
		if (!bIsBASSFree) {
			if (!abandoned) {
				Trace.TraceInformation("Closing the ASIO driver.");
				// システムタイマより先に呼び出すこと。（tAsio処理() の中でシステムタイマを参照してるため）
				if (CallDriver(BassAsio.Free))
					Trace.TraceInformation("ASIO driver closed.");
				else
					Abandon();
			}
		}
		if (hMixer_DeviceOut != -1) {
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
	protected int nBufferSizesample = 0;
	private int nCallbackFrames = 0;   // the frames the driver asked for in its first call
	private int nBytesPerFrame = 0;
	private int nOutputLatencyFrames = 0;
	protected AsioSampleFormat fmtASIODeviceFormat = AsioSampleFormat.Unknown;
	protected AsioSampleFormat fmtASIOChannelFormat = AsioSampleFormat.Bit16;     // 16bit 固定
																				//protected BASSASIOFormat fmtASIOチャンネルフォーマット = BASSASIOFormat.BASS_ASIO_FORMAT_32BIT;// 16bit 固定
	protected AsioProcedure? tAsioProc = null;

	protected int tAsioProcess(bool input, int channel, IntPtr buffer, int length, IntPtr user) {
		// nothing once closed: a driver left alone may still call (its mixers and timer are gone)
		if (input || this.SoundDeviceType != ESoundDeviceType.ASIO) return 0;
		if (this.nCallbackFrames == 0 && this.nBytesPerFrame > 0) Volatile.Write(ref this.nCallbackFrames, length / this.nBytesPerFrame);


		// BASSミキサからの出力データをそのまま ASIO buffer へ丸投げ。

		int num = Bass.ChannelGetData(this.hMixer_DeviceOut, buffer, length);       // num = 実際に転送した長さ

		if (num == -1) num = 0;


		// 経過時間を更新。
		// データの転送差分ではなく累積転送バイト数から算出する。

		// the output delay to the frame, not cut to whole ms (3.5 ms counted as 3)
		this.dbElapsedTimeMs = (this.nCumulativeTransferByteCount * 1000.0 / this.nBytesPerSec) - this.nOutputLatencyFrames * 1000.0 / this.dbFrequency;
		this.ElapsedTimeMs = (long)this.dbElapsedTimeMs;
		this.UpdateSystemTimeMs = this.SystemTimer.SystemTimeMs;
		this.dbUpdateSystemTimeMs = this.SystemTimer.SystemTimeMs_Double;


		// 経過時間を更新後に、今回分の累積転送バイト数を反映。

		this.nCumulativeTransferByteCount += num;
		Volatile.Write(ref this.lastCallbackTick, Environment.TickCount64);
		this.calledBack = true;
		return num;
	}

	/// <summary>Environment.TickCount64 of the driver's last request for sound (or of the start).</summary>
	public long LastCallbackTick => Volatile.Read(ref this.lastCallbackTick);
	private long lastCallbackTick;
	/// <summary>Whether the driver asked for sound since the start: some take half a second to begin.</summary>
	public bool HasCalledBack => this.calledBack;
	private volatile bool calledBack;
	/// <summary>Environment.TickCount64 of the start.</summary>
	public long OpenedTick { get; private set; }

	private long nCumulativeTransferByteCount = 0;
	private bool bIsBASSFree = true;
}
