---@diagnostic disable: undefined-global, undefined-field, need-check-nil, unused-local
-- song_select_core recently played songs: per-save list and the virtual folder.
-- global LightningDB SongRecent: key "recent_<saveId>" -> pipe-separated "<UniqueId>:<ChartMd5>" list, newest first
-- the chart's MD5 tells charts apart that share a folder, and so its uniqueID.json

local M = {}
local G

local RECENT_DB  = "SongRecent"
local RECENT_MAX = 30
-- the "Recently played songs" box in Songs/ (box.def #GENRE) opens this folder
M.GENRE = "最近遊んだ曲"

local recentDB = nil
local folder   = nil   -- the open recent folder, left unsorted
local folderTitle = nil

function M.init(g)
    G = g
end

-- call from onStart
function M.loadDB()
    recentDB = DATABASE:OpenGlobalDatabase(RECENT_DB)
end

-- ==== Internal helpers ====

-- entries { uid, md5 } (md5 "" when unknown)
local function readList(saveId)
    if recentDB == nil then return {} end
    local raw = recentDB:Read("recent_" .. tostring(saveId)) or ""
    local list = {}
    for entry in raw:gmatch("[^|]+") do
        local uid, md5 = entry:match("^([^:]*):?(.*)$")
        list[#list + 1] = { uid = uid, md5 = md5 }
    end
    return list
end

local function key(e) return e.uid .. ":" .. e.md5 end

-- song nodes for the entries, in list order: one pass over the song list, then the chart
-- with the entry's MD5 among the songs sharing its UniqueId (the first one when none matches)
local function findSongs(list)
    local wanted = {}
    for _, e in ipairs(list) do wanted[e.uid] = true end
    local byUid = {}
    local found = G.songList:SearchSongsByPredicate(function(node)
        local uid = node.UniqueId
        return uid ~= nil and wanted[uid] == true
    end)
    for i = 0, found.Count - 1 do
        local node = found[i]
        local uid = node.UniqueId
        byUid[uid] = byUid[uid] or {}
        table.insert(byUid[uid], node)
    end
    local nodes = {}
    for _, e in ipairs(list) do
        local cands = byUid[e.uid]
        if cands ~= nil then
            local pick = cands[1]
            if #cands > 1 and e.md5 ~= "" then
                for _, n in ipairs(cands) do
                    if n.ChartMd5 == e.md5 then pick = n; break end
                end
            end
            nodes[#nodes + 1] = pick
        end
    end
    return nodes
end

local function tr(key, fallback)
    local ok, s = pcall(function() return THEME:GetSkinString(key) end)
    if ok and type(s) == "string" and s ~= "" and s:sub(1, 1) ~= "[" then return s end
    return fallback
end

-- ==== Public API ====

-- puts a song first in each playing player's list (once per save)
function M.addPlayed(songNode)
    if recentDB == nil or songNode == nil or songNode.UniqueId == nil then return end
    local entry = { uid = songNode.UniqueId, md5 = songNode.ChartMd5 or "" }
    local done = {}
    for player = 0, math.max(CONFIG.PlayerCount, 1) - 1 do
        local saveId = GetSaveFile(player).SaveId
        if not done[saveId] then
            done[saveId] = true
            local keys = { key(entry) }
            for _, other in ipairs(readList(saveId)) do
                local k = key(other)
                -- an entry of the same folder without MD5 (an older list) is replaced too
                local stale = other.uid == entry.uid and other.md5 == ""
                if k ~= keys[1] and not stale and #keys < RECENT_MAX then keys[#keys + 1] = k end
            end
            recentDB:Write("recent_" .. tostring(saveId), table.concat(keys, "|"))
        end
    end
end

-- true for the open recent folder: sorting keeps it newest first
function M.isRecentFolder(node)
    return folder ~= nil and node == folder
end

-- back out of virtual folders (favorites, search results, this one) to the real folder,
-- so a virtual folder opened next never nests; also G.leaveVirtualFolders for favorites
function M.leaveVirtualFolders()
    for _ = 1, 8 do
        local cur    = G.songList:GetSelectedSongNode()
        local parent = cur ~= nil and cur.Parent or nil
        if parent == nil or parent.IsVirtual ~= true or not G.songList:CloseFolder() then break end
    end
end

-- opens the folder; false when the list has no song to show
-- pos: cursor position to move to (after a removal), 0 = the first entry
local function open(player, title, pos)
    local nodes = findSongs(readList(GetSaveFile(player).SaveId))
    if #nodes == 0 then return false end

    -- never inside another virtual folder (this one again, favorites, search)
    M.leaveVirtualFolders()

    local ssn        = G.songList:GetSelectedSongNode()
    local baseFolder = (ssn ~= nil and not ssn.IsRoot) and ssn.Parent or G.songList:GetRoot()
    folderTitle = title or tr("SONGSELECT_RECENT_FOLDER", "Recently played")
    G.songList:OpenVirtualFolder(baseFolder, nodes, folderTitle)
    local first = G.songList:GetSelectedSongNode()
    folder = first ~= nil and first.Parent or nil
    if pos ~= nil and pos > 0 then G.songList:Move(pos) end
    G.navRefreshPage()
    return true
end

-- virtual folder with the player's recent songs, newest first (not updated live)
-- title: the box's own title when opened from it
function M.openRecentFolder(player, title)
    if G.songList == nil or recentDB == nil or not open(player, title) then
        G.sounds.Cancel:Play()
        return
    end
    G.sounds.Decide:Play()
end

-- the selected song when it is a song of the open recent folder, else nil
local function selectedInFolder()
    if G.songList == nil or recentDB == nil or folder == nil then return nil end
    local ssn = G.songList:GetSelectedSongNode()
    if ssn == nil or ssn.IsSong ~= true or ssn.Parent ~= folder then return nil end
    return ssn
end

-- in the open recent folder: takes the selected song off the player's list and reloads the folder
-- (closed when it was the last one); false outside that folder
function M.removeSelected(player)
    local ssn = selectedInFolder()
    if ssn == nil then return false end

    local saveId = GetSaveFile(player).SaveId
    local uid, md5 = ssn.UniqueId, ssn.ChartMd5 or ""
    local keys = {}
    for _, e in ipairs(readList(saveId)) do
        -- an entry without MD5 shows its folder's first chart: it goes with that chart
        if not (e.uid == uid and (e.md5 == md5 or e.md5 == "")) then keys[#keys + 1] = key(e) end
    end
    recentDB:Write("recent_" .. tostring(saveId), table.concat(keys, "|"))

    -- the cursor comes back to the same place, now on the next song
    local pos = 0
    local siblings = ssn.Siblings
    for i = 0, siblings.Count - 1 do
        if siblings[i] == ssn then pos = i; break end
    end
    local title = folderTitle
    G.songList:CloseFolder()
    folder = nil
    if not open(player, title, pos) then G.navRefreshPage() end
    return true
end

-- ==== Delete confirmation ====

local confirm = nil   -- while asking: { ui, player, choice, justOpened, song, P, theme, px, py }
local dimCv   = nil

local function drawDim(opacity)
    if dimCv == nil then
        dimCv = CANVAS:CreateCanvas(2, 2); dimCv:Clear(0, 0, 0, 255); dimCv:Upload()
    end
    dimCv:SetScale(960, 540); dimCv:SetOpacity(opacity)
    dimCv:Draw(0, 0)
    dimCv:SetScale(1, 1); dimCv:SetOpacity(1)
end

-- Delete in the recent folder: asks before taking the selected song off; false outside that folder
function M.askRemove(player)
    if confirm ~= nil then return false end
    local ssn = selectedInFolder()
    if ssn == nil then return false end

    local Config = require("Core.Config")
    local Layout = Config.load("Config/layout.json")
    local P, theme = Layout.recent_remove, Config.plain(Layout.shortcuts.theme)
    local ui = require("PopUI").new{
        theme = theme, bg = false, navPlayer = 1,
        sfx = { click = function() G.sounds.Decide:Play() end, hover = function() G.sounds.Skip:Play() end },
    }
    local px, py = math.floor((1920 - P.w) / 2), math.floor((1080 - P.h) / 2)
    local by = py + P.h - P.button_bottom
    local c = { ui = ui, player = player, justOpened = true, song = ssn.Title or "", P = P, theme = theme, px = px, py = py }
    ui:panel{ x = px, y = py, w = P.w, h = P.h,
              title = tr("SONGSELECT_RECENT_REMOVE_CONFIRM", "Take this song off your recently played songs?") }
    local remove = ui:button{ text = tr("SONGSELECT_RECENT_REMOVE", "Remove"), x = px + P.w / 2 + P.remove_dx, y = by,
                              w = P.button_w, h = P.button_h, accent = true, onClick = function() c.choice = "remove" end }
    ui:button{ text = tr("SONGSELECT_SEARCH_CANCEL", "Cancel"), x = px + P.w / 2 + P.cancel_dx, y = by,
               w = P.button_w, h = P.button_h, onClick = function() c.choice = "cancel" end }
    for i, w in ipairs(ui.focusables) do if w == remove then ui.focusIdx = i end end
    confirm = c
    return true
end

function M.isAsking() return confirm ~= nil end

local function closeConfirm()
    if confirm ~= nil then confirm.ui:disposeWidgets() end
    confirm = nil
end

-- takes the input while asking
function M.updateConfirm(ts)
    local c = confirm
    if c == nil then return end
    -- skip the opening frame: the key that opened it must not answer it
    if c.justOpened then c.justOpened = false; return end
    local r = c.ui:update(ts)
    if c.choice == "remove" then
        closeConfirm()
        M.removeSelected(c.player)
    elseif c.choice == "cancel" or r == "cancel" then
        G.sounds.Cancel:Play()
        closeConfirm()
    end
end

function M.drawConfirm()
    local c = confirm
    if c == nil then return end
    drawDim(c.P.dim_opacity)
    c.ui:draw()
    c.ui:drawTextEx(c.P.song_font, c.song, c.px + c.P.w / 2, c.py + c.P.song_y, c.theme.colors.text,
                    c.P.song_outline_color, 1, 1, c.P.w - c.P.song_margin, "top")
end

return M
