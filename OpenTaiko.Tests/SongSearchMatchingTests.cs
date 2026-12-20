using System;
using System.IO;
using NLua;
using Xunit;

namespace OpenTaiko.Tests;

public class SongSearchMatchingTests {
	[Fact]
	public void SearchMatchesWordsWithOrWithoutSeparators() {
		string script = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "OpenTaiko", "System", "Open-World Memories", "Modules", "Lib", "SongSearch.lua"));
		using var lua = new Lua();
		lua["scriptPath"] = script;
		var result = lua.DoString("""
			package.loaded['Songs.Title'] = {
			    of = function(node) return node.Title end,
			    subtitleOf = function(node) return node.Subtitle end,
			}
			local search = dofile(scriptPath)
			local function matches(title, subtitle, charter, params)
			    local node = {
			        IsSong = true, IsLocked = false, Title = title, Subtitle = subtitle,
			        GetChart = function() return { Level = 9, NotesDesigner = charter } end,
			    }
			    return search.buildPredicate(params)(node)
			end
			assert(matches('Dragon Ball', '', '', { title = 'dragonball' }))
			assert(matches('Dragonball', '', '', { title = 'dragon ball' }))
			assert(matches('Dragon-Ball', '', '', { title = 'dragonball' }))
			assert(matches('Song', 'Dragon Ball', '', { subtitle = 'dragonball' }))
			assert(matches('Song', '', 'Dragon Ball', { charter = 'dragonball' }))
			assert(matches('Big Blue F-Zero', '', '', { title = 'f zero big blue' }))
			assert(not matches('Other Fate/Zero', '', '', { title = 'f zero' }))
			assert(not matches('Dragon Ball', '', '', { title = 'dragonballz' }))
			return true
			""");
		Assert.Equal(true, result[0]);
	}
}