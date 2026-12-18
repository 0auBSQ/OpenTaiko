namespace OpenTaiko;

/// <summary>
/// The skin's "transitions" setting: how much animation plays between screens.
/// "full": the startup intro and every animation; "none": no intro and no menu animations (loading screens still
/// appear when they are needed). Any other value, such as a "short" saved before that choice was dropped, is "full".
/// </summary>
internal static class MenuTransitions {
	internal const string SettingId = "transitions";
	internal const string Full = "full";
	internal const string None = "none";

	/// <summary>With "none" the screen fades (quitting a song or training, cleared song to results, leaving results,
	/// the settings screen, back to the title) start at their end: one frame of the final image, then the next screen.</summary>
	internal static bool SkipsFades(string? setting) => setting == None;

	/// <summary>The value a fade counter starts at.</summary>
	internal static int FadeStart(int start, int end, bool skip) => skip ? end : start;
}
