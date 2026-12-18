using System.Drawing;

namespace OpenTaiko;

internal class CSongDict {
	private static Dictionary<string, CSongListNode> nodes = new Dictionary<string, CSongListNode>();
	private static HashSet<string> urls = new HashSet<string>();

	public static CActSelectSongList.CScorePad[][] ScorePads = new CActSelectSongList.CScorePad[5][]
	{
		new CActSelectSongList.CScorePad[(int)Difficulty.Edit + 2] { new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad() },
		new CActSelectSongList.CScorePad[(int)Difficulty.Edit + 2] { new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad() },
		new CActSelectSongList.CScorePad[(int)Difficulty.Edit + 2] { new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad() },
		new CActSelectSongList.CScorePad[(int)Difficulty.Edit + 2] { new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad() },
		new CActSelectSongList.CScorePad[(int)Difficulty.Edit + 2] { new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad(), new CActSelectSongList.CScorePad() }
	};

	public static int tGetNodesCount() {
		return nodes.Count();
	}

	public static string[] tGetNodesByGenreName(string genreName) {
		return nodes.Where(_nd => _nd.Value.songGenre == genreName).Select(_nd => _nd.Key).ToArray();
	}

	// a genre's folder title: the first box.def with this GENRE, its TITLE in the current language;
	// the genre itself when no folder has it
	public static string tGetGenreTitle(string genreName) {
		var sm = OpenTaiko.SongManager;
		if (sm == null || string.IsNullOrEmpty(genreName)) return genreName;
		try {
			foreach (var root in new[] { sm.listSongRoot, sm.listSongRoot_Dan, sm.listSongRoot_Tower }) {
				string? title = FindBoxTitle(root, genreName, 0);
				if (!string.IsNullOrEmpty(title)) return title;
			}
		} catch (InvalidOperationException) {
			// the list changed under the search (enumeration running)
		}
		return genreName;
	}

	// outer boxes first: a sub-folder can repeat its parent's genre
	private static string? FindBoxTitle(List<CSongListNode>? list, string genreName, int depth) {
		if (list == null || depth > 16) return null;
		foreach (var node in list) {
			if (node.nodeType != CSongListNode.ENodeType.BOX) continue;
			if (node.songGenre == genreName) {
				string title = node.ldTitle.GetString("");
				if (!string.IsNullOrEmpty(title)) return title;
			}
			string? inner = FindBoxTitle(node.childrenList, genreName, depth + 1);
			if (inner != null) return inner;
		}
		return null;
	}

	#region [General song dict methods]

	public static CSongListNode? tGetNodeFromID(string id) {
		if (nodes.ContainsKey(id))
			return nodes[id].Clone();
		return null;
	}

	public static void tAddSongNode(CSongUniqueID? sid, CSongListNode node) {
		var id = sid?.data?.id ?? "";

		if (!string.IsNullOrEmpty(id) && !nodes.ContainsKey(id))
			nodes.Add(id, node.Clone());
		tAddSongUrl(sid);
	}

	public static bool tContainsSongUrl(string url) {
		return urls.Contains(url);
	}

	public static void tAddSongUrl(CSongUniqueID? sid) {
		var url = sid?.data?.url ?? "";

		if (!string.IsNullOrEmpty(url) && !urls.Contains(url))
			urls.Add(url);
	}

	public static void tRemoveSongUrl(CSongUniqueID? sid) {
		var url = sid?.data?.url ?? "";

		if (!string.IsNullOrEmpty(url) && urls.Contains(url))
			urls.Remove(url);
	}

	public static void tRemoveSongNode(CSongUniqueID? sid) {
		if (sid != null && nodes.ContainsKey(sid.data.id)) {
			tRemoveSongUrl(sid);
			nodes.Remove(sid.data.id);
		}
	}

	public static void tClearSongNodes() {
		nodes.Clear();
		urls.Clear();
	}

	#endregion

	#region [Extra methods]

	// Generate a back button
	public static CSongListNode tGenerateBackButton(CSongListNode parent, string? path = "/", List<string>? listStrBoxDef = null) {
		CSongListNode itemBack = new CSongListNode();
		itemBack.nodeType = CSongListNode.ENodeType.BACKBOX;


		// とじる
		itemBack.ldTitle = (path == null) ? new CLocalizationData() : CLangManager.GetAllStringsAsLocalizationDataWithArgs("SONGSELECT_RETURN_PATH", path, path);

		itemBack.BackColor = ColorTranslator.FromHtml("#513009");
		itemBack.BoxColor = Color.White;

		itemBack.BgColor = parent.BgColor;
		itemBack.isChangedBgColor = parent.isChangedBgColor;
		itemBack.BgType = parent.BgType;
		itemBack.isChangedBgType = parent.isChangedBgType;

		itemBack.songGenre = parent.songGenre;
		itemBack.strSelectBGPath = parent.strSelectBGPath;
		itemBack.difficultiesCount = 1;
		itemBack.rParentNode = parent;
		itemBack.strSkinPath = (parent.rParentNode == null) ?
			"" : parent.rParentNode.strSkinPath;

		// I guess this is used to count the number of box.def instances and only at startup, which makes using it here pretty weird
		if (listStrBoxDef != null && itemBack.strSkinPath != "" && !listStrBoxDef.Contains(itemBack.strSkinPath)) {
			listStrBoxDef.Add(itemBack.strSkinPath);
		}

		itemBack.strBreadcrumbs = (itemBack.rParentNode == null) ?
			itemBack.ldTitle.GetString("BACKBOX") : itemBack.rParentNode.strBreadcrumbs + " > " + itemBack.ldTitle.GetString("BACKBOX");

		itemBack.score[0] = new CScore();
		itemBack.score[0]!.FileInfo.FolderAbsolutePath = "";
		itemBack.score[0]!.ChartInfo.Title = itemBack.ldTitle.GetString("");
		itemBack.score[0]!.ChartInfo.Comment = "";

		return (itemBack);
	}

	public static CSongListNode tGenerateRandomButton(CSongListNode? parent, string? path = "/") {
		CSongListNode itemRandom = new CSongListNode();
		itemRandom.nodeType = CSongListNode.ENodeType.RANDOM;

		itemRandom.ldTitle = (path == null) ? new CLocalizationData() : CLangManager.GetAllStringsAsLocalizationDataWithArgs("SONGSELECT_RANDOM_PATH", path, path);

		itemRandom.difficultiesCount = (int)Difficulty.Total;
		itemRandom.rParentNode = parent;

		itemRandom.strBreadcrumbs = (itemRandom.rParentNode == null) ?
			itemRandom.ldTitle.GetString("RANDOM") : itemRandom.rParentNode.strBreadcrumbs + " > " + itemRandom.ldTitle.GetString("RANDOM");

		itemRandom.score[0] = new CScore();

		return itemRandom;
	}

	// Reset the position of all back buttons, also adds a random button at the end
	public static List<CSongListNode> tReinsertBackButtons(CSongListNode parent, List<CSongListNode> songList, string path = "/", List<string>? listStrBoxDef = null) {
		// Remove all the existing back boxes currently existing
		songList.RemoveAll(e => e.nodeType == CSongListNode.ENodeType.BACKBOX || e.nodeType == CSongListNode.ENodeType.RANDOM);

		int songCount = songList.Count;

		for (int index = 0; index < (songCount / 7) + 1; index++) {
			var backBox = tGenerateBackButton(parent, path, listStrBoxDef);
			songList.Insert(Math.Min(index * (7 + 1), songList.Count), backBox);
		}

		if (songCount > 0)
			songList.Add(tGenerateRandomButton(parent, path));

		// Return the reference in case of
		return songList;
	}


	private static CSongListNode? tReadaptChildNote(CSongListNode parent, CSongListNode? node) {
		if (node != null) {
			node.rParentNode = parent;
			node.isChangedBgType = parent.isChangedBgType;
			node.isChangedBgColor = parent.isChangedBgColor;
			node.isChangedBoxType = parent.isChangedBoxType;
			node.isChangedBoxColor = parent.isChangedBoxColor;

			node.ForeColor = parent.ForeColor;
			node.BackColor = parent.BackColor;
			node.BoxColor = parent.BoxColor;
			node.BgColor = parent.BgColor;
			node.BgType = parent.BgType;
			node.BoxType = parent.BoxType;

			return node;
		}
		return null;
	}

	// Generate the favorite folder content
	public static List<CSongListNode> tFetchFavoriteFolder(CSongListNode parent) {
		List<CSongListNode> childList = new List<CSongListNode>();

		foreach (string id in OpenTaiko.Favorites.data.favorites[0]) {
			var node = tReadaptChildNote(parent, tGetNodeFromID(id));
			if (node != null) {
				childList.Add(node);
			}

		}

		// Generate back buttons

		string favPath = "./" + parent.ldTitle.GetString("") + "/";

		tReinsertBackButtons(parent, childList, favPath);

		return childList;
	}

	// Generate recently played songs folder
	public static List<CSongListNode> tFetchRecentlyPlayedSongsFolder(CSongListNode parent) {
		List<CSongListNode> childList = new List<CSongListNode>();

		foreach (string id in OpenTaiko.RecentlyPlayedSongs.data.recentlyplayedsongs[0].Reverse()) {
			var node = tReadaptChildNote(parent, tGetNodeFromID(id));
			if (node != null) {
				childList.Add(node);
			}

		}

		// Generate back buttons

		string favPath = "./" + parent.ldTitle.GetString("") + "/";

		tReinsertBackButtons(parent, childList, favPath);

		return childList;
	}

	// 13 includes any higher difficulty
	private static bool tLevelMatches(int check, int level) {
		if (level == 13)
			return check >= level;
		return check == level;
	}

	// Generate search by difficulty folder
	public static List<CSongListNode> tFetchSongsByDifficulty(CSongListNode parent, int difficulty = (int)Difficulty.Oni, int level = 8) {
		List<CSongListNode> childList = new List<CSongListNode>();

		foreach (CSongListNode nodeT in nodes.Values) {
			var score = nodeT.nLevel;
			if (tLevelMatches(score[difficulty], level)
				|| (difficulty == (int)Difficulty.Oni && tLevelMatches(score[(int)Difficulty.Edit], level))) // Oni includes Ura
			{
				var node = tReadaptChildNote(parent, nodeT);
				if (node != null) childList.Add(node);
			}
		}

		// Generate back buttons

		string favPath = "./" + parent.ldTitle.GetString("") + "/";

		tReinsertBackButtons(parent, childList, favPath);

		return childList;
	}

	public static List<CSongListNode> tFetchSongsByTitle(CSongListNode parent, ETitleType type, string text) {
		List<CSongListNode> childList = new List<CSongListNode>();

		foreach (CSongListNode nodeT in nodes.Values) {
			string[] name = type switch {
				ETitleType.Title => nodeT.ldTitle.GetAllStrings(),
				ETitleType.Subtitle => nodeT.ldSubtitle.GetAllStrings(),
				ETitleType.Charter => [nodeT.strMaker],
				_ => nodeT.ldTitle.GetAllStrings()
			};
			if (name.Any(item => item.Contains(text, StringComparison.InvariantCultureIgnoreCase))) {
				var node = tReadaptChildNote(parent, nodeT);
				if (node != null) childList.Add(node);
			}
			// Check if Charter is listed in NOTESDESIGNER(x) command instead
			else if (type == ETitleType.Charter) {
				foreach (string charter in nodeT.strNotesDesigner) {
					if (charter.Contains(text, StringComparison.InvariantCultureIgnoreCase)) {
						var node = tReadaptChildNote(parent, nodeT);
						if (node != null) childList.Add(node);
						break;
					}
				}
			}
		}

		// Generate back buttons

		string favPath = "./" + parent.ldTitle.GetString("") + "/";

		tReinsertBackButtons(parent, childList, favPath);

		return childList;
	}

	public static List<CSongListNode> tFetchSongsByIds(CSongListNode parent) {
		if (parent.shortcutIds.Count == 0) return new();
		List<CSongListNode> childList = new List<CSongListNode>();

		foreach (CSongListNode nodeT in nodes.Values) {
			if (parent.shortcutIds.Contains(nodeT.tGetUniqueId())) {
				var node = tReadaptChildNote(parent, nodeT);
				if (node != null) childList.Add(node);
			}
		}

		// Generate back buttons

		string favPath = "./" + parent.ldTitle.GetString("") + "/";

		tReinsertBackButtons(parent, childList, favPath);

		return childList;
	}

	#endregion

	#region [Score tables methods]

	public static void tRefreshScoreTables() {
		for (int pl = 0; pl < 5; pl++) {
			CActSelectSongList.CScorePad[] SPArrRef = ScorePads[pl];
			var BestPlayStats = OpenTaiko.SaveFileInstances[pl].data.bestPlaysStats;

			for (int s = 0; s <= (int)Difficulty.Edit + 1; s++) {
				CActSelectSongList.CScorePad SPRef = SPArrRef[s];

				if (s <= (int)Difficulty.Edit) {
					SPRef.ScoreRankCount = BestPlayStats.ScoreRanks[s].Skip(1).ToArray(); ;
					SPRef.CrownCount = BestPlayStats.ClearStatuses[s].Skip(1).ToArray(); ;
				} else {
					SPRef.ScoreRankCount = BestPlayStats.ScoreRanks[(int)Difficulty.Oni].Skip(1).Zip(BestPlayStats.ScoreRanks[(int)Difficulty.Edit].Skip(1).ToArray(), (x, y) => x + y).ToArray();
					SPRef.CrownCount = BestPlayStats.ClearStatuses[(int)Difficulty.Oni].Skip(1).Zip(BestPlayStats.ClearStatuses[(int)Difficulty.Edit].Skip(1).ToArray(), (x, y) => x + y).ToArray();
				}
			}
		}
	}

	#endregion
}
