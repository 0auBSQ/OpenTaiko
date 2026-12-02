namespace OpenTaiko;

internal partial class CStageConfig {
	private void ApplyAudioSettingsForPreview() {
		if (!tSoundDeviceChanged()) return;
		tApplySoundDeviceIfChanged();
		CaptureAudioSettingsSnapshot();
	}

	private void StopDrumPreview() {
		_drumPreview?.Stop();
		if (_resumeConfigMusic) OpenTaiko.Skin.bgmConfigScreen.tResume();
		_resumeConfigMusic = false;
	}

	private void ToggleDrumPreview() {
		if (_drumPreview == null) return;
		if (_drumPreview.IsPlaying) {
			_drumPreview.Pause();
			if (_resumeConfigMusic) OpenTaiko.Skin.bgmConfigScreen.tResume();
			_resumeConfigMusic = false;
			return;
		}

		_resumeConfigMusic = OpenTaiko.Skin.bgmConfigScreen.bIsPlaying;
		if (_resumeConfigMusic) OpenTaiko.Skin.bgmConfigScreen.tPause();
		try {
			ApplyAudioSettingsForPreview();
			bool started = _drumPreview.IsPaused ? _drumPreview.Resume() : _drumPreview.Start();
			if (!started && _resumeConfigMusic) {
				OpenTaiko.Skin.bgmConfigScreen.tResume();
				_resumeConfigMusic = false;
			}
		} catch (Exception exception) {
			_drumPreview.SetUnavailable(exception.Message);
			if (_resumeConfigMusic) OpenTaiko.Skin.bgmConfigScreen.tResume();
			_resumeConfigMusic = false;
		}
	}

	private void SelectDrumPreviewSong(int index) {
		if (_drumPreview == null) return;
		try {
			ApplyAudioSettingsForPreview();
			_drumPreview.SelectSong(index);
		} catch (Exception exception) {
			_drumPreview.SetUnavailable(exception.Message);
			if (_resumeConfigMusic) OpenTaiko.Skin.bgmConfigScreen.tResume();
			_resumeConfigMusic = false;
		}
	}

	private void SelectDrumPreviewMode(int index) {
		if (_drumPreview == null) return;
		try {
			_drumPreview.SelectDrumMode(index);
		} catch (Exception exception) {
			_drumPreview.SetUnavailable(exception.Message);
		}
	}
}