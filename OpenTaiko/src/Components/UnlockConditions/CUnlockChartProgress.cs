namespace OpenTaiko {
	// dan and tower conditions: a fixed number of values per referenced dan or tower id, every reference must be met
	internal abstract class CUnlockChartProgress : CUnlockCondition {
		protected CUnlockChartProgress(CUnlockConditionFactory.UnlockConditionJsonRaw rawJson, string id, int valuesPerReference) : base(rawJson) {
			this.RequiredArgCount = valuesPerReference;
			this.ConditionId = id;
		}

		private bool tIsWellFormed()
			=> this.Values.Length > 0 && this.Values.Length % this.RequiredArgCount == 0
				&& this.Reference.Length == this.Values.Length / this.RequiredArgCount;

		// whether the player's save meets the values of one reference
		protected abstract bool tReferenceMet(SaveFile save, string id, ReadOnlySpan<int> values);

		// the line telling what one reference asks for
		protected abstract string tReferenceMessage(string name, ReadOnlySpan<int> values);

		public override (bool, string?) tConditionMet(int player, EScreen screen = EScreen.MyRoom) {
			if (!this.tIsWellFormed())
				return (false, screen == EScreen.Internal ? ""
					: CLangManager.LangInstance.GetString("UNLOCK_CONDITION_ERROR2", this.ConditionId, this.RequiredArgCount.ToString()));
			this.Type = "me";
			bool fulfilled = this.tValueRequirementMet(this.tGetCountChartsPassingCondition(player), this.Reference.Length);
			return (fulfilled, screen == EScreen.Internal ? "" : null);
		}

		public override string tConditionMessage(EScreen screen = EScreen.MyRoom) {
			if (!this.tIsWellFormed())
				return CLangManager.LangInstance.GetString("UNLOCK_CONDITION_ERROR2", this.ConditionId, this.RequiredArgCount.ToString());

			int n = this.Reference.Length;
			var rows = new List<string>(n + 1);
			for (int i = 0; i < n; i++) {
				string id = this.Reference[i];
				string name = CSongDict.tGetNodeFromID(id)?.ldTitle.GetString("") ?? "[Not found]";
				rows.Add(this.tReferenceMessage(name, this.Values.AsSpan(i * this.RequiredArgCount, this.RequiredArgCount)));
			}
			if (n == 1) return rows[0];

			for (int i = 0; i < n; i++) rows[i] = "- " + rows[i];
			// the count is 1P's: only the player loaded as 1P checks unlockables in real time
			rows.Insert(0,CLangManager.LangInstance.GetString("UNLOCK_CONDITION_CHALLENGE", this.tGetCountChartsPassingCondition(0), n));
			return string.Join("\n", rows);
		}

		protected override int tGetCountChartsPassingCondition(int player) {
			var save = OpenTaiko.SaveFileInstances[player];
			int count = 0;
			for (int i = 0; i < this.Reference.Length; i++) {
				if (this.tReferenceMet(save, this.Reference[i], this.Values.AsSpan(i * this.RequiredArgCount, this.RequiredArgCount)))
					count++;
			}
			return count;
		}
	}
}
