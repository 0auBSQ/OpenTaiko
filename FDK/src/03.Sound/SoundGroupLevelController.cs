using System.Collections.ObjectModel;
using System.Collections.Specialized;
using FDK.ExtensionMethods;

namespace FDK;

/// <summary>
/// SoundGroupLevelController holds the current sound level value for each
/// of the unique sound groups, along with an increment by which they can
/// easily be adjusted.
///
/// Configuration changes to the sound group levels are provided to the
/// controller via binding code which allows CConfigIni and
/// SoundGroupLevelController to be unaware of one another.
/// See ConfigIniToSoundGroupLevelControllerBinder for more details.
///
/// Dynamic adjustment of sound group levels during song selection and song
/// playback are managed via a small dependency taken by the respective
/// stage classes. See KeyboardSoundGroupLevelControlHandler and its usages
/// for more details.
///
/// As new sound objects are created, including when reloading sounds due
/// to a changer in audio output device, SoundGroupLevelController ensures
/// that they are provided with the current level for their associated
/// sound group by subscribing to notifications regarding changes to a
/// collection of sound objects provided during construction. This
/// observable collection comes from the sound manager, but without either
/// it or this class being directly aware of one another.
///
/// As sound group levels are changed, SoundGroupLevelController updates
/// all existing sound objects group levels by iterating that same
/// observable collection.
/// </summary>
public sealed class SoundGroupLevelController : IDisposable {
	private readonly Dictionary<ESoundGroup, int> _levelBySoundGroup = new Dictionary<ESoundGroup, int> {
		[ESoundGroup.SoundEffect] = CSound.DefaultSoundEffectLevel,
		[ESoundGroup.Voice] = CSound.DefaultVoiceLevel,
		[ESoundGroup.SongPreview] = CSound.DefaultSongPreviewLevel,
		[ESoundGroup.SongPlayback] = CSound.DefaultSongPlaybackLevel,
		[ESoundGroup.MenuMusic] = CSound.DefaultSongPlaybackLevel,
		[ESoundGroup.Unknown] = CSound.MaximumGroupLevel,
		[ESoundGroup.Master] = CSound.DefaultMasterLevel
	};
	public double GetPercentageGroupVolume(ESoundGroup soundGroup)
		=> _levelBySoundGroup[soundGroup] * (_levelBySoundGroup[ESoundGroup.Master] / 100.0);

	private readonly ObservableCollection<CSound> _sounds;
	private readonly Func<CSound[]> _getAllSoundsSnapshot;

	private int _keyboardSoundLevelIncrement;

	public SoundGroupLevelController(ObservableCollection<CSound> sounds, Func<CSound[]> getAllSoundsSnapshot) {
		_sounds = sounds;
		_sounds.CollectionChanged += SoundsOnCollectionChanged;
		_getAllSoundsSnapshot = getAllSoundsSnapshot;

		foreach (CSound sound in getAllSoundsSnapshot()) // level not set yet
			SetLevel(sound);
	}

	public void Dispose()
		=> _sounds.CollectionChanged -= SoundsOnCollectionChanged;

	public void SetLevel(ESoundGroup soundGroup, int level) {
		var clampedLevel = level.Clamp(CSound.MinimumGroupLevel, CSound.MaximumGroupLevel);

		if (_levelBySoundGroup[soundGroup] == clampedLevel) {
			return;
		}

		_levelBySoundGroup[soundGroup] = clampedLevel;

		// There was a rare chance that a null CSound slips into the `_sounds` list. Still not sure what was causing that.
		var allSounds = this._getAllSoundsSnapshot();
		var sounds = (soundGroup == ESoundGroup.Master) ?
			allSounds.Where(sound => sound != null)
			: allSounds.Where(sound => sound != null && sound.SoundGroup == soundGroup);
		foreach (var sound in sounds)
			SetLevel(sound);

		RaiseLevelChanged(soundGroup, clampedLevel);
	}

	public void SetKeyboardSoundLevelIncrement(int keyboardSoundLevelIncrement) {
		_keyboardSoundLevelIncrement = keyboardSoundLevelIncrement;
	}

	public void AdjustLevel(ESoundGroup soundGroup, bool isAdjustmentPositive) {
		var adjustmentIncrement = isAdjustmentPositive
			? _keyboardSoundLevelIncrement
			: -_keyboardSoundLevelIncrement;

		SetLevel(soundGroup, _levelBySoundGroup[soundGroup] + adjustmentIncrement);
	}

	private void SetLevel(CSound sound) {
		sound.GroupLevel = (float)this.GetPercentageGroupVolume(sound.SoundGroup);
	}

	private void SoundsOnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) {
		switch (e.Action) {
			case NotifyCollectionChangedAction.Add:
			case NotifyCollectionChangedAction.Replace:
				foreach (CSound sound in e.NewItems!) {
					SetLevel(sound);
				}
				break;
		}
	}

	private void RaiseLevelChanged(ESoundGroup soundGroup, int level) {
		LevelChanged?.Invoke(this, new LevelChangedEventArgs(soundGroup, level));
	}

	public class LevelChangedEventArgs : EventArgs {
		public LevelChangedEventArgs(ESoundGroup soundGroup, int level) {
			SoundGroup = soundGroup;
			Level = level;
		}

		public ESoundGroup SoundGroup { get; private set; }
		public int Level { get; private set; }
	}

	public event EventHandler<LevelChangedEventArgs>? LevelChanged;
}
