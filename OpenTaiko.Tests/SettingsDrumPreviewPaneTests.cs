using System;
using System.IO;
using System.Text.Json;
using NLua;
using Xunit;

namespace OpenTaiko.Tests;

/// <summary>Draws the settings screen (config_ui on SimpleUI) and checks when its info pane shows the test drum.</summary>
public class SettingsDrumPreviewPaneTests {
	private static object ToLua(Lua lua, JsonElement element) {
		if (element.ValueKind is JsonValueKind.Object or JsonValueKind.Array) {
			var table = (LuaTable)lua.DoString("return {}")[0];
			if (element.ValueKind == JsonValueKind.Object) {
				foreach (var property in element.EnumerateObject()) table[property.Name] = ToLua(lua, property.Value);
			} else {
				int index = 1;
				foreach (var item in element.EnumerateArray()) table[index++] = ToLua(lua, item);
			}
			return table;
		}
		return element.ValueKind switch {
			JsonValueKind.String => element.GetString()!,
			JsonValueKind.Number => element.TryGetInt64(out long whole) ? whole : element.GetDouble(),
			JsonValueKind.True => true,
			JsonValueKind.False => false,
			_ => null!,
		};
	}

	private const string Harness = """
		package.path = globalLib .. '/?.lua;' .. skinLib .. '/?.lua;' .. skinLib .. '/?/init.lua;' .. package.path
		package.preload['Core.Config'] = function() return {
		    load = function(name) return name:find('layout') and layout or animation end,
		    plain = function(value) return value end,
		} end
		package.preload['PopUI.widgets.coins'] = function() return {} end   -- not on this screen

		local function quiet(fields)
		    return setmetatable(fields or {}, { __index = function() return function() end end })
		end
		COLOR = quiet()
		CANVAS = { CreateCanvas = function(_, w, h) return quiet{ Width = w, Height = h } end }
		local function font()
		    return quiet{ Draw = function(_, s) texts[#texts + 1] = s end, BoxHeight = 40, LineHeight = 30, Measure = function(_, s) return 10 * #tostring(s) end,
		        DrawWrapped = function(_, s) texts[#texts + 1] = s; return 40 end }
		end
		TEXT = { Create = font, CreateGlyphCached = font }
		draws, texts = {}, {}
		SHARED = quiet{
		    GetSharedSound = function() return { Play = function() end } end,
		    GetSharedTexture = function(_, name)
		        return quiet{ Ready = true, Width = 100, Height = 100, Draw = function() draws[name] = (draws[name] or 0) + 1 end }
		    end,
		}

		local mouse = { active = false, x = -1, y = -1, dx = 0, dy = 0, wheel = 0, down = false, pressed = false, released = false }
		local keys = {}
		INPUT = quiet{
		    IsMouseActive = function() return mouse.active end,
		    IsMouseInside = function() return true end,
		    GetMouseXY = function() return mouse.x, mouse.y end,
		    GetMouseDelta = function() local x, y = mouse.dx, mouse.dy; mouse.dx, mouse.dy = 0, 0; return x, y end,
		    GetScrollDelta = function() local w = mouse.wheel; mouse.wheel = 0; return 0, w end,
		    MousePressed = function() return mouse.pressed end,
		    MousePressing = function() return mouse.down end,
		    MouseReleased = function() return mouse.released end,
		    KeyboardPressed = function(_, key) return keys[key] == true end,
		    KeyboardPressing = function(_, key) return keys[key] == true end,
		    CreateTextInput = function(_, text) return { Text = text, DisplayText = text, Update = function() return keys.Return == true end } end,
		}

		local now = 0
		function frame(count)
		    for _ = 1, count or 1 do now = now + 16; update(now); draw() end
		end
		function key(name) mouse.active = false; keys[name] = true; frame(); keys[name] = nil; frame() end
		function focused() return ui:focused() end

		local function list(items) local out = { Count = #items, Length = #items }; for i, v in ipairs(items) do out[i - 1] = v end; return out end
		function toggle(category, name)
		    return { Category = category, Section = '', Kind = 'Toggle', Name = name, Desc = '', On = false,
		        SetOn = function(self, v) self.On = v end, Display = function() return '' end }
		end
		function choice(category, name)
		    return { Category = category, Section = '', Kind = 'Choice', Name = name, Desc = '', Index = 0, ChoiceCount = 4,
		        Choices = list{ 'a', 'b', 'c', 'd' }, SetIndex = function(self, i) self.Index = i end, Display = function() return '' end }
		end
		function action(category, name, preview)
		    return { Category = category, Section = '', Kind = 'Action', Name = name, Desc = 'described', IsDrumPreview = preview, Runs = 0,
		        Activate = function(self) self.Runs = self.Runs + 1 end, Display = function() return '' end }
		end
		function open(options, preview)
		    dofile(scriptPath)
		    activate{ Options = list(options), Categories = list{ 'one', 'two', 'three' }, CategoryLabels = list{ 'one', 'two', 'three' },
		        CategoryDescs = list{ '', '', '' }, Keys = { IsCapturing = false }, DrumPreview = preview }
		    frame(2)
		end
		function control(opt) for _, w in ipairs(ui.widgets) do if w._opt == opt then return w end end end
		""";

	private static void Run(string scenario) {
		string modules = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "OpenTaiko"));
		string skin = Path.Combine(modules, "System", "Open-World Memories", "Modules");
		string screen = Path.Combine(skin, "ROActivities", "config_ui");
		using var lua = new Lua();
		lua.State.Encoding = System.Text.Encoding.UTF8;
		foreach (string name in new[] { "layout", "animation" }) {
			using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(screen, "Config", name + ".json")));
			lua[name] = ToLua(lua, json.RootElement);
		}
		lua["globalLib"] = Path.Combine(modules, "Global", "Modules", "Lib").Replace('\\', '/');
		lua["skinLib"] = Path.Combine(skin, "Lib").Replace('\\', '/');
		lua["scriptPath"] = Path.Combine(screen, "Script.lua").Replace('\\', '/');
		lua.DoString(Harness);
		lua.DoString(scenario);
	}

	[Fact]
	public void DrumReplacesTheDescriptionsUntilPaused() => Run("""
		local preview = { IsPlaying = false, IsPaused = false, SongDetails = 'Song - Mix - Oni 9', SongChoiceCount = 2, SelectedSongIndex = 0,
		    Status = 'Ready', HitAgeMs = 0, Hit = 'DonLeft', HitBrightness = 8, DurationMs = 1000, ElapsedMs = 10, RemainingMs = 990,
		    Progress = 0.01, RhythmProgress = 0.01 }
		local song, drumType, play, after = choice('one', 'song'), choice('one', 'type'), action('one', 'play', true), toggle('one', 'after')
		song.IsDrumSongChoice, drumType.IsDrumModeChoice = true, true
		local rows = { song, drumType, play, after }
		for _, option in ipairs(rows) do option.Thumbnails, option.Desc = { Length = 0 }, 'about-' .. option.Name end   -- as the game has it
		open(rows, preview)
		key('DownArrow')
		local function drum() draws, texts = {}, {}; frame(); return draws.config_drum_base ~= nil end
		local function shows(text) for _, t in ipairs(texts) do if t == text then return true end end return false end
		local function focusRow(opt) for _ = 1, 10 do if focused() == control(opt) then return end key('DownArrow') end error('cannot focus ' .. opt.Name) end
		local function everywhere(expected, why)
		    for _, row in ipairs(rows) do
		        focusRow(row)
		        assert(drum() == expected, why .. ': ' .. row.Name)
		        assert(shows('about-' .. row.Name) == not expected, 'description: ' .. why .. ': ' .. row.Name)
		    end
		end
		everywhere(false, 'before playing')
		focusRow(song); drum(); assert(shows('Song - Mix'), 'the song row does not name the song')
		preview.IsPlaying = true
		everywhere(true, 'while playing')
		preview.IsPlaying, preview.IsPaused = false, true
		everywhere(false, 'after pausing')
		focusRow(song); drum(); preview.SongDetails = 'Other - Oni 10'
		assert(drum(), 'no drum after picking a song')
		focusRow(drumType)
		everywhere(false, 'a song picked while paused')
		focusRow(song); drum(); preview.SongDetails, preview.Status = 'Third - Oni 9', 'Preview unavailable: x'
		assert(not drum() and shows('Preview unavailable: x'), 'the drum hides the error')
		""");
}
