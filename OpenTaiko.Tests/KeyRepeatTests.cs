using System;
using System.IO;
using NLua;
using Xunit;

namespace OpenTaiko.Tests;

public class KeyRepeatTests {
	[Fact]
	public void HeldDirectionRepeatsUntilReleasedOrDecided() {
		using var lua = new Lua();
		lua["path"] = Path.Combine(AppContext.BaseDirectory, "Global", "Modules", "Lib", "Input", "KeyRepeat.lua").Replace('\\', '/');
		lua.DoString("""
			fps = { deltaTime = 0.01 }
			local pressed, held, decide = nil, nil, false
			local nav = {
			    right = function() return pressed == 'right' end, rightPressing = function() return held == 'right' end,
			    left = function() return pressed == 'left' end, leftPressing = function() return held == 'left' end,
			    decide = function() return decide end, cancel = function() return false end,
			}
			local rep = dofile(path).new()
			local function frames(n)
			    local sum = 0
			    for _ = 1, n do sum = sum + rep:poll(nav, 'right', 'left'); pressed = nil end
			    return sum
			end
			held = 'right'
			assert(frames(100) == 0, 'held since before this menu: no step')
			pressed = 'right'
			assert(frames(20) == 1, 'one step on the press')
			assert(frames(100) > 8, 'repeats while held')
			held = nil
			assert(frames(100) == 0, 'stops on release')
			pressed, held = 'left', 'left'
			assert(frames(100) < -8, 'repeats the other way')
			decide = true
			assert(frames(1) == 0)
			decide = false
			assert(frames(100) == 0, 'deciding ends the repeat')
			pressed, held, fps.deltaTime = 'right', 'right', 5
			assert(frames(2) == 1, 'one slow frame does not repeat')
			""");
	}
}
