using System;
using System.IO;
using NLua;
using Xunit;

namespace OpenTaikoTests;

// OWM's SkipHint: the "[Esc] - Skip" line of the result screens and the reward pop-ups
public class SkipHintTests {
	private const string Harness = """
		package.preload['Core.Here'] = function() return function() return '' end end
		package.preload['Core.Config'] = function() return { color = function() return {} end, load = function() return { helper = {
		    font = 24, pad_x = 16, pad_y = 8, box_alpha = 150, box_radius = 10, box_color = { 0, 0, 0 },
		    text_color = { 255, 255, 255 }, outline_color = { 0, 0, 0 }, pulse_ms = 2400, opacity_min = 0.45 } } end } end
		fps = { deltaTime = 0.016 }
		drawn = 0   -- times the box was drawn
		CANVAS = { CreateCanvas = function() return { ClearTransparent = function() end, FillRoundRect = function() end,
		    Upload = function() end, SetOpacity = function() end, Draw = function() drawn = drawn + 1 end, Dispose = function() end } end }
		TEXT = { CreateGlyphCached = function() return { LineHeight = 24, Draw = function() end, Measure = function(_, t) return #t * 16 end } end }
		THEME = { GetSkinString = function() return '[LOCALE NOT FOUND]' end }
		modal = { IsActive = false }
		ROACTIVITY = { GetROActivity = function(_, name) if name == 'modal' then return modal end end }
		line = dofile(path).new()
		""";

	private static void Run(string scenario) {
		string path = Path.Combine(AppContext.BaseDirectory, "System", "Open-World Memories", "Modules", "Lib", "SkipHint.lua");
		using var lua = new Lua();
		lua["path"] = path.Replace('\\', '/');
		lua.DoString(Harness);
		lua.DoString(scenario);
	}

	[Fact]
	public void SaysEscSkipsOnABoxWiderThanTheText() => Run("""
		assert(line.text == '[Esc] - Skip', line.text)
		assert(line.boxW >= #line.text * 16, 'box ' .. line.boxW)
		""");

	[Fact]
	public void TheResultScreenLeavesTheLineToThePopUpsAndHidesItAfterThem() => Run("""
		line:drawOnResults(); assert(drawn == 1, 'not on the result screen')
		modal.IsActive = true
		line:drawOnResults(); assert(drawn == 1, 'drawn twice while a pop-up shows')
		modal.IsActive = false
		line:drawOnResults(); assert(drawn == 1, 'back on the result screen after the pop-ups')
		line:reset()
		line:drawOnResults(); assert(drawn == 2, 'not on the next result screen')
		""");
}
