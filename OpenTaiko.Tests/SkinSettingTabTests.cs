using OpenTaiko;
using Xunit;

namespace OpenTaikoTests;

public class SkinSettingTabTests {
	private static readonly string[] Categories = ["System", "Game", "Theme"];

	[Theory]
	[InlineData("", "Theme")]
	[InlineData("input", "Input")]
	[InlineData("Input", "Input")]
	[InlineData("system", "System")]
	[InlineData("gameplay", "Game")]
	[InlineData("game", "Game")]
	[InlineData("somewhere", "Theme")]   // a tab this version does not have
	public void ASkinSettingIsListedOnTheTabItNames(string tab, string category)
		=> Assert.Equal(category, CConfigOptionBuilder.TabOf(tab, Categories));
}
