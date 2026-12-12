using System;
using System.IO;
using System.Threading;
using NLua;
using OpenTaiko;
using Xunit;

namespace OpenTaiko.Tests;

public class SongSearchWorkerTests {
	[Fact]
	public void SecuredLuaCanReadCompletedSessionResults() {
		var session = new LuaSongSearchSession();
		var node = new LuaSongNode();
		session.AddSnapshot(node, "Song", "", [new(3, 9, "")]);
		session.Request(-1, -1, -1, "song", "", "");
		session.FinishSnapshot();
		Assert.True(SpinWait.SpinUntil(session.Poll, TimeSpan.FromSeconds(5)));
		using var lua = LuaLibraryTrimTests.NewState();
		lua["SONGSEARCH"] = session;
		var values = lua.DoString("return SONGSEARCH:Poll(), SONGSEARCH.Count, SONGSEARCH:Result(0) ~= nil, SONGSEARCH:Result(1) == nil");
		Assert.Equal(true, values[0]);
		Assert.Equal(1, Convert.ToInt32(values[1]));
		Assert.Equal(true, values[2]);
		Assert.Equal(true, values[3]);
		session.Reset();
	}

	[Fact]
	public void WorkerMatchesLuaPredicateAcrossQueriesAndFilters() {
		string script = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "OpenTaiko", "System", "Open-World Memories", "Modules", "Lib", "SongSearch.lua"));
		using var lua = new Lua();
		lua.State.Encoding = System.Text.Encoding.UTF8;
		lua["scriptPath"] = script;
		lua.DoString("""
			package.loaded['Songs.Title'] = { of = function(node) return node.Title end, subtitleOf = function(node) return node.Subtitle end }
			local search = dofile(scriptPath)
			function matches(title, subtitle, charter, difficulty, level, queryTitle, querySubtitle, queryCharter, from, to)
			    local node = { IsSong = true, IsLocked = false, Title = title, Subtitle = subtitle,
			        GetChart = function(_, index) if index == difficulty then return { Level = level, NotesDesigner = charter } end end }
			    return search.buildPredicate({ diff = difficulty, levelFrom = from, levelTo = to,
			        title = queryTitle, subtitle = querySubtitle, charter = queryCharter })(node)
			end
			""");
		using var matches = lua.GetFunction("matches");
		string[] titles = ["Dragon Ball", "Dragon-Ball", "Other Fate/Zero", "音 楽", "A B", "Straße", ""];
		string[] queries = ["", "dragonball", "dragon ball", "f zero", "a b", "音楽", "音", "straße", "missing"];
		foreach (string title in titles) foreach (string query in queries) foreach (int level in new[] { 5, 9 }) {
			var song = new SearchSong(0, title, "Sub Title", [new(3, level, "Some Mapper")]);
			var parameters = new SearchQuery(3, 6, 10, query, "subtitle", "somemapper");
			bool expected = (bool)matches.Call(title, song.Subtitle, "Some Mapper", 3, level, query, "subtitle", "somemapper", 6, 10)[0];
			bool actual = SongSearchWorker.Search([song], parameters, CancellationToken.None).Length == 1;
			Assert.True(expected == actual, $"Title={title}; query={query}; level={level}; Lua={expected}; worker={actual}");
		}
	}

	[Fact]
	public void SessionPublishesOnlyLatestQueryAndPreservesSnapshot() {
		var session = new LuaSongSearchSession();
		var root = new LuaSongNode();
		session.Begin(root);
		var first = new LuaSongNode();
		var second = new LuaSongNode();
		SearchChart[] charts = [new(3, 9, "Mapper")];
		session.AddSnapshot(first, "First song", "", charts);
		session.AddSnapshot(second, "Second song", "", charts);
		charts[0] = new(3, 1, "Changed");
		session.Request(-1, 8, -1, "first", "", "");
		session.FinishSnapshot();
		session.Request(-1, 8, -1, "second", "", "");
		Assert.True(SpinWait.SpinUntil(session.Poll, TimeSpan.FromSeconds(5)));
		Assert.Equal(1, session.Count);
		Assert.Same(second, session.Result(0));
		Assert.Null(session.Result(1));
		Assert.Equal(new[] { second }, session.TakeResults(root));
		Assert.False(session.Poll());
		Assert.Equal(0, session.Count);
	}

	[Fact]
	public void RapidQueriesPublishOnlyTheLatestLargeLibraryResult() {
		var session = new LuaSongSearchSession();
		var root = new LuaSongNode();
		var node = new LuaSongNode();
		session.Begin(root);
		for (int index = 0; index < 10000; index++)
			session.AddSnapshot(node, index == 9999 ? "Final match" : "Other song", "", [new(3, 9, "Mapper")]);
		session.FinishSnapshot();
		for (int index = 0; index < 100; index++) session.Request(-1, -1, -1, "other", "", "");
		session.Request(-1, -1, -1, "finalmatch", "", "");
		Assert.True(SpinWait.SpinUntil(session.Poll, TimeSpan.FromSeconds(10)));
		Assert.Equal(1, session.Count);
		Assert.Same(node, session.Result(0));
		Assert.Single(session.TakeResults(root));
	}

	[Fact]
	public void SessionDiscardsResultsFromARebuiltSongTree() {
		var session = new LuaSongSearchSession();
		session.Begin(new LuaSongNode());
		session.AddSnapshot(new LuaSongNode(), "Song", "", [new(3, 9, "")]);
		session.Request(-1, -1, -1, "song", "", "");
		session.FinishSnapshot();
		Assert.True(SpinWait.SpinUntil(session.Poll, TimeSpan.FromSeconds(5)));
		Assert.Empty(session.TakeResults(new LuaSongNode()));
		Assert.Equal(0, session.Count);
	}

	[Fact]
	public void SessionCanCancelAndRestartBeforeSnapshotCompletes() {
		var session = new LuaSongSearchSession();
		var node = new LuaSongNode();
		session.Request(-1, -1, -1, "old", "", "");
		session.Reset();
		session.AddSnapshot(node, "New song", "", [new(3, 9, "")]);
		session.Request(-1, -1, -1, "new", "", "");
		Assert.False(session.Poll());
		session.FinishSnapshot();
		Assert.True(SpinWait.SpinUntil(session.Poll, TimeSpan.FromSeconds(5)));
		Assert.Same(node, session.Result(0));
		session.Reset();
	}

	[Fact]
	public void FindsSeparatedWordsAndRespectsDifficultyAndCharter() {
		SearchSong[] songs = [
			new(3, "Dragon Ball", "Anime", [new(3, 9, "Example Mapper"), new(4, 12, "Other")]),
			new(8, "Other", "Anime", [new(3, 8, "Example Mapper")])
		];
		var query = new SearchQuery(3, 9, 10, "dragonball", "anime", "examplemapper");
		Assert.Equal(new[] { 3 }, SongSearchWorker.Search(songs, query, CancellationToken.None));
		Assert.Empty(SongSearchWorker.Search(songs, query with { Difficulty = 4 }, CancellationToken.None));
	}

	[Fact]
	public void CancelledSearchDoesNotProduceResults() {
		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();
		Assert.Throws<OperationCanceledException>(() => SongSearchWorker.Search([new(0, "Song", "", [])], new(-1, -1, -1, "", "", ""), cancellation.Token));
	}
}