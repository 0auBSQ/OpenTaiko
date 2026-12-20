using System.Linq;
using Xunit;

namespace OpenTaiko.Tests;

public class SettingsSearchTests {
	private static readonly CLuaConfigOption[] Options = [
		CLuaConfigOption.Toggle_("Video", "Display & Window", "VSync Mode", "Waits for the display.", false, _ => { }),
		CLuaConfigOption.Choice_("Video", "Performance", "Window System (Linux)", "", ["XWayland", "Wayland"], 0, _ => { }),
		CLuaConfigOption.Int_("Audio", "Volume", "Song Preview Volume", "", 50, 0, 100, 1, _ => { }),
		CLuaConfigOption.Toggle_("Audio", "Volume", "Menu Music", "Also plays while VSync is off.", false, _ => { }),
		CLuaConfigOption.Toggle_("Video", "Écran", "ノーツ ガイド", "", false, _ => { }),
	];

	private static string Find(string query, bool inDescriptions = false)
		=> string.Join(", ", SettingsSearch.Find(Options, query, inDescriptions).Select(option => option.Name));

	[Theory]
	[InlineData("vsync", "VSync Mode")]
	[InlineData("v-sync", "VSync Mode")]
	[InlineData("MODE  vsy", "VSync Mode")]             // any order and case, unfinished words
	[InlineData("wayland", "Window System (Linux)")]    // a choice
	[InlineData("volume", "Song Preview Volume, Menu Music")]   // the section
	[InlineData("music volume", "Menu Music")]
	[InlineData("ecran", "ノーツ ガイド")]
	[InlineData("ﾉｰﾂ", "ノーツ ガイド")]                  // half width
	[InlineData("modewaits", "")]                       // not across two texts
	[InlineData("vsync wayland", "")]
	[InlineData("", "")]
	[InlineData(" - ", "")]
	public void FindsByNameSectionAndChoice(string query, string expected) => Assert.Equal(expected, Find(query));

	[Fact]
	public void DescriptionsOnlyListWhatTheNamesDidNot() {
		Assert.Equal("Menu Music", Find("vsync", inDescriptions: true));
		Assert.Equal("VSync Mode", Find("vsync waits", inDescriptions: true));
	}
}
