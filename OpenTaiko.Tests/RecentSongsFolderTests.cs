using System;
using System.IO;
using NLua;
using Xunit;

namespace OpenTaiko.Tests;

// song_select_core/recent.lua: per-save list of recently played songs, newest first, opened as a virtual folder
public class RecentSongsFolderTests {
	private static readonly string ModulePath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..",
		"OpenTaiko", "System", "Open-World Memories", "Modules", "Activities", "song_select_core", "recent.lua");

	// stand-ins for the game objects recent.lua uses; every id is a song except "gone".
	// "ham" is a folder with three charts sharing its uniqueID.json, told apart by their MD5.
	private const string Stubs = @"
		db = { data = {} }
		function db:Read(k) return self.data[k] end
		function db:Write(k, v) self.data[k] = v end
		DATABASE = {}
		function DATABASE:OpenGlobalDatabase(name) return db end
		CONFIG = { PlayerCount = 1 }
		saves = { [0] = 'A', [1] = 'B' }
		function GetSaveFile(p) return { SaveId = saves[p] } end
		THEME = {}
		function THEME:GetSkinString(k) return 'Recent (' .. k .. ')' end

		-- an open virtual folder: page = back box, then the songs (re-wrapped under the folder); cursor 0-based
		opened = nil
		folderNode = {}
		page, cursor = nil, 0
		songList = {}
		function song(uid, md5) return { UniqueId = uid, ChartMd5 = md5 or ('md5-' .. uid) } end
		hams = { song('ham', 'MD5AC46'), song('ham', 'MD5MAIN'), song('ham', 'MD5WII4') }
		searches = 0
		-- like the C# List<LuaSongNode>: Count and 0-based items; asks the predicate for each candidate
		function songList:SearchSongsByPredicate(pred)
			searches = searches + 1
			local all = { hams[1], hams[2], hams[3] }
			for _, uid in ipairs(knownIds) do all[#all + 1] = song(uid) end
			local out, n = {}, 0
			for _, node in ipairs(all) do if pred(node) then out[n] = node; n = n + 1 end end
			out.Count = n
			return out
		end
		knownIds = {}
		for c in ('abcdefghijklmnopqrstuvwxyz'):gmatch('.') do knownIds[#knownIds + 1] = c end
		for i = 0, 9 do knownIds[#knownIds + 1] = 'x' .. i end
		function songList:GetRoot() return { IsRoot = true } end
		function songList:GetSelectedSongNode()
			if opened ~= nil then return page[cursor] end
			return { IsRoot = false, Parent = { name = 'base' } }
		end
		function songList:OpenVirtualFolder(base, nodes, title)
			local uids = {}
			for i, n in ipairs(nodes) do uids[i] = n.UniqueId end
			openedNodes = nodes
			if opened ~= nil then depth = depth + 1 else depth = 1 end
			opened = { title = title, uids = table.concat(uids, ',') }
			folderNode = { IsVirtual = true }
			page = { Count = #nodes + 1 }
			page[0] = { IsSong = false, Parent = folderNode, Siblings = page }
			for i, n in ipairs(nodes) do
				page[i] = setmetatable({ IsSong = true, Parent = folderNode, Siblings = page, orig = n }, { __index = n })
			end
			cursor = 0
			return true
		end
		function songList:Move(k) cursor = math.min(page.Count - 1, cursor + k) end
		function songList:CloseFolder()
			if opened == nil then return false end
			closes = closes + 1; opened = nil; page = nil; cursor = 0; depth = 0
			return true
		end
		closes, depth = 0, 0
		-- the dialog: PopUI and the layout stand-ins; nextUpdate is what ui:update returns next
		buttons, nextUpdate = {}, nil
		package.loaded['Core.Config'] = {
			load = function() return { recent_remove = { w = 720, h = 320, button_bottom = 92, remove_dx = -250, cancel_dx = 20,
				button_w = 230, button_h = 62, dim_opacity = 0.5, song_y = 120, song_font = 24, song_margin = 120 },
				shortcuts = { theme = { colors = { text = {0, 0, 0} } } } } end,
			plain = function(t) return t end }
		package.loaded['PopUI'] = { new = function()
			local ui = { focusables = {} }
			function ui:panel(t) self.title = t.title end
			function ui:button(t) buttons[t.text] = t; self.focusables[#self.focusables + 1] = t; return t end
			function ui:update() local r = nextUpdate; nextUpdate = nil; return r end
			function ui:disposeWidgets() end
			return ui
		end }
		played = {}
		local function sound(name) return { Play = function() played[#played + 1] = name end } end
		G = { songList = songList, sounds = { Cancel = sound('cancel'), Decide = sound('decide') },
			navRefreshPage = function() end }
	";

	private static Lua NewState() {
		var lua = new Lua();
		lua.DoString(Stubs);
		lua.DoString("Recent = (function() " + File.ReadAllText(ModulePath) + " end)()");
		lua.DoString("Recent.init(G); Recent.loadDB()");
		return lua;
	}

	private static object Eval(Lua lua, string code) => lua.DoString(code)[0];

	private static void Play(Lua lua, string uid) => lua.DoString($"Recent.addPlayed(song('{uid}'))");

	[Fact]
	public void NewestSongComesFirst() {
		using var lua = NewState();
		Play(lua, "a"); Play(lua, "b"); Play(lua, "c");
		Assert.Equal("c:md5-c|b:md5-b|a:md5-a", Eval(lua, "return db.data.recent_A"));
	}

	[Fact]
	public void PlayingASongAgainMovesItToTheFront() {
		using var lua = NewState();
		Play(lua, "a"); Play(lua, "b"); Play(lua, "a");
		Assert.Equal("a:md5-a|b:md5-b", Eval(lua, "return db.data.recent_A"));
	}

	[Fact]
	public void TheListKeepsThirtySongs() {
		using var lua = NewState();
		for (char c = 'a'; c <= 'z'; c++) Play(lua, c.ToString());
		for (int i = 0; i < 10; i++) Play(lua, "x" + i);
		string list = (string)Eval(lua, "return db.data.recent_A");
		string[] uids = list.Split('|');
		Assert.Equal(30, uids.Length);
		Assert.Equal("x9:md5-x9", uids[0]);
		Assert.Equal("g:md5-g", uids[^1]);   // the six oldest (a..f) dropped out
	}

	[Fact]
	public void EachPlayingSaveGetsTheSongOnce() {
		using var lua = NewState();
		lua.DoString("CONFIG.PlayerCount = 3; saves[2] = 'A'");   // players 1 and 3 share a save
		Play(lua, "a");
		Assert.Equal("a:md5-a", Eval(lua, "return db.data.recent_A"));
		Assert.Equal("a:md5-a", Eval(lua, "return db.data.recent_B"));
	}

	[Fact]
	public void ASongWithoutIdIsNotRecorded() {
		using var lua = NewState();
		lua.DoString("Recent.addPlayed({ ChartMd5 = 'x' })");
		Assert.Null(Eval(lua, "return db.data.recent_A"));
	}

	[Fact]
	public void TheFolderListsThePlayersSongsNewestFirst() {
		using var lua = NewState();
		Play(lua, "a"); Play(lua, "gone"); Play(lua, "b");
		lua.DoString("Recent.openRecentFolder(0)");
		Assert.Equal("b,a", Eval(lua, "return opened.uids"));   // a song no longer in the list is left out
		Assert.Equal("Recent (SONGSELECT_RECENT_FOLDER)", Eval(lua, "return opened.title"));
		Assert.Equal("decide", Eval(lua, "return played[#played]"));
	}

	[Fact]
	public void ChartsSharingAFolderAreToldApart() {
		using var lua = NewState();
		// the second chart of the folder, then the third: each is its own entry, and the folder shows those two
		lua.DoString("Recent.addPlayed(hams[2]); Recent.addPlayed(hams[3])");
		Assert.Equal("ham:MD5WII4|ham:MD5MAIN", Eval(lua, "return db.data.recent_A"));
		lua.DoString("Recent.openRecentFolder(0)");
		Assert.Equal(true, Eval(lua, "return openedNodes[1] == hams[3] and openedNodes[2] == hams[2]"));
		Assert.Equal(1L, Eval(lua, "return searches"));   // one pass over the song list
	}

	[Fact]
	public void AnEntryWithoutChartMd5ShowsTheFirstChartOfItsFolder() {
		using var lua = NewState();
		lua.DoString("db.data.recent_A = 'ham'");   // no MD5 stored
		lua.DoString("Recent.openRecentFolder(0)");
		Assert.Equal(true, Eval(lua, "return openedNodes[1] == hams[1]"));
	}

	[Fact]
	public void PlayingAChartReplacesItsFoldersEntryWithoutMd5() {
		using var lua = NewState();
		lua.DoString("db.data.recent_A = 'a|ham|b'");   // an older list, without MD5
		lua.DoString("Recent.addPlayed(hams[2])");
		Assert.Equal("ham:MD5MAIN|a:|b:", Eval(lua, "return db.data.recent_A"));
	}

	[Fact]
	public void DeleteTakesTheSelectedSongOffAndKeepsTheCursorThere() {
		using var lua = NewState();
		Play(lua, "a"); Play(lua, "b"); Play(lua, "c");
		lua.DoString("Recent.openRecentFolder(0); songList:Move(2)");   // back, c, b, a: on b
		Assert.Equal(true, Eval(lua, "return Recent.removeSelected(0)"));
		Assert.Equal("c:md5-c|a:md5-a", Eval(lua, "return db.data.recent_A"));
		Assert.Equal("c,a", Eval(lua, "return opened.uids"));   // the folder was reloaded
		Assert.Equal("a", Eval(lua, "return songList:GetSelectedSongNode().UniqueId"));   // the next song
		Assert.Equal(true, Eval(lua, "return Recent.isRecentFolder(folderNode)"));   // still left unsorted
	}

	[Fact]
	public void DeletingTheLastSongClosesTheFolder() {
		using var lua = NewState();
		Play(lua, "a");
		lua.DoString("Recent.openRecentFolder(0); songList:Move(1)");
		Assert.Equal(true, Eval(lua, "return Recent.removeSelected(0)"));
		Assert.Equal("", Eval(lua, "return db.data.recent_A"));
		Assert.Null(Eval(lua, "return opened"));
	}

	[Fact]
	public void DeleteOnlyActsOnASongInTheRecentFolder() {
		using var lua = NewState();
		Play(lua, "a");
		Assert.Equal(false, Eval(lua, "return Recent.removeSelected(0)"));   // folder not open
		lua.DoString("Recent.openRecentFolder(0)");
		Assert.Equal(false, Eval(lua, "return Recent.removeSelected(0)"));   // on the back box
		Assert.Equal("a:md5-a", Eval(lua, "return db.data.recent_A"));
	}

	[Fact]
	public void DeleteAlsoTakesAnEntryWithoutMd5Off() {
		using var lua = NewState();
		lua.DoString("db.data.recent_A = 'ham|a'");   // the old entry shows the folder's first chart
		lua.DoString("Recent.openRecentFolder(0); songList:Move(1)");
		Assert.Equal(true, Eval(lua, "return Recent.removeSelected(0)"));
		Assert.Equal("a:", Eval(lua, "return db.data.recent_A"));
	}

	[Fact]
	public void F8InsideTheFolderReloadsItInsteadOfNesting() {
		using var lua = NewState();
		Play(lua, "a");
		lua.DoString("Recent.openRecentFolder(0)");
		Play(lua, "b");
		lua.DoString("songList:Move(1); Recent.openRecentFolder(0)");
		Assert.Equal(1L, Eval(lua, "return depth"));   // one folder deep, not two
		Assert.Equal(1L, Eval(lua, "return closes"));
		Assert.Equal("b,a", Eval(lua, "return opened.uids"));   // and it shows the new list
	}

	[Fact]
	public void F8WithAnEmptyListLeavesTheOpenFolderAlone() {
		using var lua = NewState();
		Play(lua, "a");
		lua.DoString("Recent.openRecentFolder(0); db.data.recent_A = ''; Recent.openRecentFolder(0)");
		Assert.Equal(0L, Eval(lua, "return closes"));
		Assert.Equal("a", Eval(lua, "return opened.uids"));
	}

	private static void AskOnB(Lua lua) {
		Play(lua, "a"); Play(lua, "b");
		lua.DoString("Recent.openRecentFolder(0); songList:Move(1)");   // back, b, a: on b
		Assert.Equal(true, Eval(lua, "return Recent.askRemove(0)"));
		Assert.Equal(true, Eval(lua, "return Recent.isAsking()"));
		lua.DoString("Recent.updateConfirm(0)");   // the opening frame is skipped
	}

	[Fact]
	public void DeleteAsksAndRemoveTakesTheSongOff() {
		using var lua = NewState();
		AskOnB(lua);
		Assert.Equal("b:md5-b|a:md5-a", Eval(lua, "return db.data.recent_A"));   // nothing yet
		lua.DoString("buttons['Recent (SONGSELECT_RECENT_REMOVE)'].onClick(); Recent.updateConfirm(0)");
		Assert.Equal(false, Eval(lua, "return Recent.isAsking()"));
		Assert.Equal("a:md5-a", Eval(lua, "return db.data.recent_A"));
	}

	[Fact]
	public void CancelKeepsTheSong() {
		using var lua = NewState();
		AskOnB(lua);
		lua.DoString("buttons['Recent (SONGSELECT_SEARCH_CANCEL)'].onClick(); Recent.updateConfirm(0)");
		Assert.Equal(false, Eval(lua, "return Recent.isAsking()"));
		Assert.Equal("b:md5-b|a:md5-a", Eval(lua, "return db.data.recent_A"));
		Assert.Equal("cancel", Eval(lua, "return played[#played]"));
	}

	[Fact]
	public void EscKeepsTheSong() {
		using var lua = NewState();
		AskOnB(lua);
		lua.DoString("nextUpdate = 'cancel'; Recent.updateConfirm(0)");
		Assert.Equal(false, Eval(lua, "return Recent.isAsking()"));
		Assert.Equal("b:md5-b|a:md5-a", Eval(lua, "return db.data.recent_A"));
	}

	[Fact]
	public void DeleteOutsideTheFolderAsksNothing() {
		using var lua = NewState();
		Play(lua, "a");
		Assert.Equal(false, Eval(lua, "return Recent.askRemove(0)"));
		Assert.Equal(false, Eval(lua, "return Recent.isAsking()"));
	}

	[Fact]
	public void TheBoxGivesTheFolderItsTitle() {
		using var lua = NewState();
		Play(lua, "a");
		lua.DoString("Recent.openRecentFolder(0, 'Recently played songs')");
		Assert.Equal("Recently played songs", Eval(lua, "return opened.title"));
	}

	[Fact]
	public void AnEmptyListOpensNothing() {
		using var lua = NewState();
		lua.DoString("Recent.openRecentFolder(0)");
		Assert.Null(Eval(lua, "return opened"));
		Assert.Equal("cancel", Eval(lua, "return played[#played]"));
	}

	[Fact]
	public void SortingSkipsOnlyTheOpenRecentFolder() {
		using var lua = NewState();
		Assert.Equal(false, Eval(lua, "return Recent.isRecentFolder(folderNode)"));
		Play(lua, "a");
		lua.DoString("Recent.openRecentFolder(0)");
		Assert.Equal(true, Eval(lua, "return Recent.isRecentFolder(folderNode)"));
		Assert.Equal(false, Eval(lua, "return Recent.isRecentFolder({})"));
	}
}
