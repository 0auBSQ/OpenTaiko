using System.Diagnostics;
using FDK;

namespace OpenTaiko;

// Thin adapter: builds the in-game pause-menu model (Resume / Restart / Exit) + action dispatch, and drives the
// shared CPopupMenuManager (which renders via the popup_menu ROActivity). Replaces the old CActSelectPopupMenu-based
// implementation; the Pause/Resume/tPlayRetry/tPlayAbort state logic stays in CStagePlayScreenCommon.
internal class CActPlayPauseMenu : CActivity {
	private enum EOrder { Continue, AudioSettings, ScrollSpeed, Redoing, Return }
	private enum EAudioGroup { Master, SongPlayback, Voice, SoundEffect }
	private static readonly (string Name, string Path)[] VoicePreviewSlots = {
		(CCharacter.VOICE_MENU_SONGSELECT, "Sounds/Menu/SongSelect.ogg"),
		(CCharacter.VOICE_MENU_SONGDECIDE, "Sounds/Menu/SongDecide.ogg"),
		(CCharacter.VOICE_MENU_SONGDECIDE_AI, "Sounds/Menu/SongDecide_AI.ogg"),
		(CCharacter.VOICE_MENU_DIFFSELECT, "Sounds/Menu/DiffSelect.ogg"),
		(CCharacter.VOICE_MENU_DANSELECTSTART, "Sounds/Menu/DanSelectStart.ogg"),
		(CCharacter.VOICE_MENU_DANSELECTPROMPT, "Sounds/Menu/DanSelectPrompt.ogg"),
		(CCharacter.VOICE_MENU_DANSELECTCONFIRM, "Sounds/Menu/DanSelectConfirm.ogg"),
		(CCharacter.VOICE_END_CLEAR, "Sounds/Clear/Clear.ogg"),
		(CCharacter.VOICE_END_FAILED, "Sounds/Clear/Failed.ogg"),
		(CCharacter.VOICE_END_FULLCOMBO, "Sounds/Clear/FullCombo.ogg"),
		(CCharacter.VOICE_END_ALLPERFECT, "Sounds/Clear/AllPerfect.ogg"),
		(CCharacter.VOICE_END_AIBATTLE_WIN, "Sounds/Clear/AIBattle_Win.ogg"),
		(CCharacter.VOICE_END_AIBATTLE_LOSE, "Sounds/Clear/AIBattle_Lose.ogg"),
		(CCharacter.VOICE_TITLE_SANKA, "Sounds/Title/Sanka.ogg"),
		(CCharacter.VOICE_TOWER_MISS, "Sounds/Tower/Miss.ogg"),
		(CCharacter.VOICE_RESULT_BESTSCORE, "Sounds/Result/BestScore.ogg"),
		(CCharacter.VOICE_RESULT_CLEARFAILED, "Sounds/Result/ClearFailed.ogg"),
		(CCharacter.VOICE_RESULT_CLEARSUCCESS, "Sounds/Result/ClearSuccess.ogg"),
		(CCharacter.VOICE_RESULT_DANFAILED, "Sounds/Result/DanFailed.ogg"),
		(CCharacter.VOICE_RESULT_DANREDPASS, "Sounds/Result/DanRedPass.ogg"),
		(CCharacter.VOICE_RESULT_DANGOLDPASS, "Sounds/Result/DanGoldPass.ogg")
	};
	private List<EOrder> menuActions = new();
	private CCharacter? voicePreviewCharacter;
	private string? voicePreviewName;
	private CSound? numberedVoicePreviewSound;
	private bool songPreviewPlayed;

	private bool bRetrySelected;
	private Stopwatch sw = new();

	public CActPlayPauseMenu() {
		base.IsDeActivated = true;
	}

	public bool bIsActivePopupMenu => OpenTaiko.PopupMenuManager.IsActive;

	// the key that closed the menu is still pressed in this frame: it must not count as the pause key
	public bool ClosedThisFrame { get; private set; }

	public void tActivatePopupMenu(EKeyConfigPart einst) {
		this.bRetrySelected = false;
		this.sw.Reset();
		OpenPauseMenu();
	}

	private void OpenPauseMenu() {
		var items = BuildPauseMenuItems();
		OpenTaiko.PopupMenuManager.Open(
			CLangManager.LangInstance.GetString("PAUSE_TITLE"),
			items, 0, OnDecide, ResumeFromPauseMenu, escEnabled: true, onUpdateSub: OnUpdateSub,
			onAdjust: AdjustPauseMenuSetting);
	}

	private void ResumeFromPauseMenu() {
		StopPreviews();
		OpenTaiko.stageGameScreen.Resume();
		OpenTaiko.PopupMenuManager.Close();
	}

	private string[] BuildPauseMenuItems() {
		var items = new List<string>();
		menuActions = new List<EOrder>();

		items.Add(CLangManager.LangInstance.GetString("PAUSE_RESUME"));
		menuActions.Add(EOrder.Continue);
		items.Add(CLangManager.LangInstance.GetString("PAUSE_AUDIO"));
		menuActions.Add(EOrder.AudioSettings);
		if (OpenTaiko.ConfigIni.bTokkunMode) {
			var scrollSpeed = (OpenTaiko.ConfigIni.nScrollSpeed[0] + 1.0) / 10.0;
			items.Add($"{CLangManager.LangInstance.GetString("PAUSE_SCROLLSPEED")}\t< {scrollSpeed:F1}x >");
			menuActions.Add(EOrder.ScrollSpeed);
		}
		// Restart is unavailable in Dan mode and after a song-jump (matches the original).
		if (OpenTaiko.SongMount.nChoosenSongDifficulty[0] != (int)Difficulty.Dan && !OpenTaiko.SongMount.bIsAfterSongJump) {
			items.Add(CLangManager.LangInstance.GetString("PAUSE_RESTART"));
			menuActions.Add(EOrder.Redoing);
		}
		items.Add(CLangManager.LangInstance.GetString("PAUSE_EXIT"));
		menuActions.Add(EOrder.Return);
		return items.ToArray();
	}

	private void OpenAudioSettings() {
		OpenTaiko.PopupMenuManager.Open(
			CLangManager.LangInstance.GetString("PAUSE_AUDIO"),
			BuildAudioItems(), 0, OnAudioDecide, CloseAudioSettings, escEnabled: true,
			onAdjust: AdjustAudioLevel, playDecideSound: false);
	}

	private void CloseAudioSettings() {
		StopPreviews();
		OpenPauseMenu();
	}

	private static string[] BuildAudioItems() => new[] {
		FormatAudioItem("SETTINGS_SYSTEM_MASTERVOL", OpenTaiko.ConfigIni.MasterLevel),
		FormatAudioItem("SETTINGS_SYSTEM_SONGVOL", OpenTaiko.ConfigIni.SongPlaybackLevel),
		FormatAudioItem("SETTINGS_SYSTEM_VOICEVOL", OpenTaiko.ConfigIni.VoiceLevel),
		FormatAudioItem("SETTINGS_SYSTEM_SEVOL", OpenTaiko.ConfigIni.SoundEffectLevel)
	};

	private static string FormatAudioItem(string labelKey, int level)
		=> $"{CLangManager.LangInstance.GetString(labelKey)}\t< {level}% >";

	private void OnAudioDecide(int index) {
		if (index < (int)EAudioGroup.Master || index > (int)EAudioGroup.SoundEffect) return;

		switch ((EAudioGroup)index) {
			case EAudioGroup.Master:
			case EAudioGroup.SoundEffect:
				OpenTaiko.Skin.soundDecideSFX.tPlay();
				break;
			case EAudioGroup.SongPlayback:
				OpenTaiko.Skin.bgmTitleIn.tPlay();
				this.songPreviewPlayed = true;
				break;
			case EAudioGroup.Voice:
				if (TryPlayCharacterVoicePreview()) break;
				var puchicharas = OpenTaiko.Tx.Puchichara;
				var puchicharaIndex = PuchiChara.tGetPuchiCharaIndexByName(0);
				if (puchicharaIndex >= 0 && puchicharaIndex < puchicharas.Length) {
					var puchichara = puchicharas[puchicharaIndex];
					if (File.Exists(Path.Combine(puchichara._path, "Welcome.ogg"))) {
						puchichara.welcome.tPlay();
						break;
					}
				}
				LogNotification.PopInfo("No voice sample found for the selected character or puchichara. See the character's Sounds/CharacterVoicesGoHere.txt; puchichara greetings use Welcome.ogg.");
				break;
		}
	}

	private bool TryPlayCharacterVoicePreview() {
		StopPreviews();
		var character = CCharacter.GetCharacter(0);
		foreach (var (name, relativePath) in VoicePreviewSlots) {
			var voicePath = OpenTaiko.ResolveAssetPath(Path.Combine(character.info._path, relativePath));
			if (!File.Exists(voicePath)) continue;

			character.LoadVoice(name);
			this.voicePreviewCharacter = character;
			this.voicePreviewName = name;
			character.PlayVoice(name);
			return true;
		}
		return TryPlayNumberedVoice(character, "Combo") || TryPlayNumberedVoice(character, "Tower_Combo");
	}

	private bool TryPlayNumberedVoice(CCharacter character, string voiceFolder) {
		var voiceDirectory = OpenTaiko.ResolveAssetPath(Path.Combine(character.info._path, "Sounds", voiceFolder));
		if (!Directory.Exists(voiceDirectory)) return false;

		foreach (var voicePath in Directory.GetFiles(voiceDirectory).OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)) {
			if (!int.TryParse(Path.GetFileNameWithoutExtension(voicePath), out _)) continue;
			var sound = OpenTaiko.SoundManager.tCreateSound(voicePath, ESoundGroup.Voice);
			if (sound == null) continue;

			OpenTaiko.SoundManager.AddMixer(sound);
			this.numberedVoicePreviewSound = sound;
			sound.PlayStart();
			return true;
		}
		return false;
	}

	private void StopPreviews() {
		if (this.songPreviewPlayed) OpenTaiko.Skin.bgmTitleIn.tStop();
		this.songPreviewPlayed = false;
		if (this.numberedVoicePreviewSound != null)
			OpenTaiko.SoundManager.tDisposeSound(this.numberedVoicePreviewSound);
		this.numberedVoicePreviewSound = null;
		if (this.voicePreviewCharacter != null && this.voicePreviewName != null)
			this.voicePreviewCharacter.DisposeVoice(this.voicePreviewName);
		this.voicePreviewCharacter = null;
		this.voicePreviewName = null;
	}

	private void AdjustPauseMenuSetting(int index, int direction) {
		if (!(OpenTaiko.ConfigIni.bTokkunMode && index >= 0 && index < menuActions.Count && menuActions[index] == EOrder.ScrollSpeed)) return;

		OpenTaiko.ConfigIni.nScrollSpeed[0] = Math.Clamp(
			OpenTaiko.ConfigIni.nScrollSpeed[0] + direction,
			CConfigIni.MinimumScrollSpeed,
			CConfigIni.MaximumScrollSpeed);
		OpenTaiko.PopupMenuManager.RefreshItems(BuildPauseMenuItems());
	}

	private void AdjustAudioLevel(int index, int direction) {
		if (index < (int)EAudioGroup.Master || index > (int)EAudioGroup.SoundEffect) return;

		var group = (EAudioGroup)index;
		var currentLevel = group switch {
			EAudioGroup.Master => OpenTaiko.ConfigIni.MasterLevel,
			EAudioGroup.SongPlayback => OpenTaiko.ConfigIni.SongPlaybackLevel,
			EAudioGroup.Voice => OpenTaiko.ConfigIni.VoiceLevel,
			EAudioGroup.SoundEffect => OpenTaiko.ConfigIni.SoundEffectLevel,
			_ => 0
		};
		OpenTaiko.SoundGroupLevelController?.SetLevel(
			group switch {
				EAudioGroup.Master => ESoundGroup.Master,
				EAudioGroup.SongPlayback => ESoundGroup.SongPlayback,
				EAudioGroup.Voice => ESoundGroup.Voice,
				EAudioGroup.SoundEffect => ESoundGroup.SoundEffect,
				_ => ESoundGroup.Unknown
			}, Math.Clamp(currentLevel + direction * OpenTaiko.ConfigIni.KeyboardSoundLevelIncrement, CSound.MinimumGroupLevel, CSound.MaximumGroupLevel));
		OpenTaiko.PopupMenuManager.RefreshItems(BuildAudioItems());
	}

	public void tDeativatePopupMenu() => OpenTaiko.PopupMenuManager.Close();

	private void OnDecide(int index) {
		if (index < 0 || index >= menuActions.Count) return;
		switch (menuActions[index]) {
			case EOrder.Continue:
				ResumeFromPauseMenu();
				break;
			case EOrder.AudioSettings:
				OpenAudioSettings();
				break;
			case EOrder.ScrollSpeed:   // the popup lets the rims change the value
				break;
			case EOrder.Redoing:
				StopPreviews();
				// Defer the retry: lock input + run the 1.5 s delay in OnUpdateSub (matches the old UpdateSub).
				this.bRetrySelected = true;
				OpenTaiko.PopupMenuManager.LockSelection();
				break;
			case EOrder.Return:
				StopPreviews();
				OpenTaiko.stageGameScreen.tPlayAbort();
				OpenTaiko.PopupMenuManager.Close();
				break;
		}
	}

	private void OnUpdateSub() {
		if (this.bRetrySelected) {
			if (!sw.IsRunning)
				this.sw = Stopwatch.StartNew();
			if (sw.ElapsedMilliseconds > 1500) {
				OpenTaiko.stageGameScreen.tPlayRetry();
				OpenTaiko.PopupMenuManager.Close();
				this.sw.Reset();
				this.bRetrySelected = false;
			}
		}
	}

	public int Update() {
		bool wasActive = bIsActivePopupMenu;
		OpenTaiko.PopupMenuManager.Update();
		this.ClosedThisFrame = wasActive && !bIsActivePopupMenu;
		if (this.numberedVoicePreviewSound?.IsFinishedPlaying == true)
			StopPreviews();
		return 0;
	}

	public override int Draw() {
		OpenTaiko.PopupMenuManager.Draw();
		return 0;
	}

	public override void DeActivate() {
		StopPreviews();
		if (OpenTaiko.PopupMenuManager.IsActive) OpenTaiko.PopupMenuManager.Close();
		base.DeActivate();
	}
}
