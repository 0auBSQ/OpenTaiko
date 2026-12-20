using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using FDK.BassMixExtension;
using FDK.ExtensionMethods;
using ManagedBass;
using ManagedBass.Fx;
using ManagedBass.Mix;
using ManagedBass.Opus;


namespace FDK;
// CSound は、サウンドデバイスが変更されたときも、インスタンスを再作成することなく、新しいデバイスで作り直せる必要がある。
// そのため、デバイスごとに別のクラスに分割するのではなく、１つのクラスに集約するものとする。

public class CSound : IDisposable {
	public const int MinimumSongVol = 0;
	public const int MaximumSongVol = 200; // support an approximate doubling in volume.
	public const int DefaultSongVol = 100;

	// 2018-08-19 twopointzero: Note the present absence of a MinimumAutomationLevel.
	// We will revisit this if/when song select BGM fade-in/fade-out needs
	// updating due to changing the type or range of AutomationLevel
	public const int MaximumAutomationLevel = 100;
	public const int DefaultAutomationLevel = 100; // expected volume before applying any adjustments

	public const int MinimumGroupLevel = 0;
	public const int MaximumGroupLevel = 100;
	public const int DefaultGroupLevel = 100; // expected volume before applying any adjustments
	public const int DefaultMasterLevel = 20;
	public const int DefaultSoundEffectLevel = 80;
	public const int DefaultVoiceLevel = 90;
	public const int DefaultSongPreviewLevel = 90;
	public const int DefaultSongPlaybackLevel = 90;

	public static readonly Lufs MinimumLufs = new Lufs(-100.0);
	public static readonly Lufs MaximumLufs = new Lufs(10.0); // support an approximate doubling in volume.

	private static readonly Lufs DefaultGain = new Lufs(0.0); // expected volume before applying any adjustments

	public readonly ESoundGroup SoundGroup;

	#region [ DTXMania用拡張 ]

	public double dbTotalPlayTime {
		get;
		private set;
	}
	public int TotalPlayTime {
		get;
		private set;
	}
	public int SoundBufferSize      // 取りあえず0固定★★★★★★★★★★★★★★★★★★★★
	{
		get { return 0; }
	}
	public bool IsStreamPlay            // 取りあえずfalse固定★★★★★★★★★★★★★★★★★★★★
										// trueにすると同一チップ音の多重再生で問題が出る(4POLY音源として動かない)
	{
		get { return false; }
	}
	public double Frequency {
		get {
			return _Frequency;
		}
		set {
			if (_Frequency != value) {
				_Frequency = value;
				if (IsBassSound) {
					Bass.ChannelSetAttribute(this.hBassStream, ChannelAttribute.Frequency, (float)(_Frequency * (_stretch != null ? 1.0 : _PlaySpeed) * nOriginalFrequency));
				}
			}
		}
	}
	public double PlaySpeed {
		get {
			return _PlaySpeed;
		}
		set {
			if (this.IsUserStream || this._tempoFromStart)
				this.SetSpeedWhilePlaying(value);
			else if (_PlaySpeed != value)
				this.SetSpeed(value);
		}
	}

	/// <summary>
	/// Sets playback speed on all BASS streams.
	/// With time-stretch it sets the tempo (pitch kept); otherwise it scales the sample rate,
	/// so the pitch shifts with the speed.
	/// </summary>
	private void SetSpeed(double value) {
		_PlaySpeed = value;
		IsNormalSpeed = (_PlaySpeed == 1.000f);
		if (_stretch != null) {
			_stretch.SetSpeed(value);
			return;
		}
		if (IsBassSound) {
			if (_hTempoStream != 0 && !this.IsNormalSpeed)  // 再生速度がx1.000のときは、TempoStreamを用いないようにして高速化する
			{
				this.hBassStream = _hTempoStream;
			} else {
				this.hBassStream = _hBassStream;
			}

			if (SoundManager.bIsTimeStretch) {
				Bass.ChannelSetAttribute(this.hBassStream, ChannelAttribute.Tempo, (float)(PlaySpeed * 100 - 100));
				// clear a sample rate SetSpeedWhilePlaying left on either stream
				Bass.ChannelSetAttribute(_hBassStream, ChannelAttribute.Frequency, (float)(_Frequency * nOriginalFrequency));
				if (_hTempoStream != 0)
					Bass.ChannelSetAttribute(_hTempoStream, ChannelAttribute.Frequency, (float)(_Frequency * nOriginalFrequency));
				//double seconds = Bass.BASS_ChannelBytes2Seconds( this.hTempoStream, nBytes );
				//this.n総演奏時間ms = (int) ( seconds * 1000 );
			} else {
				Bass.ChannelSetAttribute(this.hBassStream, ChannelAttribute.Frequency, (float)(_Frequency * _PlaySpeed * nOriginalFrequency));
			}
		}
	}

	/// <summary>
	/// Sets playback speed on whichever BASS stream is currently connected to the mixer.
	/// Unlike <see cref="SetSpeed"/>, this works even when the sound
	/// was initially added to the mixer at 1.0x speed (i.e. via <c>_hBassStream</c>).
	/// With time-stretch and the tempo stream in the mixer it sets the tempo (pitch kept); otherwise it scales the sample
	/// rate, so the pitch shifts with the speed.
	/// </summary>
	public void SetSpeedWhilePlaying(double speed) {
		_PlaySpeed = speed;
		IsNormalSpeed = (speed == 1.000);
		if (_stretch != null) {
			_stretch.SetSpeed(speed);
			return;
		}
		if (IsBassSound && nOriginalFrequency != 0) {
			// Find which stream is actually connected to the mixer and apply there.
			// IsUserStream: the speed on the stream that is in the mixer: tempo (pitch kept) when the tempo stream is there, the sample rate otherwise
			int streamInMixer = this.IsUserStream ? hBassStream
				: (BassMix.ChannelGetMixer(_hBassStream) != 0) ? _hBassStream
				: (BassMix.ChannelGetMixer(_hTempoStream) != 0) ? _hTempoStream
				: hBassStream;
			if ((this.IsUserStream || this._tempoFromStart || SoundManager.bIsTimeStretch) && _hTempoStream != 0 && streamInMixer == _hTempoStream)
				Bass.ChannelSetAttribute(streamInMixer, ChannelAttribute.Tempo, (float)(speed * 100 - 100));
			else
				Bass.ChannelSetAttribute(streamInMixer, ChannelAttribute.Frequency, (float)(_Frequency * speed * nOriginalFrequency));
		}
	}
	#endregion

	public bool bSpeedRaiseTooProblem = false;
	public bool bPlayEndAfterPlaybackContinuesChip = false; // これがtrueなら、本サウンドの再生終了のコールバック時に自動でミキサーから削除する

	private SyncProcedure _cbEndofStream = null!;

	/// <summary>
	/// Gain is applied "first" to the audio data, much as in a physical or
	/// software mixer. Later steps in the flow of audio apply "channel" level
	/// (e.g. AutomationLevel) and mixing group level (e.g. GroupLevel) before
	/// the audio is output.
	/// 
	/// This method, taking an number representing a percent value, is used
	/// for mixing in the SONGVOL value, when available. It is also used for
	/// DTXViewer preview mode.
	/// </summary>
	public void SetGain(double songVol) {
		SetGain(LinearPercentToLufs(songVol), null);
	}

	public double GetGainPercent() => LufsToLinearPercent(_gain);
	public Lufs GetGainLufs() => _gain;

	// 2018-08-27 twopointzero: We'll use the standard conversion until an appropriate curve can be selected
	public static Lufs LinearToLufs(double vol) => new(20.0 * Math.Log10(vol));
	public static double LufsToLinear(Lufs lufs) => Math.Pow(10, lufs.ToDouble() / 20.0);

	public static Lufs LinearPercentToLufs(double percent) => LinearToLufs(percent / 100.0);
	public static double LufsToLinearPercent(Lufs lufs) => 100.0 * LufsToLinear(lufs);

	// the value is linear to Lufs (0: -100 dB, 1: 0dB), as specified using Bass.Configure(Configuration.LogarithmicVolumeCurve, true);
	public static double LufsToLogarithmicVolume(Lufs lufs) => (lufs.ToDouble() / 100.0) + 1.0;
	public static Lufs LogarithmicVolumeToLufs(double vol) => new((vol - 1.0) * 100.0);

	/// <summary>
	/// Gain is applied "first" to the audio data, much as in a physical or
	/// software mixer. Later steps in the flow of audio apply "channel" level
	/// (e.g. AutomationLevel) and mixing group level (e.g. GroupLevel) before
	/// the audio is output.
	/// 
	/// This method, taking a LUFS gain value and a LUFS true audio peak value,
	/// is used for mixing in the loudness-metadata-base gain value, when available.
	/// </summary>
	public void SetGain(Lufs gain, Lufs? truePeak) {
		if (Equals(_gain, gain)) {
			return;
		}

		_gain = gain;
		_truePeak = truePeak;

		// NOTE: no per-change trace here (nor in AutomationLevel/GroupLevel/SetVolume). With
		// Trace.AutoFlush on, each line is a synchronous log-file flush — sounds whose volume is
		// adjusted CONTINUOUSLY (the myroom jukebox fades its SongPlayback stream with the player's
		// distance every step) turned these diagnostics into dozens of disk flushes per second and
		// visibly stuttered the frame loop.

		SetVolume();
	}

	/// <summary>
	/// AutomationLevel is applied "second" to the audio data, much as in a
	/// physical or sofware mixer and its channel level. Before this Gain is
	/// applied, and after this the mixing group level is applied.
	///
	/// This is currently used only for automated fade in and out as is the
	/// case right now for the song selection screen background music fade
	/// in and fade out.
	/// </summary>
	public float AutomationLevel {
		get => _automationLevel;
		set {
			if (_automationLevel == value) {
				return;
			}

			_automationLevel = value;

			SetVolume();
		}
	}

	/// <summary>
	/// GroupLevel is applied "third" to the audio data, much as in the sub
	/// mixer groups of a physical or software mixer. Before this both the
	/// Gain and AutomationLevel are applied, and after this the audio
	/// flows into the audio subsystem for mixing and output based on the
	/// master volume.
	///
	/// This is currently automatically managed for each sound based on the
	/// configured and dynamically adjustable sound group levels for each of
	/// sound effects, voice, song preview, and song playback.
	///
	/// See the SoundGroupLevelController and related classes for more.
	/// </summary>
	public float GroupLevel {
		private get => _groupLevel;
		set {
			if (_groupLevel == value) {
				return;
			}

			_groupLevel = value;

			SetVolume();
		}
	}

	private void SetVolume() {
		var automationLevel = LinearPercentToLufs(AutomationLevel);
		var groupLevel = LinearPercentToLufs(GroupLevel);

		var gain =
			_gain +
			automationLevel +
			groupLevel;

		var safeTruePeakGain = _truePeak?.Negate() ?? new Lufs(0);
		var finalGain = gain.Min(safeTruePeakGain);

		lufsVolume = finalGain;
	}

	private Lufs lufsVolume {
		set {
			if (this.IsBassSound) {
				var dbVolume = LufsToLogarithmicVolume(value).Clamp(0, 1);
				Bass.ChannelSetAttribute(this._hBassStream, ChannelAttribute.Volume, (float)dbVolume);
				Bass.ChannelSetAttribute(this._hTempoStream, ChannelAttribute.Volume, (float)dbVolume);
				if (this._stretch != null) Bass.ChannelSetAttribute(this._stretch.Handle, ChannelAttribute.Volume, (float)dbVolume);
			}
		}
	}

	/// <summary>
	/// <para>左:-100～中央:0～100:右。set のみ。</para>
	/// </summary>
	public float SoundPosition {
		get {
			if (this.IsBassSound) {
				float fPosition = 0.0f;
				if (!Bass.ChannelGetAttribute(this.hBassStream, ChannelAttribute.Pan, out fPosition))
					//if( BassMix.BASS_Mixer_ChannelGetEnvelopePos( this.hBassStream, BASSMIXEnvelope.BASS_MIXER_ENV_PAN, ref f位置 ) == -1 )
					return 0;
				return fPosition * 100;
			}
			return -9999;
		}
		set {
			if (this.IsBassSound) {
				float fPosition = Math.Min(Math.Max(value, -100), 100) / 100.0f;  // -100～100 → -1.0～1.0
																			//var nodes = new BASS_MIXER_NODE[ 1 ] { new BASS_MIXER_NODE( 0, f位置 ) };
																			//BassMix.BASS_Mixer_ChannelSetEnvelope( this.hBassStream, BASSMIXEnvelope.BASS_MIXER_ENV_PAN, nodes );
				Bass.ChannelSetAttribute(this.hBassStream, ChannelAttribute.Pan, fPosition);
			}
		}
	}

	public void SetPanning(float pan) {
		if (SoundPosition == pan) return;

		SoundPosition = pan;
	}

	public uint Pointer { get => (uint)this._hBassStream; }

	/// <summary>
	/// <para>全インスタンスリスト。</para>
	/// <para>～を作成する() で追加され、t解放する() or Dispose() で解放される。</para>
	/// </summary>
	public static readonly ObservableCollection<CSound> SoundInstances = new ObservableCollection<CSound>();
	private static readonly object _soundInstancesLock = new object();

	public static CSound[] GetAllSoundsSnapshot() {
		lock (_soundInstancesLock)
			return SoundInstances.ToArray();
	}

	/// <summary>queued audio, pinned source and decoded duration in bytes, excluding private decoder allocations.</summary>
	public (long queued, long pinned, long decoded) StreamBytes() {
		long queued = 0;
		if (IsBassSound && hBassStream > 0 && (hMixer == NoMixerHandle || BassMix.ChannelGetMixer(hBassStream) != 0))
			queued = UserStreamBufferedBytes;
		long pinned = hGC.IsAllocated && hGC.Target is byte[] data ? data.LongLength : 0;
		return (queued, pinned, nBytes > 0 && nBytes < long.MaxValue ? nBytes : 0);
	}

	public static void ShowAllCSoundFiles() {
		int i = 0;
		foreach (CSound cs in GetAllSoundsSnapshot()) {
			Debug.WriteLine(i++.ToString("d3") + ": " + Path.GetFileName(cs.FileName));
		}
	}

	public CSound(ESoundGroup soundGroup) {
		SoundGroup = soundGroup;
		this.SoundPosition = 0;
		this._Frequency = 1.0;
		this._PlaySpeed = 1.0;
		//			this._cbRemoveMixerChannel = new WaitCallback( RemoveMixerChannelLater );
		this._hBassStream = -1;
		this._hTempoStream = 0;
	}

	#region [ DTXMania用の変換 ]

	public void DisposeSound(CSound cs) {
		cs.tDispose();
	}

	public void SetLoop(bool looped) {
		if (IsBassSound) {
			if (_stretch != null) {
				_stretchLooped = looped;
				_stretch.SetLoop(looped);
				return;
			}
			if (looped) {
				Bass.ChannelAddFlag(this.hBassStream, BassFlags.Loop);
			} else {
				Bass.ChannelRemoveFlag(this.hBassStream, BassFlags.Loop);
			}
		}
	}

	public void PlayStart(double? msFrameworkTime = null) {
		tSetPositionToBegin();
		if (!bSpeedRaiseTooProblem)
			tPlay(false, msFrameworkTime);
	}
	public void PlayStart(bool looped, double? msFrameworkTime = null) {
		this.SetLoop(looped);
		tSetPositionToBegin();
		tPlay(looped, msFrameworkTime);
	}

	public void StopReset(double? msFrameworkTime = null) {
		tStop(msFrameworkTime);
		tSetPositionToBegin();
	}
	public void Pause(double? msFrameworkTime = null) {
		tStop(true, msFrameworkTime);
		this.PauseCount++;
	}
	public void Resume(bool looped, double? msFrameworkTime = null) {
		tPlay(looped, msFrameworkTime);
		this.PauseCount--;
	}
	public void Resume(long t, double? msFrameworkTime = null)  // ★★★★★★★★★★★★★★★★★★★★★★★★★★★★
	{
		Debug.WriteLine("t再生を再開する(long " + t + ")");
		tSetPosition(t);
		tPlay(msFrameworkTime);
		this.PauseCount--;
	}
	public bool IsPaused {
		get {
			if (this.IsBassSound) {
				if (this.hMixer == NoMixerHandle) {
					return Bass.ChannelIsActive(this.hBassStream) == PlaybackState.Paused;
				}
				bool ret = (!BassMixExtensions.ChannelIsPlaying(this.hBassStream)) &
						   (this.MixerPositionBytes() > 0);
				return ret;
			} else {
				return (this.PauseCount > 0);
			}
		}
	}
	public bool IsPlaying {
		get {
			if (this.hMixer == NoMixerHandle) {
				return Bass.ChannelIsActive(this.hBassStream) == PlaybackState.Playing;
			}
			// 基本的にはBASS_ACTIVE_PLAYINGなら再生中だが、最後まで再生しきったchannelも
			// BASS_ACTIVE_PLAYINGのままになっているので、小細工が必要。
			bool ret = BassMixExtensions.ChannelIsPlaying(this.hBassStream)
				&& !(this.MixerPositionBytes() >= nBytes);
			return ret;
		}
	}

	public bool IsFinishedPlaying {
		get {
			if (this.PauseCount > 0)
				return false; // paused in middle
			if (!this.IsBassSound)
				return true;
			if (this.hMixer == NoMixerHandle) {
				return Bass.ChannelIsActive(this.hBassStream) == PlaybackState.Paused
					|| Bass.ChannelGetPosition(this.hBassStream) >= nBytes;
			}
			return (!BassMixExtensions.ChannelIsPlaying(this.hBassStream))
				|| (this.MixerPositionBytes() >= nBytes);
		}
	}

	// where the mixer is in the sound, in bytes of the source (with the stretch, its own bytes are output samples)
	private long MixerPositionBytes()
		=> this._stretch?.PlayedSourceBytes() ?? BassMix.ChannelGetPosition(this.hBassStream);

	//public lint t時刻から位置を返す( long t )
	//{
	//    double num = ( n時刻 * this.db再生速度 ) * this.db周波数倍率;
	//    return (int) ( ( num * 0.01 ) * this.nSamplesPerSecond );
	//}
	#endregion


	public void tDispose() {
		tDispose(false);
	}

	public void tDispose(bool deleteInstance) {
		this.tDispose(deleteInstance, keepFileData: false);
	}
	private void tDispose(bool deleteInstance, bool keepFileData) {
		if (this.IsBassSound)       // stream数の削減用
		{
			tRemoveFromMixer();
			//_cbStreamXA = null;
			SoundManager.nStreams--;
		}
		bool disposeWithManaged = true;
		this.Dispose(disposeWithManaged, deleteInstance, keepFileData);
		//Debug.WriteLine( "Disposed: " + _bインスタンス削除 + " : " + Path.GetFileName( this.strファイル名 ) );
	}
	public void tPlay(double? msFrameworkTime = null) {
		tPlay(false, msFrameworkTime);
	}

	// ── offline-export capture ──────────────────────────────────────────────────────────────────
	// Every actual playback start and/or stop funnels through tPlay()/tStop(); the video exporter subscribes here
	// to log (file, virtual time, volume, pan) and later reproduce the session's audio offline.
	public static Action<CSound, double>? SoundPlayCapture = null;
	public static Action<CSound, double>? SoundStopCapture = null;

	/// <summary>Current effective BASS channel volume/pan of this sound (linear, 1.0/0.0 when unavailable).</summary>
	public (float volume, float pan) tGetChannelLevels() {
		float vol = 1f, pan = 0f;
		if (this.IsBassSound && this.hBassStream != 0) {
			if (Bass.ChannelGetAttribute(this.hBassStream, ChannelAttribute.Volume, out vol))
				vol = (float)LufsToLinear(LogarithmicVolumeToLufs(vol));
			else
				vol = 1f;
			if (!Bass.ChannelGetAttribute(this.hBassStream, ChannelAttribute.Pan, out pan)) pan = 0f;
		}
		return (vol, pan);
	}

#if DEBUG
	private static int s_profPlay = -1, s_profAdd = -1, s_profRemove = -1;
	private static int ProfSlot(ref int slot, string name) => slot >= 0 ? slot : slot = CFrameProfiler.Extra(name);
#endif

	public void tPlay(bool bLoop, double? msFrameworkTime = null) {
#if DEBUG
		long prof = CFrameProfiler.ExtraBegin();
		try {
			this.tPlayCore(bLoop, msFrameworkTime);
		} finally {
			CFrameProfiler.ExtraEnd(ProfSlot(ref s_profPlay, "sound: play"), prof);
		}
#else
		this.tPlayCore(bLoop, msFrameworkTime);
#endif
	}

	private void tPlayCore(bool bLoop, double? msFrameworkTime) {
		SoundStopCapture?.Invoke(this, msFrameworkTime ?? Game.dbTimeMs);
		SoundPlayCapture?.Invoke(this, msFrameworkTime ?? Game.dbTimeMs);
		this.SetLoop(bLoop);
		if (this.IsBassSound)           // BASSサウンド時のループ処理は、t再生を開始する()側に実装。ここでは「bループする」は未使用。
		{
			if (this.hMixer == NoMixerHandle) {
				Bass.ChannelPlay(this.hBassStream, false);
				return;
			}
			//Debug.WriteLine( "再生中?: " +  System.IO.Path.GetFileName(this.strファイル名) + " status=" + BassMix.BASS_Mixer_ChannelIsActive( this.hBassStream ) + " current=" + BassMix.BASS_Mixer_ChannelGetPosition( this.hBassStream ) + " nBytes=" + nBytes );
			bool b = BassMixExtensions.ChannelPlay(this.hBassStream);
			if (!b) {
				//Debug.WriteLine( "再生しようとしたが、Mixerに登録されていなかった: " + Path.GetFileName( this.strファイル名 ) + ", stream#=" + this.hBassStream + ", ErrCode=" + Bass.BASS_ErrorGetCode() );

				bool bb = AddBassSoundFromMixer();
				if (!bb) {
					Debug.WriteLine("Mixerへの登録に失敗: " + Path.GetFileName(this.FileName) + ", ErrCode=" + Bass.LastError);
				} else {
					//Debug.WriteLine( "Mixerへの登録に成功: " + Path.GetFileName( this.strファイル名 ) + ": " + Bass.BASS_ErrorGetCode() );
				}
				//this.t再生位置を先頭に戻す();

				bool bbb = BassMixExtensions.ChannelPlay(this.hBassStream);
				if (!bbb) {
					Debug.WriteLine("更に再生に失敗: " + Path.GetFileName(this.FileName) + ", ErrCode=" + Bass.LastError);
				} else {
					//						Debug.WriteLine("再生成功(ミキサー追加後)                       : " + Path.GetFileName(this.strファイル名));
				}
			} else {
				//Debug.WriteLine( "再生成功: " + Path.GetFileName( this.strファイル名 ) + " (" + hBassStream + ")" );
			}
		}
	}
	public void tStopAndRemoveFromMixer(double? msFrameworkTime = null) {
		tStop(false, msFrameworkTime);
		if (IsBassSound) {
			tRemoveFromMixer();
		}
	}
	public void tStop(double? msFrameworkTime = null) {
		tStop(false, msFrameworkTime);
	}
	private void tStop(bool pause, double? msFrameworkTime = null) {
		SoundStopCapture?.Invoke(this, msFrameworkTime ?? Game.dbTimeMs);
		if (this.IsBassSound) {
			if (this.hMixer == NoMixerHandle) {
				Bass.ChannelPause(this.hBassStream);
				this.PauseCount = 0;
				return;
			}
			//Debug.WriteLine( "停止: " + System.IO.Path.GetFileName( this.strファイル名 ) + " status=" + BassMix.BASS_Mixer_ChannelIsActive( this.hBassStream ) + " current=" + BassMix.BASS_Mixer_ChannelGetPosition( this.hBassStream ) + " nBytes=" + nBytes );
			BassMixExtensions.ChannelPause(this.hBassStream);
			if (!pause) {
				//		tBASSサウンドをミキサーから削除する();		// PAUSEと再生停止を区別できるようにすること!!
			}
		}
		this.PauseCount = 0;
	}

	public void tSetPositionToBegin() {
		if (this.IsUserStream) return;
		if (this.IsBassSound) {
			if (this._stretch != null) {
				this._stretch.Seek(0);
				return;
			}
			if (this.hMixer == NoMixerHandle) {
				Bass.ChannelSetPosition(this.hBassStream, 0);
				return;
			}
			BassMix.ChannelSetPosition(this.hBassStream, 0);
			//pos = 0;
		}
	}
	public void tSetPosition(long positionMs) {
		if (this.IsUserStream) return;
		if (this.IsBassSound) {
			// A stream that has a mixer but is not plugged into it cannot be seeked through the mixer, and it
			// does not need to be: AddBassSoundFromMixer rewinds it when it next starts. This is the normal
			// state of a system sound's idle buffer, so it is not an error.
			if (this.hMixer != NoMixerHandle && BassMix.ChannelGetMixer(this.hBassStream) == 0) return;
			bool b = true;
			try {
				if (this._stretch != null) {
					b = this._stretch.Seek(Bass.ChannelSeconds2Bytes(this._hBassStream, positionMs * this.Frequency * this.PlaySpeed / 1000.0));
					return;
				}
				long bytes = Bass.ChannelSeconds2Bytes(this.hBassStream, positionMs * this.Frequency * this.PlaySpeed / 1000.0);
				b = this.hMixer == NoMixerHandle
					? Bass.ChannelSetPosition(this.hBassStream, bytes, PositionFlags.Bytes)
					: BassMix.ChannelSetPosition(this.hBassStream, bytes, PositionFlags.Bytes);
			} catch (Exception e) {
				Trace.TraceError(e.ToString());
				Trace.TraceInformation(Path.GetFileName(this.FileName) + ": Seek error: " + e.ToString() + ": " + positionMs + "ms");
			} finally {
				if (!b) {
					Errors be = Bass.LastError;
					Trace.TraceInformation(Path.GetFileName(this.FileName) + ": Seek error: " + be.ToString() + ": " + positionMs + "MS");
				}
			}
			//if ( this.n総演奏時間ms > 5000 )
			//{
			//    Trace.TraceInformation( Path.GetFileName( this.strファイル名 ) + ": Seeked to " + n位置ms + "ms = " + Bass.BASS_ChannelSeconds2Bytes( this.hBassStream, n位置ms * this.db周波数倍率 * this.db再生速度 / 1000.0 ) );
			//}
		}
	}
	/// <summary>Playback position on the play-timer timeline in ms — the inverse of tSetPositonToBegin's
	/// mapping (source seconds ÷ (Frequency × PlaySpeed)). Returns -1 when unavailable.</summary>
	public long tGetPositionWallTimeMs() {
		if (!this.IsBassSound) return -1;
		long posByte = this.MixerPositionBytes();
		if (posByte < 0) return -1;
		double denom = this.Frequency * this.PlaySpeed;
		if (denom <= 0.0) return -1;
		return (long)(1000.0 * Bass.ChannelBytes2Seconds(this._stretch != null ? this._hBassStream : this.hBassStream, posByte) / denom);
	}

	/// <summary>
	/// デバッグ用
	/// </summary>
	/// <param name="positionByte"></param>
	/// <param name="positionMs"></param>
	public void tGetPlayPosition(out long positionByte, out double positionMs) {
		if (this.IsBassSound) {
			positionByte = this._stretch != null ? this._stretch.PlayedSourceBytes()
				: this.hMixer == NoMixerHandle
				? Bass.ChannelGetPosition(this.hBassStream)
				: BassMix.ChannelGetPosition(this.hBassStream);
			if (positionByte != -1) {
				positionMs = 1000 * Bass.ChannelBytes2Seconds(this._stretch != null ? this._hBassStream : this.hBassStream, positionByte);
				return;
			}
		}
		positionByte = 0;
		positionMs = 0.0;
	}


	public static void tResetAllSound() {
		foreach (var sound in GetAllSoundsSnapshot()) {
			sound.tDispose(false, keepFileData: true);   // tReloadSound makes the streams again from the same bytes
		}
	}
	internal static void tReloadSound(ISoundDevice device) {
		CSound[] sounds;
		lock (_soundInstancesLock) {
			if (CSound.SoundInstances.Count == 0)
				return;

			// サウンドを再生する際にインスタンスリストも更新されるので、配列にコピーを取っておき、リストはクリアする。
			sounds = CSound.SoundInstances.ToArray();
			CSound.SoundInstances.Clear();
		}


		// 配列に基づいて個々のサウンドを作成する。

		for (int i = 0; i < sounds.Length; i++) {
			try {
				switch (sounds[i].CurrnetCreateType) {
					#region [ ファイルから ]
					case CreateType.FromFile:
						string strFileName = sounds[i].FileName!;
						sounds[i].Dispose(true, false, keepFileData: true);
						device.tCreateSound(strFileName, sounds[i]);
						break;
					#endregion
					case CreateType.UserStream:
						// rebuilt in place: its owner keeps this instance and the procedure feeding it
						var s = sounds[i];
						s.Dispose(true, false);
						device.tCreateUserSound(s._userFrequency, s._userChannels, s._userSeconds, s._userProc!, s);
						break;
				}
			} catch (Exception e) {
				// one sound that cannot be rebuilt (its file gone) leaves the others to rebuild
				Trace.TraceWarning($"Could not rebuild a sound on the new device ({Path.GetFileName(sounds[i].FileName)}): {e.Message}");
			}
		}
	}

	// a new stream starts at full volume, normal speed and centred: the sound's settings go on it again
	private void ReapplyAttributes() {
		if (!this.IsBassSound) return;
		this.SetVolume();
		if (this.IsUserStream || this._tempoFromStart)
			this.SetSpeedWhilePlaying(this._PlaySpeed);
		else
			this.SetSpeed(this._PlaySpeed);
	}

	/// <summary>What a sound was doing when the sound device is about to be rebuilt.</summary>
	internal readonly record struct PlayState(CSound Sound, float Pan, bool Playing, bool Paused, bool Looped, long WallMs);

	internal static List<PlayState> tCaptureStates() {
		var states = new List<PlayState>();
		foreach (var s in GetAllSoundsSnapshot()) {
			if (!s.IsBassSound) continue;
			bool playing = s.IsPlaying, paused = !playing && s.IsPaused;
			bool looped = s._stretch != null ? s._stretchLooped : Bass.ChannelHasFlag(s.hBassStream, BassFlags.Loop);
			long wallMs = (playing || paused) && !s.IsUserStream ? Math.Max(0, s.tGetPositionWallTimeMs()) : 0;
			states.Add(new PlayState(s, s.SoundPosition, playing, paused, looped, wallMs));
		}
		return states;
	}

	/// <summary>Puts the captured states back on the rebuilt sounds. A sound that was playing goes on from
	/// where it would be by now (the output was silent for <paramref name="msOutage"/>); one that was paused
	/// waits at its place for its Resume.</summary>
	internal static void tRestoreStates(List<PlayState> states, double msOutage) {
		foreach (var st in states) {
			var s = st.Sound;
			if (!s.IsBassSound) continue;   // not rebuilt (disposed meanwhile, or its file is gone)
			if (st.Pan != 0) s.SoundPosition = st.Pan;
			if (!st.Playing && !st.Paused) continue;
			if (s.IsUserStream) {
				// its owner holds the samples and the clock: it only has to be playing again
				if (st.Playing) {
					s.AddBassSoundFromMixer();
					s.tPlay(st.Looped);
				}
				continue;
			}
			long wallMs = st.WallMs + (st.Playing ? (long)msOutage : 0);
			double msLength = s.dbTotalPlayTime / Math.Max(1e-6, s.Frequency * s.PlaySpeed);
			if (wallMs >= msLength) {
				if (!st.Looped || msLength < 1) continue;   // it would have ended by now
				wallMs %= (long)msLength;
			}
			s.AddBassSoundFromMixer();   // in the mixer, paused, at the start
			s.tSetPosition(wallMs);
			if (st.Playing) s.tPlay(st.Looped);
		}
	}

	#region [ Dispose-Finalizeパターン実装 ]
	//-----------------
	public void Dispose() {
		this.Dispose(true, true);
		GC.SuppressFinalize(this);
	}
	private void Dispose(bool deleteWithManaged, bool deleteInstance, bool keepFileData = false) {
		if (this.IsBassSound) {
			#region [ ASIO, WASAPI の解放 ]
			//-----------------
			if (_stretch != null) {
				// before its source, which it reads from
				if (this.hMixer != NoMixerHandle) BassMix.MixerRemoveChannel(this._stretch.Handle);
				this._stretch.Dispose();
				this._stretch = null;
			}
			if (_hTempoStream != 0) {
				if (this.hMixer != NoMixerHandle) BassMix.MixerRemoveChannel(this._hTempoStream);
				Bass.StreamFree(this._hTempoStream);
			}
			if (this.hMixer != NoMixerHandle) BassMix.MixerRemoveChannel(this._hBassStream);
			else Bass.ChannelStop(this._hBassStream);
			Bass.StreamFree(this._hBassStream);
			this.hBassStream = -1;
			this._hBassStream = -1;
			this._hTempoStream = 0;
			//-----------------
			#endregion
		}
		if (!keepFileData) this.tFreePinnedFile();   // after the streams that decoded from it

		if (deleteWithManaged) {
			//int freeIndex = -1;

			//if ( CSound.listインスタンス != null )
			//{
			//    freeIndex = CSound.listインスタンス.IndexOf( this );
			//    if ( freeIndex == -1 )
			//    {
			//        Debug.WriteLine( "ERR: freeIndex==-1 : Count=" + CSound.listインスタンス.Count + ", filename=" + Path.GetFileName( this.strファイル名 ) );
			//    }
			//}

			this.CurrentSoundDeviceType = ESoundDeviceType.Unknown;

			if (deleteInstance) {
				//try
				//{
				//    CSound.listインスタンス.RemoveAt( freeIndex );
				//}
				//catch
				//{
				//    Debug.WriteLine( "FAILED to remove CSound.listインスタンス: Count=" + CSound.listインスタンス.Count + ", filename=" + Path.GetFileName( this.strファイル名 ) );
				//}
				bool b;
				lock (_soundInstancesLock) { b = CSound.SoundInstances.Remove(this); }  // これだと、Clone()したサウンドのremoveに失敗する
				if (!b) {
					Debug.WriteLine("FAILED to remove CSound.listインスタンス: Count=" + CSound.SoundInstances.Count + ", filename=" + Path.GetFileName(this.FileName));
				}

			}
		}
	}
	~CSound() {
		this.Dispose(false, true);
	}
	//-----------------
	#endregion

	#region [ protected ]
	//-----------------
	protected enum CreateType { FromFile, UserStream, Unknown }
	protected CreateType CurrnetCreateType = CreateType.Unknown;
	protected ESoundDeviceType CurrentSoundDeviceType = ESoundDeviceType.Unknown;
	public string? FileName = null;
	protected GCHandle hGC;                         // pins the file bytes a song's stream decodes from
	private string? pinnedFileName;
	private const long MemoryStreamMinBytes = 1024 * 1024;
	// set by the chart loader around its sounds: only a chart's audio is read whole (menu music keeps streaming)
	[ThreadStatic] public static bool ReadSongFileWhole;
	protected int _hTempoStream = 0;
	// Keep Pitch with Signalsmith Stretch (song and preview sounds): in the mixer in place of the tempo stream
	private TimeStretchStream? _stretch;
	private bool _stretchLooped;

	// How the tempo stream keeps the pitch: it plays the sound as short overlapping pieces and leaves some out (at
	// x2.0 every other one). The quick search for where the pieces join sounded choppy at high speeds; the full
	// search joins them more cleanly. BASS_FX picks the piece lengths for the speed itself.
	public static void SetTimeStretchQuality(int hTempoStream)
		=> Bass.ChannelSetAttribute(hTempoStream, ChannelAttribute.TempoUseQuickAlgorithm, 0);
	private bool _tempoFromStart;   // the tempo stream is the one in the mixer at every speed, x1.000 included
	protected int _hBassStream = -1;                    // ASIO, WASAPI 用
	protected int hBassStream = 0;                      // #31076 2013.4.1 yyagi; プロパティとして実装すると動作が低速になったため、
														// tBASSサウンドを作成する_ストリーム生成後の共通処理()のタイミングと、
														// 再生速度を変更したタイミングでのみ、
														// hBassStreamを更新するようにした。
														//{
														//    get
														//    {
														//        if ( _hTempoStream != 0 && !this.bIs1倍速再生 )	// 再生速度がx1.000のときは、TempoStreamを用いないようにして高速化する
														//        {
														//            return _hTempoStream;
														//        }
														//        else
														//        {
														//            return _hBassStream;
														//        }
														//    }
														//    set
														//    {
														//        _hBassStream = value;
														//    }
														//}
	public const int NoMixerHandle = 0;    // hMixer value signalling mixerless direct playback
	protected int hMixer = -1;  // 設計壊してゴメン Mixerに後で登録するときに使う
								//-----------------
	#endregion

	#region [ private ]
	//-----------------
	private bool IsBassSound => SoundManager.IsDeviceTypeSupported(this.CurrentSoundDeviceType);
	private Lufs _gain = DefaultGain;
	private Lufs? _truePeak = null;
	private float _automationLevel = DefaultAutomationLevel;
	private float _groupLevel = DefaultGroupLevel;
	private long nBytes = 0;
	private int PauseCount = 0;
	private int nOriginalFrequency = 0;
	private double _Frequency = 1.0;
	private double _PlaySpeed = 1.0;
	private bool IsNormalSpeed = true;

	// A stream fed from code through a BASS stream procedure (a video's audio track). The owner holds the
	// samples and the position, so the BASS position calls are no-ops here; pause, resume and volume work as
	// on any other sound, and the speed is applied live on the stream in the mixer (SetSpeedWhilePlaying). When the
	// sound device is rebuilt it is rebuilt in place around the same procedure.
	public bool IsUserStream { get; private set; }
	private StreamProcedure? _userProc;   // referenced for as long as BASS may call it
	private int _userFrequency, _userChannels;
	private double _userSeconds;

	private void CreateBassGenericSound(Action<CSound> createImpl, ESoundDeviceType deviceType) {
		try {
			this.CurrentSoundDeviceType = deviceType; // set before common processings, so that IsBassSound is true and the sound's attributes can be successfully initialized
			createImpl(this);
			++SoundManager.nStreams;
		} catch (Exception) {
			this.tFreeFailedMemoryStream();
			this.CurrentSoundDeviceType = ESoundDeviceType.Unknown;
			throw;
		}
	}
	// Without mixer: playable stream (direct output). With mixer: decoding-only stream (output from mixer).
	public void CreateBassSound(string strFileName, int hMixer, BassFlags flags = BassFlags.Default, ESoundDeviceType deviceType = ESoundDeviceType.Bass)
		=> CreateBassGenericSound(sound => sound.CreateBassSoundImpl(strFileName, hMixer, flags | ((hMixer == NoMixerHandle) ? 0 : BassFlags.Decode)), deviceType);
	public void CreateBassUserSound(int frequency, int channels, double durationSeconds, int hMixer, StreamProcedure proc, ESoundDeviceType deviceType = ESoundDeviceType.Bass, bool timeStretch = false)
		=> CreateBassGenericSound(sound => sound.CreateBassUserSoundImpl(frequency, channels, durationSeconds, hMixer, proc, timeStretch), deviceType);

	private void CreateBassUserSoundImpl(int frequency, int channels, double durationSeconds, int hMixer, StreamProcedure proc, bool timeStretch = false) {
		this.CurrnetCreateType = CreateType.UserStream;
		this.FileName = "";
		this.IsUserStream = true;
		this._userProc = proc;
		this._userFrequency = frequency;
		this._userChannels = channels;
		this._userSeconds = durationSeconds;

		// Without mixer: playable stream (direct output). With mixer: decoding-only stream (output from mixer).
		var flags = BassFlags.Float | ((hMixer == NoMixerHandle) ? 0 : BassFlags.Decode);
		this._hBassStream = Bass.CreateStream(frequency, channels, flags, proc, IntPtr.Zero);
		if (this._hBassStream == 0)
			throw new Exception(string.Format("サウンドストリームの生成に失敗しました。(BASS_StreamCreate user)[{0}]", Bass.LastError.ToString()));

		nBytes = durationSeconds > 0 ? Bass.ChannelSeconds2Bytes(this._hBassStream, durationSeconds) : long.MaxValue;

		tBASSSoundCreate_StreamCreateAfterCommonProcess(hMixer, timeStretch);
	}

	/// <summary>Bytes taken from the stream procedure and not yet heard: the mixer's buffering, or BASS's own playback buffer without a mixer.</summary>
	public long UserStreamBufferedBytes {
		get {
			if (!this.IsBassSound) return 0;
			if (this.hMixer == NoMixerHandle) {
				int buffered = Bass.ChannelGetData(this.hBassStream, IntPtr.Zero, (int)DataFlags.Available);
				return buffered < 0 ? 0 : buffered;
			}
			long pulled = Bass.ChannelGetPosition(this.hBassStream);
			long output = BassMix.ChannelGetPosition(this.hBassStream);
			if (pulled < 0 || output < 0) return 0;
			return Math.Max(0, pulled - output);
		}
	}

	/// <summary>Drops what the mixer still buffers from the stream (a seek); false when BASS refuses.</summary>
	public bool UserStreamFlush() {
		if (!this.IsBassSound) return false;
		return this.hMixer == NoMixerHandle
			? Bass.ChannelSetPosition(this.hBassStream, 0)
			: BassMix.ChannelSetPosition(this.hBassStream, 0);
	}

	public long UserStreamBytesPerSecond => this.IsBassSound ? Bass.ChannelSeconds2Bytes(this._hBassStream, 1.0) : 0;

	private void CreateBassSoundImpl(string strFileName, int hMixer, BassFlags flags) {
		this.CurrnetCreateType = CreateType.FromFile;
		this.FileName = strFileName;


		// BASSファイルストリームを作成。

		bool isOpus = string.Equals(Path.GetExtension(strFileName), ".opus", StringComparison.OrdinalIgnoreCase);
		// A stream on a file reads it as it decodes, on the mixing thread, where a slow disk read stalls the output.
		// Song audio is read whole once and decoded from memory; the bytes stay through a device rebuild.
		if (!(this.hGC.IsAllocated && this.pinnedFileName == strFileName)) {
			this.tFreePinnedFile();
			if (ReadSongFileWhole && this.SoundGroup == ESoundGroup.SongPlayback && new FileInfo(strFileName).Length >= MemoryStreamMinBytes) {
				this.hGC = GCHandle.Alloc(File.ReadAllBytes(strFileName), GCHandleType.Pinned);
				this.pinnedFileName = strFileName;
			}
		}
		if (this.hGC.IsAllocated) {
			IntPtr data = this.hGC.AddrOfPinnedObject();
			long length = ((byte[])this.hGC.Target!).LongLength;
			this._hBassStream = isOpus
				? BassOpus.CreateStream(data, 0, length, flags)
				: Bass.CreateStream(data, 0, length, flags);
		} else {
			this._hBassStream = isOpus
				? BassOpus.CreateStream(strFileName, 0, 0, flags)
				: Bass.CreateStream(strFileName, 0, 0, flags);
		}
		if (this._hBassStream == 0) {
			Errors errcode = Bass.LastError;
			throw new Exception(string.Format("サウンドストリームの生成に失敗しました。(BASS_StreamCreateFile)[{0}]", errcode.ToString()));
		}

		nBytes = Bass.ChannelGetLength(this._hBassStream);

		// a song preview changes speed while it plays (the song speed keys): with time-stretch its tempo stream is
		// in the mixer from the start, so the pitch stays as in the game
		tBASSSoundCreate_StreamCreateAfterCommonProcess(hMixer, this.SoundGroup == ESoundGroup.SongPreview && SoundManager.bIsTimeStretch);
	}

	// only once no stream decodes from them
	private void tFreePinnedFile() {
		if (this.hGC.IsAllocated) this.hGC.Free();
		this.pinnedFileName = null;
	}

	// a creation that failed after its stream was made from memory: the stream goes before the bytes it reads
	private void tFreeFailedMemoryStream() {
		this._stretch?.Dispose();
		this._stretch = null;
		if (this._hTempoStream != 0)
			Bass.StreamFree(this._hTempoStream);   // frees its source as well
		if (this._hBassStream != -1)
			Bass.StreamFree(this._hBassStream);
		this._hTempoStream = 0;
		this._hBassStream = -1;
		this.hBassStream = -1;
		this.tFreePinnedFile();
	}

	private void tBASSSoundCreate_StreamCreateAfterCommonProcess(int hMixer, bool userTimeStretch = false) {
		// 個々のストリームの出力をテンポ変更のストリームに入力する。テンポ変更ストリームの出力を、Mixerに出力する。

		//			if ( CSound管理.bIsTimeStretch )	// TimeStretchのON/OFFに関わりなく、テンポ変更のストリームを生成する。後からON/OFF切り替え可能とするため。
		// Keep Pitch on a song or its preview: Signalsmith Stretch, in the mixer from the start at every speed, when the
		// library is there; otherwise BASS_FX's tempo stream
		if (hMixer != NoMixerHandle && SoundManager.bIsTimeStretch && this.CurrnetCreateType == CreateType.FromFile
			&& this.SoundGroup is ESoundGroup.SongPlayback or ESoundGroup.SongPreview)
			this._stretch = TimeStretchStream.Create(this._hBassStream);
		if (this._stretch != null) {
			this._tempoFromStart = true;
			this.hBassStream = this._stretch.Handle;
			this._stretch.SetSpeed(this._PlaySpeed);
			this._stretch.SetLoop(this._stretchLooped);
		} else {
			if (hMixer != NoMixerHandle) {
				this._hTempoStream = BassFx.TempoCreate(this._hBassStream, BassFlags.Decode | BassFlags.FxFreeSource);
				if (this._hTempoStream == 0) {
					Errors errcode = Bass.LastError;
					throw new Exception(string.Format("サウンドストリームの生成に失敗しました。(BASS_FX_TempoCreate)[{0}]", errcode.ToString()));
				} else {
					SetTimeStretchQuality(this._hTempoStream);
				}
			}

			// with time-stretch the tempo stream is the one in the mixer from the start, so the speed can change
			// at any time without touching the mixer
			this._tempoFromStart = _hTempoStream != 0 && userTimeStretch;
			if (_hTempoStream != 0 && (userTimeStretch || !this.IsNormalSpeed))  // 再生速度がx1.000のときは、TempoStreamを用いないようにして高速化する
			{
				this.hBassStream = _hTempoStream;
			} else {
				this.hBassStream = _hBassStream;
			}
		}

		if (hMixer != NoMixerHandle) {
			// #32248 再生終了時に発火するcallbackを登録する (演奏終了後に再生終了するチップを非同期的にミキサーから削除するため。)
			// BASS calls it from its sync thread, not inside the mix (a sync on a decoding channel is mixtime even
			// without the Mixtime flag). A queued call can come after a rebuild, so the delegate lives with the sound.
			_cbEndofStream ??= new SyncProcedure(CallbackEndofStream);
			Bass.ChannelSetSync(hBassStream, SyncFlags.End | SyncFlags.Thread, 0, _cbEndofStream, IntPtr.Zero);
		}

		// n総演奏時間の取得; DTXMania用に追加。
		double seconds = Bass.ChannelBytes2Seconds(this._hBassStream, nBytes);
		this.dbTotalPlayTime = seconds * 1000;
		this.TotalPlayTime = (int)Math.Ceiling(this.dbTotalPlayTime);
		//this.pos = 0;
		this.hMixer = hMixer;
		float freq = 0.0f;
		if (!Bass.ChannelGetAttribute(this._hBassStream, ChannelAttribute.Frequency, out freq)) {
			Errors errcode = Bass.LastError;
			throw new Exception(string.Format("サウンドストリームの周波数取得に失敗しました。(BASS_ChannelGetAttribute)[{0}]", errcode.ToString()));
		}
		this.nOriginalFrequency = (int)freq;

		// インスタンスリストに登録。

		this.ReapplyAttributes();
		lock (_soundInstancesLock) { CSound.SoundInstances.Add(this); }
	}
	//-----------------

	//private int pos = 0;
	//private int CallbackPlayingXA( int handle, IntPtr buffer, int length, IntPtr user )
	//{
	//    int bytesread = ( pos + length > Convert.ToInt32( nBytes ) ) ? Convert.ToInt32( nBytes ) - pos : length;

	//    Marshal.Copy( byArrWAVファイルイメージ, pos, buffer, bytesread );
	//    pos += bytesread;
	//    if ( pos >= nBytes )
	//    {
	//        // set indicator flag
	//        bytesread |= (int) BASSStreamProc.BASS_STREAMPROC_END;
	//    }
	//    return bytesread;
	//}
	/// <summary>
	/// ストリームの終端まで再生したときに呼び出されるコールバック
	/// </summary>
	/// <param name="handle"></param>
	/// <param name="channel"></param>
	/// <param name="data"></param>
	/// <param name="user"></param>
	private void CallbackEndofStream(int handle, int channel, int data, IntPtr user)    // #32248 2013.10.14 yyagi
	{
		// Trace.TraceInformation( "Callback!(remove): " + Path.GetFileName( this.strファイル名 ) );
		if (bPlayEndAfterPlaybackContinuesChip)         // 演奏終了後に再生終了するチップ音のミキサー削除は、再生終了のコールバックに引っ掛けて、自前で行う。
		{                                                   // そうでないものは、ミキサー削除予定時刻に削除する。
			RemoveBassSoundFromMixer(channel);
		}
	}

	// mixerからの削除

	public bool tRemoveFromMixer() {
		return RemoveBassSoundFromMixer(this.hBassStream);
	}
	public bool RemoveBassSoundFromMixer(int channel) {
		if (this.hMixer == NoMixerHandle) return true;    // direct playback uses no mixer
#if DEBUG
		long prof = CFrameProfiler.ExtraBegin();
		bool b = BassMix.MixerRemoveChannel(channel);
		CFrameProfiler.ExtraEnd(ProfSlot(ref s_profRemove, "sound: remove from mixer"), prof);
#else
		bool b = BassMix.MixerRemoveChannel(channel);
#endif
		if (b) {
			Interlocked.Decrement(ref SoundManager.nMixing);
			//				Debug.WriteLine( "Removed: " + Path.GetFileName( this.strファイル名 ) + " (" + channel + ")" + " MixedStreams=" + CSound管理.nMixing );
		}
		return b;
	}


	// mixer への追加

	public bool AddBassSoundFromMixer() {
#if DEBUG
		long prof = CFrameProfiler.ExtraBegin();
		try {
			return this.AddBassSoundFromMixerCore();
		} finally {
			CFrameProfiler.ExtraEnd(ProfSlot(ref s_profAdd, "sound: add to mixer"), prof);
		}
#else
		return this.AddBassSoundFromMixerCore();
#endif
	}

	private bool AddBassSoundFromMixerCore() {
		if (this.hMixer == NoMixerHandle) return true;    // direct playback uses no mixer
		if (BassMix.ChannelGetMixer(hBassStream) == 0) {
			BassFlags bf = BassFlags.SpeakerFront | BassFlags.MixerChanNoRampin | BassFlags.MixerChanPause;
			Interlocked.Increment(ref SoundManager.nMixing);

			// preloadされることを期待して、敢えてflagからはBASS_MIXER_PAUSEを外してAddChannelした上で、すぐにPAUSEする
			// -> ChannelUpdateでprebufferできることが分かったため、BASS_MIXER_PAUSEを使用することにした

			bool b1 = BassMix.MixerAddChannel(this.hMixer, this.hBassStream, bf);
			//bool b2 = BassMix.BASS_Mixer_ChannelPause( this.hBassStream );
			tSetPositionToBegin();   // StreamAddChannelの後で再生位置を戻さないとダメ。逆だと再生位置が変わらない。
									//Trace.TraceInformation( "Add Mixer: " + Path.GetFileName( this.strファイル名 ) + " (" + hBassStream + ")" + " MixedStreams=" + CSound管理.nMixing );
			Bass.ChannelUpdate(this.hBassStream, 0);    // pre-buffer
			return b1;  // &b2;
		}
		return true;
	}

	#endregion
}
