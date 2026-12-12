namespace OpenTaiko {
	// dr: dan songs reached, [songs] per dan; a pass reaches them all
	internal class CUnlockDR : CUnlockChartProgress {
		public CUnlockDR(CUnlockConditionFactory.UnlockConditionJsonRaw rawJson) : base(rawJson, "dr", 1) { }

		protected override bool tReferenceMet(SaveFile save, string id, ReadOnlySpan<int> values)
			=> save.tDanSongsReached(id) >= Math.Max(1, values[0]);

		protected override string tReferenceMessage(string name, ReadOnlySpan<int> values)
			=> CLangManager.LangInstance.GetString("UNLOCK_CONDITION_DAN_REACHED", name, Math.Max(1, values[0]));
	}
}
