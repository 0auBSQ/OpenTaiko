---@diagnostic disable: undefined-global, lowercase-global, need-check-nil, undefined-field
-- Settings menu in PopUI: tab row over a settings pane and a preview pane.
-- The search box on top of the settings pane lists the matching settings of every tab in their place.
-- C# CStageConfig builds the model (CLuaConfigModel), owns the config and saving; activate(model) renders it.

local PopUI = require("PopUI")
local NavInput = require("NavInput")
local Shape = require("PopUI.shape")

-- positions, sizes and colours: Config/layout.json; timings: Config/animation.json
local Config = require("Core.Config")
local Layout = Config.load("Config/layout.json")
local Animation = Config.load("Config/animation.json")

local SW, SH = 1920, 1080

-- ==== Layout ====
local PANE = Layout.pane
local CONTROLS = Layout.controls
local SCROLLBAR = Layout.scrollbar
local PREVIEW = Layout.preview
local BACKGROUND = Layout.background
local CARD = Layout.card
local CARD_W = PANE.w - PANE.gutter   -- the scrollbar runs in the gutter right of the cards
local TAB_Y, TAB_H = Layout.tabs.y, Layout.tabs.h
local VX, VW       = PANE.x, PANE.w     -- left pane viewport
local VY, VH                            -- set by setListTop: the search box takes its room from the list
local PX, PY, PW   = PREVIEW.x, PANE.y, PREVIEW.w   -- right preview pane
local PH           = SH - PANE.y - PANE.bottom_margin
local NAME_X       = VX + PANE.name_x   -- setting-name column x
local HEADER_X     = VX + PANE.header_x -- section header x
local CTRL_RIGHT   = VX + VW - PANE.control_right_inset   -- every control right-aligns to this edge
local ROW_H, HEADER_H = PANE.row_h, PANE.header_h
local W_SLIDER, VALUE_W, W_CHOOSER = CONTROLS.slider_w, CONTROLS.value_w, CONTROLS.chooser_w   -- value_w: slider number room, clear of the scrollbar
local SB_X, SB_W = VX + VW - SCROLLBAR.x_inset, SCROLLBAR.w   -- scrollbar gutter
local NAME_MAXW    = PANE.name_max_w
local descFont     = PREVIEW.desc_font_size   -- preview description font size
local nameFont     = PREVIEW.name_font_size   -- preview heading font size
local TRANSP       = PREVIEW.prompt_back_color   -- transparent text backcolor
local DESC_COLOR   = PREVIEW.desc_color
local BUTTON_H     = CONTROLS.button_h
local BG_TOP, BG_BOTTOM = BACKGROUND.top_color, BACKGROUND.bottom_color

local function setListTop(y) VY, VH = y, SH - y - PANE.bottom_margin end
local LIST_TOP = PANE.y + Layout.search.h + Layout.search.gap
setListTop(LIST_TOP)

-- ==== Theme ====
local THEME = Config.plain(Layout.theme)
local CARD_SHAPE = Config.plain(CARD)   -- part of a bake key

-- ==== Module state ====
ui   = nil   -- PopUI manager
mode = nil   -- "main" (a category / keys-index page) | "bind" (a key-binding capture page)

local M               -- the model
local tabs            -- tab list (exit tab last)
-- tabs.n             -- #tabs
-- tabs.idxKeysTab    -- index of the keys tab (exit is the last tab)
-- tabs.idxActive
local pages
-- pages.cats         -- pages.cats[catId]  = page
-- pages.keysTab      -- the keys tab page (lists the key-config rows)
-- pages.binds        -- pages.binds[group] = the key-binding page for a group
-- pages.search       -- the search results
-- pages.current      -- shown page
local rows             -- rows[option] = its entry, shared by its tab and the search results so both show its value
local headers          -- headers[text] = label, shared the same way
local searchBox
local search = { query = "", dirty = false }   -- query ~= "": the results show instead of a tab
local keysBack, keysTitle
local bgCanvas
local scrollTarget, scrollCur = 0, 0
local lastTs = 0
local lastFocusIdx = -1   -- scroll snaps to the focused row when the keys move the focus only (free wheel)
local mouseLed = false    -- the mouse was the last device used
local wasCapturing = false
local captureBtn = nil
local lastThumbIdx, lastThumbOpt = nil, nil
local thumbWantIdx, thumbWantOpt, thumbWantSince = nil, nil, 0   -- debounce: load the skin thumbnail after the selection settles
local exitRequested = false   -- set by the exit tab; update() returns "exit" next
local EXIT_TRANSITION = "settings_iris_back"   -- the way back to the title (a Modules/Transitions module)
local sbDrag = false          -- dragging the scrollbar thumb

local floor, min, max = math.floor, math.min, math.max
local function lerp(a, b, t) return a + (b - a) * t end
local function clamp(v, lo, hi) if v < lo then return lo elseif v > hi then return hi else return v end end

-- ==== Skin locale ====
-- option texts come localized from C#; the menu chrome goes through the skin locale
-- global THEME: the engine's LuaThemeFunc (GetSkinString); the local THEME colour table shadows it here
-- tr(key, fallback): skin string, or fallback on the "[LOCALE NOT FOUND: key]" sentinel
local function tr(key, fallback)
    local SL = _G.THEME
    if SL then
        local ok, s = pcall(SL.GetSkinString, SL, key)
        if ok and type(s) == "string" and s ~= "" and s:sub(1, 1) ~= "[" then return s end
    end
    return fallback
end

-- ==== Helpers ====
local function copyChoices(opt)
    local t = {}
    for i = 0, opt.ChoiceCount - 1 do t[#t + 1] = opt.Choices[i] end
    return t
end

local function groupTitle(group)
    if group == "system" then return tr("SETTINGS_UI_KEYS_GROUP_SYSTEM", "System Input Settings")
    elseif group == "drums" then return tr("SETTINGS_UI_KEYS_GROUP_GAME", "Gameplay Input Settings")
    elseif group == "training" then return tr("SETTINGS_UI_KEYS_GROUP_TRAINING", "Training Mode Input Settings") end
    return tr("SETTINGS_UI_KEYS_GROUP_DEFAULT", "Input Settings")
end

local function activeTab() return tabs[tabs.idxActive] end

local function setFocusTo(w)
    if not w then return end
    for i, fw in ipairs(ui.focusables) do if fw == w then ui.focusIdx = i; return end end
end

local function requestExit() exitRequested = true end

function focusedOpt()
    local fw = ui.focusables[ui.focusIdx]
    if fw and fw._opt then return fw._opt end
    return nil
end

-- ==== Control factory ====
-- returns (widget, customDisplay); customDisplay = true: :Display() differs from the raw int,
-- slider value hidden and :Display() drawn here
local function makeControl(opt)
    local kind = opt.Kind
    if kind == "Toggle" then
        local w = ui:toggle{ value = opt.On, text = "", gap = CONTROLS.toggle_gap, w = CONTROLS.toggle_w,
            onChange = function(v) opt:SetOn(v) end }
        return w, false
    elseif kind == "Int" and opt.TextInput then
        -- number-only text box
        local maxLen = #tostring(opt.Max)
        local w = ui:textbox{ w = CONTROLS.text_input_w, h = BUTTON_H, value = tostring(opt.Value), maxLen = maxLen,
            onChange = function(t, box)
                local digits = t:gsub("%D", "")            -- strip non-digits
                if digits ~= t and box._ti then box._ti.Text = digits end
                if digits ~= "" then opt:SetValue(tonumber(digits)) end   -- SetValue clamps to [Min,Max]
            end,
            onSubmit = function(_, box) box.value = tostring(opt.Value) end }   -- snap display to the clamped value
        w._isTextInput = true
        return w, false
    elseif kind == "Int" then
        local custom = (opt:Display() ~= tostring(opt.Value))
        local valueW = VALUE_W - 25   -- glyph box padding: the number ends on the controls' right edge
        local w = ui:slider{ w = W_SLIDER + valueW, valueW = valueW, valueRight = true, h = CONTROLS.slider_h, min = opt.Min, max = opt.Max, step = opt.Step,
            value = opt.Value, showValue = not custom or function () return opt:Display() end,
            onChange = function(v) opt:SetValue(floor(v + 0.5)) end }
        return w, custom
    elseif kind == "Choice" then
        local w = ui:chooser{ w = W_CHOOSER, h = BUTTON_H, options = copyChoices(opt), index = opt.Index + 1,
            wrap = true, onChange = function(i) opt:SetIndex(i - 1) end }
        return w, false
    elseif kind == "Action" then
        local w = ui:button{ text = tr("SETTINGS_UI_RUN", "Run"), h = BUTTON_H, onClick = function() opt:Activate() end }
        return w, false
    elseif kind == "KeyConfig" then
        local w = ui:button{ text = tr("SETTINGS_UI_CONFIGURE", "Configure"), h = BUTTON_H,
            onClick = function() enterKeys(opt.KeyGroup ~= "" and opt.KeyGroup or "system") end }
        return w, false
    elseif kind == "Key" then
        -- a theme "key" setting: the button shows the key; decide/click captures one (Esc keeps the old one)
        local w = ui:button{ text = opt:Display(), h = BUTTON_H, w = CONTROLS.key_button_w,
            onClick = function(self)
                captureBtn = self
                M.Keys:StartKeyNameCapture(function(name)
                    if name ~= nil and name ~= "" then opt:SetKey(name) end
                    self:setText(opt:Display())
                end)
            end }
        w._keyOpt = opt
        return w, false
    end
    return ui:button{ text = "?", h = BUTTON_H }, false
end

-- rows scrolled past the pane edges are covered by the masks: the mouse must not reach them there
local function clipToPane(ctrl)
    local hitTest = ctrl.hitTest
    ctrl.hitTest = function(self, px, py) return py >= VY and py < VY + VH and hitTest(self, px, py) end
end

-- right-align the control and tag it for focus/preview/scroll
local function placeControl(ctrl, kind, entry, opt)
    local x
    if kind == "Int" and not opt.TextInput then x = CTRL_RIGHT - VALUE_W - W_SLIDER
    else x = CTRL_RIGHT - ctrl.w end
    ctrl.x = floor(x)
    ctrl._entry = entry
    ctrl._opt = opt
    clipToPane(ctrl)
    -- up from the first row: search box (main mode); bind mode falls through to focusPrev (back button)
    ctrl.onNavUpOrPadLeft = function(self)
        if mode == "main" and pages.current and self == pages.current.firstCtrl then setFocusTo(searchBox); return true end
        return false
    end
    -- down from the last row wraps to the tab strip
    ctrl.onNavDownOrPadRight = function(self)
        if mode == "main" and pages.current and self == pages.current.lastCtrl then setFocusTo(activeTab()); return true end
        return false
    end
end

-- ==== Page building ====
local function layoutPage(page)
    local y = 0
    local card, header
    page.cards = {}
    for _, e in ipairs(page.entries) do
        if e.kind == "header" then
            if card then y = y + PANE.section_gap end
            card, header = nil, e
            e.h = HEADER_H; e.baseY = y; y = y + HEADER_H
        else
            if not card then card = { y = y, rows = 0 }; page.cards[#page.cards + 1] = card end
            e.topY = card.rows == 0 and header and header.baseY or y   -- the first row brings its header into view
            card.rows = card.rows + 1
            e.h = ROW_H; e.baseY = y; y = y + ROW_H
        end
    end
    page.contentH = y + PANE.bottom_padding   -- last row clears the pane edge
end

local function addHeader(page, text)
    page.headerUses = page.headerUses or {}
    local use = (page.headerUses[text] or 0) + 1
    page.headerUses[text] = use
    local key = use .. text
    local lbl = headers[key]
    if not lbl then
        lbl = ui:label{ text = text, x = HEADER_X, size = PANE.header_font_size, color = THEME.colors.accent2, maxWidth = VW }
        lbl:setVisible(false)
        headers[key] = lbl
    end
    page.widgets[#page.widgets + 1] = lbl
    page.entries[#page.entries + 1] = { kind = "header", label = lbl }
end

local function makeRow(opt)
    local nameLbl = ui:label{ text = opt.Name, x = NAME_X, size = "label", color = THEME.colors.text, maxWidth = NAME_MAXW }
    nameLbl:setVisible(false)
    local ctrl, custom = makeControl(opt)
    ctrl:setVisible(false)
    local entry = { kind = "option", nameLabel = nameLbl, ctrl = ctrl, opt = opt, customDisplay = custom }
    placeControl(ctrl, opt.Kind, entry, opt)
    return entry
end

local function addOptionRow(page, opt)
    if not rows[opt] then rows[opt] = makeRow(opt) end
    local entry = rows[opt]
    page.widgets[#page.widgets + 1] = entry.nameLabel
    page.widgets[#page.widgets + 1] = entry.ctrl
    page.entries[#page.entries + 1] = entry
    if not page.firstCtrl then page.firstCtrl = entry.ctrl end
    page.lastCtrl = entry.ctrl
end

local function newPage(keys)
    return { keys = keys, entries = {}, widgets = {}, firstCtrl = nil, contentH = 0 }
end

local function buildCatPage(catId)
    local page = newPage{ "cats", catId }
    local lastSection = nil
    for i = 0, M.Options.Count - 1 do
        local opt = M.Options[i]
        if opt.Category == catId and opt.Kind ~= "KeyConfig" then
            if opt.Section ~= "" and opt.Section ~= lastSection then
                addHeader(page, opt.Section); lastSection = opt.Section
            end
            addOptionRow(page, opt)
        end
    end
    return page
end

local function buildKeysTabPage()
    local page = newPage{ "idxKeysTab" }
    addHeader(page, tr("SETTINGS_UI_KEYS_INDEX_HEADER", "Input Settings"))
    for i = 0, M.Options.Count - 1 do
        local opt = M.Options[i]
        if opt.Kind == "KeyConfig" then addOptionRow(page, opt) end
    end
    -- then the skin's own controls (skin settings with "tab": "input"), under their sections
    local lastSection = nil
    for i = 0, M.Options.Count - 1 do
        local opt = M.Options[i]
        if opt.Category == "Input" then
            if opt.Section ~= lastSection then addHeader(page, opt.Section); lastSection = opt.Section end
            addOptionRow(page, opt)
        end
    end
    return page
end

-- where a setting is found without the search: "Audio › Volume"
local function placeOf(opt)
    if opt.Kind == "KeyConfig" then return tr("SETTINGS_UI_KEYS", "Input") end
    local label = ""
    for i = 0, M.Categories.Count - 1 do if M.Categories[i] == opt.Category then label = M.CategoryLabels[i] end end
    if opt.Section == "" or opt.Section == label then return label end
    return label .. " › " .. opt.Section
end

local function buildSearchPage(query)
    local page = newPage{ "search" }
    local found = M:Search(query, false)
    local place = nil
    for i = 0, found.Count - 1 do
        local at = placeOf(found[i])
        if at ~= place then addHeader(page, at); place = at end
        addOptionRow(page, found[i])
    end
    found = M:Search(query, true)
    if found.Count > 0 then addHeader(page, tr("SETTINGS_UI_SEARCH_DESCRIPTIONS", "Mentioned in the description")) end
    for i = 0, found.Count - 1 do addOptionRow(page, found[i]) end
    if #page.entries == 0 then addHeader(page, tr("SETTINGS_UI_SEARCH_NONE", "No settings found")) end
    return page
end

-- a key-binding row: name + a button showing the current binding; decide/click starts capture
local function addBindRow(page, act)
    local nameLbl = ui:label{ text = act.Name, x = NAME_X, size = "label", color = THEME.colors.text, maxWidth = NAME_MAXW }
    nameLbl:setVisible(false)
    -- an action can hold several bindings: the button shows them all; decide adds one into the next free slot,
    -- delete (handled in update) removes the most recent
    local btn = ui:button{ text = M.Keys:GetAllBindings(act), h = BUTTON_H, w = CONTROLS.bind_button_w,
        onClick = function(self)
            captureBtn = self
            local slot = M.Keys:FirstFreeSlot(act); if slot < 0 then slot = 0 end   -- full -> overwrite slot 0
            -- refresh via the capture callback and via the IsCapturing transition
            M.Keys:StartCapture(act, slot, function(ok) if ok then self:setText(M.Keys:GetAllBindings(act)) end end)
        end }
    btn:setVisible(false)
    local entry = { kind = "option", nameLabel = nameLbl, ctrl = btn, opt = { Name = act.Name, Desc = act.Desc }, customDisplay = false }
    btn.x = floor(CTRL_RIGHT - btn.w)
    btn._entry = entry
    btn._opt = entry.opt
    btn._act = act
    clipToPane(btn)
    btn.onNavUpOrPadLeft = function(self)
        if mode == "main" and pages.current and self == pages.current.firstCtrl then setFocusTo(activeTab()); return true end
        return false
    end
    page.widgets[#page.widgets + 1] = nameLbl
    page.widgets[#page.widgets + 1] = btn
    page.entries[#page.entries + 1] = entry
    if not page.firstCtrl then page.firstCtrl = btn end
    page.lastCtrl = btn
end

local function buildBindPage(group)
    local page = newPage{ "binds", group }
    local actions = M.Keys:ListActions(group)
    local lastGroup = nil
    for i = 0, actions.Count - 1 do
        local act = actions[i]
        if act.Group ~= "" and act.Group ~= lastGroup then addHeader(page, act.Group); lastGroup = act.Group end
        addBindRow(page, act)
    end
    return page
end

-- ==== Page show / tab switching ====
local function showPage(page)
    layoutPage(page)   -- every time: the search results share rows with the tabs
    -- the keys walk the widgets in this order: tabs, search box, then the rows as the page lists them
    local onPage, order = {}, {}
    for _, w in ipairs(page.widgets) do onPage[w] = true end
    for _, w in ipairs(ui.widgets) do
        if not onPage[w] then
            if w._pageWidget then w.visible = false end
            order[#order + 1] = w
        end
    end
    for _, w in ipairs(page.widgets) do
        w._pageWidget, w.visible = true, true
        order[#order + 1] = w
    end
    ui.widgets = order
    pages.current = page
    scrollTarget, scrollCur = 0, 0
    lastFocusIdx = -1   -- force one ensureFocusedVisible after the page changes
    ui:_rebuildFocus()
    ui:clearPrevFocus()
end

local function setTabsVisible(b) for _, t in ipairs(tabs) do t:setVisible(b) end end

local function restyleTabs()
    for i, t in ipairs(tabs) do
        local want = (i == tabs.idxActive) and search.query == ""
        if t.accent ~= want then t.accent = want; t:restyle() end
    end
end

local function enterMainMode()
    mode = "main"
    setListTop(LIST_TOP)
    keysBack:setVisible(false); keysTitle:setVisible(false)
    setTabsVisible(true)
    searchBox:setVisible(true)
end

function switchTab(i)
    if tabs[i] and tabs[i]._exit then requestExit(); return end   -- never switch to the exit tab; it just leaves
    tabs.idxActive = i
    search.query, search.dirty, searchBox.value = "", false, ""
    enterMainMode()
    -- build the page lazily on first view (see the note in activate)
    if tabs[i]._catId then
        local catId = tabs[i]._catId
        if not pages.cats[catId] then pages.cats[catId] = buildCatPage(catId) end
        showPage(pages.cats[catId])
    else
        if not pages.keysTab then pages.keysTab = buildKeysTabPage() end
        showPage(pages.keysTab)
    end
    restyleTabs()
    setFocusTo(tabs[i])
end

-- shows the results for the query; an empty one goes back to the tab
local function applySearch(query)
    local focus = ui:focused()
    if query:match("^%s*$") then
        switchTab(tabs.idxActive)
        searchBox.value = query
    else
        search.query, search.dirty = query, false
        enterMainMode()
        pages.search = buildSearchPage(query)
        showPage(pages.search)
        restyleTabs()
    end
    setFocusTo(focus)
end

local function closeSearch()
    switchTab(tabs.idxActive)
    SHARED:GetSharedSound("Cancel"):Play()
end

local function typeInSearch()
    setFocusTo(searchBox)
    searchBox:onActivate()
end

function enterKeys(group)
    if not pages.binds[group] then pages.binds[group] = buildBindPage(group) end
    mode = "bind"
    setListTop(PANE.y)
    pages.bindsFrom = ui:focused()
    setTabsVisible(false)
    searchBox:setVisible(false)
    keysBack:setVisible(true)
    keysTitle:setVisible(true); keysTitle:setText(groupTitle(group))
    showPage(pages.binds[group])
    setFocusTo(pages.current.firstCtrl or keysBack)
end

local function backToKeysTab()
    if search.query ~= "" then
        applySearch(search.query)   -- back to the results it was opened from
        setFocusTo(pages.bindsFrom)
    else
        switchTab(tabs.idxKeysTab)   -- back to the keys tab, not the exit tab
    end
    SHARED:GetSharedSound("Cancel"):Play()
end

function enterMain() if mode == "bind" then backToKeysTab() end end

-- ==== Scrolling and row placement ====
local function ensureFocusedVisible()
    if not pages.current then return end
    local fw = ui.focusables[ui.focusIdx]
    if not (fw and fw._entry) then return end
    local e = fw._entry
    if (e.topY or e.baseY) < scrollTarget then scrollTarget = e.topY or e.baseY end
    local bottom = e.baseY + e.h + PANE.bottom_padding
    if bottom > scrollTarget + VH then scrollTarget = bottom - VH end
end

local function reposition(dt)
    if not pages.current then return end
    local maxS = max(0, pages.current.contentH - VH)
    scrollTarget = clamp(scrollTarget, 0, maxS)
    scrollCur = scrollCur + (scrollTarget - scrollCur) * min(1, dt * Animation.scroll_follow_per_s)
    for _, e in ipairs(pages.current.entries) do
        local sy = VY + e.baseY - scrollCur
        -- rows scroll past the pane edges (masked in draw); cull only when fully off
        local onscreen = (sy + e.h >= 0) and (sy <= VY + VH)
        if e.kind == "header" then
            e.label.y = onscreen and floor(sy + (HEADER_H - e.label.h) * 0.5) + ui:textNudge(PANE.header_font_size) or -10000
        else
            local rowCenter = sy + ROW_H * 0.5
            if onscreen then
                e.nameLabel.y = floor(rowCenter - e.nameLabel.h * 0.5) + ui:textNudge(ui.theme.font.label)
                e.ctrl.y = floor(rowCenter - e.ctrl.h * 0.5)
            else
                e.nameLabel.y = -10000; e.ctrl.y = -10000
            end
        end
    end
end

-- scrollbar geometry: returns maxScroll, thumbY, thumbH (or nil when the content fits)
local function scrollMetrics()
    if not pages.current or not pages.current.contentH or pages.current.contentH <= VH then return nil end
    local maxS = max(0, pages.current.contentH - VH)
    local thumbH = max(SCROLLBAR.min_thumb_h, VH * VH / pages.current.contentH)
    local t = (maxS > 0) and clamp(scrollCur / maxS, 0, 1) or 0
    local thumbY = VY + (VH - thumbH) * t
    return maxS, thumbY, thumbH
end

-- scrollbar drag/click; before ui:update (a drag sets ui._suppressMouse for the rows)
local function handleScrollbar()
    local maxS, _, thumbH = scrollMetrics()
    if not maxS then sbDrag = false; return end
    local mx, my = INPUT:GetMouseXY()
    local grab = SCROLLBAR.grab_margin
    local overTrack = mx >= SB_X - grab and mx <= SB_X + SB_W + grab and my >= VY and my <= VY + VH
    if INPUT:MousePressed("Left") and overTrack then sbDrag = true end
    if not INPUT:MousePressing("Left") then sbDrag = false end
    if sbDrag then
        ui._suppressMouse = true   -- the drag owns the mouse this frame; no hover/press on the rows
        local t = clamp((my - VY - thumbH * 0.5) / max(1, VH - thumbH), 0, 1)
        scrollTarget = t * maxS
    end
end

-- the settings row under the mouse, name included
local function rowUnderMouse()
    if not pages.current or not ui:mouseActive() or not INPUT:IsMouseInside() or sbDrag then return nil end
    local mx, my = INPUT:GetMouseXY()
    if mx < VX or mx >= SB_X - SCROLLBAR.grab_margin or my < VY or my >= VY + VH then return nil end
    local y = my - VY + scrollCur
    for _, e in ipairs(pages.current.entries) do
        if e.ctrl and y >= e.baseY and y < e.baseY + e.h then return e end
    end
    return nil
end

-- the info pane describes the setting last pointed at or focused, whichever came later; the focus stays put
local pointed = { opt = nil, page = nil, focus = nil }
local function trackPointed()
    local focus = ui.focusables[ui.focusIdx]
    if pointed.page ~= pages.current or pointed.focus ~= focus or not ui:mouseActive() then pointed.opt = nil end
    pointed.page, pointed.focus = pages.current, focus
    local e = rowUnderMouse()
    if e and e.opt then pointed.opt = e.opt end
end

-- the whole row takes the click, not just its control: clicking a name focuses it without changing its value
local function clickRow()
    if not INPUT:MousePressed("Left") or ui._hoverW or ui._pressW then return end
    local e = rowUnderMouse()
    if e then setFocusTo(e.ctrl) end
end

-- focus a tab: category/keys tabs switch page; the exit tab only highlights (decide/click exits)
local function focusTab(i)
    if tabs[i]._exit then
        setFocusTo(tabs[i])
    else
        switchTab(i)
        SHARED:GetSharedSound("Skip"):Play()
    end
end

-- left/right (or LBlue/RBlue) move between tabs while one is focused, wrapping
-- from the focused tab, which the mouse may have hovered without opening it
local function setupHandleTabKeys(tab)
    function tab:onNavRight() focusTab(self._tab % tabs.n + 1); return true end
    function tab:onNavLeft() focusTab((self._tab - 2) % tabs.n + 1); return true end
end

-- ==== Gradient background ====
local function bakeGradient()
    if bgCanvas then return end   -- static bake; survives language reloads (freed in deactivate)
    local H = 256
    bgCanvas = CANVAS:CreateCanvas(2, H)
    for iy = 0, H - 1 do
        local t = iy / (H - 1)
        bgCanvas:FillRect(0, iy, 2, 1, floor(lerp(BG_TOP[1], BG_BOTTOM[1], t)), floor(lerp(BG_TOP[2], BG_BOTTOM[2], t)), floor(lerp(BG_TOP[3], BG_BOTTOM[3], t)), 255)
    end
    bgCanvas:Upload()
end

local function drawGradient()
    if not bgCanvas then return end
    bgCanvas:SetScale(SW / 2, SH / bgCanvas.Height)
    bgCanvas:Draw(0, 0)
end

-- ==== Section cards ====
local cardPieces = {}   -- baked shapes of this screen: name -> { canvas, key }

local function releaseCards()
    for _, p in pairs(cardPieces) do ui.releaseBaked(p.key) end
    cardPieces = {}
end

-- a rounded box of any height: its baked top and bottom with plain rows between
local function drawBox(name, x, y, w, h, color, border)
    local r, b = CARD.radius, border and CARD.border_w or 0
    local p = cardPieces[name]
    if not p then
        p = { key = ui.keyOf("config.box", name, w, CARD_SHAPE) }
        p.canvas = ui:bakedCanvas(p.key, w, 2 * r, function(cv)
            Shape.panel(cv, 0, 0, w, 2 * r, { radius = r, outline = border and { col = border, width = b } or nil, top = color })
        end)
        cardPieces[name] = p
    end
    local cv = p.canvas
    cv:DrawRect(x, y, 0, 0, w, r)
    if h > 2 * r then
        if border then ui:rect(x, y + r, w, h - 2 * r, border[1], border[2], border[3], border[4]) end
        ui:rect(x + b, y + r, w - 2 * b, h - 2 * r, color[1], color[2], color[3], color[4])
    end
    cv:DrawRect(x, y + h - r, 0, r, w, r)
end

-- the cards under the rows, the lines between rows, and the mark on the focused row
local function drawCards()
    local page = pages.current
    if not page then return end
    for _, card in ipairs(page.cards) do
        local y, h = floor(VY + card.y - scrollCur), card.rows * ROW_H
        if y < VY + VH and y + h > VY then
            drawBox("card", VX, y, CARD_W, h, CARD.color, CARD.border_color)
            local c = CARD.line_color
            for i = 1, card.rows - 1 do
                ui:rect(VX + CARD.line_inset, y + i * ROW_H - 1, CARD_W - 2 * CARD.line_inset, 2, c[1], c[2], c[3], c[4])
            end
        end
    end
    local fw = ui:focused()
    local e = fw and fw._entry
    if e and e.baseY then
        local y, inset = floor(VY + e.baseY - scrollCur), CARD.row_inset
        drawBox("focus", VX + inset, y + inset, CARD_W - 2 * inset, ROW_H - 2 * inset, CARD.focus_color)
        local c = CARD.bar_color
        ui:rect(VX + CARD.bar_inset, y + CARD.bar_inset + 4, CARD.bar_w, ROW_H - 2 * CARD.bar_inset - 8, c[1], c[2], c[3], c[4])
    end
end

-- where a setting is found: "Audio › Volume"
local function placeOf(opt)
    if opt.Kind == "KeyConfig" then return tr("SETTINGS_UI_KEYS", "Input") end
    local label = ""
    for i = 0, M.Categories.Count - 1 do if M.Categories[i] == opt.Category then label = M.CategoryLabels[i] end end
    if opt.Section == "" or opt.Section == label then return label end
    return label .. " › " .. opt.Section
end

-- a list with a dot per line, the current one marked; nothing when it would not fit above bottom
local function drawItems(items, current, x, y, w, bottom)
    local h = PREVIEW.choice_h
    if #items == 0 or y + #items * h > bottom then return y end
    for i, text in ipairs(items) do
        local on = i == current
        if on then drawBox("choice", x, y, w, h, CARD.focus_color) end
        local c = on and CARD.bar_color or PREVIEW.line_color
        ui:rect(x + 18, y + floor(h / 2) - 4, 8, 8, c[1], c[2], c[3], c[4])
        ui:drawText(descFont, text, x + 17, y + floor((h - ui:textHeight(descFont)) / 2) + ui:textNudge(descFont),
            on and THEME.colors.primary2 or PREVIEW.choice_color, 1, 1, w - 42)
        y = y + h
    end
    return y
end

-- the sections of a tab
local function sectionsOf(page)
    local names = {}
    for _, e in ipairs(page and page.entries or {}) do if e.kind == "header" then names[#names + 1] = e.label.text end end
    return names
end

-- ==== Preview pane ====
local function currentTitleDesc()
    local opt = pointed.opt or focusedOpt()
    if opt then return opt.Name, opt.Desc, opt end
    if mode == "bind" then return keysTitle.text, tr("SETTINGS_UI_KEYS_BIND_DESC", "Pick an action. Each can hold several keys: Enter adds one, Delete removes the most recent."), nil end
    if ui:focused() == searchBox or search.query ~= "" then
        return tr("SETTINGS_UI_SEARCH", "Search"), tr("SETTINGS_UI_SEARCH_DESC", "Type a word to find settings in every tab, by their name, section, choices or description."), nil
    end
    if tabs.idxActive and tabs.idxActive < tabs.idxKeysTab then
        return M.CategoryLabels[tabs.idxActive - 1], M.CategoryDescs[tabs.idxActive - 1], nil
    end
    return tr("SETTINGS_UI_KEYS", "Input Settings"), tr("SETTINGS_UI_KEYS_PREVIEW_DESC", "Configure your controls."), nil
end

local function drawThumb(opt, x, y, w, h)
    if opt.Thumbnails == nil or not opt.Thumbnails.Length or opt.Thumbnails.Length == 0 then return end
    local idx = opt.Index
    -- debounce: thumbnail loads after ~150 ms of stable selection (each load decodes a full image)
    if idx ~= thumbWantIdx or opt ~= thumbWantOpt then thumbWantIdx, thumbWantOpt, thumbWantSince = idx, opt, lastTs end
    if (idx ~= lastThumbIdx or lastThumbOpt ~= opt) and (lastTs - thumbWantSince) >= 150 then
        SHARED:SetSharedTextureUsingAbsolutePath("config_skin_thumb", opt.Thumbnails[idx])
        lastThumbIdx, lastThumbOpt = idx, opt
    end
    local tex = SHARED:GetSharedTexture("config_skin_thumb")
    if tex and tex.Width and tex.Width > 0 and tex.Height > 0 then
        local scale = min(w / tex.Width, h / tex.Height)
        local dw, dh = tex.Width * scale, tex.Height * scale
        tex:SetScale(scale, scale)
        tex:Draw(floor(x + (w - dw) * 0.5), floor(y))
    end
end

local function drawPreview()
    local pad = PREVIEW.padding
    local innerX, innerY, innerW = PX + pad, PY + pad, PW - 2 * pad
    local title, desc, opt = currentTitleDesc()
    -- glyph text: title squished to the pane width; description word-wrapped, its height places the thumbnail
    local y = innerY
    local place = opt and opt.Kind and placeOf(opt)
    if place and place ~= "" then
        ui:drawText(PREVIEW.place_font_size, place, innerX, y - 8, PREVIEW.place_color, 1, 1, innerW)
        y = y + ui:textHeight(PREVIEW.place_font_size) - 8
    end
    local boxX, boxW = innerX + 25, innerW - 50   -- the glyph box pads text by 25 px a side
    if title and title ~= "" then
        ui:drawText(nameFont, title, innerX, y, THEME.colors.primary2, 1, 1, innerW)
        y = y + ui:textHeight(nameFont) + PREVIEW.name_gap
        local c = PREVIEW.line_color
        ui:rect(boxX, y, boxW, 2, c[1], c[2], c[3], c[4])
        y = y + PREVIEW.line_gap
    end
    if desc and desc ~= "" then
        -- wrap width less desc_wrap_inset (glyph box padding): right margin equals the left
        y = y + ui:drawWrapped(descFont, desc, innerX, y, innerW - PREVIEW.desc_wrap_inset, DESC_COLOR) + PREVIEW.desc_gap
    end
    local bottom = VY + VH - pad
    if opt and opt.Thumbnails ~= nil and opt.Thumbnails.Length > 0 then drawThumb(opt, innerX, y, innerW, PREVIEW.thumb_h)
    elseif opt and opt.Kind == "Choice" then drawItems(copyChoices(opt), opt.Index + 1, boxX, y, boxW, bottom)
    elseif not opt and mode == "main" then drawItems(sectionsOf(pages.current), 0, boxX, y, boxW, bottom)
    end
    -- multi-bind hint while configuring keys
    if mode == "bind" then
        ui:drawText(PREVIEW.hint_font_size, tr("SETTINGS_UI_KEYS_MULTIBIND_HINT", "Enter: add a key    Delete: remove the last"), innerX, PY + PH - PREVIEW.hint_y, PREVIEW.hint_color)
    end
end

-- ==== Lifecycle ====
function onStart() end

-- model (NLua): Options is a 0-based list (Options[i], Options.Count); each option has
-- .Category/.Section/.Kind/.Name/.Desc/.On/.Value/.Min/.Max/.Step/.Choices/.ChoiceCount/.Index/.KeyGroup/
-- .Thumbnails, :Display() and the mutators :SetOn(b)/:SetValue(v)/:SetIndex(i)/:Activate().
-- model.Keys: key-config service; model.RequestExit()/model.PlaySfx(name): callbacks.
function activate(model)
    M = model
    mode = "main"; scrollTarget, scrollCur = 0, 0; lastTs = 0
    wasCapturing = false; captureBtn = nil; lastThumbIdx, lastThumbOpt = nil, nil
    thumbWantIdx, thumbWantOpt, thumbWantSince = nil, nil, 0
    pages = { cats = {}, keysTab = nil, binds = {}, current = nil }; tabs = {}
    rows, headers = {}, {}
    search.query, search.dirty = "", false

    ui = PopUI.new{ theme = THEME, bg = false }
    bakeGradient()

    -- tabs first: leading focusables (categories, then keys)
    local tabLabels = {}
    for i = 0, M.CategoryLabels.Count - 1 do tabLabels[#tabLabels + 1] = M.CategoryLabels[i] end
    tabLabels[#tabLabels + 1] = tr("SETTINGS_UI_KEYS", "Input")
    local tx = VX
    -- decide goes straight to the settings; down passes the search box
    local function tabDecide(self)
        self:keyActivate()
        if not (pages.current and pages.current.firstCtrl) then return false end
        setFocusTo(pages.current.firstCtrl)
        return true
    end
    -- a tab focused by the mouse isn't open yet: the keys enter its own page
    local function openHovered(self)
        if not self._exit and self._tab ~= tabs.idxActive then switchTab(self._tab) end
    end
    local function tabNavDown(self)
        openHovered(self)
        setFocusTo(searchBox)
        return true
    end
    local function tabNavUp(self)
        openHovered(self)
        if mode == "main" and pages.current and pages.current.lastCtrl then setFocusTo(pages.current.lastCtrl); return true end
        return true
    end
    for i, label in ipairs(tabLabels) do
        local catId = (i <= M.Categories.Count) and M.Categories[i - 1] or nil
        local t = ui:button{ text = label, y = TAB_Y, h = TAB_H, onClick = function() switchTab(i) end }
        t._tab = i; t._catId = catId
        t.onDecide = tabDecide
        t.onNavDown = tabNavDown
        t.onNavUp = tabNavUp   -- up from a tab wraps to the last row
        setupHandleTabKeys(t)
        t.x = floor(tx); tx = tx + t.w + Layout.tabs.gap
        tabs[i] = t
    end
    tabs.idxKeysTab = #tabs   -- the keys tab is the last category-strip entry (exit is appended after)
    -- exit tab: decide/click leaves; cycling onto it only highlights
    do
        local i = #tabs + 1
        local t = ui:button{ text = tr("SETTINGS_UI_EXIT", "Exit"), y = TAB_Y, h = TAB_H, onClick = requestExit, sfx = { click = "" } }
        t._tab = i; t._exit = true
        t.onNavDown = tabNavDown
        t.onNavUp = tabNavUp
        setupHandleTabKeys(t)
        t.x = floor(tx); tx = tx + t.w + Layout.tabs.gap
        tabs[i] = t
    end
    tabs.n = #tabs
    -- long names: the tabs give up their inner margins to stay above the two panes
    local over = tx - Layout.tabs.gap - (PX + PW)
    if over > 0 then
        tx = VX
        for _, t in ipairs(tabs) do
            t.padX = max(0, t.padX - math.ceil(over / (2 * tabs.n)))
            t:restyle()
            t.x = floor(tx); tx = tx + t.w + Layout.tabs.gap
        end
    end

    -- bind mode chrome
    keysBack = ui:button{ text = tr("SETTINGS_UI_BACK", "< Back"), x = VX, y = TAB_Y, h = TAB_H, onClick = backToKeysTab, sfx = { click = "" } }
    keysBack:setVisible(false)
    keysTitle = ui:label{ text = "", x = floor(keysBack.x + keysBack.w + Layout.keys_title.gap), y = TAB_Y + Layout.keys_title.y, size = "title", color = THEME.colors.text }
    keysTitle:setVisible(false)

    searchBox = ui:textbox{ x = VX, y = PANE.y, w = VW, h = Layout.search.h, placeholder = tr("SETTINGS_UI_SEARCH_BOX", "Search all settings (Ctrl+F)"),
        onChange = function(text) search.typed, search.dirty = text, true end }   -- shown after ui:update, which walks the widgets
    searchBox.onNavUpOrPadLeft = function() setFocusTo(activeTab()); return true end
    searchBox.onNavDownOrPadRight = function()
        setFocusTo(pages.current.firstCtrl or activeTab())
        return true
    end

    -- right preview pane
    previewPanel = ui:panel{ x = PX, y = PY, w = PW, h = PH }

    -- pages are built on first view (switchTab: category/keys page, enterKeys: bind page)
    switchTab(1)   -- builds and shows the first category
end

function reload(model)
    -- language change: rebuild, keeping the place; shared PopUI fonts flushed (the main font depends on the language)
    PopUI.flushSharedFonts()
    local keepTab   = tabs.idxActive or 1
    local keepFocus = ui and ui.focusIdx or 1
    local keepWidget = ui and ui:focused()
    local keepCapturing = keepWidget and keepWidget.capturing or false
    local keepName = keepWidget and keepWidget._opt and keepWidget._opt.Name
    local keepQuery = search.dirty and search.typed or search.query
    local keepST, keepSC = scrollTarget, scrollCur
    local keepPageKeys = pages.current and pages.current.keys
    if ui then releaseCards(); ui:disposeWidgets(); ui:clear() end
    activate(model)
    if keepTab > 1 and keepTab <= tabs.n then switchTab(keepTab) end
    if keepQuery ~= "" then searchBox.value = keepQuery; applySearch(keepQuery) end
    if keepPageKeys and keepPageKeys[1] == "binds" then enterKeys(keepPageKeys[2]) end
    scrollTarget, scrollCur = keepST, keepSC
    ui.focusIdx = clamp(keepFocus, 1, math.max(1, #ui.focusables))
    local sameWidget = ui.focusIdx == keepFocus
    if keepPageKeys and keepPageKeys[1] == "search" and keepName then
        -- the results may have changed with the setting: stay on it
        for i, w in ipairs(ui.focusables) do
            if w._opt and w._opt.Name == keepName then ui.focusIdx, sameWidget = i, true; break end
        end
    end
    lastFocusIdx = ui.focusIdx   -- keep the restored scroll: no focus-follow snap on the next update
    local fw = ui.focusables[ui.focusIdx]
    if sameWidget and fw then
        if keepCapturing and (fw == searchBox or fw._isTextInput) then fw:onActivate(true)
        else fw:setCapturing(keepCapturing) end
    end
end

function update(ts)
    if M == nil then return end

    -- key capture is owned by C#; don't run the UI input while it polls
    if M.Keys ~= nil and M.Keys.IsCapturing then wasCapturing = true; return end
    if wasCapturing then
        wasCapturing = false
        if captureBtn and captureBtn._act then captureBtn:setText(M.Keys:GetAllBindings(captureBtn._act)) end
        -- a captured key may have been freed from another Key row: refresh them all
        for _, w in ipairs(ui.widgets or {}) do
            if w._keyOpt ~= nil then w:setText(w._keyOpt:Display()) end
        end
    end

    local dt = (ts - lastTs) / 1000.0
    lastTs = ts
    if dt < 0 then dt = 0 elseif dt > 0.1 then dt = 0.1 end

    -- no config-level input while a textbox has the keyboard
    -- the search box keeps the mouse working: its results are scrolled while typing
    if mode == "main" and not ui:isCapturing() and INPUT:KeyboardPressed("F")
        and (INPUT:KeyboardPressing("LeftControl") or INPUT:KeyboardPressing("RightControl")) then typeInSearch() end
    local typing = ui:isCapturing() and not searchBox.capturing

    if not typing then
        -- mouse wheel: read before ui:update (it drains the scroll accumulator)
        local _, sdy = INPUT:GetScrollDelta()
        if sdy and sdy ~= 0 then
            local mx, my = INPUT:GetMouseXY()
            if INPUT:IsMouseInside() and mx >= VX and mx <= VX + VW and my >= VY and my <= VY + VH then
                scrollTarget = scrollTarget - sdy * PANE.wheel_step
            end
        end
        handleScrollbar()  -- before ui:update: a drag may set ui._suppressMouse (no row hover/click)
    end

    local r = ui:update(ts)
    if search.dirty then applySearch(search.typed) end

    if not typing then
        clickRow()
        -- bind mode: delete/backspace clears the most-recently-added binding of the focused action
        if mode == "bind" and (INPUT:KeyboardPressed("Delete") or INPUT:KeyboardPressed("Backspace")) then
            local fw = ui.focusables[ui.focusIdx]
            if fw and fw._act then
                local slot = M.Keys:LastBoundSlot(fw._act)
                if slot >= 0 then M.Keys:ClearBinding(fw._act, slot) end
                fw:setText(M.Keys:GetAllBindings(fw._act))
            end
        end
    end

    -- the exit tab (decide/click) leaves the config
    if exitRequested then
        exitRequested = false
        if M.RequestExit then M.RequestExit() end
        SHARED:GetSharedSound("Cancel"):Play()
        return "exit", EXIT_TRANSITION
    end

    -- number boxes re-sync to opt.Value once editing ends (click-away / esc leave the typed text)
    if pages.current then
        for _, e in ipairs(pages.current.entries) do
            if e.ctrl and e.ctrl._isTextInput and not e.ctrl._capturing then e.ctrl.value = tostring(e.opt.Value) end
        end
    end

    -- follow the focused row when the keys move the focus or take over from the mouse
    -- never for the mouse: hovering a cut-off row would scroll the next one under the pointer, and so on
    local byMouse = ui:mouseActive()
    if not byMouse and (mouseLed or ui.focusIdx ~= lastFocusIdx) then ensureFocusedVisible() end
    lastFocusIdx, mouseLed = ui.focusIdx, byMouse
    reposition(dt)
    trackPointed()

    if r == "cancel" then
        if mode == "bind" then backToKeysTab()
        elseif search.query ~= "" then closeSearch()
        else
            if M.RequestExit then M.RequestExit() end
            SHARED:GetSharedSound("Cancel"):Play()
            return "exit", EXIT_TRANSITION
        end
    end
end

function draw()
    if M == nil then return end
    drawGradient()
    drawCards()
    ui:draw()             -- tabs (bottom z) + rows (top z) + preview panel

    -- header masks, the search box's own only over the list; colour = gradient at their lower edge
    local function mask(y, w, h)
        local t = (y + h) / SH
        ui:rect(0, y, w, h, lerp(BG_TOP[1], BG_BOTTOM[1], t), lerp(BG_TOP[2], BG_BOTTOM[2], t), lerp(BG_TOP[3], BG_BOTTOM[3], t), 255)
    end
    mask(0, SW, PY)
    if VY > PY then mask(PY, VX + VW, VY - PY) end
    -- footer mask, left pane x-range only (keeps the preview shadow)
    local mb = (VY + VH) / SH
    ui:rect(0, VY + VH, VX + VW, SH - (VY + VH), lerp(BG_TOP[1], BG_BOTTOM[1], mb), lerp(BG_TOP[2], BG_BOTTOM[2], mb), lerp(BG_TOP[3], BG_BOTTOM[3], mb), 255)
    -- redraw the chrome on top of the mask
    for _, t in ipairs(tabs) do if t.visible then t:draw() end end
    if keysBack.visible then keysBack:draw() end
    if keysTitle.visible then keysTitle:draw() end
    if searchBox.visible then searchBox:draw() end

    -- scrollbar (track + thumb) in the right gutter
    local maxS, thumbY, thumbH = scrollMetrics()
    if maxS then
        local tc = SCROLLBAR.track_color
        local hc = sbDrag and SCROLLBAR.thumb_drag_color or SCROLLBAR.thumb_color
        ui:rect(SB_X, VY, SB_W, VH, tc[1], tc[2], tc[3], tc[4])
        ui:rect(SB_X, thumbY, SB_W, thumbH, hc[1], hc[2], hc[3], hc[4])
    end

    drawPreview()
    if M.Keys ~= nil and M.Keys.IsCapturing then
        local pad = PREVIEW.padding
        local tex = ui:renderText(PREVIEW.prompt_font_size, tr("SETTINGS_UI_KEYS_CAPTURE_PROMPT", "Press a key...  (Esc to cancel)"), PREVIEW.prompt_color, TRANSP, false, PW - 2 * pad)
        tex:Draw(PX + pad, PY + PH - PREVIEW.prompt_y)
    end
end

function deactivate()
    if ui then releaseCards(); ui:disposeWidgets(); ui:clear() end
    if bgCanvas then bgCanvas:Dispose(); bgCanvas = nil end
    if SHARED ~= nil then SHARED:ClearSharedTexture("config_skin_thumb") end
end

function afterSongEnum() end
function onDestroy() end
