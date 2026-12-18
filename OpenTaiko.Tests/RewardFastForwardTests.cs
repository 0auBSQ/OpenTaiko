using System;
using System.IO;
using NLua;
using Xunit;

namespace OpenTaikoTests;

/// <summary>Drives the reward pop-ups' script (modal) with stubbed animations.</summary>
public class RewardFastForwardTests {
	private const string Harness = """
		local Animation = { input_grace_s = 0.25, fast_forward = { hold_s = 0.5, speed = 4, card_s = 0.5 } }
		package.preload['Core.Config'] = function() return {
		    load = function(name) return name:find('animation') and Animation or { fonts = {}, colors = {} } end, color = function() end } end
		pressed, pressing = false, false
		local nav = { decide = function() return pressed end, decidePressing = function() return pressing end }
		package.preload['NavInput'] = function() return { p = { [''] = nav, nav } } end
		package.preload['modal_fx'] = function() return { RARITIES = {}, RARITY_COLOR = {}, makeFill = function() end, rarityKey = function() return 'common' end } end
		-- each flow is ready after `length` seconds; a press finishes it, the next one closes it
		local function flow(length, closesItself) return function() return { new = function()
		    local f = {}
		    function f:start() self.t, self.done = 0, false end
		    function f:stop() end
		    function f:draw() end
		    function f:ready() return self.done end
		    function f:update(dt, decide)
		        self.t = self.t + dt
		        if self.t >= length then
		            if closesItself then return true end
		            self.done = true
		        end
		        if not decide then return false end
		        if self.done or closesItself then return true end
		        self.done = true
		        return false
		    end
		    return f
		end } end end
		package.preload['modal_coins'] = flow(3)
		package.preload['modal_chest'] = flow(5, true)
		package.preload['modal_card'] = flow(1.2)
		TEXTURE = { CreateTexture = function() end }
		SOUND = { CreateSFX = function() end }
		TEXT = { CreateGlyphCached = function() end, Create = function() end }
		fps = { deltaTime = 1 / 60 }
		open = false
		DEACTIVATE = function() open = false end
		dofile(scriptPath)
		onStart()
		function show(kind) open = true; activate(1, 0, kind, 'x') end
		-- seconds until the pop-up closes, or nil after `limit` seconds
		function run(limit)
		    for frame = 1, limit * 60 do
		        update()
		        pressed = false
		        if not open then return frame / 60 end
		    end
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
	public void PopUpsWaitForThePlayer() => Run("""
		show(0); assert(run(20) == nil, 'the coins closed by themselves')
		show(1); assert(run(20) == nil, 'the card closed by itself')
		""");

	[Fact]
	public void HoldingDecideGoesThroughTheWholeQueue() => Run("""
		pressing, pressed = true, true
		show(0)
		local coins = run(5)
		assert(coins and coins > 1, 'coins: ' .. tostring(coins))
		for i = 1, 3 do
		    show(1)
		    local card = run(5)
		    assert(card and card > 0.5 and card < 1.2, 'card ' .. i .. ': ' .. tostring(card))   -- no new half second of holding
		end
		pressing = false
		show(1); assert(run(20) == nil, 'went on after the key was released')
		""");

	[Fact]
	public void AShortPressOnlyDoesOneStep() => Run("""
		show(0); run(1)
		pressing, pressed = true, true
		assert(run(0.3) == nil)
		pressing = false
		assert(run(20) == nil, 'one press closed the pop-up')
		pressed = true
		assert(run(1), 'the second press did not close it')
		""");
}
