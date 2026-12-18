---@diagnostic disable: undefined-global, undefined-field
-- locked dans and towers: what a node asks for and how to unlock it

local M = {}

-- coin conditions: bought, never granted on their own
local COIN_CONDS = { ch = true, cs = true, cm = true }

-- 0 displayed, 1 grayed, 2 blurred (3 never listed); nil when the node is not locked
function M.state(node)
    if node == nil or not node.IsSong or node.IsLocked ~= true then return nil end
    return node.HiddenIndex or 0
end

-- node: a locked song node; player: 0-based
-- lines: the condition text, one entry per line; met: unlockable now; coin: the price of a coin condition;
-- blocked: why a coin condition is not met
function M.of(node, player)
    local info = { lines = {}, met = false, coin = nil }
    local cond = node ~= nil and node.UnlockCondition or nil
    if cond == nil or not cond.HasCondition then return info end
    local text = node.UnlockText
    if type(text) ~= "string" or text == "" then text = cond:GetConditionMessage() end
    for line in tostring(text or ""):gsub("\r", ""):gmatch("[^\n]+") do
        info.lines[#info.lines + 1] = line
    end
    local price = cond:GetCoinPrice()
    if COIN_CONDS[cond:GetConditionType()] and price > 0 then info.coin = price end
    info.met = cond:IsUnlockable(player or 0)
    -- a coin condition not met: why (not enough coins)
    if info.coin ~= nil and not info.met then
        local why = cond:GetBlockedMessage(player or 0)
        if type(why) == "string" and why ~= "" then info.blocked = why end
    end
    return info
end

-- confirm_dialog: a met condition unlocks at once and shows its modal, a coin price opens the purchase panel
-- returns true when the dialog opened
function M.unlock(dialog, node, info, player)
    if dialog == nil or dialog.IsActive or node == nil then return false end
    if info.coin ~= nil then
        dialog:Activate(player or 0, node)
    else
        dialog:Activate(player or 0, node, "direct")
    end
    return true
end

return M
