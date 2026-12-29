using FDK;

namespace OpenTaiko;

/// <summary>
/// The ConfigIniToSongGainControllerBinder allows for SONGVOL and/or other
/// properties related to the Gain levels applied to song preview and
/// playback, to be applied conditionally based on settings flowing from
/// ConfigIni. This binder class allows that to take place without either
/// ConfigIni or SongGainController having awareness of one another.
/// See those classes properties, methods, and events for more details.
/// </summary>
internal static class ConfigIniToSongGainControllerBinder {
	internal static void Bind(CConfigIni configIni, SongGainController songGainController) {
		void BindLoudness() {
			songGainController.ApplyLoudnessMetadata = configIni.CorrectsLoudness;
			songGainController.TargetLoudness = new Lufs(configIni.AutoLoudnessTarget ? configIni.AutoLoudnessTargetValue : configIni.TargetLoudness);
		}
		BindLoudness();
		songGainController.ApplySongVol = configIni.ApplySongVol;

		configIni.PropertyChanged += (sender, args) => {
			switch (args.PropertyName) {
				case nameof(CConfigIni.ApplyLoudnessMetadata):
				case nameof(CConfigIni.TargetLoudness):
				case nameof(CConfigIni.AutoLoudnessTarget):
				case nameof(CConfigIni.AutoLoudnessTargetValue):
					BindLoudness();
					break;
				case nameof(CConfigIni.ApplySongVol):
					songGainController.ApplySongVol = configIni.ApplySongVol;
					break;
			}
		};
	}
}
