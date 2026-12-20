using System;
using System.IO;
using NLua;
using Xunit;

namespace OpenTaikoTests;

// popup_menu's activate(): the value position comes last, so scripts and engines from before it still work together
public class PopupMenuScriptTests {
	private const string Positions = "0, 0, 0, 0, 0, 0, 10, 20, 0, 30";   // title background, title, cursor, names, row spacing

	private static string Draw(string arguments) {
		string script = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "OpenTaiko", "System", "Open-World Memories", "Modules", "ROActivities", "popup_menu", "Script.lua"));
		using var lua = new Lua();
		lua["popupPath"] = script;
		lua.DoString($$"""
			package.preload["Core.Config"] = function() return { load = function() return { cursor = { middle_tiles = 1 } } end } end
			drawn = {}
			TEXT = { Create = function() return { GetText = function(_, text)
			    return { Draw = function(_, x, y) drawn[#drawn + 1] = text .. "@" .. x .. "," .. y end }
			end } end }
			dofile(popupPath)
			activate("Title", "Resume\nMaster\t80%", 18, {{arguments}})
			draw(0)
			result = table.concat(drawn, "|")
			""");
		return (string)lua["result"];
	}

	[Fact]
	public void ValuesHaveTheirOwnColumn()
		=> Assert.Equal("Title@0,0|Resume@10,20|Master@10,50|80%@200,50", Draw(Positions + ", 200, 20"));

	[Fact]
	public void WithoutAValuePositionTheValueFollowsTheName()
		=> Assert.Equal("Title@0,0|Resume@10,20|Master  80%@10,50", Draw(Positions));
}
