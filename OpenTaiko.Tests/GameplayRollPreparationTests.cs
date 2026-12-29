using OpenTaiko;
using Xunit;

namespace OpenTaikoTests;

public class GameplayRollPreparationTests {
	[Fact]
	public void PreparationDoesNotRequireGameState() {
		CStagePlayScreenCommon.PrepareRollMethods();
		CStagePlayScreenCommon.PrepareRollMethods();
	}
}