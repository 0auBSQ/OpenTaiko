using System;
using System.IO;
using NLua;
using Xunit;

namespace OpenTaikoTests;

public class KeyRepeatTests {
	[Fact]
	public void HeldDirectionRepeatsUntilReleasedOrDecided() {
		using var lua = new Lua();
		lua["path"] = Path.Combine(AppContext.BaseDirectory, "System", "Open-World Memories", "Modules", "Lib", "KeyRepeat.lua").Replace('\\', '/');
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

	// the song speed keys (PgUp/PgDn by default) repeat while held
	[Fact]
	public void HeldKeyboardKeyRepeatsUntilReleased() {
		using var lua = new Lua();
		lua["path"] = Path.Combine(AppContext.BaseDirectory, "System", "Open-World Memories", "Modules", "Lib", "KeyRepeat.lua").Replace('\\', '/');
		lua.DoString("""
			fps = { deltaTime = 0.01 }
			local pressed, held = nil, nil
			INPUT = {
			    KeyboardPressed = function(_, k) return pressed == k end,
			    KeyboardPressing = function(_, k) return held == k end,
			}
			local keys = dofile(path).new()
			local function frames(key, n)
			    local count = 0
			    for _ = 1, n do if keys:key(key) then count = count + 1 end; pressed = nil end
			    return count
			end
			held = 'PageUp'
			assert(frames('PageUp', 100) == 0, 'held since before this screen: nothing')
			pressed = 'PageUp'
			assert(frames('PageUp', 1) == 1, 'one step on the press')
			assert(frames('PageUp', 20) == 0, 'then a short wait')
			assert(frames('PageUp', 100) >= 8, 'then it repeats while held')
			held = nil
			assert(frames('PageUp', 100) == 0, 'and stops on release')
			pressed, held = 'PageDown', 'PageDown'
			assert(frames('PageDown', 1) == 1)
			assert(frames('PageUp', 100) == 0, 'each key repeats on its own')
			pressed, held, fps.deltaTime = 'PageUp', 'PageUp', 5
			assert(frames('PageUp', 2) == 1, 'one slow frame does not repeat')
			assert(not keys:key(nil) and not keys:key(''), 'an unbound key never fires')
			""");
	}
}
