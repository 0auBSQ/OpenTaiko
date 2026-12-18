namespace OpenTaiko {
	// tf: tower floor, [floor] per tower
	internal class CUnlockTF : CUnlockChartProgress {
		public CUnlockTF(CUnlockConditionFactory.UnlockConditionJsonRaw rawJson) : base(rawJson, "tf", 1) { }

		protected override bool tReferenceMet(SaveFile save, string id, ReadOnlySpan<int> values)
			=> save.tTowerBestFloor(id) >= Math.Max(1, values[0]);

		protected override string tReferenceMessage(string name, ReadOnlySpan<int> values)
			=> CLangManager.LangInstance.GetString("UNLOCK_CONDITION_TOWER_FLOOR", name, Math.Max(1, values[0]));
	}
}
