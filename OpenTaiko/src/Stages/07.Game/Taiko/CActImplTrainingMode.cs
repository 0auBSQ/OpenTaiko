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
		this.msLoopStart = this.msLoopEnd = this.msLoopFirstEnd = -1;
		this.bStartedBeforeLoopEnd = false;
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
		this.tLoadMarkers();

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
			OpenTaiko.actTextConsole.Print(0, 16, CTextConsole.EFontType.White, this.tGetPracticeStatusText());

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
			if (!bMenuOpen && OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingReturnToPracticePoint.IsPressedExcludePlayer(this.bTrainingPAUSE ? null : 0))
				this.tReturnToPracticePoint();
			if (!bMenuOpen && OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingSetLoopStart.IsPressedExcludePlayer(this.bTrainingPAUSE ? null : 0))
				this.tSetLoopMarker(isStart: true);
			if (!bMenuOpen && OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingSetLoopEnd.IsPressedExcludePlayer(this.bTrainingPAUSE ? null : 0))
				this.tSetLoopMarker(isStart: false);
			this.tControlWithMouse();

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

				// A-B loop: A and B are positions, as drawn on the progress bar. Reaching B jumps back to A. Play
				// started at or after B is left alone, so other parts can still be practiced.
				if (this.bLoopActive && this.bStartedBeforeLoopEnd
					&& tja.GameTimeToTjaTime(SoundManager.PlayTimer.NowTimeMs) >= this.msLoopEnd)
					this.tRestartPlayAt(this.msLoopStart);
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

			// loop markers: A in green, B in red
			this.tDrawLoopMarker(this.msLoopStart, new Color4(0.4f, 1f, 0.4f, 1f));
			this.tDrawLoopMarker(this.msLoopEnd, new Color4(1f, 0.4f, 0.4f, 1f));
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
		this.bStartedBeforeLoopEnd = this.msCursor < this.msLoopEnd - msSamePosition;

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
			this.tSaveMarkers();
		}
	}

	/// <summary>Return to the practice point: loop start A if set, otherwise where play was last started.
	/// While playing, play restarts there at once; while paused, the position moves there.</summary>
	public void tReturnToPracticePoint() {
		double target = this.msLoopStart >= 0 ? this.msLoopStart : this.msPracticePoint;
		if (this.bTrainingPAUSE) {
			if (Math.Abs(this.msCursor - target) > msSamePosition) {
				this.tMoveTo(target);
				OpenTaiko.Skin.soundTrainingModeScrollSFX.tPlay();
			}
		} else {
			this.tRestartPlayAt(target);
			OpenTaiko.Skin.soundTrainingSkipSound.tPlay();
		}
	}

	/// <summary>Set loop start (A) or end (B); on the position it is already at, clear it.
	/// Paused: at the cursor. Playing: A at the start of the measure being played,
	/// B at its end, so B can be pressed during the last measure to include.</summary>
	public void tSetLoopMarker(bool isStart) {
		if (this.bCurrentlyScrolling) return;
		// the lead-in counts as the measure it leads to
		int measure = Math.Max(this.nCurrentMeasure, MeasureSeek.MeasureAt(this.measureTimes, this.msPracticePoint));
		double position = this.bTrainingPAUSE ? this.msCursor : this.MeasureStart(isStart ? measure : measure + 1);
		ref double marker = ref (isStart ? ref this.msLoopStart : ref this.msLoopEnd);
		marker = (Math.Abs(marker - position) <= msSamePosition) ? -1 : position;
		this.msLoopFirstEnd = -1;
		this.tLoopMarkersChanged();
	}

	/// <summary>Right click on a note or measure: the first one starts the loop, the second one completes it, in either
	/// order. With both set, a click clears the loop.</summary>
	private void tExtendLoop(double msStart, double msEnd) {
		(this.msLoopStart, this.msLoopEnd, this.msLoopFirstEnd)
			= MeasureSeek.ExtendLoop(this.msLoopStart, this.msLoopEnd, this.msLoopFirstEnd, msStart, msEnd);
		this.tLoopMarkersChanged();
	}

	private void tLoopMarkersChanged() {
		if (this.msLoopStart >= 0 && this.msLoopEnd >= 0 && this.msLoopStart > this.msLoopEnd)
			(this.msLoopStart, this.msLoopEnd) = (this.msLoopEnd, this.msLoopStart);
		// for the play under way, from where it is now; the lead-in counts as where it leads to
		this.bStartedBeforeLoopEnd = Math.Max(this.msPracticePoint, OpenTaiko.TJA!.GameTimeToTjaTime(SoundManager.PlayTimer.NowTimeMs))
			< this.msLoopEnd - msSamePosition;
		OpenTaiko.Skin.soundTrainingToggleBookmarkSFX.tPlay();
		this.tSaveMarkers();
	}

	/// <summary>In training mode, the bookmarks and loop last set on this chart and difficulty come back.</summary>
	private void tLoadMarkers() {
		this.markerKey = null;
		if (!OpenTaiko.ConfigIni.bTokkunMode) return;
		string md5 = CSongReplay.tComputeChartMd5Cached(OpenTaiko.TJA!.strFullPath);
		if (md5 == "") return;
		this.markerKey = TrainingMarkers.Key(md5, OpenTaiko.SongMount.nChoosenSongDifficulty[0]);
		var markers = TrainingMarkerStore.Load(this.markerKey).FitTo(length, this.nMeasureCount);
		foreach (var (time, measure) in markers.Bookmarks)
			this.JumpPointList!.Add(new STJUMPP() { Time = time, Measure = measure });
		this.msLoopStart = markers.LoopStart;
		this.msLoopEnd = markers.LoopEnd;
		this.bStartedBeforeLoopEnd = this.msCursor < this.msLoopEnd - msSamePosition;
	}

	/// <summary>Kept for the next session on this chart and difficulty, after each change.</summary>
	private void tSaveMarkers() {
		if (this.markerKey == null || this.JumpPointList == null) return;
		var markers = new TrainingMarkers { LoopStart = this.msLoopStart, LoopEnd = this.msLoopEnd };
		foreach (var jump in this.JumpPointList) markers.Bookmarks.Add((jump.Time, jump.Measure));
		TrainingMarkerStore.Save(this.markerKey, markers);
	}

	/// <summary>The start of a measure, or the chart end after the last one.</summary>
	private double MeasureStart(int measure)
		=> measure > this.nMeasureCount ? length : this.measureTimes[Math.Max(measure, 1) - 1];

	/// <summary>At chart end: loop back to A instead of pausing, unless play was started after the loop.</summary>
	public bool tLoopOnChartEnd() {
		if (!this.bLoopActive || this.bTrainingPAUSE || !this.bStartedBeforeLoopEnd) return false;
		this.tRestartPlayAt(this.msLoopStart);
		return true;
	}

	private void tRestartPlayAt(double msPosition) {
		this.tPausePlay(msPosition); // resets chips and moves the display there
		this.tResumePlay();
	}

	private string tGetPracticeStatusText() {
		string measure(double ms) => ms < 0 ? "-"
			: ms >= length ? (this.nMeasureCount + 1).ToString() : MeasureSeek.MeasureAt(this.measureTimes, ms).ToString();
		return $"PRACTICE POINT {measure(this.msLoopStart >= 0 ? this.msLoopStart : this.msPracticePoint)}"
			+ $"  LOOP {measure(this.msLoopStart)}-{measure(this.msLoopEnd)}";
	}

	private void tDrawLoopMarker(double time, Color4 color) {
		CTexture? tex = OpenTaiko.Tx.Tokkun_JumpPoint;
		if (time < 0 || tex == null) return;
		var width = OpenTaiko.Tx.Tokkun_ProgressBar?.szTextureSize.Width ?? 0;
		int x = (int)(width * (time / length));
		tex.color4 = color;
		tex.t2DDraw(x + OpenTaiko.Skin.Game_Training_ProgressBar_XY[0] - (tex.szTextureSize.Width / 2), OpenTaiko.Skin.Game_Training_JumpPoint_Y);
		tex.color4 = new Color4(1f, 1f, 1f, 1f);
	}

	private int tPollSeekKey(CConfigIni.CKeyAssign.STKEYASSIGN[] keys, SeekKeyRepeat repeat, int measuresPerStep)
		=> repeat.Poll(keys.IsPressed(), keys.IsPressing(), SoundManager.PlayTimer.SystemTimeMs, this.nMeasureCount / measuresPerStep + 1);

	/// <summary>On the progress bar and the notes: left click goes there (while playing, play restarts there) and right
	/// click sets the loop. The bar can be dragged while paused. Middle click pauses and resumes. While paused, the
	/// wheel moves by measures, or by notes with the pointer on the lane.</summary>
	private void tControlWithMouse() {
		if (OpenTaiko.InputManager.Mouse is not CInputMouse mouse) return;
		var screen = OpenTaiko.stageGameScreen;
		var (mx, my) = mouse.SurfacePosition;
		double wheel = mouse.TakeScroll().y;   // taken in any case, so that nothing piles up while playing
		if (screen.IsPauseMenuOpen) return;

		if (tIsClicked(mouse, Silk.NET.Input.MouseButton.Middle)) {
			if (this.bTrainingPAUSE) {
				this.tResumePlay();
				OpenTaiko.Skin.soundTrainingPlaybackSound.tPlay();
			} else {
				this.tPausePlay();
				OpenTaiko.Skin.soundTrainingStopSound.tPlay();
			}
			return;
		}

		bool left = tIsClicked(mouse, Silk.NET.Input.MouseButton.Left), right = tIsClicked(mouse, Silk.NET.Input.MouseButton.Right);
		double? msBar = null;   // the time on the progress bar at the pointer's x
		bool onBar = false;
		if (OpenTaiko.Tx.Tokkun_ProgressBar is { } bar) {
			const int margin = 8;   // the bar is thin
			int barX = OpenTaiko.Skin.Game_Training_ProgressBar_XY[0], barY = OpenTaiko.Skin.Game_Training_ProgressBar_XY[1];
			Size size = bar.szTextureSize;
			msBar = Math.Clamp((mx - barX) / size.Width, 0, 1) * length;
			onBar = mx >= barX - margin && mx < barX + size.Width + margin && my >= barY - margin && my < barY + size.Height + margin;
		}

		if (left) this.bDraggingProgressBar = onBar && this.bTrainingPAUSE;
		else if (!this.bTrainingPAUSE || !mouse.KeyPressing((int)Silk.NET.Input.MouseButton.Left)) this.bDraggingProgressBar = false;

		if (this.bDraggingProgressBar) {
			int before = this.nCurrentMeasure;
			if (Math.Abs(msBar!.Value - this.msCursor) > msSamePosition) this.tMoveTo(msBar.Value, false);
			if (left || this.nCurrentMeasure != before) OpenTaiko.Skin.soundTrainingModeScrollSFX.tPlay();
		} else if (left || right) {
			CChip? note = onBar ? null : screen.GetNoteAt(mx, my);
			if (left && (onBar ? msBar : note?.dbSoundTimems) is double target) {
				if (this.bTrainingPAUSE) {
					this.tMoveTo(target);
					OpenTaiko.Skin.soundTrainingModeScrollSFX.tPlay();
				} else {
					this.tRestartPlayAt(target);
					OpenTaiko.Skin.soundTrainingSkipSound.tPlay();
				}
			} else if (right && onBar) {
				int measure = MeasureSeek.MeasureAt(this.measureTimes, msBar!.Value);
				this.tExtendLoop(this.MeasureStart(measure), this.MeasureStart(measure + 1));
			} else if (right && note != null) {
				// up to the next note, to keep the rhythm
				double msNoteEnd = NotesManager.IsGenericRoll(note) ? note.end.dbSoundTimems : note.dbSoundTimems;
				double msNext = MeasureSeek.StepFrom(this.NoteTimes(), msNoteEnd, 1);
				this.tExtendLoop(note.dbSoundTimems, msNext > msNoteEnd ? msNext : length);
			}
		}

		if (!this.bTrainingPAUSE || this.bDraggingProgressBar) {
			this.wheelRest = 0;
			return;
		}
		this.wheelRest -= wheel;   // down: forward
		int notches = (int)this.wheelRest;
		if (notches == 0) return;
		this.wheelRest -= notches;
		double msBefore = this.msCursor;
		if (screen.IsOnLane(my)) this.tMoveTo(MeasureSeek.StepFrom(this.NoteTimes(), this.msCursor, notches));
		else this.tStepMeasures(notches);
		if (this.msCursor != msBefore) OpenTaiko.Skin.soundTrainingModeScrollSFX.tPlay();
	}

	private List<double> NoteTimes() {
		var times = OpenTaiko.stageGameScreen.ShownNotes().Select(note => note.dbSoundTimems).ToList();
		times.Sort();
		return times;
	}

	// a button the player uses as a key stays just that
	private static bool tIsClicked(CInputMouse mouse, Silk.NET.Input.MouseButton button) {
		if (!mouse.KeyPressed((int)button)) return false;
		for (int pad = 0; pad < (int)EKeyConfigPad.Max; pad++)
			if (OpenTaiko.ConfigIni.KeyAssign.Taiko[pad] is { } keys
				&& keys.Any(key => key.InputDevice == InputDeviceType.Mouse && key.Code == (int)button)) return false;
		return true;
	}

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
	private string? markerKey; // the saved markers of this chart and difficulty; null outside training mode
	private double msLoopStart = -1; // -1: not set
	private double msLoopEnd = -1; // -1: not set
	private double msLoopFirstEnd = -1; // with only the start set by a click: where the clicked note or measure ends
	private bool bPastMeasureStart => this.msCursor > this.MeasureStart(this.nCurrentMeasure) + msSamePosition;
	private bool bStartedBeforeLoopEnd; // play loops when it reaches B
	private bool bLoopActive => this.msLoopStart >= 0 && this.msLoopEnd > this.msLoopStart;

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
