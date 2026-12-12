namespace OpenTaiko {
	// dc: dan clear, [status, gold] per dan; status 0 played, 1 pass, 2 full combo, 3 perfect; gold 1 asks for a gold pass
	internal class CUnlockDC : CUnlockChartProgress {
		public CUnlockDC(CUnlockConditionFactory.UnlockConditionJsonRaw rawJson) : base(rawJson, "dc", 2) { }

		protected override bool tReferenceMet(SaveFile save, string id, ReadOnlySpan<int> values) {
			int status = Math.Clamp(values[0], 0, 3);
			if (values[1] > 0) return save.tDanGoldTier(id) >= Math.Max(1, status);
			if (status == 0) return save.tHasPlayed(id, Difficulty.Dan);
			return save.tDanBestTier(id) >= status;
		}

		protected override string tReferenceMessage(string name, ReadOnlySpan<int> values) {
			int status = Math.Clamp(values[0], 0, 3);
			bool gold = values[1] > 0;
			string key = (gold, status) switch {
				(false, 0) => "UNLOCK_CONDITION_DAN_PLAY",
				(false, 1) => "UNLOCK_CONDITION_DAN_PASS",
				(false, 2) => "UNLOCK_CONDITION_DAN_PASS_FC",
				(false, _) => "UNLOCK_CONDITION_DAN_PASS_PERFECT",
				(true, <= 1) => "UNLOCK_CONDITION_DAN_GOLD",
				(true, 2) => "UNLOCK_CONDITION_DAN_GOLD_FC",
				(true, _) => "UNLOCK_CONDITION_DAN_GOLD_PERFECT",
			};
			return CLangManager.LangInstance.GetString(key, name);
		}
	}
}
