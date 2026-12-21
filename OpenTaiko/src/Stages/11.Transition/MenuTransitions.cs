namespace OpenTaiko;

/// <summary>
/// The skin's "fast_transitions" toggle. Off: the startup intro and every animation between screens. On: no intro
/// and no menu animations or screen fades (loading screens still appear when they are needed).
/// </summary>
internal static class MenuTransitions {
	internal const string SettingId = "fast_transitions";

	/// <summary>Whether the stored value of the toggle is on ("1", or "true" as older saves may hold).</summary>
	internal static bool IsFast(string? setting) => setting == "1" || setting == "true";

	/// <summary>Whether the toggle is on now.</summary>
	internal static bool On => IsFast(OpenTaiko.Databases?.DBThemeSettings?.GetSetting(SettingId));
}
