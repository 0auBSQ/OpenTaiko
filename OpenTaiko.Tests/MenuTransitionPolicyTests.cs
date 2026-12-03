using Xunit;

namespace OpenTaiko.Tests;

public class MenuTransitionPolicyTests {
	[Theory]
	[InlineData(null, false, false, false)]
	[InlineData("0", false, false, false)]
	[InlineData("1", false, false, true)]
	[InlineData("1", true, false, false)]
	[InlineData("1", false, true, false)]
	[InlineData("1", true, true, false)]
	public void OnlyEnabledMenuTransitionsSkipAnimations(string? setting, bool loaderDrivesBar, bool revealsGameplay, bool expected) {
		Assert.Equal(expected, CStageTransition.SkipMenuAnimations(setting, loaderDrivesBar, revealsGameplay));
	}
}