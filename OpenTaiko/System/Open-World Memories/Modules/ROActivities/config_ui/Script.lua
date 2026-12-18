---@diagnostic disable: undefined-global, lowercase-global, need-check-nil, undefined-field
-- Settings menu in PopUI: tab row over a settings pane and a preview pane.
-- C# CStageConfig builds the model (CLuaConfigModel), owns the config and saving; activate(model) renders it.

local PopUI = require("PopUI")
local NavInput = require("NavInput")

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
local TAB_Y, TAB_H = Layout.tabs.y, Layout.tabs.h
local VX, VY       = PANE.x, PANE.y     -- left pane viewport top-left
local VW, VH       = PANE.w, SH - PANE.y - PANE.bottom_margin -- left pane size
local PX, PW       = PREVIEW.x, PREVIEW.w   -- right preview pane
local NAME_X       = VX + PANE.name_x   -- setting-name column x
local HEADER_X     = VX + PANE.header_x -- section header x
local CTRL_RIGHT   = VX + VW - PANE.control_right_inset   -- every control right-aligns to this edge
local ROW_H, HEADER_H, ROW_GAP = PANE.row_h, PANE.header_h, PANE.row_gap
local W_SLIDER, VALUE_W, W_CHOOSER = CONTROLS.slider_w, CONTROLS.value_w, CONTROLS.chooser_w   -- value_w: slider number room, clear of the scrollbar
local SB_X, SB_W = VX + VW - SCROLLBAR.x_inset, SCROLLBAR.w   -- scrollbar gutter
local NAME_MAXW    = PANE.name_max_w
local descFont     = PREVIEW.desc_font_size   -- preview description font size
local nameFont     = PREVIEW.name_font_size   -- preview heading font size
local TRANSP       = PREVIEW.prompt_back_color   -- transparent text backcolor
local DESC_COLOR   = PREVIEW.desc_color
local BUTTON_H     = CONTROLS.button_h
local BG_TOP, BG_BOTTOM = BACKGROUND.top_color, BACKGROUND.bottom_color

-- ==== Theme ====
local THEME = Config.plain(Layout.theme)

-- ==== Module state ====
ui   = nil   -- PopUI manager
mode = nil   -- "main" (a category / keys-index page) | "bind" (a key-binding capture page)

local M               -- the model
local tabs            -- tab list (exit tab last)
-- tabs.n             -- #tabs
-- tabs.idxKeysTab    -- index of the keys tab (exit is the last tab)
-- tabs.idxActive
-- tabs.idxFocused
local pages
-- pages.cats         -- pages.cats[catId]  = page
-- pages.keysTab      -- the keys tab page (lists the key-config rows)
-- pages.binds        -- pages.binds[group] = the key-binding page for a group
-- pages.current      -- shown page
local previewPanel
local keysBack, keysTitle
local bgCanvas
local scrollTarget, scrollCur = 0, 0
local lastTs = 0
local lastFocusIdx = -1   -- scroll snaps to the focused row on focus change only (free wheel)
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
        local w = ui:slider{ w = W_SLIDER, h = CONTROLS.slider_h, min = opt.Min, max = opt.Max, step = opt.Step,
            value = opt.Value, showValue = not custom or function () return opt:Display() end,
            onChange = function(v) opt:SetValue(floor(v + 0.5)) end }
        return w, custom
    elseif kind == "Choice" then
        local w = ui:chooser{ w = W_CHOOSER, h = BUTTON_H, options = copyChoices(opt), index = opt.Index + 1,
            wrap = true, onChange = function(i) opt:SetIndex(i - 1) end }
        return w, false
    elseif kind == "Action" then
        local isPreview = opt.IsDrumPreview
        local label = isPreview and tr("SETTINGS_UI_PLAY", "Play") or tr("SETTINGS_UI_RUN", "Run")
        local w = ui:button{ text = label, h = BUTTON_H, w = isPreview and W_CHOOSER or nil, onClick = function(self)
            opt:Activate()
            if isPreview and M.DrumPreview then
                self:setText(M.DrumPreview.IsPlaying and tr("SETTINGS_UI_PAUSE", "Pause") or tr("SETTINGS_UI_PLAY", "Play"))
            end
        end }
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

-- right-align the control and tag it for focus/preview/scroll
local function placeControl(ctrl, kind, entry, opt)
    local x
    if kind == "Int" and not opt.TextInput then x = CTRL_RIGHT - VALUE_W - W_SLIDER
    else x = CTRL_RIGHT - ctrl.w end
    ctrl.x = floor(x)
    ctrl._entry = entry
    ctrl._opt = opt
    -- up from the first row: active tab (main mode); bind mode falls through to focusPrev (back button)
    ctrl.onNavUpOrPadLeft = function(self)
        if mode == "main" and pages.current and self == pages.current.firstCtrl then setFocusTo(activeTab()); return true end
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
    for _, e in ipairs(page.entries) do
        if e.kind == "header" then e.h = HEADER_H; e.baseY = y; y = y + HEADER_H
        else e.h = ROW_H; e.baseY = y; y = y + ROW_H + ROW_GAP end
    end
    page.contentH = y + PANE.bottom_padding   -- last row clears the pane edge
end

local function addHeader(page, text)
    local lbl = ui:label{ text = text, x = HEADER_X, size = "label", color = THEME.colors.accent2, maxWidth = VW }
    lbl:setVisible(false)
    page.widgets[#page.widgets + 1] = lbl
    page.entries[#page.entries + 1] = { kind = "header", label = lbl }
end

local function addOptionRow(page, opt, nameOverride)
    local nameLbl = ui:label{ text = nameOverride or opt.Name, x = NAME_X, size = "label",
        color = THEME.colors.text, maxWidth = NAME_MAXW }
    nameLbl:setVisible(false)
    local ctrl, custom = makeControl(opt)
    ctrl:setVisible(false)
    local entry = { kind = "option", nameLabel = nameLbl, ctrl = ctrl, opt = opt, customDisplay = custom }
    placeControl(ctrl, opt.Kind, entry, opt)
    page.widgets[#page.widgets + 1] = nameLbl
    page.widgets[#page.widgets + 1] = ctrl
    page.entries[#page.entries + 1] = entry
    if not page.firstCtrl then page.firstCtrl = ctrl end
    page.lastCtrl = ctrl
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
    layoutPage(page)
    return page
end

local function buildKeysTabPage()
    local page = newPage{ "idxKeysTab" }
    addHeader(page, tr("SETTINGS_UI_KEYS_INDEX_HEADER", "Input Settings"))
    for i = 0, M.Options.Count - 1 do
        local opt = M.Options[i]
        if opt.Kind == "KeyConfig" then addOptionRow(page, opt) end
    end
    layoutPage(page)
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
    layoutPage(page)
    return page
end

-- ==== Page show / tab switching ====
local function hideAllPages()
    for _, p in pairs(pages.cats) do for _, w in ipairs(p.widgets) do w:setVisible(false) end end
    if pages.keysTab then for _, w in ipairs(pages.keysTab.widgets) do w:setVisible(false) end end
    for _, p in pairs(pages.binds) do for _, w in ipairs(p.widgets) do w:setVisible(false) end end
end

local function showPage(page)
    hideAllPages()
    for _, w in ipairs(page.widgets) do w:setVisible(true) end
    pages.current = page
    scrollTarget, scrollCur = 0, 0
    lastFocusIdx = -1   -- force one ensureFocusedVisible after the page changes
    ui:_rebuildFocus()
    ui:clearPrevFocus()
end

local function setTabsVisible(b) for _, t in ipairs(tabs) do t:setVisible(b) end end

local function restyleTabs()
    for i, t in ipairs(tabs) do
        local want = (i == tabs.idxActive)
        if t.accent ~= want then t.accent = want; t:restyle() end
    end
end

function switchTab(i)
    if tabs[i] and tabs[i]._exit then requestExit(); return end   -- never switch to the exit tab; it just leaves
    tabs.idxActive = i
    tabs.idxFocused = i
    mode = "main"
    keysBack:setVisible(false); keysTitle:setVisible(false)
    setTabsVisible(true)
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

function enterKeys(group)
    if not pages.binds[group] then pages.binds[group] = buildBindPage(group) end
    mode = "bind"
    setTabsVisible(false)
    keysBack:setVisible(true)
    keysTitle:setVisible(true); keysTitle:setText(groupTitle(group))
    showPage(pages.binds[group])
    setFocusTo(pages.current.firstCtrl or keysBack)
end

local function backToKeysTab()
    keysBack:setVisible(false); keysTitle:setVisible(false)
    switchTab(tabs.idxKeysTab)   -- back to the keys tab, not the exit tab
    SHARED:GetSharedSound("Cancel"):Play()
end

function enterMain() if mode == "bind" then backToKeysTab() end end

-- ==== Scrolling and row placement ====
local function ensureFocusedVisible()
    if not pages.current then return end
    local fw = ui.focusables[ui.focusIdx]
    if not (fw and fw._entry) then return end
    local e = fw._entry
    if e.baseY < scrollTarget then scrollTarget = e.baseY end
    local bottom = e.baseY + e.h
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
            e.label.y = onscreen and floor(sy + (HEADER_H - e.label.h) * 0.5) or -10000
        else
            local rowCenter = sy + ROW_H * 0.5
            if onscreen then
                e.nameLabel.y = floor(rowCenter - e.nameLabel.h * 0.5)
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

-- focus a tab: category/keys tabs switch page; the exit tab only highlights (decide/click exits)
local function focusTab(i, silence)
    if tabs[i]._exit then
        setFocusTo(tabs[i]); tabs.idxFocused = i
        if silence then ui:clearPrevFocus() end
    else
        switchTab(i)
        if silence then ui:clearPrevFocus()
        else SHARED:GetSharedSound("Skip"):Play()
        end
    end
end

-- left/right (or LBlue/RBlue) move between tabs while one is focused, wrapping
local function setupHandleTabKeys(tab)
    function tab:onNavRight() focusTab((tabs.idxFocused or 1) % tabs.n + 1); return true end
    function tab:onNavLeft() focusTab(((tabs.idxFocused or 1) - 2) % tabs.n + 1); return true end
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

-- ==== Preview pane ====
local function currentTitleDesc()
    local opt = focusedOpt()
    if opt then return opt.Name, opt.Desc, opt end
    if mode == "bind" then return keysTitle.text, tr("SETTINGS_UI_KEYS_BIND_DESC", "Pick an action. Each can hold several keys: Enter adds one, Delete removes the most recent."), nil end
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

local DRUM_SLOT_MAX_SCALE = 2.5
local GLYPH_PAD = 25   -- empty margin of the glyph box on each side of a text

local function drawDrumPreview(x, y, w, h)
    local preview = M.DrumPreview
    if not preview then return end
    local baseName = preview.IsKongaPreview and "config_drum_base_konga" or "config_drum_base"
    local base = SHARED:GetSharedTexture(baseName)
    if not base or not base.Ready or base.Width <= 0 or base.Height <= 0 then
        baseName = "config_drum_base"
        base = SHARED:GetSharedTexture(baseName)
    end
    if not base or not base.Ready or base.Width <= 0 or base.Height <= 0 then return end
    local scale = preview.IsKongaPreview
        and min(w / base.Width, h / base.Height, 180 / base.Width)
        or min(w / base.Width, h / base.Height, DRUM_SLOT_MAX_SCALE)
    local drawX = floor(x + (w - base.Width * scale) * 0.5)
    local drawY = floor(y + (h - base.Height * scale) * 0.5)
    base:SetScale(scale, scale)
    base:Draw(drawX, drawY)
    if not preview.IsPlaying then return end
    local hit = preview.Hit
    local age = preview.HitAgeMs
    if age < 0 or age > 120 or hit == "" then return end
    local overlayNames
    if preview.IsKongaPreview then
        if hit:sub(1, 4) == "Clap" then
            overlayNames = { "config_drum_clap" }
        elseif hit:sub(1, 2) == "Po" then
            overlayNames = { "config_drum_don_konga" }
        elseif hit:sub(1, 2) == "Pa" then
            overlayNames = { "config_drum_ka_konga" }
        elseif hit == "DonKa" then
            overlayNames = { "config_drum_don_konga", "config_drum_ka_konga" }
        else
            overlayNames = {}
        end
    else
        if hit == "DonKa" then
            overlayNames = { "config_drum_don", "config_drum_ka" }
        elseif hit:sub(1, 2) == "Ka" then
            overlayNames = { "config_drum_ka" }
        else
            overlayNames = { "config_drum_don" }
        end
    end
    local right = hit:sub(-5) == "Right"
    local brightness = preview.HitBrightness
    local opacity = preview.SimpleMode and (brightness > 0 and 1 or 0) or clamp(brightness * 73 / 255, 0, 1)
    for _, overlayName in ipairs(overlayNames) do
        local overlay = SHARED:GetSharedTexture(overlayName)
        if overlay and overlay.Ready and overlay.Width > 0 and overlay.Height > 0 then
            local overlayHalf = floor(overlay.Width / 2)
            overlay:SetScale(scale, scale)
            overlay:SetOpacity(opacity)
            if preview.IsKongaPreview then
                overlay:Draw(drawX, drawY)
            else
                overlay:DrawRect(drawX + (right and overlayHalf * scale or 0), drawY, right and overlayHalf or 0, 0, overlayHalf, overlay.Height)
            end
            overlay:SetOpacity(1)
        end
    end
end

local function drawDrumIndicators(x, y, w, preview)
    local indicators = preview.IsKongaPreview and {
        { "Po", "PO / RED", { 226, 82, 72 } },
        { "Pa", "PA / YELLOW", { 240, 180, 64 } },
        { "Clap", "CLAP", { 176, 118, 208 } },
    } or {
        { "DonLeft", "DON LEFT", { 226, 82, 72 } },
        { "DonRight", "DON RIGHT", { 226, 82, 72 } },
        { "KaLeft", "KA LEFT", { 68, 139, 218 } },
        { "KaRight", "KA RIGHT", { 68, 139, 218 } },
    }
    local gap = 14
    local segmentW = (w - gap * (#indicators - 1)) / #indicators
    local age = preview.HitAgeMs
    for index, indicator in ipairs(indicators) do
        local active = preview.IsPlaying and preview.Hit == indicator[1] and age >= 0 and age < 180
        local alpha = active and floor(70 + 185 * (1 - age / 180)) or 44
        local left = x + (index - 1) * (segmentW + gap)
        ui:rect(left, y, segmentW, 4, indicator[3][1], indicator[3][2], indicator[3][3], alpha)
        local color = active and { indicator[3][1], indicator[3][2], indicator[3][3] } or { 126, 140, 158 }
        ui:drawText(16, indicator[2], left - GLYPH_PAD, y + 10, color, active and (0.55 + 0.45 * (1 - age / 180)) or 0.7, 1, segmentW + 2 * GLYPH_PAD)
    end
end

local function formatClock(milliseconds)
    local seconds = floor(max(0, milliseconds) / 1000)
    return string.format("%d:%02d", floor(seconds / 60), seconds % 60)
end

local function drawRhythmProfile(x, y, w, h, preview)
    local profile = preview.RhythmProfile
    if not profile or not profile.Length or profile.Length == 0 then return end
    local gap = 2
    local barW = (w - gap * (profile.Length - 1)) / profile.Length
    local baseY = y + h - 1
    ui:rect(x, baseY, w, 1, 150, 164, 178, 120)
    for index = 0, profile.Length - 1 do
        local density = profile[index]
        if density > 0 then
            local barH = max(2, floor(density * (h - 5)))
            ui:rect(x + index * (barW + gap), baseY - barH, barW, barH, 96, 168, 176, 190)
        end
    end
    if preview.IsPlaying or preview.IsPaused then
        local playheadX = x + w * clamp(preview.RhythmProgress, 0, 1)
        ui:rect(playheadX - 1, y, 2, h, 226, 103, 78, 245)
    end
end

-- "ONI / 9    77 / 176": the test song's difficulty and its place in the list
local function songLevel(preview, difficulty)
    local level = difficulty and difficulty:gsub(" ", " / "):upper() or "ONI / 9"
    if preview.SongChoiceCount > 0 then
        level = level .. string.format("    %02d / %02d", preview.SelectedSongIndex + 1, preview.SongChoiceCount)
    end
    return level
end

-- the test drum shows while the test plays, whatever is focused
-- otherwise only on the song row, from picking another song until the focus leaves the row
local pickedOnRow, rowSong = false, nil
local function showsDrum(preview, opt)
    if not (preview and opt and opt.IsDrumSongChoice) then pickedOnRow, rowSong = false, nil
    else
        if rowSong and rowSong ~= preview.SongDetails then pickedOnRow = true end
        rowSong = preview.SongDetails
    end
    if not preview or (preview.Status and preview.Status:find("unavailable", 1, true)) then return false end
    return preview.IsPlaying or pickedOnRow
end

-- hit indicators, drum, note density and timeline, from y down to the bottom of the pane
local DRUM_MIN_H = 110
local function drawDrumPlayer(preview, innerX, y, innerW)
    local timelineY = VY + VH - PREVIEW.padding - 54
    local hasProfile = preview.RhythmProfile and preview.RhythmProfile.Length > 0
    if hasProfile and timelineY - 82 - y - 38 < DRUM_MIN_H then hasProfile = false end
    local graphY = timelineY - (hasProfile and 68 or 0)
    local drumH = graphY - y - 38 - (hasProfile and 14 or 0)
    if drumH < DRUM_MIN_H then return end   -- a long description leaves no room
    -- lines and bars span the text's ink, not its glyph boxes
    local barX, barW = innerX + GLYPH_PAD, innerW - 2 * GLYPH_PAD
    drawDrumIndicators(barX, y, barW, preview)
    drawDrumPreview(barX, y + 38, barW, drumH)
    if hasProfile then
        ui:drawText(14, "NOTE DENSITY", innerX, graphY, { 96, 108, 128 }, 0.9)
        drawRhythmProfile(barX, graphY + 18, barW, 40, preview)
    end
    if preview.DurationMs > 0 then
        ui:rect(barX, timelineY, barW, 5, 194, 205, 216, 170)
        local progressWidth = barW * clamp(preview.Progress, 0, 1)
        if progressWidth > 0 then ui:rect(barX, timelineY, progressWidth, 5, 96, 168, 176, 255) end
        local elapsed = formatClock(preview.ElapsedMs) .. " / " .. formatClock(preview.DurationMs)
        local remaining = formatClock(preview.RemainingMs) .. " LEFT"
        ui:drawText(16, elapsed, innerX, timelineY + 13, { 96, 108, 128 }, 0.9)
        ui:drawText(18, remaining, barX + barW - GLYPH_PAD - ui:measureText(18, remaining), timelineY + 10, { 72, 108, 156 }, 1)
    end
end

local function drawPreview()
    local pad = PREVIEW.padding
    local innerX, innerY, innerW = PX + pad, VY + pad, PW - 2 * pad
    local title, desc, opt = currentTitleDesc()
    local preview = M.DrumPreview
    local previewFocused = opt and (opt.IsDrumPreview or opt.IsDrumSongChoice or opt.IsDrumModeChoice or opt.IsDrumHitSoundChoice)
    local song = preview and preview.SongDetails
    local songTitle, difficulty
    if song then songTitle, difficulty = song:match("^(.*) %- (.-)$") end
    -- while the test plays, the player has the whole pane whatever is focused: descriptions return on Pause
    -- (key binding keeps its instructions)
    if showsDrum(preview, opt) and mode ~= "bind" then
        local barX, barW = innerX + GLYPH_PAD, innerW - 2 * GLYPH_PAD
        local level = songLevel(preview, difficulty)
        ui:drawText(16, preview.IsPlaying and "PLAYING" or preview.IsPaused and "PAUSED" or "READY", innerX, innerY, { 96, 132, 180 }, 0.9)
        ui:drawText(16, level, barX + barW - GLYPH_PAD - ui:measureText(16, level), innerY, { 72, 108, 156 }, 0.9)
        innerY = innerY + ui:textHeight(16) + 10
        ui:drawText(nameFont, songTitle or song or "Katharsis", innerX, innerY, THEME.colors.primary2, 1, 1, innerW)
        innerY = innerY + ui:textHeight(nameFont) + 10
        ui:rect(barX, innerY, barW, 2, 126, 196, 200, 150)
        drawDrumPlayer(preview, innerX, innerY + 20, innerW)
        return
    end
    -- glyph text: title squished to the pane width; description word-wrapped, its height places the thumbnail
    local y = innerY
    if title and title ~= "" then
        ui:drawText(nameFont, title, innerX, y, THEME.colors.primary2, 1, 1, innerW)
        y = y + ui:textHeight(nameFont) + PREVIEW.name_gap
    end
    if desc and desc ~= "" then
        -- wrap width less desc_wrap_inset (glyph box padding): right margin equals the left
        y = y + ui:drawWrapped(descFont, desc, innerX, y, innerW - PREVIEW.desc_wrap_inset, DESC_COLOR) + PREVIEW.desc_gap
    end
    if preview and previewFocused then
        -- the song row's control only shows a number: its title and length go under the description
        if opt.IsDrumSongChoice and song and song ~= "" then
            ui:drawText(descFont, songTitle or song, innerX, y, THEME.colors.primary2, 1, 1, innerW)
            y = y + ui:textHeight(descFont)
            local info = songLevel(preview, difficulty)
            if preview.DurationMs > 0 then
                info = info .. "    " .. formatClock(preview.DurationMs)
            end
            ui:drawText(16, info, innerX, y, { 96, 108, 128 }, 1, 1, innerW)
            y = y + ui:textHeight(16) + PREVIEW.desc_gap
        end
        local status = preview.Status
        if status and status:find("unavailable", 1, true) then
            ui:drawWrapped(descFont, status, innerX, y, innerW - PREVIEW.desc_wrap_inset, DESC_COLOR)
        end
    end
    if opt and opt.Thumbnails ~= nil then drawThumb(opt, innerX, y, innerW, PREVIEW.thumb_h) end
    -- multi-bind hint while configuring keys
    if mode == "bind" then
        ui:drawText(PREVIEW.hint_font_size, tr("SETTINGS_UI_KEYS_MULTIBIND_HINT", "Enter: add a key    Delete: remove the last"), innerX, VY + VH - PREVIEW.hint_y, PREVIEW.hint_color)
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
    if M.DrumBasePath and M.DrumBasePath ~= "" then SHARED:SetSharedTextureUsingAbsolutePath("config_drum_base", M.DrumBasePath) end
    if M.DrumDonPath and M.DrumDonPath ~= "" then SHARED:SetSharedTextureUsingAbsolutePath("config_drum_don", M.DrumDonPath) end
    if M.DrumKaPath and M.DrumKaPath ~= "" then SHARED:SetSharedTextureUsingAbsolutePath("config_drum_ka", M.DrumKaPath) end
    if M.DrumClapPath and M.DrumClapPath ~= "" then SHARED:SetSharedTextureUsingAbsolutePath("config_drum_clap", M.DrumClapPath) end
    if M.DrumBaseKongaPath and M.DrumBaseKongaPath ~= "" then SHARED:SetSharedTextureUsingAbsolutePath("config_drum_base_konga", M.DrumBaseKongaPath) end
    if M.DrumDonKongaPath and M.DrumDonKongaPath ~= "" then SHARED:SetSharedTextureUsingAbsolutePath("config_drum_don_konga", M.DrumDonKongaPath) end
    if M.DrumKaKongaPath and M.DrumKaKongaPath ~= "" then SHARED:SetSharedTextureUsingAbsolutePath("config_drum_ka_konga", M.DrumKaKongaPath) end
    mode = "main"; scrollTarget, scrollCur = 0, 0; lastTs = 0
    wasCapturing = false; captureBtn = nil; lastThumbIdx, lastThumbOpt = nil, nil
    thumbWantIdx, thumbWantOpt, thumbWantSince = nil, nil, 0
    pages = { cats = {}, keysTab = nil, binds = {}, current = nil }; tabs = {}

    ui = PopUI.new{ theme = THEME, bg = false }
    bakeGradient()

    -- tabs first: leading focusables (categories, then keys)
    local tabLabels = {}
    for i = 0, M.CategoryLabels.Count - 1 do tabLabels[#tabLabels + 1] = M.CategoryLabels[i] end
    tabLabels[#tabLabels + 1] = tr("SETTINGS_UI_KEYS", "Input")
    local tx = VX
    local function tabDecide(self) self:keyActivate(); return self:onNavDown() end
    local function tabNavDown()
        if mode == "main" and pages.current and pages.current.firstCtrl then setFocusTo(pages.current.firstCtrl); return true end
        return false
    end
    local function tabNavUp()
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

    -- bind mode chrome
    keysBack = ui:button{ text = tr("SETTINGS_UI_BACK", "< Back"), x = VX, y = TAB_Y, h = TAB_H, onClick = backToKeysTab, sfx = { click = "" } }
    keysBack:setVisible(false)
    keysTitle = ui:label{ text = "", x = floor(keysBack.x + keysBack.w + Layout.keys_title.gap), y = TAB_Y + Layout.keys_title.y, size = "title", color = THEME.colors.text }
    keysTitle:setVisible(false)

    -- right preview pane
    previewPanel = ui:panel{ x = PX, y = VY, w = PW, h = VH }

    -- pages are built on first view (switchTab: category/keys page, enterKeys: bind page)
    switchTab(1)   -- builds and shows the first category
end

function reload(model)
    -- language change: rebuild, keeping the place; shared PopUI fonts flushed (the main font depends on the language)
    PopUI.flushSharedFonts()
    local keepTab   = tabs.idxActive or 1
    local keepTabFocus = tabs.idxFocused or keepTab
    local keepFocus = ui and ui.focusIdx or 1
    local keepCapturing = ui and ui.focusables[ui.focusIdx] and ui.focusables[ui.focusIdx].capturing or false
    local keepST, keepSC = scrollTarget, scrollCur
    local keepPageKeys = pages.current and pages.current.keys
    if ui then ui:disposeWidgets(); ui:clear() end
    activate(model)
    if keepTab > 1 and keepTab <= tabs.n then switchTab(keepTab) end
    if keepTabFocus ~= keepTab and keepTabFocus > 1 and keepTabFocus <= tabs.n then focusTab(keepTab, silence) end
    if keepPageKeys and keepPageKeys[1] == "binds" then enterKeys(keepPageKeys[2]) end
    scrollTarget, scrollCur = keepST, keepSC
    ui.focusIdx = clamp(keepFocus, 1, math.max(1, #ui.focusables))
    lastFocusIdx = ui.focusIdx   -- keep the restored scroll: no focus-follow snap on the next update
    local fw = ui.focusables[ui.focusIdx]
    if ui.focusIdx == keepFocus and fw then fw:setCapturing(keepCapturing) end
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
    local typing = ui:isCapturing()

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

    if not typing then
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
            if e.ctrl and e.opt and e.opt.IsDrumPreview and M.DrumPreview then
                e.ctrl:setText(M.DrumPreview.IsPlaying and tr("SETTINGS_UI_PAUSE", "Pause") or tr("SETTINGS_UI_PLAY", "Play"))
            end
        end
    end

    -- follow the focused row on focus change only (free wheel)
    if ui.focusIdx ~= lastFocusIdx then ensureFocusedVisible(); lastFocusIdx = ui.focusIdx end
    reposition(dt)

    if r == "cancel" then
        if mode == "bind" then backToKeysTab()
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
    ui:draw()             -- tabs (bottom z) + rows (top z) + preview panel

    -- header mask above the pane top; colour = gradient at y = VY
    local mt = VY / SH
    ui:rect(0, 0, SW, VY, lerp(BG_TOP[1], BG_BOTTOM[1], mt), lerp(BG_TOP[2], BG_BOTTOM[2], mt), lerp(BG_TOP[3], BG_BOTTOM[3], mt), 255)
    -- footer mask, left pane x-range only (keeps the preview shadow)
    local mb = (VY + VH) / SH
    ui:rect(0, VY + VH, VX + VW, SH - (VY + VH), lerp(BG_TOP[1], BG_BOTTOM[1], mb), lerp(BG_TOP[2], BG_BOTTOM[2], mb), lerp(BG_TOP[3], BG_BOTTOM[3], mb), 255)
    -- redraw the chrome on top of the mask
    for _, t in ipairs(tabs) do if t.visible then t:draw() end end
    if keysBack.visible then keysBack:draw() end
    if keysTitle.visible then keysTitle:draw() end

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
        tex:Draw(PX + pad, VY + VH - PREVIEW.prompt_y)
    end
end

function deactivate()
    if ui then ui:disposeWidgets(); ui:clear() end
    if bgCanvas then bgCanvas:Dispose(); bgCanvas = nil end
    if SHARED ~= nil then
        SHARED:ClearSharedTexture("config_skin_thumb")
        SHARED:ClearSharedTexture("config_drum_base")
        SHARED:ClearSharedTexture("config_drum_don")
        SHARED:ClearSharedTexture("config_drum_ka")
        SHARED:ClearSharedTexture("config_drum_clap")
        SHARED:ClearSharedTexture("config_drum_base_konga")
        SHARED:ClearSharedTexture("config_drum_don_konga")
        SHARED:ClearSharedTexture("config_drum_ka_konga")
    end
end

function afterSongEnum() end
function onDestroy() end
