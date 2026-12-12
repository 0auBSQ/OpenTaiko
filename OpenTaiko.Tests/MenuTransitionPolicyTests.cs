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
	[InlineData("0", false, false, false)]
	[InlineData("1", false, false, true)]
	[InlineData("1", true, false, true)]
	[InlineData("1", false, true, true)]
	[InlineData("1", true, true, true)]
	public void OnlyEnabledMenuTransitionsSkipAnimations(string? setting, bool loaderDrivesBar, bool revealsGameplay, bool expected) {
		Assert.Equal(expected, CStageTransition.SkipMenuAnimations(setting, loaderDrivesBar, revealsGameplay));
	}

	[Theory]
	[InlineData(null, false)]
	[InlineData("0", false)]
	[InlineData("1", true)]
	public void ClosingScreenObeysFastTransitionSetting(string? setting, bool expected) {
		Assert.Equal(expected, CStageShutdown.SkipClosingScreen(setting));
	}

	[Theory]
	[InlineData(null, false)]
	[InlineData("0", false)]
	[InlineData("1", true)]
	public void LuaStageExitObeysFastTransitionSetting(string? setting, bool expected) {
		Assert.Equal(expected, LuaStageWrapper.SkipStageTransition(setting));
	}
}