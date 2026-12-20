using System;
using System.IO;
using NLua;
using Xunit;

namespace OpenTaikoTests;

/// <summary>The reward pop-ups' script (modal), with stubbed animations: its "Esc: skip" line.</summary>
public class RewardPopUpTests {
	private const string Harness = """
		package.preload['Core.Config'] = function() return { load = function() return { fonts = {}, colors = {}, input_grace_s = 0.25 } end,
		    color = function() end } end
		pressed = false
		local nav = { decide = function() return pressed end }
		package.preload['NavInput'] = function() return { p = { [''] = nav, nav } } end
		package.preload['modal_fx'] = function() return { RARITIES = {}, RARITY_COLOR = {}, makeFill = function() end,
		    rarityKey = function() return 'common' end } end
		-- a press finishes a flow, the next one closes it
		local function flow() return function() return { new = function()
		    local f = {}
		    function f:start() self.done = false end
		    function f:stop() end
		    function f:draw() end
		    function f:update(dt, decide)
		        if not decide then return false end
		        if self.done then return true end
		        self.done = true
		        return false
		    end
		    return f
		end } end end
		package.preload['modal_coins'] = flow()
		package.preload['modal_chest'] = flow()
		package.preload['modal_card'] = flow()
		TEXTURE = { CreateTexture = function() end }
		SOUND = { CreateSFX = function() end }
		TEXT = { CreateGlyphCached = function() end, Create = function() end }
		hints = 0   -- times the line was drawn
		package.preload['SkipHint'] = function() return { new = function() return {
		    draw = function() hints = hints + 1 end, reload = function() end, dispose = function() end } end } end
		results = { IsActive = true }   -- a result screen is on: the pop-ups come after a song
		ROACTIVITY = { GetROActivity = function(_, name) if name == 'results_regular' then return results end end }
		fps = { deltaTime = 1 / 60 }
		open = false
		DEACTIVATE = function() open = false end
		dofile(scriptPath)
		onStart()
		function show(kind) open = true; activate(1, 0, kind, 'x') end
		-- presses until the pop-up closes, after its input grace
		function closeIt()
		    for _ = 1, 60 do update() end
		    for _ = 1, 10 do
		        pressed = true; update(); pressed = false
		        if not open then return end
		    end
		    error('the pop-up did not close')
		end
		""";

	private static void Run(string scenario) {
		string script = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "OpenTaiko", "System",
			"Open-World Memories", "Modules", "ROActivities", "modal", "Script.lua"));
		using var lua = new Lua();
		lua["scriptPath"] = script.Replace('\\', '/');
		lua.DoString(Harness);
		lua.DoString(scenario);
	}

	[Fact]
	public void PopUpsAfterASongShowTheLine() => Run("""
		show(0); update(); draw()
		assert(hints == 1, 'no "Esc: skip" on a pop-up after a song')
		""");

	[Fact]
	public void PopUpsOfALuaStageDoNotShowTheLine() => Run("""
		results.IsActive = false
		show(0); update(); draw()
		assert(hints == 0, '"Esc: skip" where Escape does not skip')
		""");

	[Fact]
	public void TheLineStaysOnTheFrameAPopUpCloses() => Run("""
		show(1); closeIt()
		draw()
		assert(hints == 1, 'no line on the frame the pop-up closed: it blinks')
		""");
}
