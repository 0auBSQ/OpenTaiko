---@diagnostic disable: undefined-global
-- Input.HeldKey: auto-repeat for held keyboard keys (the song speed shortcuts)

local HeldKey = {}
HeldKey.__index = HeldKey

local DELAY_S    = 0.25
local INTERVAL_S = 0.08
local MAX_DT_S   = 0.1   -- a slow frame (loading a preview) must not use up the whole delay

function HeldKey.new() return setmetatable({ wait = {} }, HeldKey) end

-- call once a frame for each key: true on the press, then, while the key stays down,
-- once after DELAY_S and every INTERVAL_S after that
function HeldKey:poll(key)
    if key == nil or key == "" then return false end
    if INPUT:KeyboardPressed(key) then
        self.wait[key] = DELAY_S
        return true
    end
    local wait = self.wait[key]
    if wait == nil then return false end
    if not INPUT:KeyboardPressing(key) then
        self.wait[key] = nil
        return false
    end
    wait = wait - math.min(fps.deltaTime, MAX_DT_S)
    if wait > 0 then
        self.wait[key] = wait
        return false
    end
    self.wait[key] = INTERVAL_S
    return true
end

return HeldKey
