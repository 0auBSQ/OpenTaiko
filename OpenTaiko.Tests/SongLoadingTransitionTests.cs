using System;
using System.IO;
using NLua;
using Xunit;

namespace OpenTaiko.Tests;

public class SongLoadingTransitionTests {
	[Fact]
	public void ConsecutiveLoadsRefreshSongAndReleaseTextures() {
		string path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "OpenTaiko", "System", "Open-World Memories", "Modules", "Transitions", "song_loading", "Script.lua"));
		string script = File.ReadAllText(path);
		int start = script.IndexOf("function fadeOut(t)", StringComparison.Ordinal);
		int end = script.IndexOf("function onStart()", start, StringComparison.Ordinal);
		Assert.True(start >= 0 && end > start);
		using var lua = new Lua();
		var result = lua.DoString("""
			local initialized, luaPhase = false, nil
			local title, visible, cleanups = '', '', 0
			local wait = { reset = function() end, progress = function(_, value) return value end }
			local tx_bg
			local function tower_view_ready() return true end
			local function setup() visible = title; initialized = true end
			local function draw_bg() end
			local function tick_update() end
			local function draw_screen() end
			local function close_tower_view() end
			local function freeTextures() cleanups = cleanups + 1 end
			""" + "\n" + script[start..end] + "\n" + """
			title = 'First song'
			fadeOut(1); loading(0, 0); fadeIn(1)
			assert(visible == 'First song' and cleanups == 1)
			title = 'Second song'
			fadeOut(1); loading(0, 0); fadeIn(1)
			assert(visible == 'Second song' and cleanups == 2)
			return true
			""");
		Assert.Equal(true, result[0]);
	}
}
