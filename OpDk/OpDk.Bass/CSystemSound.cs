using System.Diagnostics;

namespace OpDk;

/// <summary>A sound file loaded twice, so it can start again while it still plays.</summary>
public class CSystemSound : ILoadedSound {
	// static フィールド

	public static CSystemSound? rLastPlaybackExclusiveSystemSound;

	public ESoundGroup SoundGroup { get; private init; }

	// フィールド、プロパティ

	public bool bPlayed;
	public bool bCompactTarget;
	private bool _bLoop;
	public bool bLoop {
		get => _bLoop;
		set {
			this.rSound[0]?.SetLoop(value);
			this.rSound[1]?.SetLoop(value);
			_bLoop = value;
		}
	}
	public bool bNotLoadedYet;
	public bool bLoadedSuccessfuly;
	public bool bExclusive;
	public string strFileName = "";

	// a BGM started during a transition waits until the fade-in ends; it reads as playing meanwhile
	internal bool HoldExempt;                    // a transition's own sounds play at once
	private bool _held, _heldResume;
	private long? _heldTimestamp;
	private static readonly List<CSystemSound> _heldSounds = [];

	private bool HoldBack => SoundGroup == ESoundGroup.SongPlayback && !HoldExempt && BassSound.Host.HoldsNewMusic();

	private void Hold(bool resume) {
		if (!_held) { _held = true; _heldSounds.Add(this); }
		_heldResume = resume;
		_heldTimestamp = null;
	}

	private void DropHold() {
		if (!_held) return;
		_held = false;
		_heldSounds.Remove(this);
	}

	internal static void ReleaseHeld() {
		var held = _heldSounds.ToArray();
		_heldSounds.Clear();
		foreach (var s in held) {
			if (!s._held) continue;
			s._held = false;
			if (s.bDisposed) continue;
			s.tPlay(s._heldResume);
			if (s._heldTimestamp is long ms) s.SetTimestamp(ms);
		}
	}

	internal static void DropHeld() {
		foreach (var s in _heldSounds) s._held = false;
		_heldSounds.Clear();
	}

	private CSound? nowSound => this.rSound[1 - this.nNextPlayingSoundNumber];
	private CSound? nextSound => this.rSound[this.nNextPlayingSoundNumber];
	public bool bIsPlaying {
		get => _held || (this.nowSound?.IsPlaying ?? false);
	}
	public bool bIsFinishedPlaying {
		get => !_held && (this.nowSound?.IsFinishedPlaying ?? false);
	}
	public float nPosition_CurrentlyPlayingSound {
		get => this.nowSound?.SoundPosition ?? 0;
		set => this.nowSound?.SetPanning(value);
	}
	public float nPosition_NextPlayingSound {
		get => nextSound?.SoundPosition ?? 0;
		set => nextSound?.SetPanning(value);
	}
	public double VolumePercent => this.nowSound?.GetGainPercent() ?? 100;
	public float nAutomationLevel_CurrentSound {
		get => this.nowSound?.AutomationLevel ?? 0;
		set {
			CSound? sound = this.nowSound;
			if (sound != null) {
				sound.AutomationLevel = value;
			}
		}
	}
	public double msTimeStamp_nowSound {
		get {
			if (_held) return _heldTimestamp ?? 0;
			double msTimeStamp = 0;
			this.nowSound?.tGetPlayPosition(out var bytesTimeStamp, out msTimeStamp);
			return msTimeStamp;
		}
	}
	public double msTimeStamp_nextSound {
		get {
			double msTimeStamp = 0;
			this.nextSound?.tGetPlayPosition(out var bytesTimeStamp, out msTimeStamp);
			return msTimeStamp;
		}
	}
	public double Speed => this.nowSound?.PlaySpeed ?? 1;
	public double nLength => nLength_of(0); // all rSound[i] has the same audio loaded
	public double nLength_of(int i)
		=> this.rSound[i]?.dbTotalPlayTime ?? 0; // only for debugging purpose

	public uint Pointer { get => this.rSound[0]?.Pointer ?? 0; }


	/// <summary>
	/// コンストラクタ
	/// </summary>
	/// <param name="strFileName"></param>
	/// <param name="bLoop"></param>
	/// <param name="bExclusive"></param>
	/// <param name="bCompact対象"></param>
	public CSystemSound(string strFileName, bool bLoop, bool bExclusive, bool bCompactTarget, ESoundGroup soundGroup) {
		this.strFileName = strFileName;
		this.bLoop = bLoop;
		this.bExclusive = bExclusive;
		this.bCompactTarget = bCompactTarget;
		SoundGroup = soundGroup;
		this.bNotLoadedYet = true;
		this.bPlayed = false;
	}

	public void UpdateSound(CSystemSound sound) {
		if (sound.bDisposed)
			return;
		this.Dispose();
		this.rSound = sound.rSound;
		this.strFileName = sound.strFileName;

		this.bLoadedSuccessfuly = sound.bLoadedSuccessfuly;
		this.bDisposed = sound.bDisposed;
	}


	// メソッド

	public void tLoading() {
		this.bNotLoadedYet = false;
		this.bLoadedSuccessfuly = false;
		if (string.IsNullOrEmpty(this.strFileName))
			throw new InvalidOperationException("ファイル名が無効です。");

		if (!File.Exists(BassSound.Host.FullPath(this.strFileName))) {
			Trace.TraceWarning($"File not found: {this.strFileName}");
			return;
		}

		for (int i = 0; i < 2; i++)     // 一旦Cloneを止めてASIO対応に専念
		{
			try {
				this.rSound[i] = BassSound.Host.Manager()?.tCreateSound(BassSound.Host.FullPath(this.strFileName), SoundGroup);
			} catch {
				this.rSound[i] = null;
				throw;
			}
		}
		this.bLoadedSuccessfuly = true;
		this.bDisposed = false;
	}
	public void tPlay(bool resume, double? msFrameworkTime = null) {
		if (HoldBack) {
			Hold(resume);
			return;
		}
		if (this.bNotLoadedYet) {
			try {
				tLoading();
			} catch (Exception e) {
				Trace.TraceError(e.ToString());
				Trace.TraceError("An exception occurred; continuing. (17668977-4686-4aa7-b3f0-e0b9a44975b8)");
				this.bNotLoadedYet = false;
			}
		}
		if (this.bExclusive) {
			if (rLastPlaybackExclusiveSystemSound != null)
				rLastPlaybackExclusiveSystemSound.tStop(msFrameworkTime);

			rLastPlaybackExclusiveSystemSound = this;
		}
		if (resume) {
			this.rSound[0]?.Resume(this.bLoop, msFrameworkTime);
			this.rSound[1]?.Resume(this.bLoop, msFrameworkTime);
		} else {
			this.nextSound?.PlayStart(this.bLoop, msFrameworkTime);
		}

		this.bPlayed = true;
		this.nNextPlayingSoundNumber = 1 - this.nNextPlayingSoundNumber;
	}
	public void tPlay(double? msFrameworkTime = null) => tPlay(resume: false, msFrameworkTime: msFrameworkTime);
	public void tResume(double? msFrameworkTime = null) => tPlay(resume: true, msFrameworkTime: msFrameworkTime);
	public void tStop(bool pause, double? msFrameworkTime = null) {
		DropHold();
		this.bPlayed = false;

		if (pause) {
			this.rSound[0]?.Pause(msFrameworkTime);
			this.rSound[1]?.Pause(msFrameworkTime);
		} else {
			this.rSound[0]?.tStop(msFrameworkTime);
			this.rSound[1]?.tStop(msFrameworkTime);
		}
		if (rLastPlaybackExclusiveSystemSound == this)
			rLastPlaybackExclusiveSystemSound = null;
	}
	public void tStop(double? msFrameworkTime = null) => tStop(pause: false, msFrameworkTime: msFrameworkTime);
	public void tPause(double? msFrameworkTime = null) => tStop(pause: true, msFrameworkTime: msFrameworkTime);

	public void SetPanning(float pan) {
		nPosition_CurrentlyPlayingSound = pan;
		nPosition_NextPlayingSound = pan;
	}

	public void SetVolume(double vol) {
		this.rSound[0]?.SetGain(vol);
		this.rSound[1]?.SetGain(vol);
	}

	public void SetSpeed(double speed) {
		if (this.rSound[0] != null) this.rSound[0]!.SetSpeedWhilePlaying(speed);
		if (this.rSound[1] != null) this.rSound[1]!.SetSpeedWhilePlaying(speed);
	}

	public void SetTimestamp(long ms) {
		if (_held) {
			_heldTimestamp = ms;
			return;
		}
		if (this.bNotLoadedYet) {
			try {
				tLoading();
			} catch (Exception e) {
				Trace.TraceError(e.ToString());
				Trace.TraceError("An exception occurred; continuing. (17668977-4686-4aa7-b3f0-e0b9a44975b8)");
				this.bNotLoadedYet = false;
			}
		}
		// the buffer that plays; the idle one starts from the beginning whenever it is next used
		this.nowSound?.tSetPosition(ms);
	}

	public void tAddMixer() {
		if (BassSound.Host.Manager()!.GetCurrentSoundDeviceType() != "DirectShow") {
			for (int i = 0; i < 2; i++) {
				if (this.rSound[i] != null) {
					BassSound.Host.Manager()!.AddMixer(this.rSound[i]!);
				}
			}
		}
	}

	public void tRemoveMixer() {
		if (BassSound.Host.Manager()!.GetCurrentSoundDeviceType() != "DirectShow") {
			for (int i = 0; i < 2; i++) {
				if (this.rSound[i] != null) {
					BassSound.Host.Manager()!.RemoveMixer(this.rSound[i]!);
				}
			}
		}
	}

	#region [ IDisposable 実装 ]
	//-----------------
	public void Dispose() {
		DropHold();
		if (!this.bDisposed) {
			for (int i = 0; i < 2; i++) {
				if (this.rSound[i] != null) {
					BassSound.Host.Manager()!.tDisposeSound(this.rSound[i]!);
					this.rSound[i] = null;
				}
			}
			this.bLoadedSuccessfuly = false;
			this.bDisposed = true;
		}
	}
	//-----------------
	#endregion

	#region [ ILoadedSound ]
	void ILoadedSound.Play() => tPlay();
	void ILoadedSound.Resume() => tResume();
	void ILoadedSound.Pause() => tPause();
	void ILoadedSound.Stop() => tStop();
	bool ILoadedSound.Playing => bIsPlaying;
	bool ILoadedSound.Finished => bIsFinishedPlaying;
	bool ILoadedSound.Loop { get => bLoop; set => bLoop = value; }
	float ILoadedSound.Pan { get => nPosition_CurrentlyPlayingSound; set => SetPanning(value); }
	double ILoadedSound.Volume { get => VolumePercent; set => SetVolume(value); }
	double ILoadedSound.Speed { get => Speed; set => SetSpeed(value); }
	double ILoadedSound.Length => nLength;
	double ILoadedSound.Position { get => msTimeStamp_nowSound; set => SetTimestamp((long)value); }

	internal IReadOnlyList<CSound?> Buffers => rSound;
	#endregion

	#region [ private ]
	//-----------------
	private bool bDisposed;
	private int nNextPlayingSoundNumber;
	private CSound?[] rSound = new CSound?[2];
	//-----------------
	#endregion
}
