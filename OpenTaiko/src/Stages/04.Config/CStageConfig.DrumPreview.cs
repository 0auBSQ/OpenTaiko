namespace OpenTaiko;

internal partial class CStageConfig {
	private void ApplyAudioSettingsForPreview() {
		if (!tSoundDeviceChanged()) return;
		StopDrumPreview();
		tApplySoundDeviceIfChanged();
		if (OperatingSystem.IsWindows()) {
			ValidatePreviewBackend(OpenTaiko.ConfigIni.nSoundDeviceType, OpenTaiko.SoundManager.GetCurrentSoundDeviceType());
		}
		CaptureAudioSettingsSnapshot();
	}

	internal static void ValidatePreviewBackend(int selected, string actual) {
		string expected = selected switch {
			0 => "Bass", 1 => "ASIO", 2 => "Exclusive WASAPI", 3 => "Shared WASAPI", _ => "Unknown"
		};
		if (actual != expected)
			throw new InvalidOperationException($"Could not open the selected {expected} audio backend.");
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

		try {
			ApplyAudioSettingsForPreview();
			_resumeConfigMusic = OpenTaiko.Skin.bgmConfigScreen.bIsPlaying;
			if (_resumeConfigMusic) OpenTaiko.Skin.bgmConfigScreen.tPause();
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
			// a song that cannot be played ends the test: the music of the settings comes back
			if (!_drumPreview.IsPlaying && _resumeConfigMusic) {
				OpenTaiko.Skin.bgmConfigScreen.tResume();
				_resumeConfigMusic = false;
			}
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