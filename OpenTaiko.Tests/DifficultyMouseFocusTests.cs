using System;
using System.IO;
using NLua;
using Xunit;

namespace OpenTaiko.Tests;

public class DifficultyMouseFocusTests {
	[Fact]
	public void MouseAndKeyboardSelectionCoexist() {
		string module = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "OpenTaiko", "System", "Open-World Memories", "Modules", "Activities", "song_select_core", "diffselect.lua"));
		using var lua = new Lua();
		lua["modulePath"] = module;
		lua.DoString("""
			local dummy = {}
			setmetatable(dummy, { __index = function(_, key) if type(key) ~= "number" then return dummy end end })
			package.preload["Core.Config"] = function() return { load = function() return dummy end } end
			package.preload["Color"] = function() return {} end
			package.preload["Songs.Title"] = function() return {} end
			package.preload["replaylist"] = function()
			    return { init = function() end, handleUpdate = function() end }
			end
			COLOR = { CreateColorFromHex = function() return {} end }
			CONFIG = { PlayerCount = 1 }
			local mouseX, mouseY, inside, clicked, target = 100, 200, true, false, 3
			INPUT = {
			    GetMouseXY = function() return mouseX, mouseY end,
			    IsMouseInside = function() return inside end,
			    MousePressed = function() return clicked end,
			}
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
			local selection = dofile(modulePath)
			selection.init(game)
			local found = false
			for index = 1, 50 do
			    local name = debug.getupvalue(selection.handleUpdate, index)
			    if not name then break end
			    if name == "mouseTarget" then
			        debug.setupvalue(selection.handleUpdate, index, function() return inside and target or nil end)
			        found = true
			        break
			    end
			end
			assert(found, "mouse target function not found")
			selection.handleUpdate(0)
			right = true
			selection.handleUpdate(0)
			assert(game.diffIndex[1] == 4, "arrow should move the selection")
			right = false
			selection.handleUpdate(0)
			assert(game.diffIndex[1] == 4, "stationary hover must not undo arrow selection")
			confirm = true
			assert(selection.handleUpdate(0) == "play" and decided == 1, "keyboard confirmation should use the keyboard-selected difficulty")
			confirm, decided = false, nil
			game.diffSelected[1] = false
			left = true
			selection.handleUpdate(0)
			left = false
			assert(game.diffIndex[1] == 3, "left arrow should also move the selection")
			mouseX, target = 101, 5
			selection.handleUpdate(0)
			assert(game.diffIndex[1] == 5, "mouse movement should restore hover selection")
			inside = false
			selection.handleUpdate(0)
			inside, target = true, 4
			selection.handleUpdate(0)
			assert(game.diffIndex[1] == 4, "mouse re-entry should update hover selection")
			right = true
			selection.handleUpdate(0)
			right = false
			assert(game.diffIndex[1] == 5, "arrow should move away from hovered target")
			clicked = true
			assert(selection.handleUpdate(0) == "play", "click should confirm the hovered difficulty")
			assert(decided == 1, "stationary click should select the hovered difficulty, not the keyboard selection")
			""");
	}
}