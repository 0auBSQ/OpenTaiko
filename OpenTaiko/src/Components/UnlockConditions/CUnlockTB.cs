namespace OpenTaiko {
	// tb: tower badge, [badge] per tower on the ETowerClearStatus scale: 0 played, 1 assisted clear, 2-5 10% to 75%,
	// 6 clear, 7 full combo, 8 perfect; the badge or a better one
	internal class CUnlockTB : CUnlockChartProgress {
		// the names on the badge art
		private static readonly string[] BadgeNames = ["", "Assisted Clear", "10%", "25%", "50%", "75%", "Clear!", "Full Combo!", "PERFECT!"];

		public CUnlockTB(CUnlockConditionFactory.UnlockConditionJsonRaw rawJson) : base(rawJson, "tb", 1) { }

		protected override bool tReferenceMet(SaveFile save, string id, ReadOnlySpan<int> values) {
			int badge = Math.Clamp(values[0], 0, 8);
			if (badge == 0) return save.tHasPlayed(id, Difficulty.Tower);
			return save.tTowerBadge(id) >= badge;
		}

		protected override string tReferenceMessage(string name, ReadOnlySpan<int> values) {
			int badge = Math.Clamp(values[0], 0, 8);
			if (badge == 0) return CLangManager.LangInstance.GetString("UNLOCK_CONDITION_TOWER_PLAY", name);
			return CLangManager.LangInstance.GetString("UNLOCK_CONDITION_TOWER_BADGE", name, BadgeNames[badge]);
		}
	}
}
