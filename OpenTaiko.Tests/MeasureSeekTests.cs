using System.Collections.Generic;
using System.Linq;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests;

public class MeasureSeekTests {
	private static List<int> Hold(SeekKeyRepeat repeat, int ms, int total) {
		var steps = new List<int> { repeat.Poll(true, true, 1000, total) };
		for (int t = 1; t <= ms; t++)
			if (repeat.Poll(false, true, 1000 + t, total) is var step and > 0) steps.Add(step);
		return steps;
	}

	[Theory]
	[InlineData(10)]
	[InlineData(50)]
	[InlineData(300)]
	[InlineData(2000)]
	public void HoldingAKeyPassesAChartOfAnyLengthInTheSameTime(int measures) {
		var repeat = new SeekKeyRepeat();
		Assert.Equal([1], Hold(repeat, SeekKeyRepeat.DelayMs - 1, measures));

		List<int> steps = Hold(repeat, SeekKeyRepeat.DelayMs + SeekKeyRepeat.SweepMs, measures);
		Assert.InRange(steps.Sum(), measures, measures + 1);
		Assert.InRange(steps[1], 1, 1);   // starts slow
	}

	[Fact]
	public void ANewPressStartsSlowAgain() {
		var repeat = new SeekKeyRepeat();
		Hold(repeat, 1200, 100);
		Assert.Equal(0, repeat.Poll(false, false, 6001, 100));
		Assert.Equal(0, repeat.Poll(false, true, 9000, 100));   // held, but never pressed here
		Assert.Equal([1, 1, 1], Hold(repeat, SeekKeyRepeat.DelayMs + SeekKeyRepeat.IntervalMs, 100));
	}

	[Theory]
	[InlineData(-1, 1)]
	[InlineData(999, 1)]
	[InlineData(1000, 2)]
	[InlineData(2400, 3)]
	[InlineData(9000, 3)]
	public void FindsTheMeasureAtATime(double time, int measure)
		=> Assert.Equal(measure, MeasureSeek.MeasureAt([100, 1000, 2000], time));

	[Fact]
	public void AChartWithoutMeasuresStaysAtTheStart() => Assert.Equal(1, MeasureSeek.MeasureAt([], 2000));

	[Theory]
	[InlineData(100, 200, 300, 400)]
	[InlineData(300, 400, 100, 200)]   // the second click before the first
	public void TwoClicksMakeALoopInEitherOrderAndAThirdClearsIt(double start1, double end1, double start2, double end2) {
		var loop = MeasureSeek.ExtendLoop(-1, -1, -1, start1, end1);
		Assert.Equal((start1, -1, end1), loop);
		loop = MeasureSeek.ExtendLoop(loop.start, loop.end, loop.firstEnd, start2, end2);
		Assert.Equal((100, 400, -1), loop);
		Assert.Equal((-1, -1, -1), MeasureSeek.ExtendLoop(loop.start, loop.end, loop.firstEnd, start2, end2));
	}

	[Theory]
	[InlineData(250, -1, 100, 200, 100, 250)]
	[InlineData(250, -1, 300, 400, 250, 400)]
	[InlineData(-1, 250, 100, 200, 100, 250)]
	[InlineData(-1, 250, 300, 400, 250, 400)]
	public void AClickCompletesALoopBegunWithAKey(double start, double end, double clickStart, double clickEnd, double from, double to)
		=> Assert.Equal((from, to, -1), MeasureSeek.ExtendLoop(start, end, -1, clickStart, clickEnd));

	[Theory]
	[InlineData(0, 1, 100)]
	[InlineData(100, 1, 200)]
	[InlineData(150, 2, 300.4)]
	[InlineData(200, 9, 300.4)]
	[InlineData(300.4, 1, 300.4)]
	[InlineData(200, -1, 100)]
	[InlineData(250, -1, 200.2)]
	[InlineData(100, -3, 100)]
	public void StepsFromNoteToNote(double from, int count, double to)
		=> Assert.Equal(to, MeasureSeek.StepFrom([100, 200, 200.2, 300.4], from, count));

	[Theory]
	[InlineData(0x11, false)]   // don
	[InlineData(0x15, true)]    // drumroll
	[InlineData(0x17, true)]    // balloon
	public void APassedRollCanStillBeClicked(int channel, bool drawn) {
		var chip = new CChip { nChannelNo = channel, bHit = true };
		Assert.Equal(drawn, CStagePlayDrumsScreen.IsStillDrawn(chip));
		chip.bHit = false;
		Assert.True(CStagePlayDrumsScreen.IsStillDrawn(chip));
		chip.bVisible = false;   // popped, or of another branch
		Assert.False(CStagePlayDrumsScreen.IsStillDrawn(chip));
	}
}
