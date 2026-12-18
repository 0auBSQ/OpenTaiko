---@diagnostic disable: undefined-global
-- Input.KeyRepeat: auto-repeat for a pair of held NavInput directions

local KeyRepeat = {}
KeyRepeat.__index = KeyRepeat

local DELAY_S    = 0.25
local INTERVAL_S = 0.08
local MAX_DT_S   = 0.1   -- a slow frame (loading a preview) must not use up the whole delay

function KeyRepeat.new() return setmetatable({ dir = 0, wait = 0 }, KeyRepeat) end

-- call once per frame: 1 to step to the next entry, -1 to the previous one, 0 to stay
-- nextKey, prevKey: NavInput bindings ("right", "upOrPadLeft", ...); useUniversal: as NavInput takes it
-- decide and cancel end the repeat, so that a repeated step never swallows them
function KeyRepeat:poll(navPn, nextKey, prevKey, useUniversal)
    local dir = navPn[nextKey](useUniversal) and 1 or navPn[prevKey](useUniversal) and -1 or 0
    if dir ~= 0 then
        self.dir, self.wait = dir, DELAY_S
        return dir
    end
    if self.dir == 0 then return 0 end

    local held = navPn[(self.dir == 1 and nextKey or prevKey) .. "Pressing"](useUniversal)
    if not held or navPn.decide(useUniversal) or navPn.cancel(useUniversal) then
        self.dir = 0
        return 0
    end
    self.wait = self.wait - math.min(fps.deltaTime, MAX_DT_S)
    if self.wait > 0 then return 0 end
    self.wait = INTERVAL_S
    return self.dir
end

return KeyRepeat
