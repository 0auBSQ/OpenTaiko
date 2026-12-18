-- Songs.FolderFocus: a song list's focused child per folder, restored when the folder reopens
-- keyed by node (stable cached wrappers; boxes have no UniqueId); any node type, back box included
local M = {}
M.__index = M

function M.new() return setmetatable({ map = {} }, M) end

function M:clear() self.map = {} end

-- call whenever the selection changes
function M:remember(list)
    local sel = list ~= nil and list:GetSelectedSongNode() or nil
    if sel ~= nil and sel.Parent ~= nil then self.map[sel.Parent] = sel end
end

-- after OpenFolder: back to the child focused when it was left; true when moved
-- no match (first visit, removed, re-enumerated): stays on the first child
function M:restore(list, folder)
    local target = folder ~= nil and self.map[folder] or nil
    if target == nil then return false end
    local limit = (folder.ChildrenCount or 0) + 2   -- children + the Return/Random bars in the page
    for k = 1, limit do
        local n = list:GetSongNodeAtOffset(k)
        if n == nil then break end
        if n == target then list:Move(k); return true end
    end
    return false
end

return M
