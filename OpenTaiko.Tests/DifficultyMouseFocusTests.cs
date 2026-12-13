using System;
using System.IO;
using System.Text.Json;
using NLua;
using Xunit;

namespace OpenTaikoTests;

public class DifficultyMouseFocusTests {
	[Fact]
	public void MouseAndKeyboardSelectionCoexist() {
		using var lua = new Lua();
		string folder = Path.Combine(AppContext.BaseDirectory, "System", "Open-World Memories", "Modules", "Activities", "song_select_core");
		foreach (string name in new[] { "layout", "animation" }) {
			using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "Config", name + ".json")));
			lua[name] = MenuInputOwnershipTests.ToLua(lua, json.RootElement);
		}
		lua["difficultyScript"] = Path.Combine(folder, "diffselect.lua").Replace('\\', '/');
		lua.DoString("""
			package.preload["Core.Config"] = function()
			    return { load = function(file) return file == "Config/layout.json" and layout or animation end }
			end
			package.preload["Color"] = function() return {} end
			package.preload["Songs.Title"] = function() return {} end
			package.preload["replaylist"] = function()
			    return { init = function() end, handleUpdate = function() end }
			end
			COLOR = { CreateColorFromHex = function() return {} end }
			CONFIG = { PlayerCount = 1 }
			-- the pointer rests on a difficulty before the menu opens; the keys own the focus
			local mouseX, mouseY, mouseActive, inside, clicked = 0, 0, false, true, false
			INPUT = {
			    IsMouseActive = function() return mouseActive end,
			    GetMouseXY = function() return mouseX, mouseY end,
			    IsMouseInside = function() return inside end,
			    MousePressed = function() return clicked end,
			}
			local function pointAt(index)
			    local bars, plate = layout.difficulty_select.difficulty_bars, layout.difficulty_select.plate_diff
			    mouseX = bars.origin_x + (index - 3) * bars.step_x + plate.cx
			    mouseY = bars.origin_y + (index - 3) * bars.step_y + plate.cy
			end
			local right, left, confirm, decided = false, false, false, nil
			local silent = { Play = function() end }
			local game = {
			    diffIndex = { 3, 0, 0, 0, 0 },
			    diffSelected = { false, false, false, false, false },
			    diffBars = { { difficulty = 0 }, { difficulty = 1 }, { difficulty = 2 } },
			    activeConfig = { mountAISlotToP2 = false },
			    mouseAllowed = function() return true end,
			    sounds = { Skip = silent, Decide = silent, SongDecide = silent },
			    shortcuts = { pressed = function() return false end },
			    NavInput = { p = { {
			        right = function() return right end,
			        left = function() return left end,
			        decide = function() return confirm end,
			        cancel = function() return false end,
			    } }, cancel = function() return false end },
			    selectedSongNode = { Mount = function(_, difficulty) decided = difficulty; return true end },
			}
			local selection = dofile(difficultyScript)
			selection.init(game)
			local function upvalue(func, wanted)
			    for index = 1, 100 do
			        local name, value = debug.getupvalue(func, index)
			        assert(name, "upvalue not found: " .. wanted)
			        if name == wanted then return value end
			    end
			end
			-- the Note is set up while drawing: place it unrotated at the origin
			local unmap = upvalue(upvalue(selection.handleUpdate, "mouseTarget"), "unmap")
			for index = 1, 100 do
			    local name = debug.getupvalue(unmap, index)
			    if not name then break end
			    debug.setupvalue(unmap, index, name == "nCosA" and 1 or 0)
			end
			local function frame() return selection.handleUpdate(0) end

			pointAt(5)
			frame()
			assert(game.diffIndex[1] == 3, "a resting pointer must not take the selection on the first frame")
			right = true; frame(); right = false
			assert(game.diffIndex[1] == 4, "arrow should move the selection")
			frame()
			assert(game.diffIndex[1] == 4, "stationary hover must not undo arrow selection")
			confirm = true
			assert(frame() == "play" and decided == 1, "keyboard confirmation should use the keyboard-selected difficulty")
			confirm, decided = false, nil
			game.diffSelected[1] = false
			left = true; frame(); left = false
			assert(game.diffIndex[1] == 3, "left arrow should also move the selection")

			mouseActive = true
			frame()
			assert(game.diffIndex[1] == 5, "a used mouse should select what it hovers")
			inside = false
			pointAt(4)
			frame()
			assert(game.diffIndex[1] == 5, "a pointer outside the window selects nothing")
			inside = true
			frame()
			assert(game.diffIndex[1] == 4, "mouse re-entry should update hover selection")

			mouseActive = false
			left = true; frame(); left = false
			frame()
			assert(game.diffIndex[1] == 3, "arrow should move away from the hovered target")
			mouseActive, clicked = true, true
			assert(frame() == "play", "click should confirm the hovered difficulty")
			assert(decided == 1, "stationary click should select the hovered difficulty, not the keyboard selection")
			""");
	}
}
