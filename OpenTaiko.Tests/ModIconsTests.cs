using System;
using System.IO;
using NLua;
using Xunit;

namespace OpenTaikoTests {
	// modicons picks each icon with an if-chain instead of building lookup tables every frame:
	// it must pick what the old ordered lookups picked, also for a CONFIG without Hidden or Flashlight or with merged modes
	public class ModIconsTests {
		[Fact]
		public void IconChoiceMatchesTheOrderedLookups() {
			using var lua = new Lua();
			lua["scriptPath"] = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "OpenTaiko", "System", "Open-World Memories",
				"Modules", "ROActivities", "modicons", "Script.lua").Replace('\\', '/');
			lua.DoString("""
				local drawn = {}
				local selection = {}
				local offsets = {1, 2, 3, 4, 5, 6, 7, 8}
				package.preload["Core.Config"] = function()
				    return {
				        load = function() return {menu = {offset_x = offsets, offset_y = offsets}, game = {offset_x = offsets, offset_y = offsets}, value = {font_size = 12, color = {}}} end,
				        color = function() return {} end,
				    }
				end
				CONFIG = {
				    SCROLLSPEED = {Normal = 9, ToActual = function(_, value) return (value + 1) / 10 end},
				    SONGSPEED = {Normal = 20, ToActual = function(_, value) return value / 20 end},
				    STEALTH = {Doron = 1, Stealth = 2, Hidden = 3, Flashlight = 4},
				    RANDOM = {Random = 1, Mirror = 2, SuperRandom = 3, MirrorRandom = 4},
				    JUSTICE = {Just = 1, Safe = 2}, TIMINGZONE = {Normal = 0}, SongSpeed = 20,
				    GetScrollSpeed = function() return 9 end,
				    GetStealthMod = function() return selection.stealth end,
				    GetRandomMod = function() return selection.random end,
				    GetFunMod = function() return 0 end,
				    GetJusticeMod = function() return selection.just end,
				    GetTimingZone = function() return 2 end,
				    GetSpecialMod = function() return 0 end,
				    GetAutoStatus = function() return false end,
				}
				TEXTURE = {CreateTexture = function(_, path)
				    local name = path:match("([^/]+)%.png$")
				    return {Width = 32, Height = 32, Draw = function(_, x) drawn[x] = name end,
				        SetOpacity = function() end, Dispose = function() end}
				end}
				TEXT = {CreateGlyphCached = function() return {Draw = function() end, Dispose = function() end} end}
				dofile(scriptPath)
				onStart()
				activate()

				local function reference(value, choices)
				    for _, pair in ipairs(choices) do
				        if value == pair[1] then return pair[2] end
				    end
				    return "None"
				end

				local function verify()
				    for stealth = -2, 6 do
				        for random = -2, 6 do
				            for just = -2, 4 do
				                selection = {stealth = stealth, random = random, just = just}
				                drawn = {}
				                draw(0, 0, 0, "game")
				                local expectedStealth = reference(stealth, {{CONFIG.STEALTH.Doron, "Doron"}, {CONFIG.STEALTH.Stealth, "Stealth"},
				                    {CONFIG.STEALTH.Hidden or -1, "Hidden"}, {CONFIG.STEALTH.Flashlight or -1, "Flashlight"}, {stealth, "None"}})
				                local expectedRandom = reference(random, {{CONFIG.RANDOM.Random, "Random"}, {CONFIG.RANDOM.Mirror, "Mirror"},
				                    {CONFIG.RANDOM.SuperRandom, "Super"}, {CONFIG.RANDOM.MirrorRandom, "Hyper"}, {random, "None"}})
				                local expectedJust = reference(just, {{CONFIG.JUSTICE.Just, "Just"}, {CONFIG.JUSTICE.Safe, "Safe"}, {just, "None"}})
				                assert(drawn[2] == expectedStealth, "stealth " .. stealth)
				                assert(drawn[3] == expectedRandom, "random " .. random)
				                assert(drawn[5] == expectedJust, "justice " .. just)
				            end
				        end
				    end
				end

				verify()
				CONFIG.STEALTH.Hidden, CONFIG.STEALTH.Flashlight = nil, nil
				CONFIG.RANDOM.Mirror = CONFIG.RANDOM.Random
				CONFIG.JUSTICE.Safe = CONFIG.JUSTICE.Just
				verify()
				""");
		}
	}
}
