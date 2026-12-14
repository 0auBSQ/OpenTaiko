using System;
using System.IO;
using NLua;
using Xunit;

namespace OpenTaiko.Tests;

// the song speed keys (PgUp/PgDn by default) repeat while held
public class HeldKeyTests {
	[Fact]
	public void HeldKeyRepeatsUntilReleased() {
		using var lua = new Lua();
		lua["path"] = Path.Combine(AppContext.BaseDirectory, "Global", "Modules", "Lib", "Input", "HeldKey.lua").Replace('\\', '/');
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
			    for _ = 1, n do if keys:poll(key) then count = count + 1 end; pressed = nil end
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
			assert(not keys:poll(nil) and not keys:poll(''), 'an unbound key never fires')
			""");
	}
}
