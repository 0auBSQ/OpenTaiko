using System;
using System.IO;
using NLua;
using Xunit;

namespace OpenTaikoTests;

public class SongSelectLoadingTests {
	// the scan thread is not alive both before the scan starts and in the frame between its end and the new list
	[Theory]
	[InlineData(false, false, "VAULT_LOADING")]
	[InlineData(true, false, "VAULT_LOADING")]
	[InlineData(false, true, "SONGSELECT_NO_SONGS")]
	public void NoSongFoundWaitsForTheEndOfTheScan(bool enumerating, bool done, string expected) {
		string script = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "OpenTaiko", "System", "Open-World Memories", "Modules", "Activities", "song_select_core", "Script.lua"));
		using var lua = new Lua();
		lua["corePath"] = script;
		lua["enumerating"] = enumerating;
		lua["done"] = done;
		lua.DoString("""
			-- every module and engine global the script loads is a table that answers any field or call with itself
			local dummy = {}
			setmetatable(dummy, { __index = function() return dummy end, __call = function() return dummy end })
			require = function() return dummy end
			setmetatable(_G, { __index = function() return dummy end })
			IsSongsEnumerating = function() return enumerating end
			IsSongsEnumDone = function() return done end
			-- the message is the key of the string asked for: no list was built, so draw() only writes the wait screen
			dofile(corePath)
			for index = 1, 200 do
			    local name, value = debug.getupvalue(draw, index)
			    if name == nil then break end
			    if name == "G" then
			        value.skinText = function(key) return key end
			        value.textLarge = { Draw = function(_, text) shown = text end }
			    end
			end
			draw()
			""");
		Assert.Equal(expected, lua["shown"]);
	}
}
