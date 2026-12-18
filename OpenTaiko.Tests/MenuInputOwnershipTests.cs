using System;
using System.IO;
using System.Text.Json;
using NLua;
using Xunit;

namespace OpenTaikoTests;

public class MenuInputOwnershipTests {
	internal static object ToLua(Lua lua, JsonElement element) {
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
			JsonValueKind.Number => element.GetDouble(),
			JsonValueKind.True => true,
			JsonValueKind.False => false,
			_ => null!,
		};
	}

	[Fact]
	public void DifficultySelectorIgnoresCursorOverHardUntilMouseIsUsed() {
		using var lua = new Lua();
		string folder = Path.Combine(AppContext.BaseDirectory, "System", "Open-World Memories", "Modules", "Activities", "song_select_core");
		foreach (string name in new[] { "layout", "animation" }) {
			using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "Config", name + ".json")));
			lua[name] = ToLua(lua, json.RootElement);
		}
		lua["difficultyScript"] = Path.Combine(folder, "diffselect.lua").Replace('\\', '/');
		var result = lua.DoString("""
			local mouseActive = false
			local bars = layout.difficulty_select.difficulty_bars
			local plate = layout.difficulty_select.plate_diff
			local mx = bars.origin_x + 2 * bars.step_x + plate.cx
			local my = bars.origin_y + 2 * bars.step_y + plate.cy
			INPUT = {
			    IsMouseActive = function() return mouseActive end,
			    IsMouseInside = function() return true end,
			    GetMouseXY = function() return mx, my end,
			    MousePressed = function() return false end,
			}
			CONFIG = { PlayerCount = 1 }
			COLOR = { CreateColorFromHex = function(_, hex) return hex end }
			package.loaded['Core.Config'] = { load = function(file)
			    return file == 'Config/layout.json' and layout or animation
			end }
			package.loaded['replaylist'] = { init = function() end, handleUpdate = function() end }
			package.loaded['Color'] = {}
			package.loaded['Songs.Title'] = {}
			local module = dofile(difficultyScript)
			local function upvalue(func, wanted)
			    local index = 1
			    while true do
			        local name, value = debug.getupvalue(func, index)
			        assert(name, wanted)
			        if name == wanted then return value end
			        index = index + 1
			    end
			end
			local target = upvalue(module.handleUpdate, 'mouseTarget')
			local unmap = upvalue(target, 'unmap')
			local index = 1
			while true do
			    local name = debug.getupvalue(unmap, index)
			    if not name then break end
			    debug.setupvalue(unmap, index, name == 'nCosA' and 1 or 0)
			    index = index + 1
			end
			local moves = 0
			local nav = setmetatable({}, { __index = function() return function() return false end end })
			local state = {
			    diffIndex = { 3, 0, 0, 0, 0 }, diffSelected = { false },
			    diffBars = { { difficulty = 0 }, { difficulty = 1 }, { difficulty = 2 }, { difficulty = 3 } },
			    activeConfig = {}, mouseAllowed = function() return true end,
			    NavInput = { p = { nav }, cancel = function() return false end },
			    shortcuts = { pressed = function() return false end },
			    sounds = { Skip = { Play = function() moves = moves + 1 end } },
			}
			module.init(state)
			module.handleUpdate(100)
			assert(state.diffIndex[1] == 3 and moves == 0)
			mouseActive = true
			mx = mx + 1
			module.handleUpdate(200)
			assert(state.diffIndex[1] == 3 and moves == 0)   -- hovering does not select, a click does
			INPUT.MousePressed = function() return true end
			state.selectedSongNode = { Mount = function() return false end }
			state.sounds.Error = state.sounds.Skip
			module.handleUpdate(300)
			assert(state.diffIndex[1] == 5)
			return true
			""");
		Assert.Equal(true, result[0]);
	}

	[Fact]
	public void NewAndReturningMenusIgnoreStaleMouseDeltaWhileKeyboardLeads() {
		using var lua = new Lua();
		lua["moduleRoot"] = Path.Combine(AppContext.BaseDirectory, "Global", "Modules", "Lib").Replace('\\', '/');
		var result = lua.DoString("""
			package.path = moduleRoot .. '/?.lua;' .. package.path
			local mouseActive, pressed = false, false
			INPUT = setmetatable({
			    IsMouseActive = function() return mouseActive end,
			    GetMouseXY = function() return 50, 50 end,
			    GetMouseDelta = function() return 20, 10 end,
			    IsMouseInside = function() return true end,
			    GetScrollDelta = function() return 0, 0 end,
			    MousePressed = function() return pressed end,
			}, { __index = function() return function() return false end end })
			local Manager = require('UI.SimpleUI.manager')
			local function menu()
			    local ui = Manager.new()
			    local function widget(hit)
			        return {
			            visible = true, enabled = true, focusable = true,
			            hitTest = function() return hit end,
			            setHover = function() end, setFocus = function() end,
			            press = function() end, _refreshHighlight = function() end, update = function() end,
			        }
			    end
			    ui.widgets = { widget(false), widget(true) }
			    ui.focusables = ui.widgets
			    ui.focusIdx = 1
			    return ui
			end
			local previous = menu()
			mouseActive = true
			previous:update(100)
			assert(previous.focusIdx == 1)   -- hovering does not move the focus, a click does
			pressed = true
			previous:update(116)
			pressed = false
			assert(previous.focusIdx == 2)
			mouseActive = false
			local nextMenu = menu()
			nextMenu:update(200)
			assert(nextMenu.focusIdx == 1 and not nextMenu:mouseActive())
			previous.focusIdx = 1
			previous:update(300)
			assert(previous.focusIdx == 1 and not previous:mouseActive())
			mouseActive = true
			pressed = true
			nextMenu:update(400)
			assert(nextMenu.focusIdx == 2 and nextMenu:mouseActive())
			return true
			""");
		Assert.Equal(true, result[0]);
	}
}
