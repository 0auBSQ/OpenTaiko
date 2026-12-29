using System.Diagnostics;
using ManagedBass;
using ManagedBass.Mix;
using ManagedBass.Wasapi;

namespace FDK;

internal class CSoundDeviceWASAPI : ISoundDevice {
	private MasterOutputLimiter? _outputLimiter;
	// Properties

	public ESoundDeviceType SoundDeviceType {
		get;
		protected set;
	}
	public long OutputDelay {
		get {
			this.tReadClock();
			return this.nBytesPerSec > 0 ? this.nUnplayedBytes * 1000 / this.nBytesPerSec : 0;
		}
	}
	public long BufferSize {
		get;
		protected set;
	}
	public int SampleRate { get; private set; }
	public int BufferFrames { get; private set; }
	public double TitleDelayMs => this.SampleRate > 0 && this.BufferFrames > 0 ? this.BufferFrames * 1000.0 / this.SampleRate : this.BufferSize;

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

	public enum EWASAPIMode { Exclusion, Share }

	public int nMasterVolume {
		get {
			float volume = 0.0f;
			//if ( BassMix.BASS_Mixer_ChannelGetEnvelopePos( this.hMixer, BASSMIXEnvelope.BASS_MIXER_ENV_VOL, ref f音量 ) == -1 )
			//    return 100;
			//bool b = Bass.BASS_ChannelGetAttribute( this.hMixer, BASSAttribute.BASS_ATTRIB_VOL, ref f音量 );
			bool b = Bass.ChannelGetAttribute(this.hMixer, ChannelAttribute.Volume, out volume);
			if (!b) {
				Errors be = Bass.LastError;
				Trace.TraceInformation("WASAPI Master Volume Get Error: " + be.ToString());
			} else {
				Trace.TraceInformation("WASAPI Master Volume Get Success: " + (volume * 100));

			}
			return (int)(volume * 100);
		}
		set {
			// bool b = Bass.BASS_SetVolume( value / 100.0f );
			// →Exclusiveモード時は無効

			//				bool b = BassWasapi.BASS_WASAPI_SetVolume( BASSWASAPIVolume.BASS_WASAPI_VOL_SESSION, (float) ( value / 100 ) );
			//				bool b = BassWasapi.BASS_WASAPI_SetVolume( BASSWASAPIVolume.BASS_WASAPI_CURVE_WINDOWS, (float) ( value / 100 ) );
			bool b = Bass.ChannelSetAttribute(this.hMixer, ChannelAttribute.Volume, (float)(value / 100.0));
			// If you would like to have a volume control in exclusive mode too, and you're using the BASSmix add-on,
			// you can adjust the source's BASS_ATTRIB_VOL setting via BASS_ChannelSetAttribute.
			// しかし、hMixerに対するBASS_ChannelSetAttribute()でBASS_ATTRIB_VOLを変更: なぜか出力音量に反映されず

			// Bass_SetVolume(): BASS_ERROR_NOTAVIL ("no sound" deviceには適用不可)

			// Mixer_ChannelSetEnvelope():

			//var nodes = new BASS_MIXER_NODE[ 1 ] { new BASS_MIXER_NODE( 0, (float) value ) };
			//bool b = BassMix.BASS_Mixer_ChannelSetEnvelope( this.hMixer, BASSMIXEnvelope.BASS_MIXER_ENV_VOL, nodes );
			//bool b = Bass.BASS_ChannelSetAttribute( this.hMixer, BASSAttribute.BASS_ATTRIB_VOL, value / 100.0f );
			if (!b) {
				Errors be = Bass.LastError;
				Trace.TraceInformation("WASAPI Master Volume Set Error: " + be.ToString());
			} else {
				// int n = this.nMasterVolume;
				// Trace.TraceInformation( "WASAPI Master Volume Set Success: " + value );

			}
		}
	}
	// メソッド

	/// <summary>
	/// WASAPIの初期化
	/// </summary>
	/// <param name="mode"></param>
	/// <param name="bufferSize">(未使用; 本メソッド内で自動設定する)</param>
	/// <param name="interval">(未使用; 本メソッド内で自動設定する)</param>
	public CSoundDeviceWASAPI(EWASAPIMode mode, long bufferSize, long interval) {
		// 初期化。

		Trace.TraceInformation("BASS (WASAPI) の初期化を開始します。");

		this.SoundDeviceType = ESoundDeviceType.Unknown;
		this.SystemTimer = new CTimer(CTimer.TimerType.GameTimeAtDraw);

		// BASS の設定。

		this.bIsBASSFree = true;

		if (!Bass.Configure(Configuration.UpdatePeriod, 0)) // 0:BASSストリームの自動更新を行わない。
		{
			Trace.TraceWarning($"Configure({nameof(Configuration.UpdatePeriod)}) failed. [{Bass.LastError.ToString()}]");
		}
		if (!Bass.Configure(Configuration.UpdateThreads, 0)) // 0:BASSストリームの自動更新を行わない。
		{
			Trace.TraceWarning($"Configure({nameof(Configuration.UpdateThreads)}) failed. [{Bass.LastError.ToString()}]");
		}

		// BASS の初期化。

		int nDevice = 0;      // 0:"no device" … BASS からはデバイスへアクセスさせない。アクセスは BASSWASAPI アドオンから行う。
		int nFrequency = 44100;   // 仮決め。lデバイス（≠ドライバ）がネイティブに対応している周波数であれば何でもいい？ようだ。BASSWASAPIでデバイスの周波数は変えられる。いずれにしろBASSMXで自動的にリサンプリングされる。
							//if( !Bass.Init( nデバイス, n周波数, DeviceInitFlags.Default, IntPtr.Zero ) )
							//	throw new Exception( string.Format( "BASS (WASAPI) の初期化に失敗しました。(BASS_Init)[{0}]", Bass.LastError.ToString() ) );

		Bass.Configure(Configuration.LogarithmicVolumeCurve, true);

		#region [ デバッグ用: WASAPIデバイスのenumerateと、ログ出力 ]
		//(デバッグ用)
		Trace.TraceInformation("サウンドデバイス一覧:");
		int a;
		string? strDefaultSoundDeviceName = null;
		DeviceInfo[] bassDevInfos = new DeviceInfo[Bass.DeviceCount];
		for (int j = 0; j < bassDevInfos.Length; j++) {
			bassDevInfos[j] = Bass.GetDeviceInfo(j);
		}
		for (a = 0; a < bassDevInfos.GetLength(0); a++) {
			{
				Trace.TraceInformation("Sound Device #{0}: {1}: IsDefault={2}, isEnabled={3}",
					a,
					bassDevInfos[a].Name,
					bassDevInfos[a].IsDefault,
					bassDevInfos[a].IsEnabled
				);
				if (bassDevInfos[a].IsDefault) {
					// これはOS標準のdefault device。後でWASAPIのdefault deviceと比較する。
					strDefaultSoundDeviceName = bassDevInfos[a].Name;
				}
			}
		}
		#endregion

		// BASS WASAPI の初期化。

		nDevice = -1;
		nFrequency = 0;           // デフォルトデバイスの周波数 (0="mix format" sample rate)
		int nChannelCount = 0;    // デフォルトデバイスのチャンネル数 (0="mix format" channels)

		// WASAPIの更新間隔(period)は、バッファサイズにも影響を与える。
		// 更新間隔を最小にするには、BassWasapi.BASS_WASAPI_GetDeviceInfo( ndevNo ).minperiod の値を使えばよい。
		// これをやらないと、更新間隔ms=6ms となり、バッファサイズを 6ms x 4 = 24msより小さくできない。
		#region [ 既定の出力デバイスと設定されているWASAPIデバイスを検索し、更新間隔msを設定できる最小値にする ]
		int nDevNo = -1;
		WasapiDeviceInfo deviceInfo;
		for (int n = 0; BassWasapi.GetDeviceInfo(n, out deviceInfo); n++) {
			// #37940 2018.2.15: BASS_DEVICEINFOとBASS_WASAPI_DEVICEINFOで、IsDefaultとなっているデバイスが異なる場合がある。
			// (WASAPIでIsDefaultとなっているデバイスが正しくない場合がある)
			// そのため、BASS_DEVICEでIsDefaultとなっているものを探し、それと同じ名前のWASAPIデバイスを使用する。
			// #39490 2019.8.19: 更に、環境によっては同じ名前のWASAPIデバイスが複数定義されている場合があるため、
			// 実際に利用可能なWASAPIデバイスのみに対象を絞り込む。
			// (具体的には、defperiod, minperiod, mixchans, mixfreqがすべて0のデバイスは使用不可のため
			//  これらが0でないものを選択する)
			//if ( deviceInfo.IsDefault )
			if (deviceInfo.Name == strDefaultSoundDeviceName && deviceInfo.MixFrequency > 0) {
				nDevNo = n;
				#region [ 既定の出力デバイスの情報を表示 ]
				Trace.TraceInformation("WASAPI Device #{0}: {1}: IsDefault={2}, defPeriod={3}s, minperiod={4}s, mixchans={5}, mixfreq={6}",
					n,
					deviceInfo.Name,
					deviceInfo.IsDefault, deviceInfo.DefaultUpdatePeriod, deviceInfo.MinimumUpdatePeriod, deviceInfo.MixChannels, deviceInfo.MixFrequency);
				#endregion
				break;
			}
		}
		if (nDevNo != -1) {
			Trace.TraceInformation("Start Bass_Init(device=0(fixed value: no sound), deviceInfo.mixfreq=" + deviceInfo.MixFrequency + ", BASS_DEVICE_DEFAULT, Zero)");
			if (!Bass.Init(0, deviceInfo.MixFrequency, DeviceInitFlags.Latency, IntPtr.Zero))  // device = 0:"no device": BASS からはデバイスへアクセスさせない。アクセスは BASSWASAPI アドオンから行う。
				throw new Exception(string.Format("BASS (WASAPI{0}) の初期化に失敗しました。(BASS_Init)[{1}]", mode.ToString(), Bass.LastError.ToString()));

			// Trace.TraceInformation( "Selected Default WASAPI Device: {0}", deviceInfo.name );
			// Trace.TraceInformation( "MinPeriod={0}, DefaultPeriod={1}", deviceInfo.minperiod, deviceInfo.defperiod );

			// n更新間隔ms = ( mode == Eデバイスモード.排他 )?	Convert.ToInt64(Math.Ceiling(deviceInfo.minperiod * 1000.0f)) : Convert.ToInt64(Math.Ceiling(deviceInfo.defperiod * 1000.0f));
			// 更新間隔として、WASAPI排他時はminperiodより大きい最小のms値を、WASAPI共有時はdefperiodより大きい最小のms値を用いる
			// Win10では、更新間隔がminperiod以下だと、確実にBASS_ERROR_UNKNOWNとなる。

			//if ( n希望バッファサイズms <= 0 || n希望バッファサイズms < n更新間隔ms + 1 )
			//{
			//	n希望バッファサイズms = n更新間隔ms + 1; // 2013.4.25 #31237 yyagi; バッファサイズ設定の完全自動化。更新間隔＝バッファサイズにするとBASS_ERROR_UNKNOWNになるので+1する。
			//}
		} else {
			Trace.TraceError("Error: Default WASAPI Device is not found.");
		}
		#endregion

		//Retry:
		var flags = (mode == EWASAPIMode.Exclusion) ? WasapiInitFlags.AutoFormat | WasapiInitFlags.Exclusive : WasapiInitFlags.Shared | WasapiInitFlags.AutoFormat;
		//var flags = ( mode == Eデバイスモード.排他 ) ? BASSWASAPIInit.BASS_WASAPI_AUTOFORMAT | BASSWASAPIInit.BASS_WASAPI_EVENT | BASSWASAPIInit.BASS_WASAPI_EXCLUSIVE : BASSWASAPIInit.BASS_WASAPI_AUTOFORMAT | BASSWASAPIInit.BASS_WASAPI_EVENT;

		// BASS feeds the device from hMixer_DeviceOut itself (WASAPIPROC_BASS), so no C# runs on the audio thread.
		// The mixers come first, in the device's mix format. A device that takes another format gets them again in
		// that one, since the clock counts bytes in the mixer's format.
		int nMixFrequency = deviceInfo.MixFrequency > 0 ? deviceInfo.MixFrequency : 48000;
		int nMixChannels = deviceInfo.MixChannels > 0 ? deviceInfo.MixChannels : 2;
		this.tCreateMixers(nMixFrequency, nMixChannels);
		bool bInitialized = BassWasapi.InitEx(nDevice, nFrequency, nChannelCount, flags, (bufferSize / 1000.0f), (interval / 1000.0f), BassWasapi.WasapiProc_Bass, new IntPtr(this.hMixer_DeviceOut));
		if (bInitialized && BassWasapi.GetInfo(out var deviceFormat) && (deviceFormat.Frequency != nMixFrequency || deviceFormat.Channels != nMixChannels)) {
			BassWasapi.Free();
			_outputLimiter?.Dispose();
			_outputLimiter = null;
			Bass.StreamFree(this.hMixer_DeviceOut);
			Bass.StreamFree(this.hMixer);
			this.tCreateMixers(deviceFormat.Frequency, deviceFormat.Channels);
			bInitialized = BassWasapi.InitEx(nDevice, nFrequency, nChannelCount, flags, (bufferSize / 1000.0f), (interval / 1000.0f), BassWasapi.WasapiProc_Bass, new IntPtr(this.hMixer_DeviceOut));
		}

		if (bInitialized) {
			if (mode == EWASAPIMode.Exclusion) {
				#region [ 排他モードで作成成功。]
				//-----------------
				this.SoundDeviceType = ESoundDeviceType.ExclusiveWASAPI;

				nDevNo = BassWasapi.CurrentDevice;
				deviceInfo = BassWasapi.GetDeviceInfo(nDevNo);
				BassWasapi.GetInfo(out var wasapiInfo);
				int n1SampleByteCount = 2 * wasapiInfo.Channels;  // default;
				switch (wasapiInfo.Format)      // BASS WASAPI で扱うサンプルはすべて 32bit float で固定されているが、デバイスはそうとは限らない。
				{
					case WasapiFormat.Bit8: n1SampleByteCount = 1 * wasapiInfo.Channels; break;
					case WasapiFormat.Bit16: n1SampleByteCount = 2 * wasapiInfo.Channels; break;
					case WasapiFormat.Bit24: n1SampleByteCount = 3 * wasapiInfo.Channels; break;
					case WasapiFormat.Bit32: n1SampleByteCount = 4 * wasapiInfo.Channels; break;
					case WasapiFormat.Float: n1SampleByteCount = 4 * wasapiInfo.Channels; break;
					case WasapiFormat.Unknown: throw new ArgumentOutOfRangeException($"WASAPI format error ({wasapiInfo.ToString()})");
				}
				int n1SecondByteCount = n1SampleByteCount * wasapiInfo.Frequency;
				this.BufferSize = (long)(wasapiInfo.BufferLength * 1000.0f / n1SecondByteCount);
				this.SampleRate = wasapiInfo.Frequency;
				this.BufferFrames = wasapiInfo.BufferLength / n1SampleByteCount;
				Trace.TraceInformation("使用デバイス: #" + nDevNo + " : " + deviceInfo.Name);
				Trace.TraceInformation("BASS を初期化しました。(WASAPI排他モード, {0}Hz, {1}ch, フォーマット:{2}, バッファ{3}bytes [{4}ms(希望{5}ms)], 更新間隔{6}ms)",
					wasapiInfo.Frequency,
					wasapiInfo.Channels,
					wasapiInfo.Format.ToString(),
					wasapiInfo.BufferLength,
					BufferSize.ToString(),
					bufferSize.ToString(),
					interval.ToString());
				Trace.TraceInformation("デバイスの最小更新時間={0}ms, 既定の更新時間={1}ms", deviceInfo.MinimumUpdatePeriod * 1000, deviceInfo.DefaultUpdatePeriod * 1000);
				this.bIsBASSFree = false;
				//-----------------
				#endregion
			} else {
				#region [ 共有モードで作成成功。]
				//-----------------
				this.SoundDeviceType = ESoundDeviceType.SharedWASAPI;

				var devInfo = BassWasapi.GetDeviceInfo(BassWasapi.CurrentDevice);
				BassWasapi.GetInfo(out var wasapiInfo);
				int n1SampleByteCount = 2 * wasapiInfo.Channels; // default;
				switch (wasapiInfo.Format)      // BASS WASAPI で扱うサンプルはすべて 32bit float で固定されているが、デバイスはそうとは限らない。
				{
					case WasapiFormat.Bit8: n1SampleByteCount = 1 * wasapiInfo.Channels; break;
					case WasapiFormat.Bit16: n1SampleByteCount = 2 * wasapiInfo.Channels; break;
					case WasapiFormat.Bit24: n1SampleByteCount = 3 * wasapiInfo.Channels; break;
					case WasapiFormat.Bit32: n1SampleByteCount = 4 * wasapiInfo.Channels; break;
					case WasapiFormat.Float: n1SampleByteCount = 4 * wasapiInfo.Channels; break;
					case WasapiFormat.Unknown: throw new ArgumentOutOfRangeException($"WASAPI format error ({wasapiInfo.ToString()})");
				}
				int n1SecondByteCount = n1SampleByteCount * wasapiInfo.Frequency;
				this.BufferSize = (long)(wasapiInfo.BufferLength * 1000.0f / n1SecondByteCount);
				this.SampleRate = wasapiInfo.Frequency;
				this.BufferFrames = wasapiInfo.BufferLength / n1SampleByteCount;

				Trace.TraceInformation("BASS を初期化しました。(WASAPI共有モード, {0}ms, 更新間隔{1}ms)", bufferSize, devInfo.DefaultUpdatePeriod * 1000.0f);
				this.bIsBASSFree = false;
				//-----------------
				#endregion
			}

		}
		#region [ #31737 WASAPI排他モードのみ利用可能とし、WASAPI共有モードは使用できないようにするために、WASAPI共有モードでの初期化フローを削除する。 ]
		//else if ( mode == Eデバイスモード.排他 )
		//{
		//    Trace.TraceInformation("Failed to initialize setting BASS (WASAPI) mode [{0}]", Bass.BASS_ErrorGetCode().ToString() );
		//    #region [ 排他モードに失敗したのなら共有モードでリトライ。]
		//    //-----------------
		//    mode = Eデバイスモード.共有;
		//    goto Retry;
		//    //-----------------
		//    #endregion
		//}
		#endregion
		else {
			#region [ それでも失敗したら例外発生。]
			//-----------------
			Errors errcode = Bass.LastError;
			this.tFreeBass();
			throw new Exception(string.Format("BASS (WASAPI) の初期化に失敗しました。(BASS_WASAPI_Init)[{0}]", errcode));
			//-----------------
			#endregion
		}


		// 出力を開始。

		BassWasapi.Start();
		this.bStarted = true;
	}

	// WASAPI出力と同じフォーマットを持つ BASS ミキサーを作成。
	private void tCreateMixers(int frequency, int channels) {
		this.hMixer = BassMix.CreateMixerStream(
			frequency,
			channels,
			BassFlags.MixerNonStop | BassFlags.Float | BassFlags.Decode);   // デコードのみ＝発声しない。WASAPIに出力されるだけ。
		if (this.hMixer == 0) {
			Errors errcode = Bass.LastError;
			this.tFreeBass();
			throw new Exception(string.Format("BASSミキサ(mixing)の作成に失敗しました。[{0}]", errcode));
		}


		// BASS ミキサーの1秒あたりのバイト数を算出。

		var mixerInfo = Bass.ChannelGetInfo(this.hMixer);
		long nMixer1SamplePerByteCount = mixerInfo.Channels * 4;  // 4 = sizeof(FLOAT)
		this.nBytesPerSec = nMixer1SamplePerByteCount * mixerInfo.Frequency;



		// 単純に、hMixerの音量をMasterVolumeとして制御しても、
		// ChannelGetData()の内容には反映されない。
		// そのため、もう一段mixerを噛ませて、一段先のmixerからChannelGetData()することで、
		// hMixerの音量制御を反映させる。
		this.hMixer_DeviceOut = BassMix.CreateMixerStream(
			frequency,
			channels,
			BassFlags.MixerNonStop | BassFlags.Float | BassFlags.Decode);   // デコードのみ＝発声しない。WASAPIに出力されるだけ。
		if (this.hMixer_DeviceOut == 0) {
			Errors errcode = Bass.LastError;
			this.tFreeBass();
			throw new Exception(string.Format("BASSミキサ(最終段)の作成に失敗しました。[{0}]", errcode));
		}

		{
			bool b1 = BassMix.MixerAddChannel(this.hMixer_DeviceOut, this.hMixer, BassFlags.Default);
			if (!b1) {
				Errors errcode = Bass.LastError;
				this.tFreeBass();
				throw new Exception(string.Format("BASSミキサ(最終段とmixing)の接続に失敗しました。[{0}]", errcode));
			};
		}
		_outputLimiter = new MasterOutputLimiter(this.hMixer_DeviceOut);
	}

	// the streams go with BASS, so their handles go too: Dispose must not free them again
	private void tFreeBass() {
		_outputLimiter?.Dispose();
		_outputLimiter = null;
		Bass.Free();
		this.hMixer = this.hMixer_DeviceOut = -1;
		this.bIsBASSFree = true;
	}

	public void tCreateSound(string strFileName, CSound sound)
		=> sound.CreateBassSound(strFileName, this.hMixer, BassFlags.Float, deviceType: this.SoundDeviceType);
	public void tCreateUserSound(int frequency, int channels, double durationSeconds, StreamProcedure proc, CSound sound)
		=> sound.CreateBassUserSound(frequency, channels, durationSeconds, this.hMixer, proc, this.SoundDeviceType, SoundManager.bIsTimeStretch);

	#region [ Dispose-Finallizeパターン実装 ]
	//-----------------
	public void Dispose() {
		this.Dispose(true);
		GC.SuppressFinalize(this);
	}
	protected void Dispose(bool bManagedDispose) {
		SoundDeviceType = ESoundDeviceType.Unknown;     // まず出力停止する(Dispose中にクラス内にアクセスされることを防ぐ)
		lock (this.clockLock) this.bStarted = false;    // the clock reads no more of the device or of the system timer
		_outputLimiter?.Dispose();
		_outputLimiter = null;
		if (hMixer != -1) {
			Bass.StreamFree(hMixer);
		}
		if (!bIsBASSFree) {
			BassWasapi.Free();
			Bass.Free();
		}
		if (bManagedDispose) {
			SystemTimer.Dispose();
			SystemTimer = null!;
		}
	}
	~CSoundDeviceWASAPI() {
		this.Dispose(false);
	}
	//-----------------
	#endregion

	protected int hMixer = -1;
	protected int hMixer_DeviceOut = -1;

	// The clock is read when asked: what the device took from the mixer, less what it has not played yet. The stamp
	// moves only with that count, so once the output stops, it tells since when it is silent.
	private void tReadClock() {
		lock (this.clockLock) {
			if (!this.bStarted) return;
			long nPulledBytes = Bass.ChannelGetPosition(this.hMixer_DeviceOut);
			if (nPulledBytes < 0) return;
			int nUnplayed = BassWasapi.GetData(null, (int)DataFlags.Available);
			if (nUnplayed >= 0) this.nUnplayedBytes = nUnplayed;   // else the last count read
			double played = (nPulledBytes - this.nUnplayedBytes) * 1000.0 / this.nBytesPerSec;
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
	private long nUnplayedBytes = 0;
	private long msUpdateSystemTime = CTimer.UnusedNum;
	private double dbmsUpdateSystemTime = CTimer.UnusedNum;
	private bool bIsBASSFree = true;
}
