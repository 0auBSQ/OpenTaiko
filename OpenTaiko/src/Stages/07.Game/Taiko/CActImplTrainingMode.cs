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
		this.nPracticePointMeasure = 1;
		this.nLoopStartMeasure = 0;
		this.nLoopEndMeasure = 0;
		this.bLoopRangeReached = false;
		this.msRepeatMoveForward = this.msRepeatMoveBack = this.msRepeatSkipForward = this.msRepeatSkipBack = 0;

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

			if (OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingPause.IsPressedExcludePlayer(this.bTrainingPAUSE ? null : 0)) {
				if (this.bTrainingPAUSE) {
					this.tResumePlay();
					OpenTaiko.Skin.soundTrainingPlaybackSound.tPlay();
				} else {
					this.tPausePlay();
					OpenTaiko.Skin.soundTrainingStopSound.tPlay();
				}
			}
			if (this.tIsPressedOrRepeating(OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingSkipForwardMeasure, ref this.msRepeatSkipForward)) {
				if (this.bTrainingPAUSE) {
					this.nCurrentMeasure += OpenTaiko.ConfigIni.TokkunSkipMeasures;
					if (this.nCurrentMeasure > this.nMeasureCount)
						this.nCurrentMeasure = this.nMeasureCount;

					this.tMatchWithTheChartDisplayPosition(true);
					OpenTaiko.Skin.soundTrainingModeScrollSFX.tPlay();
				}
			}
			if (this.tIsPressedOrRepeating(OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingSkipBackMeasure, ref this.msRepeatSkipBack)) {
				if (this.bTrainingPAUSE) {
					this.nCurrentMeasure -= OpenTaiko.ConfigIni.TokkunSkipMeasures;
					if (this.nCurrentMeasure <= 0)
						this.nCurrentMeasure = 1;

					this.tMatchWithTheChartDisplayPosition(true);
					OpenTaiko.Skin.soundTrainingModeScrollSFX.tPlay();
				}
			}
			// only real presses count towards mashing to a bookmark, not auto-repeats of a held key
			bool bMoveForwardPressed = OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingMoveForwardMeasure.IsPressed();
			if (this.tIsPressedOrRepeating(OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingMoveForwardMeasure, ref this.msRepeatMoveForward)) {
				if (this.bTrainingPAUSE) {
					if (this.nCurrentMeasure < this.nMeasureCount) {
						this.nCurrentMeasure++;

						this.tMatchWithTheChartDisplayPosition(true);
						OpenTaiko.Skin.soundTrainingModeScrollSFX.tPlay();
					}
					if (bMoveForwardPressed && tIsArrayValueBelowInterval(ref this.RBlue, SoundManager.PlayTimer.SystemTimeMs, OpenTaiko.ConfigIni.TokkunMashInterval)) {
						for (int index = 0; index < this.JumpPointList!.Count; index++) {
							if (this.JumpPointList[index].Time >= tja.GameTimeToTjaTime(SoundManager.PlayTimer.NowTimeMs)) {
								this.nCurrentMeasure = this.JumpPointList[index].Measure;
								OpenTaiko.Skin.soundSkip.tPlay();
								this.tMatchWithTheChartDisplayPosition(false);
								break;
							}
						}
					}

				}
			}
			bool bMoveBackPressed = OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingMoveBackMeasure.IsPressed();
			if (this.tIsPressedOrRepeating(OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingMoveBackMeasure, ref this.msRepeatMoveBack)) {
				if (this.bTrainingPAUSE) {
					if (this.nCurrentMeasure > 1) {
						this.nCurrentMeasure--;
						OpenTaiko.stageGameScreen.actPlayInfo.NowMeasure[0] = this.nCurrentMeasure;

						this.tMatchWithTheChartDisplayPosition(true);
						OpenTaiko.Skin.soundTrainingModeScrollSFX.tPlay();
					}
					if (bMoveBackPressed && tIsArrayValueBelowInterval(ref this.LBlue, SoundManager.PlayTimer.SystemTimeMs, OpenTaiko.ConfigIni.TokkunMashInterval)) {
						for (int index = this.JumpPointList!.Count - 1; index >= 0; index--) {
							if (this.JumpPointList[index].Time <= tja.GameTimeToTjaTime(SoundManager.PlayTimer.NowTimeMs)) {
								this.nCurrentMeasure = this.JumpPointList[index].Measure;
								OpenTaiko.Skin.soundTrainingSkipSound.tPlay();
								this.tMatchWithTheChartDisplayPosition(false);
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
					if (this.nCurrentMeasure > 1) {
						this.nCurrentMeasure = 1;

						this.tMatchWithTheChartDisplayPosition(true);
						OpenTaiko.Skin.soundTrainingModeScrollSFX.tPlay();
					}
				}
			}
			if (OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingJumpToLastMeasure.IsPressed()) {
				if (this.bTrainingPAUSE) {
					if (this.nCurrentMeasure < this.nMeasureCount) {
						this.nCurrentMeasure = this.nMeasureCount;

						this.tMatchWithTheChartDisplayPosition(true);
						OpenTaiko.Skin.soundTrainingModeScrollSFX.tPlay();
					}
				}
			}
			if (OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingBookmark.IsPressedExcludePlayer(this.bTrainingPAUSE ? null : 0))
				this.tToggleBookmarkAtTheCurrentPosition();
			if (OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingReturnToPracticePoint.IsPressedExcludePlayer(this.bTrainingPAUSE ? null : 0))
				this.tReturnToPracticePoint();
			if (OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingSetLoopStart.IsPressedExcludePlayer(this.bTrainingPAUSE ? null : 0))
				this.tSetLoopMarker(isStart: true);
			if (OpenTaiko.ConfigIni.KeyAssign.Taiko.TrainingSetLoopEnd.IsPressedExcludePlayer(this.bTrainingPAUSE ? null : 0))
				this.tSetLoopMarker(isStart: false);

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

				// A-B loop: A and B are positions (measure starts, as drawn on the progress bar). Once play has
				// entered [A, B), reaching B jumps back to A. Play started at or after B is left alone, so other
				// parts can still be practiced.
				if (this.bLoopActive) {
					if (this.nCurrentMeasure >= this.nLoopStartMeasure && this.nCurrentMeasure < this.nLoopEndMeasure) {
						this.bLoopRangeReached = true;
					} else if (this.nCurrentMeasure >= this.nLoopEndMeasure && this.bLoopRangeReached) {
						this.tRestartPlayAt(this.nLoopStartMeasure);
					}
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

			// loop markers: A in green, B in red
			this.tDrawLoopMarker(this.nLoopStartMeasure, new Color4(0.4f, 1f, 0.4f, 1f));
			this.tDrawLoopMarker(this.nLoopEndMeasure, new Color4(1f, 0.4f, 0.4f, 1f));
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

	public void tPausePlay() {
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

		OpenTaiko.stageGameScreen.actPlayInfo.NowMeasure[0] = this.nCurrentMeasure;
		this.bTrainingPAUSE = true;

		this.tMatchWithTheChartDisplayPosition(false);
	}

	/// <param name="hideNotesBeforeStartMeasure">Also clear the notes of the lead-in before the start measure,
	/// so that only notes from that measure on can be played (used when looping).</param>
	public void tResumePlay(bool hideNotesBeforeStartMeasure = false) {
		CTja dTX = OpenTaiko.TJA!;

		this.bCurrentlyScrolling = false;
		SoundManager.PlayTimer.NowTimeMs = this.nScrollAfterms;

		int finalStartBar;

		finalStartBar = this.nCurrentMeasure;
		if (finalStartBar < 0) finalStartBar = 0;
		this.nPracticePointMeasure = Math.Max(1, finalStartBar);
		this.bLoopRangeReached = false;

		var (nPlayStartChip, msStartGameTime) = OpenTaiko.stageGameScreen.tPlayPositionChange(finalStartBar);

		OpenTaiko.stageGameScreen.tValueInitialize(true, true);

		int nHideUpToChip = nPlayStartChip;
		if (hideNotesBeforeStartMeasure && finalStartBar > 0)
			nHideUpToChip = Math.Max(nHideUpToChip, dTX.GetListChipIndexOfMeasure(finalStartBar));
		for (int i = 0; i < nHideUpToChip; i++) {
			//2020.07.08 ノーツだけ消す。
			CChip chip = dTX.listChip[i];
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

	public void tMatchWithTheChartDisplayPosition(bool doScroll) {
		this.nScrollPrevms = SoundManager.PlayTimer.NowTimeMs;

		CTja dTX = OpenTaiko.TJA!;

		int iCurrentMeasureChip = dTX.GetListChipIndexOfMeasure(this.nCurrentMeasure);
		if (OpenTaiko.stageGameScreen.hasChipBeenPlayed(iCurrentMeasureChip + 1, 0)) {
			OpenTaiko.stageGameScreen.tValueInitialize(false, false); // reset to handle past chips
		}

		if (doScroll) {
			this.nScrollAfterms = (long)dTX.TjaTimeToGameTime(dTX.listChip[iCurrentMeasureChip].nSoundTimems);
			this.bCurrentlyScrolling = true;

			this.ctScrollCounter = new CCounter(0, OpenTaiko.Skin.Game_Training_ScrollTime, 1, OpenTaiko.Timer);
		} else {
			SoundManager.PlayTimer.NowTimeMs = (long)dTX.TjaTimeToGameTime(dTX.listChip[iCurrentMeasureChip].nSoundTimems);
			this.nScrollAfterms = SoundManager.PlayTimer.NowTimeMs;
		}
	}

	public void tToggleBookmarkAtTheCurrentPosition() {
		if (!this.bCurrentlyScrolling && this.bTrainingPAUSE) {
			CTja tja = OpenTaiko.TJA!;
			STJUMPP _JumpPoint = new STJUMPP() { Time = (long)tja.GameTimeToTjaTime(SoundManager.PlayTimer.NowTimeMs), Measure = this.nCurrentMeasure };

			if (!JumpPointList!.Contains(_JumpPoint))
				JumpPointList.Add(_JumpPoint);
			else
				JumpPointList.Remove(_JumpPoint);
			OpenTaiko.Skin.soundTrainingToggleBookmarkSFX.tPlay();
			JumpPointList.Sort((a, b) => a.Time.CompareTo(b.Time));
		}
	}

	/// <summary>Return to the practice point: loop start A if set, otherwise where play was last started.
	/// While playing, play restarts there at once; while paused, the position moves there.</summary>
	public void tReturnToPracticePoint() {
		int target = Math.Clamp(this.nLoopStartMeasure > 0 ? this.nLoopStartMeasure : this.nPracticePointMeasure, 1, Math.Max(1, this.nMeasureCount));
		if (this.bTrainingPAUSE) {
			if (this.nCurrentMeasure != target) {
				this.nCurrentMeasure = target;
				this.tMatchWithTheChartDisplayPosition(true);
				OpenTaiko.Skin.soundTrainingModeScrollSFX.tPlay();
			}
		} else {
			this.tRestartPlayAt(target);
			OpenTaiko.Skin.soundTrainingSkipSound.tPlay();
		}
	}

	/// <summary>Set loop start (A) or end (B); on the position it is already at, clear it.
	/// Paused: at the cursor (start of the current measure). Playing: A at the start of the measure being played,
	/// B at its end, so B can be pressed during the last measure to include.</summary>
	public void tSetLoopMarker(bool isStart) {
		if (this.bCurrentlyScrolling) return;
		int measureCount = Math.Max(1, this.nMeasureCount);
		int measure = Math.Clamp(this.nCurrentMeasure, 1, measureCount);
		if (!isStart && !this.bTrainingPAUSE)
			measure = Math.Min(measure + 1, measureCount + 1); // measureCount + 1: the chart end
		ref int marker = ref (isStart ? ref this.nLoopStartMeasure : ref this.nLoopEndMeasure);
		marker = (marker == measure) ? 0 : measure;
		if (this.nLoopStartMeasure > 0 && this.nLoopEndMeasure > 0 && this.nLoopStartMeasure > this.nLoopEndMeasure)
			(this.nLoopStartMeasure, this.nLoopEndMeasure) = (this.nLoopEndMeasure, this.nLoopStartMeasure);
		// play already inside the new range counts as having reached it
		this.bLoopRangeReached = !this.bTrainingPAUSE && this.bLoopActive
			&& this.nCurrentMeasure >= this.nLoopStartMeasure && this.nCurrentMeasure < this.nLoopEndMeasure;
		OpenTaiko.Skin.soundTrainingToggleBookmarkSFX.tPlay();
	}

	/// <summary>At chart end: loop back to A instead of pausing when play reached the loop range.</summary>
	public bool tLoopOnChartEnd() {
		if (!this.bLoopActive || this.bTrainingPAUSE || !this.bLoopRangeReached) return false;
		this.tRestartPlayAt(this.nLoopStartMeasure);
		return true;
	}

	private void tRestartPlayAt(int measure) {
		this.nCurrentMeasure = measure;
		this.tPausePlay(); // resets chips and moves the display to nCurrentMeasure
		this.tResumePlay(hideNotesBeforeStartMeasure: true);
	}

	private string tGetPracticeStatusText() {
		int point = this.nLoopStartMeasure > 0 ? this.nLoopStartMeasure : this.nPracticePointMeasure;
		string a = this.nLoopStartMeasure > 0 ? this.nLoopStartMeasure.ToString() : "-";
		string b = this.nLoopEndMeasure > 0 ? this.nLoopEndMeasure.ToString() : "-";
		return $"PRACTICE POINT {point}  LOOP {a}-{b}";
	}

	private void tDrawLoopMarker(int measure, Color4 color) {
		CTexture? tex = OpenTaiko.Tx.Tokkun_JumpPoint;
		if (measure <= 0 || tex == null) return;
		CTja tja = OpenTaiko.TJA!;
		var width = OpenTaiko.Tx.Tokkun_ProgressBar?.szTextureSize.Width ?? 0;
		double time = (measure > this.nMeasureCount) ? length // chart end
			: tja.listChip[tja.GetListChipIndexOfMeasure(measure)].nSoundTimems;
		int x = (int)(width * (time / length));
		tex.color4 = color;
		tex.t2DDraw(x + OpenTaiko.Skin.Game_Training_ProgressBar_XY[0] - (tex.szTextureSize.Width / 2), OpenTaiko.Skin.Game_Training_JumpPoint_Y);
		tex.color4 = new Color4(1f, 1f, 1f, 1f);
	}

	/// <summary>True on a press, then repeatedly while the key stays held (after an initial delay).</summary>
	private bool tIsPressedOrRepeating(CConfigIni.CKeyAssign.STKEYASSIGN[] keys, ref long msNextRepeat) {
		long now = SoundManager.PlayTimer.SystemTimeMs;
		if (keys.IsPressed()) {
			msNextRepeat = now + KeyRepeatDelayMs;
			return true;
		}
		if (msNextRepeat == 0) return false;
		if (!keys.IsPressing()) {
			msNextRepeat = 0;
			return false;
		}
		if (now < msNextRepeat) return false;
		msNextRepeat = now + KeyRepeatIntervalMs;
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

	private const int KeyRepeatDelayMs = 400;
	private const int KeyRepeatIntervalMs = 70;
	private long msRepeatMoveForward, msRepeatMoveBack, msRepeatSkipForward, msRepeatSkipBack;

	private int nPracticePointMeasure = 1; // measure play was last started from
	private int nLoopStartMeasure; // 0: not set
	private int nLoopEndMeasure; // 0: not set
	private bool bLoopRangeReached; // play has been inside the loop range since it was last started
	private bool bLoopActive => this.nLoopStartMeasure > 0 && this.nLoopEndMeasure > this.nLoopStartMeasure;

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
