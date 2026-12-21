---@diagnostic disable: undefined-global
-- KeyRepeat: auto-repeat for held keys, either a pair of NavInput directions (menus) or keyboard keys by name
-- (shortcuts such as the song speed keys)

local KeyRepeat = {}
KeyRepeat.__index = KeyRepeat

local DELAY_S    = 0.25
local INTERVAL_S = 0.08
local MAX_DT_S   = 0.1   -- a slow frame (loading a preview) must not use up the whole delay

function KeyRepeat.new() return setmetatable({ dir = 0, wait = 0, keys = {} }, KeyRepeat) end

-- counts down the wait of a held key: whether the next repeat is due, and the new wait
local function due(wait)
    wait = wait - math.min(fps.deltaTime, MAX_DT_S)
    if wait > 0 then return false, wait end
    return true, INTERVAL_S
end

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
    local fire
    fire, self.wait = due(self.wait)
    return fire and self.dir or 0
end

-- call once a frame for each keyboard key: true on the press, then, while the key stays down,
-- once after DELAY_S and every INTERVAL_S after that
function KeyRepeat:key(name)
    if name == nil or name == "" then return false end
    if INPUT:KeyboardPressed(name) then
        self.keys[name] = DELAY_S
        return true
    end
    local wait = self.keys[name]
    if wait == nil then return false end
    if not INPUT:KeyboardPressing(name) then
        self.keys[name] = nil
        return false
    end
    local fire
    fire, self.keys[name] = due(wait)
    return fire
end

return KeyRepeat
