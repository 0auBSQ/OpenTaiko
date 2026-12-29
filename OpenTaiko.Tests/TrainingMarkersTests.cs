using OpenTaiko;
using Xunit;

namespace OpenTaikoTests;

// the bookmarks and A-B loop that training mode keeps per chart and difficulty
public class TrainingMarkersTests {
	private static TrainingMarkers Sample() {
		var m = new TrainingMarkers { LoopStart = 4000, LoopEnd = 12000 };
		m.Bookmarks.Add((2000, 2));
		m.Bookmarks.Add((9000, 5));
		return m;
	}

	[Fact]
	public void MarkersComeBackAsSaved() {
		var back = TrainingMarkers.Parse(Sample().ToJson());
		Assert.Equal(new[] { (2000L, 2), (9000L, 5) }, back.Bookmarks);
		Assert.Equal(4000, back.LoopStart);
		Assert.Equal(12000, back.LoopEnd);
	}

	[Fact]
	public void ALoopWithOnlyOneEndIsKept() {
		var back = TrainingMarkers.Parse(new TrainingMarkers { LoopStart = 3000 }.ToJson());
		Assert.Equal(3000, back.LoopStart);
		Assert.Equal(-1, back.LoopEnd);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("not json")]
	[InlineData("{\"bookmarks\":[[1]]}")]
	public void NothingOrABrokenTextGivesNoMarkers(string? text) {
		var m = TrainingMarkers.Parse(text);
		Assert.Empty(m.Bookmarks);
		Assert.True(m.LoopStart < 0 && m.LoopEnd < 0);
	}

	[Fact]
	public void NoMarkersIsEmpty() {
		Assert.True(new TrainingMarkers().IsEmpty);
		Assert.False(Sample().IsEmpty);
	}

	[Fact]
	public void MarkersPastTheChartAreDropped() {
		// the chart is now 10 s and 4 measures long
		var fit = Sample().FitTo(10000, 4);
		Assert.Equal(new[] { (2000L, 2) }, fit.Bookmarks);   // the one in measure 5 is gone
		Assert.Equal(4000, fit.LoopStart);
		Assert.Equal(-1, fit.LoopEnd);                       // B was past the end
	}

	[Fact]
	public void BookmarksComeSortedAndOnce() {
		var m = new TrainingMarkers();
		m.Bookmarks.Add((9000, 5)); m.Bookmarks.Add((2000, 2)); m.Bookmarks.Add((9000, 5));
		Assert.Equal(new[] { (2000L, 2), (9000L, 5) }, m.FitTo(20000, 8).Bookmarks);
	}

	[Fact]
	public void AReversedLoopIsPutInOrder() {
		var fit = new TrainingMarkers { LoopStart = 8000, LoopEnd = 3000 }.FitTo(20000, 8);
		Assert.Equal(3000, fit.LoopStart);
		Assert.Equal(8000, fit.LoopEnd);
	}

	[Fact]
	public void EachDifficultyOfAChartHasItsOwnKey() {
		Assert.NotEqual(TrainingMarkers.Key("ABC", 3), TrainingMarkers.Key("ABC", 4));
		Assert.NotEqual(TrainingMarkers.Key("ABC", 3), TrainingMarkers.Key("ABD", 3));
	}
}
