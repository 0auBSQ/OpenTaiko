using System;
using System.Collections.Generic;
using Xunit;

namespace OpenTaiko.Tests;

// dc, dr, tb, tf, tl: dan and tower unlock conditions read the best records and the progress counters of 1P's save
[Collection("save-instances")]
public class DanTowerUnlockTests : IDisposable {
	private readonly SaveFile? before = OpenTaiko.SaveFileInstances[0];
	private readonly SaveFile save = new();

	public DanTowerUnlockTests() => OpenTaiko.SaveFileInstances[0] = save;

	public void Dispose() => OpenTaiko.SaveFileInstances[0] = before!;

	private void Best(string id, Difficulty diff, long status, long floor = 0, long mods = 0) {
		var r = new BestPlayRecords.CBestPlayRecord {
			ChartUniqueId = id, ChartDifficulty = (int)diff, ClearStatus = status, TowerBestFloor = floor, PlayMods = mods,
		};
		save.data.bestPlays[id + (int)diff + mods] = r;
		save.data.tFactorizeBestPlays();
	}

	private static bool Met(string condition, int[] values, params string[] refs) {
		var cond = new CUnlockConditionFactory().GenerateUnlockObjectFromJsonRaw(
			new CUnlockConditionFactory.UnlockConditionJsonRaw(condition, values, "me", refs));
		return cond.tConditionMet(0, CUnlockCondition.EScreen.Internal).Item1;
	}

	[Theory]
	[InlineData(-1, 0, false)]
	[InlineData(0, 0, false)]   // assisted red
	[InlineData(1, 0, false)]   // assisted gold
	[InlineData(2, 1, false)]   // red pass
	[InlineData(3, 1, true)]    // gold pass
	[InlineData(4, 2, false)]   // red full combo
	[InlineData(5, 2, true)]
	[InlineData(6, 3, false)]
	[InlineData(7, 3, true)]    // gold perfect
	public void DanClearOf_ReadsTierAndColour(long stored, int tier, bool gold) {
		Assert.Equal((tier, gold), SaveFile.tDanClearOf(stored));
	}

	[Fact]
	public void DanClear_RedFullComboMeetsPassButNotGoldPass() {
		Best("dan", Difficulty.Dan, 4);   // red full combo
		Assert.True(Met("dc", [1, 0], "dan"));
		Assert.True(Met("dc", [2, 0], "dan"));
		Assert.False(Met("dc", [3, 0], "dan"));
		Assert.False(Met("dc", [1, 1], "dan"));
	}

	[Fact]
	public void DanClear_GoldTierCounterKeepsAGoldPassHiddenByARedFullCombo() {
		Best("dan", Difficulty.Dan, 4);   // red full combo outranks the gold pass below
		save.data.GlobalCounters[".dan_gold_tier_dan"] = 1;
		Assert.True(Met("dc", [1, 1], "dan"));
		Assert.False(Met("dc", [2, 1], "dan"));
	}

	[Fact]
	public void DanClear_AssistedPassOnlyCountsAsPlayed() {
		Best("dan", Difficulty.Dan, 1);   // assisted gold
		Assert.True(Met("dc", [0, 0], "dan"));
		Assert.False(Met("dc", [1, 0], "dan"));
		Assert.False(Met("dc", [0, 1], "dan"));
	}

	[Fact]
	public void DanClear_EveryReferenceMustBeMet() {
		Best("a", Difficulty.Dan, 3);
		Assert.True(Met("dc", [1, 1], "a"));
		Assert.False(Met("dc", [1, 1, 1, 0], "a", "b"));
		Best("b", Difficulty.Dan, 2);
		Assert.True(Met("dc", [1, 1, 1, 0], "a", "b"));
	}

	[Fact]
	public void DanReached_CounterOrPass() {
		Assert.False(Met("dr", [1], "dan"));
		Best("dan", Difficulty.Dan, -1);   // played, failed
		Assert.True(Met("dr", [1], "dan"));
		save.data.GlobalCounters[".dan_reached_dan"] = 2;
		Assert.True(Met("dr", [2], "dan"));
		Assert.False(Met("dr", [3], "dan"));
		Best("dan", Difficulty.Dan, 2);    // a pass reaches every song
		Assert.True(Met("dr", [9], "dan"));
	}

	[Fact]
	public void TowerBadge_ReadsTheClearScale() {
		Assert.False(Met("tb", [0], "tower"));
		Best("tower", Difficulty.Tower, 0);   // assisted
		Assert.True(Met("tb", [0], "tower"));
		Assert.True(Met("tb", [1], "tower"));
		Assert.False(Met("tb", [2], "tower"));
		Best("tower", Difficulty.Tower, 5);   // Clear!
		Assert.True(Met("tb", [6], "tower"));
		Assert.False(Met("tb", [7], "tower"));
	}

	[Fact]
	public void TowerFloor_IsMergedAcrossModSets() {
		Best("tower", Difficulty.Tower, 3, floor: 40, mods: 0);
		Best("tower", Difficulty.Tower, 2, floor: 70, mods: 1);
		Assert.Equal(70, save.tTowerBestFloor("tower"));
		Assert.True(Met("tf", [70], "tower"));
		Assert.False(Met("tf", [71], "tower"));
	}

	[Fact]
	public void TowerLives_ReadsTheCounter() {
		Assert.False(Met("tl", [1], "tower"));
		save.data.GlobalCounters[".tower_lives_tower"] = 3;
		Assert.True(Met("tl", [3], "tower"));
		Assert.False(Met("tl", [4], "tower"));
	}

	[Fact]
	public void WrongValueCount_IsNeverMet() {
		Best("dan", Difficulty.Dan, 7);
		Assert.False(Met("dc", [1], "dan"));
		Assert.False(Met("tb", [1, 2], "dan"));
	}
}
