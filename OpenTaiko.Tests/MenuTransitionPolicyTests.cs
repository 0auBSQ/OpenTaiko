using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Xunit;
using OpenTaiko;

namespace OpenTaikoTests;

public class MenuTransitionPolicyTests {
	[Theory]
	[InlineData(false, false, true)]
	[InlineData(false, true, true)]
	[InlineData(true, false, false)]
	[InlineData(true, true, true)]
	public void SongLoadsAlwaysRunFadeLifecycleCallbacks(bool skip, bool songLoad, bool expected) {
		Assert.Equal(expected, CStageTransition.RunFadeCallbacks(skip, songLoad));
	}
	// "true": the value older saves may hold
	[Theory]
	[InlineData(null, false)]
	[InlineData("0", false)]
	[InlineData("true", true)]
	[InlineData("1", true)]
	public void TheToggleIsOnOnlyWhenSet(string? setting, bool expected) {
		Assert.Equal(expected, MenuTransitions.IsFast(setting));
	}

	// the existing toggle, off by default, with its text in every language of the game
	[Fact]
	public void FastTransitionsIsAToggleDescribedInEveryLanguage() {
		string path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "OpenTaiko", "System", "Open-World Memories", "ThemeSettings.json"));
		var setting = JObject.Parse(File.ReadAllText(path))["settings"]!.Single(s => (string?)s["id"] == MenuTransitions.SettingId);
		Assert.Equal("bool", (string?)setting["type"]);
		Assert.Equal("0", (string?)setting["default"]);
		foreach (string lang in new[] { "default", "ja", "fr", "de", "es", "ko", "zh", "nl", "ru" }) {
			Assert.False(string.IsNullOrWhiteSpace((string?)setting["description"]!["strings"]![lang]), lang);
		}
	}
}
