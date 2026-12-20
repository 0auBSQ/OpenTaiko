using System.Drawing;
using FDK;

namespace OpenTaiko;

class CActImplTrainingMode : CActivity {
	public CActImplTrainingMode() {
		base.IsDeActivated = true;
	}

	public override void Activate() {
		this.nCurrentMeasure = 0;
		this.bTrainingPAUSE = false;
		this.nLastPlayPositionms = 0;
		foreach (var repeat in new[] { this.repeatMoveForward, this.repeatMoveBack, this.repeatSkipForward, this.repeatSkipBack })
			repeat.Reset();
		this.bDraggingProgressBar = false;
		this.wheelRest = 0;

		base.Activate();

		CTja dTX = OpenTaiko.TJA!;

		var measureCount = 1;
		var bIsInGoGo = false;

		int endtime = 1;
		int bgmlength = 1;

		for (int index = 0; index < OpenTaiko.TJA!.listChip.Count; index++) {
			if (OpenTaiko.TJA.listChip[index].nChannelNo == 0xff) {
				endtime = OpenTaiko.TJA.listChip[index].nSoundTimems;
				break;
			}
		}
		for (int index = 0; index < OpenTaiko.TJA.listChip.Count; index++) {
			if (OpenTaiko.TJA.listChip[index].nChannelNo == 0x01) {
				bgmlength = OpenTaiko.TJA.listChip[index].GetDuration() + OpenTaiko.TJA.listChip[index].nSoundTimems;
				break;
			}
		}

		length = Math.Max(endtime, bgmlength);

		gogoXList = new List<int>();
		JumpPointList = new List<STJUMPP>();

		for (int i = 0; i < dTX.listChip.Count; i++) {
			CChip pChip = dTX.listChip[i];

			if (pChip.nIntValue_InternalNumber > measureCount && pChip.nChannelNo == 0x50) measureCount = pChip.nIntValue_InternalNumber;

			if (pChip.nChannelNo == 0x9E && !bIsInGoGo) {
				bIsInGoGo = true;

				var current = pChip.dbSoundTimems;
				var width = 0;
				if (OpenTaiko.Tx.Tokkun_ProgressBar != null) width = OpenTaiko.Tx.Tokkun_ProgressBar.szTextureSize.Width;

				this.gogoXList.Add((int)(width * (current / length)));
			}
			if (pChip.nChannelNo == 0x9F && bIsInGoGo) {
				bIsInGoGo = false;
			}
		}

		this.nMeasureCount = measureCount;
		this.measureTimes = new double[measureCount];
		for (int i = 0; i < measureCount; i++)
			this.measureTimes[i] = dTX.listChip.ElementAtOrDefault(dTX.GetListChipIndexOfMeasure(i + 1))?.dbSoundTimems ?? 0;
		this.msCursor = this.msPracticePoint = this.measureTimes[0];

		if (OpenTaiko.Tx.Tokkun_Background_Up != null) this.ctBackgroundScrollTimer = new CCounter(1, OpenTaiko.Tx.Tokkun_Background_Up.szTextureSize.Width, 16, OpenTaiko.Timer);
	}

	public override void DeActivate() {
		length = 1;
		gogoXList = null;
		JumpPointList = null;

		this.ctScrollCounter = null;
		this.ctBackgroundScrollTimer = null;
		base.DeActivate();
	}

	public override void CreateManagedResource() {
		base.CreateManagedResource();
	}

	public override void ReleaseManagedResource() {
		base.ReleaseManagedResource();
	}

	public override int Draw() {
		CTja tja = OpenTaiko.TJA!;

		if (!base.IsDeActivated) {
			if (base.IsFirstDraw) {
				base.IsFirstDraw = false;
			}

			OpenTaiko.actTextConsole.Print(0, 0, CTextConsole.EFontType.White, "TRAINING MODE (BETA)");

			bool bMenuOpen = OpenTaiko.stageGameScreen.IsPauseMenuOpen; // play is not to go on behind it
			if (!bMenuOpen && OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingPause.IsPressedExcludePlayer(this.bTrainingPAUSE ? null : 0)) {
				if (this.bTrainingPAUSE) {
					this.tResumePlay();
					OpenTaiko.Skin.soundTrainingPlaybackSound.tPlay();
				} else {
					this.tPausePlay();
					OpenTaiko.Skin.soundTrainingStopSound.tPlay();
				}
			}
			int nSkip = OpenTaiko.ConfigIni.TokkunSkipMeasures;
			int nSkipForward = this.tPollSeekKey(OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingSkipForwardMeasure, this.repeatSkipForward, nSkip);
			if (nSkipForward > 0) {
				if (this.bTrainingPAUSE) {
					this.tStepMeasures(nSkipForward * nSkip);
					OpenTaiko.Skin.soundTrainingModeScrollSFX.tPlay();
				}
			}
			int nSkipBack = this.tPollSeekKey(OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingSkipBackMeasure, this.repeatSkipBack, nSkip);
			if (nSkipBack > 0) {
				if (this.bTrainingPAUSE) {
					this.tStepMeasures(-nSkipBack * nSkip);
					OpenTaiko.Skin.soundTrainingModeScrollSFX.tPlay();
				}
			}
			// only real presses count towards mashing to a bookmark, not auto-repeats of a held key
			bool bMoveForwardPressed = OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingMoveForwardMeasure.IsPressed();
			int nMoveForward = this.tPollSeekKey(OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingMoveForwardMeasure, this.repeatMoveForward, 1);
			if (nMoveForward > 0) {
				if (this.bTrainingPAUSE) {
					if (this.nCurrentMeasure < this.nMeasureCount) {
						this.tStepMeasures(nMoveForward);
						OpenTaiko.Skin.soundTrainingModeScrollSFX.tPlay();
					}
					if (bMoveForwardPressed && tIsArrayValueBelowInterval(ref this.RBlue, SoundManager.PlayTimer.SystemTimeMs, OpenTaiko.ConfigIni.TokkunMashInterval)) {
						for (int index = 0; index < this.JumpPointList!.Count; index++) {
							if (this.JumpPointList[index].Time >= tja.GameTimeToTjaTime(SoundManager.PlayTimer.NowTimeMs)) {
								OpenTaiko.Skin.soundSkip.tPlay();
								this.tMoveTo(this.JumpPointList[index].Time, false);
								break;
							}
						}
					}

				}
			}
			bool bMoveBackPressed = OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingMoveBackMeasure.IsPressed();
			int nMoveBack = this.tPollSeekKey(OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingMoveBackMeasure, this.repeatMoveBack, 1);
			if (nMoveBack > 0) {
				if (this.bTrainingPAUSE) {
					if (this.nCurrentMeasure > 1 || this.bPastMeasureStart) {
						this.tStepMeasures(-nMoveBack);
						OpenTaiko.stageGameScreen.actPlayInfo.NowMeasure[0] = this.nCurrentMeasure;
						OpenTaiko.Skin.soundTrainingModeScrollSFX.tPlay();
					}
					if (bMoveBackPressed && tIsArrayValueBelowInterval(ref this.LBlue, SoundManager.PlayTimer.SystemTimeMs, OpenTaiko.ConfigIni.TokkunMashInterval)) {
						for (int index = this.JumpPointList!.Count - 1; index >= 0; index--) {
							if (this.JumpPointList[index].Time <= tja.GameTimeToTjaTime(SoundManager.PlayTimer.NowTimeMs)) {
								OpenTaiko.Skin.soundTrainingSkipSound.tPlay();
								this.tMoveTo(this.JumpPointList[index].Time, false);
								break;
							}
						}
					}
				}
			}
			if (OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingDecreaseSongSpeed.IsPressed()) {
				if (this.bTrainingPAUSE) {
					if (OpenTaiko.ConfigIni.nSongSpeed > CConfigIni.MinimumSongSpeed + 1) {
						OpenTaiko.ConfigIni.nSongSpeed = OpenTaiko.ConfigIni.nSongSpeed - 2;
						this.tMatchWithTheChartDisplayPosition(false);
					}
				}
			}
			if (OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingIncreaseSongSpeed.IsPressed()) {
				if (this.bTrainingPAUSE) {
					if (OpenTaiko.ConfigIni.nSongSpeed < CConfigIni.MaximumSongSpeed - 1) {
						OpenTaiko.ConfigIni.nSongSpeed = OpenTaiko.ConfigIni.nSongSpeed + 2;
						this.tMatchWithTheChartDisplayPosition(false);
					}
				}
			}
			if (OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingJumpToFirstMeasure.IsPressed()) {
				if (this.bTrainingPAUSE) {
					if (this.nCurrentMeasure > 1 || this.bPastMeasureStart) {
						this.tMoveToMeasure(1);
						OpenTaiko.Skin.soundTrainingModeScrollSFX.tPlay();
					}
				}
			}
			if (OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingJumpToLastMeasure.IsPressed()) {
				if (this.bTrainingPAUSE) {
					if (this.nCurrentMeasure < this.nMeasureCount) {
						this.tMoveToMeasure(this.nMeasureCount);
						OpenTaiko.Skin.soundTrainingModeScrollSFX.tPlay();
					}
				}
			}
			if (OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingBookmark.IsPressedExcludePlayer(this.bTrainingPAUSE ? null : 0))
				this.tToggleBookmarkAtTheCurrentPosition();

			if (this.bCurrentlyScrolling) {
				int msTargetTime = (int)Easing.EaseOut(this.ctScrollCounter!, (int)this.nScrollPrevms, (int)this.nScrollAfterms, Easing.CalcType.Circular);

				this.ctScrollCounter!.Tick();

				if (msTargetTime == (int)this.nScrollAfterms) {
					this.bCurrentlyScrolling = false;
				}
				CChip? lastChipAtNow = OpenTaiko.TJA!.listChip.ElementAtOrDefault(OpenTaiko.stageGameScreen.nCurrentTopChip[0] - 1);
				if (lastChipAtNow != null && !CStagePlayScreenCommon.hasChipBeenPlayedAt(lastChipAtNow, OpenTaiko.TJA!.GameTimeToTjaTime(msTargetTime)))
					OpenTaiko.stageGameScreen.tValueInitialize(false, false); // rewind

				SoundManager.PlayTimer.NowTimeMs = msTargetTime;
			}
			if (!this.bTrainingPAUSE) {
				this.nCurrentMeasure = OpenTaiko.stageGameScreen.actPlayInfo.NowMeasure[0];

				if (tja.GameTimeToTjaTime(SoundManager.PlayTimer.NowTimeMs) > this.nLastPlayPositionms) {
					this.nLastPlayPositionms = (long)(tja.GameTimeToTjaTime(SoundManager.PlayTimer.NowTimeMs));
				}
			}

		}

		if (OpenTaiko.Tx.Tokkun_GoGoPoint != null) {
			foreach (int xpos in gogoXList!) {
				OpenTaiko.Tx.Tokkun_GoGoPoint.t2DDraw(xpos + OpenTaiko.Skin.Game_Training_ProgressBar_XY[0] - (OpenTaiko.Tx.Tokkun_GoGoPoint.szTextureSize.Width / 2), OpenTaiko.Skin.Game_Training_GoGoPoint_Y);
			}
		}

		if (OpenTaiko.Tx.Tokkun_JumpPoint != null) {
			foreach (STJUMPP xpos in JumpPointList!) {
				var width = 0;
				if (OpenTaiko.Tx.Tokkun_ProgressBar != null) width = OpenTaiko.Tx.Tokkun_ProgressBar.szTextureSize.Width;

				int x = (int)((double)width * ((double)xpos.Time / (double)length));
				OpenTaiko.Tx.Tokkun_JumpPoint.t2DDraw(x + OpenTaiko.Skin.Game_Training_ProgressBar_XY[0] - (OpenTaiko.Tx.Tokkun_JumpPoint.szTextureSize.Width / 2), OpenTaiko.Skin.Game_Training_JumpPoint_Y);
			}
		}

		return base.Draw();
	}

	public int OnProgressDraw_Background() {
		CTja tja = OpenTaiko.TJA!;

		if (this.ctBackgroundScrollTimer != null) {
			this.ctBackgroundScrollTimer.TickLoop();

			double TexSize = OpenTaiko.Skin.Resolution[0] / OpenTaiko.Tx.Tokkun_Background_Up!.szTextureSize.Width;
			// 1280をテクスチャサイズで割ったものを切り上げて、プラス+1足す。
			int ForLoop = (int)Math.Ceiling(TexSize) + 1;
			OpenTaiko.Tx.Tokkun_Background_Up.t2DDraw(0 - this.ctBackgroundScrollTimer.CurrentValue, OpenTaiko.Skin.Background_Scroll_Y[0]);
			for (int l = 1; l < ForLoop + 1; l++) {
				OpenTaiko.Tx.Tokkun_Background_Up.t2DDraw(+(l * OpenTaiko.Tx.Tokkun_Background_Up.szTextureSize.Width) - this.ctBackgroundScrollTimer.CurrentValue, OpenTaiko.Skin.Background_Scroll_Y[0]);
			}
		}

		if (OpenTaiko.Tx.Tokkun_DownBG != null) OpenTaiko.Tx.Tokkun_DownBG.t2DDraw(OpenTaiko.Skin.Game_Training_DownBG[0], OpenTaiko.Skin.Game_Training_DownBG[1]);
		if (OpenTaiko.Tx.Tokkun_BigTaiko != null) OpenTaiko.Tx.Tokkun_BigTaiko.t2DDraw(OpenTaiko.Skin.Game_Training_BigTaiko[0], OpenTaiko.Skin.Game_Training_BigTaiko[1]);

		// make the progress bar part of background to reduce obscuring vertical scrolling notes
		var current = tja.GameTimeToTjaTime(SoundManager.PlayTimer.NowTimeMs);
		var percentage = double.Clamp(current / length, 0, 1);

		var currentWhite = (double)(this.nLastPlayPositionms);
		var percentageWhite = double.Clamp(currentWhite / length, 0, 1);

		if (OpenTaiko.Tx.Tokkun_ProgressBarWhite != null) OpenTaiko.Tx.Tokkun_ProgressBarWhite.t2DDraw(OpenTaiko.Skin.Game_Training_ProgressBar_XY[0], OpenTaiko.Skin.Game_Training_ProgressBar_XY[1], new Rectangle(1, 1, (int)(OpenTaiko.Tx.Tokkun_ProgressBarWhite.szTextureSize.Width * percentageWhite), OpenTaiko.Tx.Tokkun_ProgressBarWhite.szTextureSize.Height));
		if (OpenTaiko.Tx.Tokkun_ProgressBar != null) OpenTaiko.Tx.Tokkun_ProgressBar.t2DDraw(OpenTaiko.Skin.Game_Training_ProgressBar_XY[0], OpenTaiko.Skin.Game_Training_ProgressBar_XY[1], new Rectangle(1, 1, (int)(OpenTaiko.Tx.Tokkun_ProgressBar.szTextureSize.Width * percentage), OpenTaiko.Tx.Tokkun_ProgressBar.szTextureSize.Height));

		return base.Draw();
	}

	public void OnProgressDraw_Measure_Speed() {
		if (OpenTaiko.Tx.Tokkun_Speed_Measure != null)
			OpenTaiko.Tx.Tokkun_Speed_Measure.t2DDraw(OpenTaiko.Skin.Game_Training_Speed_Measure[0], OpenTaiko.Skin.Game_Training_Speed_Measure[1]);
		var maxMeasureStr = this.nMeasureCount.ToString();
		var measureStr = this.nCurrentMeasure.ToString();
		if (OpenTaiko.Tx.Tokkun_SmallNumber != null) {
			var x = OpenTaiko.Skin.Game_Training_MaxMeasureCount_XY[0];
			foreach (char c in maxMeasureStr) {
				var currentNum = int.Parse(c.ToString());
				OpenTaiko.Tx.Tokkun_SmallNumber.t2DDraw(x, OpenTaiko.Skin.Game_Training_MaxMeasureCount_XY[1], new Rectangle(OpenTaiko.Skin.Game_Training_SmallNumber_Width * currentNum, 0, OpenTaiko.Skin.Game_Training_SmallNumber_Width, OpenTaiko.Tx.Tokkun_SmallNumber.szTextureSize.Height));
				x += OpenTaiko.Skin.Game_Training_SmallNumber_Width - 2;
			}
		}

		var subtractVal = (OpenTaiko.Skin.Game_Training_BigNumber_Width - 2) * (measureStr.Length - 1);

		if (OpenTaiko.Tx.Tokkun_BigNumber != null) {
			var x = OpenTaiko.Skin.Game_Training_CurrentMeasureCount_XY[0];
			foreach (char c in measureStr) {
				var currentNum = int.Parse(c.ToString());
				OpenTaiko.Tx.Tokkun_BigNumber.t2DDraw(x - subtractVal, OpenTaiko.Skin.Game_Training_CurrentMeasureCount_XY[1], new Rectangle(OpenTaiko.Skin.Game_Training_BigNumber_Width * currentNum, 0, OpenTaiko.Skin.Game_Training_BigNumber_Width, OpenTaiko.Tx.Tokkun_BigNumber.szTextureSize.Height));
				x += OpenTaiko.Skin.Game_Training_BigNumber_Width - 2;
			}

			var PlaySpdtmp = OpenTaiko.ConfigIni.SongPlaybackSpeed * 10.0d;
			PlaySpdtmp = Math.Round(PlaySpdtmp, MidpointRounding.AwayFromZero);

			var playSpd = PlaySpdtmp / 10.0d;
			var playSpdI = playSpd - (int)playSpd;
			var playSpdStr = Decimal.Round((decimal)playSpdI, 1, MidpointRounding.AwayFromZero).ToString();
			var decimalStr = (playSpdStr == "0") ? "0" : playSpdStr[2].ToString();

			OpenTaiko.Tx.Tokkun_BigNumber.t2DDraw(OpenTaiko.Skin.Game_Training_SpeedDisplay_XY[0], OpenTaiko.Skin.Game_Training_SpeedDisplay_XY[1], new Rectangle(OpenTaiko.Skin.Game_Training_BigNumber_Width * int.Parse(decimalStr), 0, OpenTaiko.Skin.Game_Training_BigNumber_Width, OpenTaiko.Tx.Tokkun_BigNumber.szTextureSize.Height));

			x = OpenTaiko.Skin.Game_Training_SpeedDisplay_XY[0] - 25;

			subtractVal = OpenTaiko.Skin.Game_Training_BigNumber_Width * (((int)playSpd).ToString().Length - 1);

			foreach (char c in ((int)playSpd).ToString()) {
				var currentNum = int.Parse(c.ToString());
				OpenTaiko.Tx.Tokkun_BigNumber.t2DDraw(x - subtractVal, OpenTaiko.Skin.Game_Training_SpeedDisplay_XY[1], new Rectangle(OpenTaiko.Skin.Game_Training_BigNumber_Width * currentNum, 0, OpenTaiko.Skin.Game_Training_BigNumber_Width, OpenTaiko.Tx.Tokkun_BigNumber.szTextureSize.Height));
				x += OpenTaiko.Skin.Game_Training_BigNumber_Width - 2;
			}
		}
	}

	/// <param name="msPosition">Where to stop; when not given, the start of the current measure, but not before the
	/// position play was started from. Play begins earlier, with the lead-in: without this, pausing and resuming
	/// quickly would go back further each time.</param>
	public void tPausePlay(double? msPosition = null) {
		CTja dTX = OpenTaiko.TJA!;

		this.nScrollAfterms = SoundManager.PlayTimer.NowTimeMs;

		OpenTaiko.stageGameScreen.tValueInitialize(true, true);
		OpenTaiko.stageGameScreen.Pause();
		OpenTaiko.Timer.Resume(); // to continue animation 

		for (int i = 0; i < dTX.listChip.Count; i++) {
			CChip pChip = dTX.listChip[i];
			pChip.bHit = false;
			pChip.ResetRollEffect();
		}

		this.bTrainingPAUSE = true;
		if (msPosition != null) this.tMoveTo(msPosition.Value, false);
		else if (this.MeasureStart(this.nCurrentMeasure) < this.msPracticePoint) this.tMoveTo(this.msPracticePoint, false);
		else this.tMoveToMeasure(this.nCurrentMeasure, false);
		OpenTaiko.stageGameScreen.actPlayInfo.NowMeasure[0] = this.nCurrentMeasure;
	}

	/// <summary>Play from the current position. It starts a little earlier, to get ready; the notes before the position
	/// are cleared.</summary>
	public void tResumePlay() {
		CTja dTX = OpenTaiko.TJA!;

		this.bCurrentlyScrolling = false;
		SoundManager.PlayTimer.NowTimeMs = this.nScrollAfterms;

		this.msPracticePoint = this.msCursor;

		double msStart = this.msCursor - CTja.GameDurationToTjaDuration(OpenTaiko.ConfigIni.MusicPreTimeMs);
		var (_, msStartGameTime) = OpenTaiko.stageGameScreen.tPlayPositionChange(this.nCurrentMeasure, msStart);

		OpenTaiko.stageGameScreen.tValueInitialize(true, true);

		for (int i = 0; i < dTX.listChip.Count; i++) {
			//2020.07.08 ノーツだけ消す。
			CChip chip = dTX.listChip[i];
			if (chip.dbSoundTimems >= this.msCursor - msSamePosition) break;
			if (!NotesManager.IsHittableNote(chip)) {
				continue;
			}
			if (NotesManager.IsRollEnd(chip)) {
				chip = chip.start;
			} else if (NotesManager.IsGenericRoll(chip)) {
				continue;
			}
			chip.bHit = true;
			chip.IsHitted = true;
			chip.bVisible = false;
			chip.bShow = false;
		}

		OpenTaiko.stageGameScreen.Resume(msStartGameTime);
		this.bTrainingPAUSE = false;
	}

	/// <summary>The song starts over from the pause menu: play is now started from the beginning.</summary>
	public void tOnRetry() {
		this.msCursor = this.msPracticePoint = this.measureTimes[0];
		this.bStartedBeforeLoopEnd = this.msCursor < this.msLoopEnd - msSamePosition;
	}

	public void tMatchWithTheChartDisplayPosition(bool doScroll) {
		this.nScrollPrevms = SoundManager.PlayTimer.NowTimeMs;

		CTja dTX = OpenTaiko.TJA!;

		// rounded up, so that what is at the position counts as reached
		long msTarget = (long)Math.Ceiling(dTX.TjaTimeToGameTime(this.msCursor));
		CChip? lastPlayed = dTX.listChip.ElementAtOrDefault(OpenTaiko.stageGameScreen.nCurrentTopChip[0] - 1);
		if (lastPlayed != null && !CStagePlayScreenCommon.hasChipBeenPlayedAt(lastPlayed, dTX.GameTimeToTjaTime(msTarget))) {
			OpenTaiko.stageGameScreen.tValueInitialize(false, false); // reset to handle past chips
		}

		if (doScroll) {
			this.nScrollAfterms = msTarget;
			this.bCurrentlyScrolling = true;

			this.ctScrollCounter = new CCounter(0, OpenTaiko.Skin.Game_Training_ScrollTime, 1, OpenTaiko.Timer);
		} else {
			this.bCurrentlyScrolling = false;
			SoundManager.PlayTimer.NowTimeMs = msTarget;
			this.nScrollAfterms = SoundManager.PlayTimer.NowTimeMs;
		}
	}

	private void tMoveTo(double msPosition, bool doScroll = true) {
		this.nCurrentMeasure = MeasureSeek.MeasureAt(this.measureTimes, msPosition);
		this.msCursor = msPosition;
		this.tMatchWithTheChartDisplayPosition(doScroll);
	}

	private void tMoveToMeasure(int measure, bool doScroll = true) {
		this.nCurrentMeasure = Math.Clamp(measure, 1, this.nMeasureCount);
		this.msCursor = this.measureTimes[this.nCurrentMeasure - 1];
		this.tMatchWithTheChartDisplayPosition(doScroll);
	}

	/// <summary>Move by whole measures. From inside a measure, the first step back goes to its start.</summary>
	private void tStepMeasures(int count)
		=> this.tMoveToMeasure(this.nCurrentMeasure + count + ((count < 0 && this.bPastMeasureStart) ? 1 : 0));

	public void tToggleBookmarkAtTheCurrentPosition() {
		if (!this.bCurrentlyScrolling && this.bTrainingPAUSE) {
			STJUMPP _JumpPoint = new STJUMPP() { Time = (long)Math.Ceiling(this.msCursor), Measure = this.nCurrentMeasure };

			if (!JumpPointList!.Contains(_JumpPoint))
				JumpPointList.Add(_JumpPoint);
			else
				JumpPointList.Remove(_JumpPoint);
			OpenTaiko.Skin.soundTrainingToggleBookmarkSFX.tPlay();
			JumpPointList.Sort((a, b) => a.Time.CompareTo(b.Time));
		}
	}

	/// <summary>The start of a measure, or the chart end after the last one.</summary>
	private double MeasureStart(int measure)
		=> measure > this.nMeasureCount ? length : this.measureTimes[Math.Max(measure, 1) - 1];

	private int tPollSeekKey(CConfigIni.CKeyAssign.STKEYASSIGN[] keys, SeekKeyRepeat repeat, int measuresPerStep)
		=> repeat.Poll(keys.IsPressed(), keys.IsPressing(), SoundManager.PlayTimer.SystemTimeMs, this.nMeasureCount / measuresPerStep + 1);

	private bool tIsArrayValueBelowInterval(ref long[] array, long num, int interval) {
		long[] arraytmp = array;
		for (int index = 0; index < (array.Length - 1); index++) {
			array[index] = array[index + 1];
		}
		array[array.Length - 1] = num;
		return Math.Abs(num - arraytmp[0]) <= interval;
	}

	public int nCurrentMeasure;
	public int nMeasureCount;

	#region [private]
	private long nScrollPrevms;
	private long nScrollAfterms;
	private long nLastPlayPositionms;

	private readonly SeekKeyRepeat repeatMoveForward = new(), repeatMoveBack = new();
	private readonly SeekKeyRepeat repeatSkipForward = new(), repeatSkipBack = new();
	private double[] measureTimes = [];
	private bool bDraggingProgressBar;
	private double wheelRest; // part of a wheel notch not used yet

	// positions, in TJA time
	private const double msSamePosition = 1;
	private double msCursor; // while paused: the current position, in the measure nCurrentMeasure
	private double msPracticePoint; // where play was last started from
	private double msLoopEnd = -1; // -1: not set
	private bool bPastMeasureStart => this.msCursor > this.MeasureStart(this.nCurrentMeasure) + msSamePosition;
	private bool bStartedBeforeLoopEnd; // play loops when it reaches B
	public bool bTrainingPAUSE { get; private set; }
	private bool bCurrentlyScrolling;

	private CCounter? ctScrollCounter;
	private CCounter? ctBackgroundScrollTimer;
	private long length = 1; // chart length in TJA time

	private List<int>? gogoXList;
	private List<STJUMPP>? JumpPointList;
	private long[] LBlue = new long[] { 0, 0, 0, 0, 0 };
	private long[] RBlue = new long[] { 0, 0, 0, 0, 0 };

	private struct STJUMPP {
		public long Time;
		public int Measure;
	}

	/// <summary>
	///
	/// </summary>
	/// <param name="time">今の時間</param>
	/// <param name="begin">最初の値</param>
	/// <param name="change">最終の値-最初の値</param>
	/// <param name="duration">全体の時間</param>
	/// <returns></returns>
	private int EasingCircular(int time, int begin, int change, int duration) {
		double t = time, b = begin, c = change, d = duration;

		t = t / d * 2;
		if (t < 1)
			return (int)(-c / 2 * (Math.Sqrt(1 - t * t) - 1) + b);
		else {
			t = t - 2;
			return (int)(c / 2 * (Math.Sqrt(1 - t * t) + 1) + b);
		}
	}

	#endregion
}
