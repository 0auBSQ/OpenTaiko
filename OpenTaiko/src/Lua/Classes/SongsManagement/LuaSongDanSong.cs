namespace OpenTaiko {
	internal class LuaSongDanSong {
		private CTja.DanSongs _dsInfo;
		private string? _danUid;
		private int _idx;

		// danUid, idx: the dan's unique id and this song's 0-based place in it
		public LuaSongDanSong(CTja.DanSongs _ds, string? danUid = null, int idx = 0) {
			_dsInfo = _ds;
			_danUid = danUid;
			_idx = idx;
		}

		#region [General Metadata]

		public string Title {
			get {
				return _dsInfo.Title;
			}
		}

		public string SubTitle {
			get {
				return _dsInfo.SubTitle;
			}
		}

		public string Genre {
			get {
				return _dsInfo.Genre;
			}
		}

		/// <summary>True when this song shows as "???" (9th #NEXTSONG field, .tcm title_show):
		/// false once player 1 reached it or passed the dan.</summary>
		public bool TitleHidden {
			get {
				return _dsInfo.bTitleShow && !OpenTaiko.SaveFileInstances[0].tIsDanSongRevealed(_danUid, _idx);
			}
		}

		public int Level {
			get {
				return _dsInfo.Level;
			}
		}

		/// <summary>The level with its decimals (e.g. 10.5); the whole Level when the dan gives none.</summary>
		public double LevelDecimal {
			get {
				return _dsInfo.LevelDecimal >= 0 ? _dsInfo.LevelDecimal : _dsInfo.Level;
			}
		}

		public Difficulty Difficulty {
			get {
				return (Difficulty)_dsInfo.Difficulty;
			}
		}

		public int DifficultyAsInt {
			get {
				return _dsInfo.Difficulty;
			}
		}

		#endregion
	}
}
