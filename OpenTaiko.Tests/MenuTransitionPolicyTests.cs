using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Xunit;

namespace OpenTaiko.Tests;

public class MenuTransitionPolicyTests {
	[Theory]
	[InlineData(false, false, true)]
	[InlineData(false, true, true)]
	[InlineData(true, false, false)]
	[InlineData(true, true, true)]
	public void SongLoadsAlwaysRunFadeLifecycleCallbacks(bool skip, bool songLoad, bool expected) {
		Assert.Equal(expected, CStageTransition.RunFadeCallbacks(skip, songLoad));
	}
	[Theory]
	[InlineData(null, false, false, false)]
	[InlineData("full", false, false, false)]
	[InlineData("short", false, false, false)]   // saved before Short was dropped: as Full
	[InlineData("none", false, false, true)]
	[InlineData("none", true, false, true)]
	[InlineData("none", false, true, true)]
	[InlineData("none", true, true, true)]
	public void OnlyEnabledMenuTransitionsSkipAnimations(string? setting, bool loaderDrivesBar, bool revealsGameplay, bool expected) {
		Assert.Equal(expected, CStageTransition.SkipMenuAnimations(setting, loaderDrivesBar, revealsGameplay));
	}

	[Theory]
	[InlineData(null, false)]
	[InlineData("full", false)]
	[InlineData("short", false)]
	[InlineData("none", true)]
	public void ClosingScreenObeysTransitionsSetting(string? setting, bool expected) {
		Assert.Equal(expected, CStageShutdown.SkipClosingScreen(setting));
	}

	[Theory]
	[InlineData(null, false)]
	[InlineData("full", false)]
	[InlineData("short", false)]
	[InlineData("none", true)]
	public void LuaStageExitObeysTransitionsSetting(string? setting, bool expected) {
		Assert.Equal(expected, LuaStageWrapper.SkipStageTransition(setting));
	}

	// one setting for every transition: each choice has a label in every language of the game
	[Fact]
	public void TransitionsSettingNamesEveryChoiceInEveryLanguage() {
		string path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "OpenTaiko", "System", "Open-World Memories", "ThemeSettings.json"));
		var setting = JObject.Parse(File.ReadAllText(path))["settings"]!.Single(s => (string?)s["id"] == MenuTransitions.SettingId);
		Assert.Equal("enum", (string?)setting["type"]);
		Assert.Equal(new[] { MenuTransitions.Full, MenuTransitions.None }, setting["options"]!.Select(o => (string)o!));
		Assert.Equal(MenuTransitions.Full, (string?)setting["default"]);
		var labels = setting["option_labels"]!.ToArray();
		Assert.Equal(2, labels.Length);
		foreach (string lang in new[] { "default", "ja", "fr", "de", "es", "ko", "zh", "nl", "ru" }) {
			Assert.False(string.IsNullOrWhiteSpace((string?)setting["description"]!["strings"]![lang]), lang);
			foreach (var label in labels) Assert.False(string.IsNullOrWhiteSpace((string?)label["strings"]![lang]), lang);
		}
	}

	[Theory]
	[InlineData(null, false)]
	[InlineData("full", false)]
	[InlineData("short", false)]
	[InlineData("none", true)]
	public void ScreenFadesAreCutOnlyWithNone(string? setting, bool skipped) {
		Assert.Equal(skipped, MenuTransitions.SkipsFades(setting));
		Assert.Equal(skipped ? 100 : 0, MenuTransitions.FadeStart(0, 100, MenuTransitions.SkipsFades(setting)));
	}
}
