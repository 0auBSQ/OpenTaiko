namespace OpenTaiko {
	// tl: tower lives, [lives left] per tower on a clear that is not assisted
	internal class CUnlockTL : CUnlockChartProgress {
		public CUnlockTL(CUnlockConditionFactory.UnlockConditionJsonRaw rawJson) : base(rawJson, "tl", 1) { }

		protected override bool tReferenceMet(SaveFile save, string id, ReadOnlySpan<int> values)
			=> save.tTowerBestLives(id) >= Math.Max(1, values[0]);

		protected override string tReferenceMessage(string name, ReadOnlySpan<int> values)
			=> CLangManager.LangInstance.GetString("UNLOCK_CONDITION_TOWER_LIVES", name, Math.Max(1, values[0]));
	}
}
