using System.Collections.ObjectModel;
using FDK;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests;

public class MenuMusicTests {
	[Fact]
	public void TurningMenuMusicOffSilencesOnlyMenuMusic() {
		var config = new CConfigIni { MasterLevel = 100, SongPlaybackLevel = 60, SongPreviewLevel = 50 };
		using var levels = new SoundGroupLevelController(new ObservableCollection<CSound>(), () => []);
		ConfigIniToSoundGroupLevelControllerBinder.Bind(config, levels);
		Assert.True(config.MenuMusic);
		Assert.Equal(60, levels.GetPercentageGroupVolume(ESoundGroup.MenuMusic));

		config.MenuMusic = false;
		Assert.Equal(0, levels.GetPercentageGroupVolume(ESoundGroup.MenuMusic));
		Assert.Equal(60, levels.GetPercentageGroupVolume(ESoundGroup.SongPlayback));
		Assert.Equal(50, levels.GetPercentageGroupVolume(ESoundGroup.SongPreview));

		levels.SetLevel(ESoundGroup.SongPlayback, 70);   // the volume keys must not bring it back
		Assert.Equal(70, config.SongPlaybackLevel);
		Assert.Equal(0, levels.GetPercentageGroupVolume(ESoundGroup.MenuMusic));

		config.MenuMusic = true;
		Assert.Equal(70, levels.GetPercentageGroupVolume(ESoundGroup.MenuMusic));
	}
}
