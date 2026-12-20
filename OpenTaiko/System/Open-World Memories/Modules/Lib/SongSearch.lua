---@diagnostic disable: undefined-global, undefined-field, need-check-nil
-- song search shared by the sort/search dialog and song_select_core

local SongTitle = require("Songs.Title")

local M = {}

-- level sliders: from 0..LEVEL_MAX, to 0..LEVEL_MAX-1, then open end ("13~") at LEVEL_MAX
M.LEVEL_MAX = 13

-- value -1 = any; 34 = Oni + Edit; labels are locale keys
M.DIFF_OPTIONS = {
    { key = "SONGSELECT_SEARCH_ANY",   value = -1 },
    { key = "SONGSELECT_DIFF_EASY",    value = 0 },
    { key = "SONGSELECT_DIFF_NORMAL",  value = 1 },
    { key = "SONGSELECT_DIFF_HARD",    value = 2 },
    { key = "SONGSELECT_DIFF_ONI_EDIT", value = 34 },
}


local function acceptsDifficulty(diff, i)
    if diff == -1 then return true end
    if diff == 34 then return i == 3 or i == 4 end
    return i == diff
end

local function normalize(value)
    return (value or ""):lower():gsub("[%p%s]+", " "):gsub("^%s+", ""):gsub("%s+$", "")
end

local function matches(value, query)
    if query == "" then return true end
    local text = normalize(value)
    if text:find(query, 1, true) then return true end
    local compactQuery = query:gsub("%s+", "")
    if #compactQuery > 1 and text:gsub("%s+", ""):find(compactQuery, 1, true) then return true end
    for term in query:gmatch("%S+") do
        if #term == 1 then
            if not (" " .. text .. " "):find(" " .. term .. " ", 1, true) then return false end
        elseif not text:find(term, 1, true) then
            return false
        end
    end
    return true
end

-- params: diff, levelFrom, levelTo, levelToOpenEnd, title, subtitle, charter -> fn(node)
-- whole levels: a chart's "+" is ignored
function M.buildPredicate(params)
    local diff = params.diff or -1
    local titlePat    = normalize(params.title)
    local subtitlePat = normalize(params.subtitle)
    local charterPat  = normalize(params.charter)
    local effFrom = (params.levelFrom == nil or params.levelFrom == -1) and -math.huge or params.levelFrom
    local effTo   = (params.levelToOpenEnd or params.levelTo == nil or params.levelTo == -1) and math.huge or params.levelTo

    return function(node)
        if not node.IsSong or node.IsLocked then return false end
        -- vault songs: vault open and song unlocked
        if node.Genre == "Secret Vault" then
            local sf = GetSaveFile(0)
            if not sf:GetGlobalTrigger(".vault_opened") then return false end
            if not sf:GetGlobalTrigger(".vault_song_unlocked_" .. (node.UniqueId or "")) then return false end
        end
        if not matches(SongTitle.subtitleOf(node), subtitlePat) then return false end

        local charts = {}
        for i = 0, 4 do
            if acceptsDifficulty(diff, i) then
                local chart = node:GetChart(i)
                if chart ~= nil then charts[#charts + 1] = chart end
            end
        end
        if #charts == 0 then return false end

        local searchText = (SongTitle.of(node) or "") .. " " .. (SongTitle.subtitleOf(node) or "")
        for _, chart in ipairs(charts) do
            searchText = searchText .. " " .. (chart.NotesDesigner or "")
        end
        if not matches(searchText, titlePat) then return false end

        local levelOk = false
        for _, chart in ipairs(charts) do
            local lv = chart.Level or 0
            if lv >= effFrom and lv <= effTo then levelOk = true; break end
        end
        if not levelOk then return false end

        if charterPat ~= "" then
            local ok = false
            for _, chart in ipairs(charts) do
                if matches(chart.NotesDesigner, charterPat) then ok = true; break end
            end
            if not ok then return false end
        end
        return true
    end
end

-- matching songs under the folder, depth first
function M.collectSongs(folderNode, predicate, results)
    for i = 0, folderNode.ChildrenCount - 1 do
        local node = folderNode:Child(i)
        if node.IsSong then
            if predicate(node) then results[#results + 1] = node end
        elseif node.IsFolder then
            M.collectSongs(node, predicate, results)
        end
    end
end

function M.newIndex(folderNode)
    local index = { songs = {}, stack = {}, complete = folderNode == nil }
    if folderNode ~= nil then index.stack[1] = { node = folderNode, nextChild = 0 } end
    return index
end

function M.stepIndex(index, budget)
    while budget > 0 and #index.stack > 0 do
        local frame = index.stack[#index.stack]
        if frame.nextChild >= frame.node.ChildrenCount then
            table.remove(index.stack)
        else
            local node = frame.node:Child(frame.nextChild)
            frame.nextChild = frame.nextChild + 1
            budget = budget - 1
            if node.IsSong then
                index.songs[#index.songs + 1] = node
            elseif node.IsFolder then
                index.stack[#index.stack + 1] = { node = node, nextChild = 0 }
            end
        end
    end
    index.complete = #index.stack == 0
end

function M.newLiveSearch(params, previewLimit)
    return { predicate = M.buildPredicate(params), position = 1, count = 0, preview = {}, limit = previewLimit or 0 }
end

function M.stepLiveSearch(index, live, budget)
    if not index.complete then M.stepIndex(index, budget) end
    local last = math.min(#index.songs, live.position + budget - 1)
    for position = live.position, last do
        local node = index.songs[position]
        if live.predicate(node) then
            live.count = live.count + 1
            if #live.preview < live.limit then live.preview[#live.preview + 1] = node end
        end
    end
    live.position = last + 1
    return index.complete and live.position > #index.songs
end

function M.count(folderNode, params)
    if folderNode == nil then return 0 end
    local results = {}
    M.collectSongs(folderNode, M.buildPredicate(params), results)
    return #results
end

-- params pass through the save file (ss_* counters + shared strings); the dialog raises ss_search_ready
-- song_select_core reads them and clears the flag
function M.write(sav, params)
    SHARED:SetSharedString("ss_title",    params.title    or "")
    SHARED:SetSharedString("ss_subtitle", params.subtitle or "")
    SHARED:SetSharedString("ss_charter",  params.charter  or "")
    sav:SetGlobalCounter("ss_diff",         params.diff or -1)
    sav:SetGlobalCounter("ss_levelFrom",    params.levelFrom or -1)
    sav:SetGlobalCounter("ss_levelTo",      params.levelTo or -1)
    sav:SetGlobalCounter("ss_levelToOE",    params.levelToOpenEnd and 1 or 0)
    sav:SetGlobalCounter("ss_search_ready", 1)
end

function M.read(sav)
    return {
        diff           = math.floor(sav:GetGlobalCounter("ss_diff")      + 0.5),
        levelFrom      = math.floor(sav:GetGlobalCounter("ss_levelFrom") + 0.5),
        levelTo        = math.floor(sav:GetGlobalCounter("ss_levelTo")   + 0.5),
        levelToOpenEnd = sav:GetGlobalCounter("ss_levelToOE") > 0.5,
        title          = SHARED:GetSharedString("ss_title"),
        subtitle       = SHARED:GetSharedString("ss_subtitle"),
        charter        = SHARED:GetSharedString("ss_charter"),
    }
end

return M
