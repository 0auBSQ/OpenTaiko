local NavInput = require("NavInput")
local TowerArt = require("TowerArt")
local EM = require("EventMode")
local Shortcuts = require("Shortcuts")
local UnlockInfo = require("UnlockInfo")
local MusicDuck = require("MusicDuck")
local FolderFocus = require("Songs.FolderFocus")
-- layout: Config/layout.json; timings: Config/animation.json
local Config = require("Core.Config")
local Layout = Config.load("Config/layout.json")
local Animation = Config.load("Config/animation.json")

local WORLD, LIST, PANEL, CRUMB, MODES = Layout.world, Layout.list, Layout.panel, Layout.crumb, Layout.modes
local PAPER, INFO, TAGS, CONF, UNL = Layout.paper, Layout.info, Layout.tags, Layout.confirm, Layout.unlock
local ENTER, HOP, SIGNS = Animation.enter, Animation.hop, Animation.signs
local MAX_SCROLL = 3              -- max camera lag behind the cursor, entries
local RISE = WORLD.rise           -- camera height over the mode screen, px

local songlist = nil
local art = nil
local clock = 0

-- "modes" (papers) | "enter" | "leave" | "select" (towers)
local state = "modes"
local T = 0                 -- enter timeline clock
local focus = 1             -- mode screen: 1, 2 papers; 3 back box
local refused = -100        -- clock of the last refusal
local backFromPlay = false  -- back from a tower play: open on the towers
local onBack = false        -- root: cursor on the back-to-modes entry (after the random box)

local entries = {}          -- the page, entry index i at entries[i + 1]; the row repeats both ways
local cur = 0               -- cursor's entry index
local vcur = 0              -- cursor's place on the endless row: cur = vcur mod #entries
local base = 0              -- world px of the row's place 0
local scroll, scrollV = 0, 0 -- camera lag behind the cursor (entries) and its speed
local hop = nil             -- camera rise between pages: { t, old, oldBase, oldV, fromPx, toPx, swapped }
local holdDir, holdT = 0, 0 -- held move: direction, s until the next repeat
local previewDuck = MusicDuck.new()   -- ducks the preview during the unlock reward modal
local path = {}             -- open folder titles under root
local folderFocus = FolderFocus.new()   -- each folder's cursor, restored when it reopens

local tex, snd, act, fonts, col = {}, {}, {}, {}, {}
local chosen = nil          -- chosen tower info; nil unless a tower
local confirm = nil
local unlockPending = false -- confirm_dialog opened for a locked tower: refresh once it closes
local chara = nil
local grey = nil
local modicons = nil
local sc = nil              -- song select shortcuts

local function skinString(key, fallback)
    local ok, s = pcall(function() return THEME:GetSkinString(key) end)
    if ok and type(s) == "string" and s ~= "" and s:sub(1, 1) ~= "[" then return s end
    return fallback
end

local function clamp01(v) return math.max(0, math.min(1, v)) end
local function smooth(v) v = clamp01(v); return v * v * (3 - 2 * v) end
local function span(t, range) return clamp01((t - range[1]) / math.max(1e-6, range[2] - range[1])) end

-- ==== Text ====
-- glyph box padding added by the engine
local function pad(font) return font.BoxHeight - math.ceil(font.LineHeight) end

-- no outline; y is the line's middle
local function text(font, s, x, y, anchor, color, scale, maxW, opacity)
    if s == nil or s == "" then return end
    scale = scale or 1
    local p = pad(font) * scale
    if anchor == "left" then x = x - p elseif anchor == "right" then x = x + p end
    font:Draw(s, x, y + (math.floor(pad(font) / 2) - 1) * scale, color, col.clear, opacity or 1, scale, maxW and (maxW * scale + 2 * p) or 0, anchor)
end

-- ==== Entries ====
local BADGE_CELLS = { [2] = 0, [3] = 1, [4] = 2, [5] = 3, [6] = 4, [7] = 5, [8] = 6 }
local CLEARED = 6           -- Clear! badge

-- folder colour lightened like song select level digits; { r, g, b }, 0-255
local function folderColor(node)
    local c = node ~= nil and node.BoxColor or nil
    if c == nil then return Config.plain(Layout.colors.no_folder) end
    local k = Layout.colors.folder_lighten
    local function up(v) return math.floor(v + (255 - v) * k + 0.5) end
    return { up(c.R), up(c.G), up(c.B) }
end

local function rawColor(node)
    local c = node ~= nil and node.BoxColor or nil
    if c == nil then return Config.plain(Layout.colors.disc) end
    return { c.R, c.G, c.B }
end

local function towerInfo(node)
    local chart = node:GetChart(5)
    local best = chart ~= nil and chart:GetPlayerBestScore(0) or nil
    local played = best ~= nil and best.HasBeenPlayed
    return {
        status = played and best.ClearStatus or 0,
        highScore = played and best.HighScore or nil,
        bestFloor = played and best.TowerReachedFloor or 0,
        floors = chart ~= nil and (chart.TotalFloorCount or 0) or 0,
        lives = chart ~= nil and (chart.Life or 5) or 5,
        level = chart ~= nil and chart.Level or 0,
        plus = chart ~= nil and chart.IsPlus == true,
        look = chart ~= nil and chart.TowerType or nil,
        bpm = chart ~= nil and chart.BPM or nil,
    }
end

-- towers under a folder: total, cleared, locked
local function folderStats(node)
    local total, cleared, locked = 0, 0, 0
    local function walk(f, d)
        local kids = f.Children
        if kids == nil or d > 8 then return end
        for i = 0, kids.Count - 1 do
            local c = kids[i]
            if c.IsSong then
                total = total + 1
                if UnlockInfo.state(c) ~= nil then locked = locked + 1 end
                local chart = c:GetChart(5)
                local best = chart ~= nil and chart:GetPlayerBestScore(0) or nil
                if best ~= nil and best.HasBeenPlayed and (best.ClearStatus or 0) >= CLEARED then cleared = cleared + 1 end
            elseif c.IsFolder then
                walk(c, d + 1)
            end
        end
    end
    pcall(walk, node, 0)
    return total, cleared, locked
end

-- true when the folder holds the song, at any depth
local function holds(folder, uid)
    local found = false
    local function walk(f, d)
        local kids = f.Children
        if kids == nil or d > 8 or found then return end
        for i = 0, kids.Count - 1 do
            local c = kids[i]
            if c.IsSong and c.UniqueId == uid then found = true; return end
            if c.IsFolder then walk(c, d + 1) end
        end
    end
    pcall(walk, folder, 0)
    return found
end

local function countText(n)
    local key = n == 1 and "TOWERSELECT_TOWER_COUNT_ONE" or "TOWERSELECT_TOWER_COUNT"
    local s = skinString(key, n == 1 and "{0} tower" or "{0} towers")
    return (s:gsub("{0}", tostring(n)))
end

local function atRoot() return #path == 0 end
local TO_MODES = { toModes = true }

local function entryOf(node)
    if node == TO_MODES then
        return { kind = "back", toModes = true, name = skinString("TOWERSELECT_TO_MODES", "Mode select"), sub = skinString("TOWERSELECT_RETURN", "Return") }
    end
    if node == nil then return { kind = "none" } end
    if node.IsSong then
        return { kind = "tower", node = node, name = node.Title, info = towerInfo(node), side = node.Side == 1 and "spicy" or "sweet",
                 color = folderColor(node), lock = UnlockInfo.state(node) }
    elseif node.IsFolder then
        local total, cleared, locked = folderStats(node)
        return { kind = "folder", node = node, name = node.Title, color = folderColor(node), disc = rawColor(node),
                 total = total, cleared = cleared, locked = locked, sub = countText(total) }
    elseif node.IsRandom then
        return { kind = "random", node = node, name = skinString("TOWERSELECT_RANDOM", "Random Tower"),
                 sub = atRoot() and skinString("TOWERSELECT_RANDOM_ALL", "All folders") or skinString("TOWERSELECT_RANDOM_HERE", "This folder") }
    elseif node.IsReturn then
        local parent = #path >= 2 and path[#path - 1] or skinString("TOWERSELECT_STANDARD", "Standard Tower")
        return { kind = "back", node = node, name = skinString("TOWERSELECT_RETURN", "Return"), sub = parent }
    end
    return { kind = "none" }
end

-- page size and the selected node's index: one random box per page, last
local function pageShape()
    local function isRandom(s)
        local n = songlist:GetSongNodeAtOffset(s)
        return n ~= nil and n.IsRandom
    end
    local s1 = nil
    for s = 0, 4096 do
        if isRandom(s) then s1 = s; break end
    end
    if s1 == nil then return 1, 0 end
    local n = 1
    for s = s1 + 1, s1 + 4097 do
        if isRandom(s) then n = s - s1; break end
    end
    return n, (n - 1 - s1) % n
end

local function pickChosen()
    chosen = nil
    local e = entries[cur + 1]
    if e == nil or e.kind ~= "tower" then return end
    local node = e.node
    chosen = e.info
    chosen.node = node
    chosen.lock = e.lock
    chosen.unlock = e.lock ~= nil and UnlockInfo.of(node, 0) or nil
    chosen.title = node.Title
    chosen.subtitle = node.Subtitle
    chosen.charter = node.Maker
    chosen.side = e.side
    chosen.color = e.color
end

local function cursorIndex()
    local n, idx = pageShape()
    return (atRoot() and onBack) and n or idx
end

-- cursor to another index of the page, the short way round; returns the step
local function stepTo(i)
    local n = math.max(1, #entries)
    local d = (i - cur) % n
    if d > n / 2 then d = d - n end
    cur, vcur = i, vcur + d
    pickChosen()
    return d
end

-- newPage: the cursor starts over at its index; else it keeps its place on the row
local function refresh(newPage)
    entries = {}
    if songlist == nil then cur, vcur, chosen = 0, 0, nil; return end
    local n, idx = pageShape()
    local root = atRoot()
    for j = 0, (root and n or n - 1) do
        local node = (root and j == n) and TO_MODES or songlist:GetSongNodeAtOffset(j - idx)
        entries[j + 1] = entryOf(node)
    end
    local i = (root and onBack) and n or idx
    if newPage then cur, vcur = i, i; pickChosen() else stepTo(i) end
end

local function preloadTowers()
    if art == nil or songlist == nil then return end
    art:preload(nil)
    local songs = songlist:SearchSongsByPredicate(function(n) return true end)
    if songs == nil then return end
    for i = 0, songs.Count - 1 do
        pcall(function()
            local chart = songs[i]:GetChart(5)
            if chart ~= nil then art:preload(chart.TowerType) end
        end)
    end
end

-- ==== Song preview ====
local preview = { node = nil, key = "", wait = -1, vol = 0, target = 0, loaded = false, playing = false, demo = 0, speed = 1, length = nil }
local P = Animation.preview

local function previewFor(node)
    local key = (node ~= nil and node.IsSong) and (node.AudioPath or "") or ""
    if key == preview.key then return end
    preview.node, preview.key, preview.loaded, preview.playing, preview.target, preview.length = node, key, false, false, 0, nil
    preview.wait = key ~= "" and P.throttle_ms / 1000 or -1
end

local function previewUpdate(dt)
    local snd = SHARED:GetSharedSound("presound")
    if preview.wait >= 0 then
        preview.wait = preview.wait - dt
        if preview.wait < 0 and preview.node ~= nil then
            local node, key = preview.node, preview.key
            SHARED:SetSharedString("presound_path", key)
            SHARED:SetSharedPreviewUsingAbsolutePath("presound", key, function(s)
                if preview.key ~= key then return end
                local speed = CONFIG.SONGSPEED:ToActual(CONFIG.SongSpeed)
                s:SetSpeed(speed)
                s:SetVolume(0)
                s:Play()
                preview.demo, preview.speed = math.floor(node.DemoStart / speed), speed
                s:SetTimestamp(preview.demo)
                preview.vol, preview.target, preview.loaded, preview.playing = 0, 100, true, false
            end)
        end
    end
    if snd == nil or not snd.Loaded then return end
    if preview.loaded and snd.DurationMs > 0 then preview.length = snd.DurationMs / preview.speed end
    local modal = ROACTIVITY:GetROActivity("modal")
    local duckBefore = previewDuck.factor
    local duck = previewDuck:update(dt, modal ~= nil and modal.IsActive)
    if preview.vol ~= preview.target or duck ~= duckBefore then
        local ms = preview.target > preview.vol and P.fade_in_ms or P.fade_out_ms
        local stepv = ms > 0 and 100 * dt * 1000 / ms or 100
        preview.vol = preview.vol < preview.target and math.min(preview.target, preview.vol + stepv) or math.max(preview.target, preview.vol - stepv)
        snd:SetVolume(preview.vol * duck)
    end
    if preview.loaded then
        if snd.IsPlaying then preview.playing = true
        elseif preview.playing then
            preview.playing = false
            snd:Stop(); snd:Play(); snd:SetTimestamp(preview.demo)
        end
    end
end

local function previewStop()
    preview.node, preview.key, preview.wait, preview.target, preview.loaded, preview.length = nil, "", -1, 0, false, nil
end

-- ==== Sounds ====
local function loadSounds()
    for k, path in pairs(Config.plain(Animation.sounds)) do
        if STORAGE:FileExists(path) then snd[k] = SOUND:CreateSFX(path) end
    end
    -- one plank sfx per confirm sign, to overlap
    snd.planks = {}
    if STORAGE:FileExists(SIGNS.sound) then
        for i = 1, 5 do
            local s = SOUND:CreateSFX(SIGNS.sound)
            s:SetSpeed(i == 1 and 0.8 or 1 + 0.08 * (i - 2))
            snd.planks[i] = s
        end
    end
end

local function play(name) if snd[name] ~= nil then snd[name]:Play() end end
local function shared(name) SHARED:GetSharedSound(name):Play() end

-- ==== Camera ====
-- camera height: the mode screen is RISE over the ground
local function cameraRise()
    if state == "modes" then return RISE end
    if state == "enter" or state == "leave" then return RISE * (1 - smooth(span(T, ENTER.descend))) end
    return 0
end

-- page hop: up, then down on the new page
local function hopRise()
    if hop == nil then return 0 end
    local half = HOP.seconds / 2
    local k = hop.t < half and smooth(hop.t / half) or smooth(1 - (hop.t - half) / half)
    return HOP.rise * k
end

local function boxAt(t) return smooth(span(t, ENTER.box)) end

-- critically damped spring, exact step
local function scrollUpdate(dt)
    local w = Animation.scroll_rad_per_s
    local e = math.exp(-w * dt)
    local j = scrollV + w * scroll
    scroll, scrollV = (scroll + j * dt) * e, (scrollV - w * j * dt) * e
    if math.abs(scroll) < 1e-3 and math.abs(scrollV) < 1e-2 then scroll, scrollV = 0, 0 end
end

local function refuseShake()
    local u = clock - refused
    local R = Animation.refuse_shake
    if u >= 0 and u < R.seconds then return R.px * math.sin(u * R.rad_per_s) * (1 - u / R.seconds) end
    return 0
end

local function camPx() return base + (vcur + scroll) * WORLD.spacing end

-- the row shown, its origin px, the camera px and the cursor's place: the old row until the hop's top
local function view()
    if hop == nil then return entries, base, camPx(), vcur end
    local px = hop.fromPx + (hop.toPx - hop.fromPx) * smooth(hop.t / HOP.seconds)
    if not hop.swapped then return hop.old, hop.oldBase, px, hop.oldV end
    return entries, base, px, vcur
end

-- ==== World ====
local towerFit = {}         -- look -> { scale, width }

local function fitTower(look)
    local key = look or ""
    local f = towerFit[key]
    if f == nil then
        local p = art:preload(look)
        local h = art:height(look, 1, WORLD.floors)
        local s = h > 0 and WORLD.tower_h / h or 0
        local w = (p ~= nil and #p.bases > 0) and p.bases[1].Width or 0
        f = { scale = s, width = w * s }
        towerFit[key] = f
    end
    return f
end

local function noise(look, on)
    local p = art:preload(look)
    if p == nil then return end
    for _, t in ipairs(p.bases) do t:SetUseNoiseEffect(on) end
    for _, t in ipairs(p.decos) do t:SetUseNoiseEffect(on) end
    if p.top ~= nil then p.top:SetUseNoiseEffect(on) end
end

local function drawShadow(x, foot, w)
    local s = tex.shadow
    s:SetScale(w * WORLD.shadow_w / s.Width, WORLD.shadow_h / s.Height)
    s:DrawAtAnchor(x, foot, "center")
end

-- back, folder and random discs; cx, cy: centre, d: diameter
local function drawDisc(e, cx, cy, d, shade, alpha)
    local k = d / tex.disc.Width
    if e.kind == "random" then
        local r = tex.rainbow
        r:SetScale(k, k); r:SetRotation(clock * Animation.rainbow_deg_per_s); r:SetColor(shade, shade, shade); r:SetOpacity(alpha)
        r:DrawAtAnchor(cx, cy, "center")
        r:SetRotation(0)
    else
        local c = e.kind == "folder" and e.disc or Layout.colors.disc
        tex.disc:SetScale(k, k); tex.disc:SetColor(c[1] / 255 * shade, c[2] / 255 * shade, c[3] / 255 * shade); tex.disc:SetOpacity(alpha)
        tex.disc:DrawAtAnchor(cx, cy, "center")
    end
    local icon = tex.icons[e.kind]
    if icon ~= nil then
        icon:SetScale(k, k); icon:SetColor(shade, shade, shade); icon:SetOpacity(alpha)
        icon:DrawAtAnchor(cx, cy, "center")
    end
end

local function drawEntry(e, x, foot, picked)
    local shade = picked and 1 or WORLD.unchosen_shade
    if e.kind == "tower" then
        local look, f = e.info.look, fitTower(e.info.look)
        drawShadow(x, foot, f.width)
        if e.lock == 1 then
            if grey ~= nil then GRADIENT:SetActive(grey) end
            art:draw(look, x, foot, f.scale, WORLD.floors, { color = picked and col.white or col.unchosen })
            if grey ~= nil then GRADIENT:ClearActive() end
        elseif e.lock == 2 then
            art:draw(look, x, foot, f.scale, WORLD.floors, { color = picked and col.blurred or col.blurredUnchosen })
            noise(look, true)
            art:draw(look, x, foot, f.scale, WORLD.floors, { opacity = UNL.static_opacity })
            noise(look, false)
        else
            art:draw(look, x, foot, f.scale, WORLD.floors, { color = picked and col.white or col.unchosen })
        end
    elseif e.kind ~= "none" then
        local d = WORLD.disc
        drawShadow(x, foot, d)
        drawDisc(e, x, foot - WORLD.disc_lift - d / 2, d, shade, 1)
    end
end

-- a looping strip across the screen, its bottom at screen y bottom, scrolled off px
local function drawStrip(t, off, bottom)
    local o = off % t.Width
    local ox = math.floor(o)
    local y = bottom - t.Height
    local ty = y < 0 and math.floor(-y) or 0
    local h = math.min(t.Height - ty, 1081 - math.floor(y + ty))
    if h <= 0 then return end
    t:SetScale(1, 1)
    t:DrawRectAtAnchor(ox - o, y + ty, ox, ty, 1922, h, "topleft")
end

-- under the chosen entry, pointing up; foot: its feet on screen
local function drawMarker(x, foot)
    local M, t = WORLD.marker, tex.marker
    t:SetScale(M.scale, M.scale)
    t:SetRotation(180)
    t:DrawAtAnchor(x, foot + M.gap + t.Height * M.scale / 2 + M.bob_px * (0.5 + 0.5 * math.sin(clock * M.bob_rad_per_s)), "center")
    t:SetRotation(0)
    t:SetScale(1, 1)
end

-- sky, clouds and treeline, ground strip, entries; list: the row from world px org, cam: camera px, picked: cursor's place
local function drawWorld(list, org, cam, picked, rise)
    local SK = Layout.sky
    -- sky bottom on screen: it goes down with the ground, the ground strip hides it
    local bottom = SK.bottom_y + rise
    drawStrip(tex.skyBase, 0, bottom)
    drawStrip(tex.clouds, cam * SK.clouds_parallax + clock * SK.clouds_px_per_s, bottom)
    drawStrip(tex.trees, cam * SK.parallax, bottom)

    local g = tex.ground
    local gy = 1080 - g.Height + rise
    if gy < 1080 then
        local go = cam % g.Width
        local gx = math.floor(go)
        g:SetScale(1, 1)
        g:DrawRectAtAnchor(gx - go, gy, gx, 0, 1922, g.Height, "topleft")
    end

    local foot = WORLD.foot_y + rise
    local n = #list
    if foot - WORLD.tower_h > 1080 or n == 0 then return end
    local SP = WORLD.spacing
    for v = math.floor((cam - org - WORLD.cam_x - 400) / SP), math.ceil((cam - org + 2320 - WORLD.cam_x) / SP) do
        drawEntry(list[(v % n) + 1], WORLD.cam_x + org + v * SP - cam, foot, v == picked)
    end
    local e = list[(picked % n) + 1]
    if e ~= nil and e.kind ~= "none" then drawMarker(WORLD.cam_x + org + picked * SP - cam, foot) end
end

-- ==== Mode screen ====
local function intersect(a, b)
    local x0, y0 = math.max(a[1], b[1]), math.max(a[2], b[2])
    local x1, y1 = math.min(a[1] + a[3], b[1] + b[3]), math.min(a[2] + a[4], b[2] + b[4])
    return { x0, y0, math.max(0, x1 - x0), math.max(0, y1 - y0) }
end

local function setClip(r)
    local x, y = math.floor(r[1]), math.floor(r[2])
    GRAPHICS:SetClip(x, y, math.max(0, math.ceil(r[1] + r[3]) - x), math.max(0, math.ceil(r[2] + r[4]) - y))
end

-- Standard Tower picture plus the climbing character, greyed
local function drawPicture(r, shade)
    if grey ~= nil then GRADIENT:SetActive(grey) end
    local pic = tex.picture
    local k = r[3] / pic.Width
    pic:SetScale(k, r[4] / pic.Height)
    pic:SetColor(shade, shade, shade)
    pic:Draw(r[1], r[2])
    if chara ~= nil then
        local c = PAPER.chara
        chara:SetColor(shade, shade, shade)
        chara:DrawAtAnchor(r[1] + c[1] * k, r[2] + c[2] * k, CHARACTER.ANIM_GAME_TOWER_CLIMBING, "bottom", c[3] * k, c[3] * k)
        chara:SetColor(1, 1, 1)
    end
    if grey ~= nil then GRADIENT:ClearActive() end
end

local MODE_TEXTS = {
    { "TOWERSELECT_STANDARD", "Standard Tower", "TOWERSELECT_STANDARD_DESC", "Climb the tower floor by floor and reach the top before your lives run out!" },
    { "TOWERSELECT_SOON", "Coming Soon...", "TOWERSELECT_SOON_DESC", "This game mode will come later, stay tuned!" },
}

-- dy: paper offset, 0 on the mode screen
local function drawPaper(i, dy)
    local W, H = PAPER.size[1], PAPER.size[2]
    local k = MODES.height / H
    local x0 = MODES.x[i] - W * k / 2 + (i == 2 and refuseShake() or 0)
    local y0 = MODES.y + dy
    if y0 + H * k < 0 then return end
    local shade = i == focus and 1 or MODES.unfocused_shade
    local paper = tex.paper
    paper:SetScale(k, k)
    paper:SetColor(shade, shade, shade)
    paper:Draw(x0, y0)
    local pic = PAPER.picture
    local r = { x0 + pic[1] * k, y0 + pic[2] * k, pic[3] * k, pic[3] * k }
    if i == 1 then
        setClip(intersect(r, { 0, 0, 1920, 1080 }))
        drawPicture(r, shade)
        GRAPHICS:ClearClip()
    end
    local t = MODE_TEXTS[i]
    local ink = i == focus and col.paperInk or col.paperInkDim
    local cx = x0 + W / 2 * k
    text(fonts.paperTitle, skinString(t[1], t[2]), cx, y0 + PAPER.title_y * k, "center", ink, k, PAPER.title_w)
    local lines = fonts.paperText:WrapToLines(skinString(t[3], t[4]), PAPER.text_w, 1)
    for n = 0, lines.Length ~= nil and lines.Length - 1 or #lines - 1 do
        local line = lines.Length ~= nil and lines[n] or lines[n + 1]
        text(fonts.paperText, line, cx, y0 + (PAPER.text_y + n * PAPER.text_pitch) * k, "center", ink, k, PAPER.text_w)
    end
end

-- mode screen back box (focus 3)
local function drawModesBack(alpha, dy)
    if alpha <= 0 then return end
    local MB = Layout.modes_back
    local picked = focus == 3
    local shade = picked and 1 or MODES.unfocused_shade
    local s = MB.scale * (picked and (1 + Animation.modes_back.pulse * math.sin(clock * Animation.modes_back.pulse_rad_per_s)) or 1)
    local y = MB.y + dy
    local box = tex.tag
    box:SetScale(s, s)
    box:SetColor(shade, shade, shade)
    box:SetOpacity(alpha)
    box:DrawAtAnchor(MB.x, y, "center")
    local w = box.Width * s
    local ix = MB.x - w / 2 + MB.icon_x * s
    local disc, icon = tex.disc, tex.icons.back
    local is = MB.icon * s / icon.Width
    local c = Layout.colors.disc
    disc:SetScale(is, is); disc:SetColor(c[1] / 255 * shade, c[2] / 255 * shade, c[3] / 255 * shade); disc:SetOpacity(alpha)
    disc:DrawAtAnchor(ix, y, "center")
    icon:SetScale(is, is); icon:SetColor(shade, shade, shade); icon:SetOpacity(alpha)
    icon:DrawAtAnchor(ix, y, "center")
    text(fonts.tag, skinString("TOWERSELECT_RETURN", "Return"), MB.x + MB.text_dx * s, y, "center", picked and col.text or col.grey, s, MB.text_w, alpha)
    box:SetColor(1, 1, 1)
    box:SetOpacity(1)
end

local function drawModes(rise)
    local dy = rise - RISE
    if dy < -1100 then return end
    drawPaper(1, dy)
    drawPaper(2, dy)
    drawModesBack(clamp01(1 + dy / 300), dy)
end

-- ==== Badges and digits ====
local function badgeTexture(status)
    local cell = BADGE_CELLS[status]
    if cell ~= nil then return tex.ranks, cell end
    if status == 1 then return tex.assisted, nil end
    return nil
end

-- assisted: crown height vs a rank cell's (crown art fills more of its frame)
local function drawBadge(status, cx, cy, h, opacity, assisted)
    local t, cell = badgeTexture(status)
    if t == nil then return end
    if cell ~= nil then
        local w = math.floor(t.Width / 7)
        local s = h / t.Height
        t:SetScale(s, s)
        t:SetOpacity(opacity or 1)
        t:DrawRectAtAnchor(cx, cy, w * cell, 0, w, t.Height, "center")
    else
        local s = h * (assisted or 1) / t.Height
        t:SetScale(s, s)
        t:SetOpacity(opacity or 1)
        t:DrawAtAnchor(cx, cy, "center")
    end
end

local function drawPadlock(lock, cx, cy, h, opacity)
    local p = tex.padlock[lock == 0 and 0 or 1]
    if p == nil or not p.Loaded or p.Height <= 0 then return end
    local s = h / p.Height
    p:SetScale(s, s)
    p:SetOpacity(opacity or 1)
    p:DrawAtAnchor(cx, cy, "center")
    p:SetOpacity(1)
    p:SetScale(1, 1)
end

-- song bar level digits: base and tinted fill, "+" for plus
-- left edge at x, middle at cy; returns width
local function barNumber(n, x, cy, scale, fill, plus, opacity)
    local D = Layout.digits
    local s = tostring(math.floor(n))
    local width = 0
    for i = 1, #s do
        local w = tex.digits[tonumber(s:sub(i, i))].Width
        width = width + (i < #s and w * 0.5 or w)
    end
    width = width * scale
    local x0 = x
    if plus then x0 = x0 + D.plus_shift * scale end
    local cursor = x0
    for i = 1, #s do
        local d = tonumber(s:sub(i, i))
        local base, over = tex.digits[d], tex.digitFills[d]
        local w = base.Width * scale
        for _, g in ipairs({ base, over }) do
            g:SetScale(scale, scale)
            g:SetOpacity(opacity or 1)
            if g == over then g:SetColor(fill[1] / 255, fill[2] / 255, fill[3] / 255) end
            g:DrawAtAnchor(cursor + w / 2, cy, "center")
            g:SetColor(1, 1, 1)
            g:SetOpacity(1)
        end
        if i < #s then cursor = cursor + w * 0.5 end
    end
    if plus then
        local px, py = x0 + width + D.plus[1] * scale, cy + D.plus[2] * scale
        for _, g in ipairs({ tex.plus, tex.plusFill }) do
            g:SetScale(scale, scale)
            g:SetOpacity(opacity or 1)
            if g == tex.plusFill then g:SetColor(fill[1] / 255, fill[2] / 255, fill[3] / 255) end
            g:DrawAtAnchor(px, py, "center")
            g:SetColor(1, 1, 1)
            g:SetOpacity(1)
        end
    end
    return width
end

-- ==== List ====
local function stripColor(e)
    if e.kind == "tower" then
        return (e.lock ~= nil and e.lock > 0) and UNL.dim_strip or e.color
    elseif e.kind == "folder" then return e.color
    elseif e.kind == "random" then return Layout.colors.random_strip end
    return Layout.colors.back_strip
end

-- one row: tag.png at scale s, top left x0, y0
local function drawRow(e, x0, y0, s, a)
    local lock = e.kind == "tower" and e.lock or nil
    local dim = lock ~= nil and lock > 0
    local t = tex.tag
    t:SetScale(s, s)
    t:SetOpacity(a)
    if dim then local d = UNL.dim_tag; t:SetColor(d[1], d[2], d[3]) end
    t:Draw(x0, y0)
    t:SetColor(1, 1, 1)
    local strip, c = tex.tagStrip, stripColor(e)
    strip:SetScale(s, s)
    strip:SetOpacity(a)
    strip:SetColor(c[1] / 255, c[2] / 255, c[3] / 255)
    strip:Draw(x0, y0)
    local w, h = t.Width * s, t.Height * s
    local fs = s / LIST.scale
    if e.kind == "tower" then
        local hasBadge = lock ~= nil or badgeTexture(e.info.status) ~= nil
        local lw = dim and 0 or barNumber(e.info.level, x0 + TAGS.level_x * s, y0 + TAGS.level_y * s, TAGS.level_scale * s, e.color, e.info.plus, a) / s
        local left = TAGS.level_x + lw + TAGS.level_gap
        local right = hasBadge and TAGS.name_right_badge or TAGS.name_right
        text(fonts.row, lock == 2 and "???" or e.name, x0 + (left + right) / 2 * s, y0 + TAGS.text_y * s, "center", col.text, fs, (right - left) * LIST.scale, a)
        if lock ~= nil then
            drawPadlock(lock, x0 + TAGS.badge_x * s, y0 + h / 2, TAGS.badge_h * UNL.padlock_h * s, a)
        elseif hasBadge then
            drawBadge(e.info.status, x0 + TAGS.badge_x * s, y0 + h / 2, TAGS.badge_h * s, a)
        end
    else
        local d = h * LIST.disc
        local dx = x0 + LIST.disc_x * s
        drawDisc(e, dx + d / 2, y0 + h / 2, d, 1, a)
        local cx, tw = (dx + d + x0 + w) / 2, (w - (dx + d - x0)) / fs - 16 * LIST.scale
        if e.sub ~= nil then
            text(fonts.rowName, e.name, cx, y0 + LIST.name_y[1] * s, "center", col.text, fs, tw, a)
            text(fonts.rowSub, e.sub, cx, y0 + LIST.name_y[2] * s, "center", col.grey, fs, tw, a)
        else
            text(fonts.row, e.name, cx, y0 + TAGS.text_y * s, "center", col.text, fs, tw, a)
        end
    end
end

-- rows grow and fade with their distance from the camera's place
local function drawList(list, org, cam, picked, alpha)
    local n = #list
    if alpha <= 0 or n == 0 then return end
    local hv = tex.hover
    local at = (cam - org) / WORLD.spacing
    for v = math.floor(at - LIST.fade_to), math.ceil(at + LIST.fade_to) do
        local e = list[(v % n) + 1]
        if e.kind ~= "none" then
            local off = v - at
            local d = math.abs(off)
            local emph = clamp01(1 - d)
            local isPicked = v == picked
            local s = LIST.scale * (1 + (LIST.chosen_scale - 1) * emph)
            local w, h = tex.tag.Width * s, tex.tag.Height * s
            local y = LIST.cy + off * LIST.gap
            local a = alpha * smooth((LIST.fade_to - d) / (LIST.fade_to - LIST.fade_from))
            if a > 0 then
                local x0 = LIST.x + (LIST.chosen_x - LIST.x) * emph
                if isPicked then
                    local p, fp = LIST.hover_pad * s, Animation.frame_pulse
                    hv:SetScale(s, s)
                    hv:SetOpacity(a * (fp.opacity_base + fp.opacity_range * math.sin(clock * fp.rad_per_s)))
                    hv:Draw(x0 - p, y - h / 2 - p)
                    hv:SetScale(1, 1)
                    hv:SetOpacity(1)
                end
                drawRow(e, x0, y - h / 2, s, a)
            end
        end
    end
end

local function drawCrumb(alpha)
    if alpha <= 0 then return end
    local t, s = tex.tagSub, CRUMB.scale
    t:SetScale(s, s)
    t:SetOpacity(alpha)
    t:Draw(CRUMB.x, CRUMB.y)
    t:SetOpacity(1)
    local w = t.Width * s
    local cx, cy = CRUMB.x + w / 2, CRUMB.y + t.Height * s / 2
    local standard = skinString("TOWERSELECT_STANDARD", "Standard Tower")
    local title, sub = standard, skinString("TOWERSELECT_FOLDERS", "Folders")
    if #path > 0 then
        title = path[#path]
        local parts = { standard }
        for i = 1, #path - 1 do parts[#parts + 1] = path[i] end
        sub = table.concat(parts, " / ")
    end
    text(fonts.crumb, title, cx, cy + CRUMB.title_dy, "center", col.text, 1, w - 40, alpha)
    text(fonts.crumbSub, sub, cx, cy + CRUMB.sub_dy, "center", col.grey, 1, w - 40, alpha)
end

-- ==== Panels ====
-- tex nine-sliced: corner c source px drawn at scale k
local function nine(t, x, y, w, h, c, k)
    local W, H = t.Width, t.Height
    local cw = math.floor(c * k + 0.5)
    local xs = { x, x + cw, x + w - cw, x + w }
    local ys = { y, y + cw, y + h - cw, y + h }
    local us = { 0, c, W - c, W }
    local vs = { 0, c, H - c, H }
    for r = 1, 3 do
        for q = 1, 3 do
            local sw, sh = us[q + 1] - us[q], vs[r + 1] - vs[r]
            t:SetScale((xs[q + 1] - xs[q]) / sw, (ys[r + 1] - ys[r]) / sh)
            t:DrawRectAtAnchor(xs[q], ys[r], us[q], vs[r], sw, sh, "topleft")
        end
    end
    t:SetScale(1, 1)
end

local function panelBack(x, y, color, alpha)
    local t, st = tex.tag, tex.tagStrip
    t:SetOpacity(alpha); st:SetOpacity(alpha)
    nine(t, x, y, PANEL.w, PANEL.h, PANEL.corner, PANEL.tag_scale)
    st:SetColor(color[1] / 255, color[2] / 255, color[3] / 255)
    nine(st, x, y, PANEL.w, PANEL.h, PANEL.corner, PANEL.tag_scale)
    st:SetColor(1, 1, 1)
    t:SetOpacity(1); st:SetOpacity(1)
end

local function panelOrigin(alpha)
    return PANEL.x + refuseShake(), PANEL.y - (1 - alpha) * (PANEL.h + PANEL.y + 40)
end

local function unlockStatus(info)
    if info.coin ~= nil then
        return info.met and (skinString("TOWERSELECT_UNLOCK_BUY", "[Decide] to buy") .. " (" .. info.coin .. ")")
            or (info.blocked or skinString("TOWERSELECT_UNLOCK_NOT_MET", "Not met yet"))
    end
    return info.met and skinString("TOWERSELECT_UNLOCK_READY", "Press [Decide] to unlock!") or skinString("TOWERSELECT_UNLOCK_NOT_MET", "Not met yet")
end

-- a locked tower: name, padlock, condition lines, status
local function drawUnlockPanel(c, alpha)
    local info = c.unlock or { lines = {}, met = false }
    local x0, y0 = panelOrigin(alpha)
    panelBack(x0, y0, (c.lock ~= nil and c.lock > 0) and UNL.dim_strip or c.color, alpha)
    local tw = PANEL.w - PANEL.text_x - 40
    text(fonts.panelName, c.lock == 2 and "???" or c.title, x0 + PANEL.w / 2, y0 + PANEL.name_y, "center", col.text, 1, PANEL.w - 80, alpha)
    drawPadlock(c.lock, x0 + PANEL.icon_x, y0 + PANEL.icon_y, PANEL.padlock_h, alpha)
    text(fonts.panelLabel, skinString("TOWERSELECT_UNLOCK_TITLE", "How to unlock"), x0 + PANEL.text_x, y0 + PANEL.label_y, "left", col.grey, 1, tw, alpha)
    local lines = info.lines or {}
    local small = #lines > 2
    local font = small and fonts.panelLineSmall or fonts.panelLine
    local pitch = small and PANEL.line_pitch_small or PANEL.line_pitch
    pitch = math.min(pitch, (PANEL.status_y - PANEL.lines_y - 36) / math.max(1, #lines - 1))
    for i, line in ipairs(lines) do
        text(font, line, x0 + PANEL.text_x, y0 + PANEL.lines_y + (i - 1) * pitch, "left", col.text, 1, tw, alpha)
    end
    text(fonts.panelStatus, unlockStatus(info), x0 + PANEL.text_x, y0 + PANEL.status_y, "left", info.met and col.readyInk or col.notMetInk, 1, tw, alpha)
end

-- a folder, back or random entry
local function drawEntryPanel(e, alpha)
    local x0, y0 = panelOrigin(alpha)
    panelBack(x0, y0, stripColor(e), alpha)
    local tw = PANEL.w - PANEL.text_x - 40
    text(fonts.panelName, e.name, x0 + PANEL.w / 2, y0 + PANEL.name_y, "center", col.text, 1, PANEL.w - 80, alpha)
    drawDisc(e, x0 + PANEL.icon_x, y0 + PANEL.icon_y, PANEL.disc, 1, alpha)
    if e.kind == "folder" then
        local rows = {
            { skinString("TOWERSELECT_COUNT_TOWERS", "Towers"), e.total },
            { skinString("TOWERSELECT_COUNT_CLEARED", "Cleared"), e.cleared },
            { skinString("TOWERSELECT_COUNT_LOCKED", "Locked"), e.locked },
        }
        for i, r in ipairs(rows) do
            local y = y0 + PANEL.rows_y + (i - 1) * PANEL.rows_pitch
            text(fonts.panelLabel, r[1], x0 + PANEL.text_x, y, "left", col.grey, 1, tw, alpha)
            text(fonts.panelValue, tostring(r[2]), x0 + PANEL.value_right, y, "right", col.text, 1, 200, alpha)
        end
    else
        text(fonts.panelLine, e.sub, x0 + PANEL.text_x, y0 + PANEL.rows_y + PANEL.rows_pitch, "left", col.grey, 1, tw, alpha)
    end
end

local function drawInfo(alpha)
    local c = chosen
    if c == nil or alpha <= 0 then return end
    local box, tint, pill = tex.infoBox, tex.infoTint, tex.pills[c.side]
    local fill = c.side == "spicy" and tex.fillSpicy or tex.fillSweet
    local x0 = INFO.x
    local y0 = INFO.y - (1 - alpha) * (box.Height + INFO.y + 40)
    local I, D = INFO, Layout.digits
    local df = c.color
    box:Draw(x0, y0)
    tint:SetColor(df[1] / 255, df[2] / 255, df[3] / 255)
    tint:Draw(x0, y0)
    pill:Draw(x0 + I.pill[1], y0 + I.pill[2] - math.floor(pill.Height / 2))
    text(fonts.title, c.title, x0 + box.Width / 2, y0 + I.title_y, "center", col.text, 1, I.title_w)
    text(fonts.subtitle, c.subtitle, x0 + I.subtitle[1], y0 + I.subtitle[2], "center", col.text, 1, I.subtitle_w)
    text(fonts.charter, c.charter, x0 + I.charter[1], y0 + I.charter[2], "right", col.grey, 1, I.charter_w)
    barNumber(c.level, x0 + I.level_x, y0 + I.row1_y, D.scale, df, c.plus)
    barNumber(c.lives, x0 + I.lives_x, y0 + I.row1_y, D.scale, df)
    text(fonts.floorCount, tostring(math.floor(c.floors)), x0 + I.floors_x, y0 + I.floors_y, "left", col.text)
    if preview.length ~= nil and c.node ~= nil and preview.key == (c.node.AudioPath or "") then
        local sec = math.floor(preview.length / 1000 + 0.5)
        text(fonts.length, string.format("%d:%02d", math.floor(sec / 60), sec % 60), x0 + I.floors_x, y0 + I.length_y, "left", col.grey)
    end
    text(fonts.label, skinString("TOWERSELECT_HIGH_SCORE", "High score"), x0 + I.score_label[1], y0 + I.score_label[2], "left", col.grey)
    text(fonts.score, c.highScore ~= nil and tostring(math.floor(c.highScore)) or "--", x0 + I.score[1], y0 + I.score[2], "left", col.text)
    text(fonts.label, skinString("TOWERSELECT_BEST_FLOOR", "Best floor"), x0 + I.floor_label[1], y0 + I.floor_label[2], "left", col.grey)
    local total = "/ " .. tostring(math.floor(c.floors))
    text(fonts.floorTotal, total, x0 + I.floor_right, y0 + I.best_total_y, "right", col.grey)
    local tw = fonts.floorTotal:Measure(total)
    text(fonts.best, tostring(math.floor(c.bestFloor)), x0 + I.floor_right - tw - 8, y0 + I.best_y, "right", col.text)
    -- best floor bar
    local bar = I.bar
    local k = c.floors > 0 and clamp01(c.bestFloor / c.floors) or 0
    if k > 0 then
        setClip({ x0 + bar[1], y0 + bar[2], bar[3] * k, bar[4] })
        fill:Draw(x0 + bar[1], y0 + bar[2])
        GRAPHICS:ClearClip()
    end
    local tick = tex.tick
    for _, pct in ipairs({ 10, 25, 50, 75 }) do
        local reached = c.floors > 0 and c.bestFloor * 100 >= c.floors * pct
        local tx = x0 + bar[1] + bar[3] * pct / 100
        tick:SetOpacity(reached and 1 or I.tick_unreached)
        tick:DrawAtAnchor(tx, y0 + bar[2] + bar[4] / 2, "center")
        text(fonts.percent, pct .. "%", tx, y0 + I.percent_y, "center", reached and col.text or col.grey)
    end
    tick:SetOpacity(1)
    drawBadge(c.status, x0 + I.badge[1], y0 + I.badge[2], I.badge[3], 1, I.assisted_scale)
end

-- the chosen entry's panel; none mid-hop
local function drawPanel(alpha)
    if alpha <= 0 or (hop ~= nil and not hop.swapped) then return end
    local e = entries[cur + 1]
    if e == nil or e.kind == "none" then return end
    if e.kind == "tower" then
        if chosen ~= nil and chosen.lock ~= nil then drawUnlockPanel(chosen, alpha) else drawInfo(alpha) end
    else
        drawEntryPanel(e, alpha)
    end
end

-- ==== Confirm menu ====
local function confirmItems()
    if EM.on() then return { "back", "settings", "challenge" } end
    return { "back", "settings", "customize", "challenge" }
end

local function openConfirm()
    local items = confirmItems()
    local tw, th = tex.planks.title.Width, tex.planks.title.Height
    local ow, oh = tex.planks.option.Width, tex.planks.option.Height
    local top = CONF.title_y
    local signs = { { w = tw, h = th, cx = CONF.center_x, cy = top, from = top - SIGNS.drop_px, start = 0, phase = SIGNS.title_phase, pose = {} } }
    local total = CONF.option_slots * ow + (CONF.option_slots - 1) * CONF.option_gap
    for i, id in ipairs(items) do
        local slot = CONF.option_slot[id]
        signs[i + 1] = { id = id, w = ow, h = oh, cx = CONF.center_x - total / 2 + (slot - 0.5) * ow + (slot - 1) * CONF.option_gap,
                         cy = top + th / 2 + CONF.rope_length + oh / 2, from = top,
                         start = SIGNS.fall_s + SIGNS.first_option_delay_s + (i - 1) * SIGNS.stagger_s, phase = SIGNS.option_phase_step * i, pose = {} }
    end
    confirm = { items = items, pos = 1, t = 0, closing = nil, signs = signs }
end

-- y offset from the landed place; returns dy, landed (nil: not started)
local function signDrop(s, t)
    local u = t - s.start
    if u < 0 then return nil end
    if u < SIGNS.fall_s then
        local k = u / SIGNS.fall_s
        return (s.from - s.cy) * (1 - k * k), false
    end
    u = u - SIGNS.fall_s
    local b = SIGNS.bounce
    return b.amplitude_px * math.sin(u * b.rad_per_s) * math.exp(-u * b.decay_per_s), true
end

-- u: sec since landing; swing decays into the idle sway
local function signPose(s, t, u)
    local q, ph = s.pose, s.phase
    local settle = math.min(1, u / SIGNS.settle_s)
    local sw, a, x, y = SIGNS.swing, SIGNS.sway.angle, SIGNS.sway.x, SIGNS.sway.y[1]
    local swing = sw.amplitude_deg * math.sin(u * sw.rad_per_s + ph) * math.exp(-u * sw.decay_per_s)
    q.angle = swing + settle * (a[1].amplitude * math.sin(t * a[1].rad_per_s + ph * a[1].phase_scale) + a[2].amplitude * math.sin(t * a[2].rad_per_s + ph * a[2].phase_scale))
    q.x = s.cx + swing * sw.x_px_per_deg + settle * (x[1].amplitude * math.sin(t * x[1].rad_per_s + ph * x[1].phase_scale) + x[2].amplitude * math.sin(t * x[2].rad_per_s + ph * x[2].phase_scale))
    q.y = s.cy + settle * y.amplitude * math.sin(t * y.rad_per_s + ph * y.phase_scale)
    return q
end

local function at(q, dx, dy)
    return q.x + dx * q.c + dy * q.s, q.y - dx * q.s + dy * q.c
end

local function drawRope(x0, y0, x1, y1)
    local dx, dy = x1 - x0, y1 - y0
    local len = math.sqrt(dx * dx + dy * dy)
    if len < 1 then return end
    local rope = tex.planks.rope
    rope:SetScale(1, len / rope.Height)
    rope:SetRotation(math.deg(math.atan(dx, dy)))
    rope:DrawAtAnchor((x0 + x1) / 2, (y0 + y1) / 2, "center")
end

local function drawConfirm()
    local c = confirm
    local t = c.t
    local k = c.closing ~= nil and math.min(1, c.closing / SIGNS.close_s) or 0
    local title = c.signs[1]
    local rise = (title.from - title.cy) * k * k
    local pk = tex.planks
    pk.veil:SetScale(CONF.veil_scale.x, CONF.veil_scale.y)
    pk.veil:SetOpacity(CONF.veil_opacity * math.min(1, t / SIGNS.fall_s) * (1 - k))
    pk.veil:Draw(0, 0)

    -- poses; options follow the title sign
    local poses = {}
    for i, s in ipairs(c.signs) do
        local dy, landed = signDrop(s, t)
        if dy ~= nil then
            local q = signPose(s, t, landed and (t - s.start - SIGNS.fall_s) or 0)
            if i > 1 then
                q.x = q.x + (poses[1].x - title.cx)
                q.y = q.y + (poses[1].y - title.cy)
            end
            q.y = q.y + dy + rise
            local rad = math.rad(q.angle)
            q.s, q.c = math.sin(rad), math.cos(rad)
            poses[i] = q
        end
    end
    local tq = poses[1]
    if tq == nil then return end

    -- ropes: title from the screen top, options from the title's bottom holes
    local hx0, hy = CONF.hole_x, CONF.hole_y
    local thx = title.w / 2 - hx0
    local tlx, tly = at(tq, -thx, -title.h / 2 + hy)
    local trx, tr_y = at(tq, thx, -title.h / 2 + hy)
    drawRope(title.cx - thx, CONF.rope_top_y, tlx, tly)
    drawRope(title.cx + thx, CONF.rope_top_y, trx, tr_y)
    local knot = pk.knot
    knot:SetRotation(0)
    for i = 2, #c.signs do
        local s, q = c.signs[i], poses[i]
        if q ~= nil then
            local hx = s.w / 2 - hx0
            for _, side in ipairs({ -1, 1 }) do
                local ax, ay = at(tq, side * hx + (s.cx - title.cx), title.h / 2 - hy)
                local bx, by = at(q, side * hx, -s.h / 2 + hy)
                drawRope(ax, ay, bx, by)
            end
        end
    end

    -- option signs, then the title sign over them
    for i = 2, #c.signs do
        local s, q = c.signs[i], poses[i]
        if q ~= nil then
            local picked = c.items[c.pos] == s.id
            if picked then
                pk.frame:SetScale(1, 1)
                pk.frame:SetRotation(q.angle)
                local fp = Animation.frame_pulse
                pk.frame:SetOpacity(fp.opacity_base + fp.opacity_range * math.sin(clock * fp.rad_per_s))
                pk.frame:DrawAtAnchor(q.x, q.y, "center")
                pk.frame:SetRotation(0)
            end
            local shade = picked and 1 or CONF.unchosen_shade
            pk.option:SetColor(shade, shade, shade)
            pk.option:SetRotation(q.angle)
            pk.option:DrawAtAnchor(q.x, q.y, "center")
            local button = tex.buttons[s.id]
            local fit = math.min(1, (s.w - 2 * CONF.button_pad_x) / button.Width, (s.h - CONF.button_pad_top - CONF.button_pad_bottom) / button.Height)
            local bx, by = at(q, 0, (CONF.button_pad_top - CONF.button_pad_bottom) / 2)
            button:SetScale(fit, fit)
            button:SetColor(shade, shade, shade)
            button:SetRotation(q.angle)
            button:DrawAtAnchor(bx, by, "center")
            local hx = s.w / 2 - hx0
            for _, side in ipairs({ -1, 1 }) do
                local kx, ky = at(q, side * hx, -s.h / 2 + hy)
                knot:DrawAtAnchor(kx, ky, "center")
            end
        end
    end
    pk.title:SetRotation(tq.angle)
    pk.title:DrawAtAnchor(tq.x, tq.y, "center")
    knot:DrawAtAnchor(tlx, tly, "center")
    knot:DrawAtAnchor(trx, tr_y, "center")
    for i = 2, #c.signs do
        local s = c.signs[i]
        if poses[i] ~= nil then
            for _, side in ipairs({ -1, 1 }) do
                local kx, ky = at(tq, side * (s.w / 2 - hx0) + (s.cx - title.cx), title.h / 2 - hy)
                knot:DrawAtAnchor(kx, ky, "center")
            end
        end
    end

    -- question, rotated with the sign
    local f = fonts.confirm
    local x, y = at(tq, 0, math.floor((f.BoxHeight - math.ceil(f.LineHeight)) / 2) - 1)
    f:Draw(skinString("TOWERSELECT_CONFIRM", "Challenge the Tower?"), x, y, col.sign, col.signOutline, 1, 1, title.w - CONF.title_text_inset, "center", 0, tq.angle)
end

-- returns "play" once a tower is mounted
local function updateConfirm()
    local c = confirm
    c.t = c.t + fps.deltaTime
    if c.closing ~= nil then
        c.closing = c.closing + fps.deltaTime
        if c.closing >= SIGNS.close_s then confirm = nil end
        return nil
    end
    local falling = false
    for i, s in ipairs(c.signs) do
        if not s.landed then
            if c.t - s.start >= SIGNS.fall_s then
                s.landed = true
                if snd.planks[i] ~= nil then snd.planks[i]:Play() end
            else
                falling = true
            end
        end
    end

    local nav = NavInput.p[1]
    if nav.cancel() then
        shared("Cancel")
        c.closing = 0
        return nil
    end
    if falling then return nil end
    if nav.right() then
        c.pos = c.pos % #c.items + 1
        shared("Move")
    elseif nav.left() then
        c.pos = (c.pos - 2) % #c.items + 1
        shared("Move")
    elseif nav.decide() then
        local id = c.items[c.pos]
        if id == "back" then
            shared("Cancel")
            c.closing = 0
        elseif id == "settings" then
            if act.mod_select_dialog ~= nil then act.mod_select_dialog:Activate(0) end
            shared("Decide")
        elseif id == "customize" then
            if act.customize_dialog ~= nil then act.customize_dialog:Activate(0) end
            shared("Decide")
        elseif id == "challenge" then
            if chosen ~= nil and chosen.node ~= nil and chosen.node:MountIfNotLocked(5) then
                shared("SongDecide")
                return "play"
            end
            shared("Error")
        end
    end
    return nil
end

-- ==== Moving between entries and pages ====
-- before a page change: the row and camera it leaves
local function snapshot() return { list = entries, base = base, v = vcur, px = camPx() } end

-- the camera rises, travels dir across, and comes down on the new page's cursor
local function startHop(snap, dir)
    scroll, scrollV = 0, 0
    local toPx = snap.px + dir * HOP.travel * WORLD.spacing
    base = toPx - vcur * WORLD.spacing
    hop = { t = 0, old = snap.list, oldBase = snap.base, oldV = snap.v, fromPx = snap.px, toPx = toPx, swapped = false }
end

local function move(d)
    if songlist == nil or hop ~= nil then return end
    if atRoot() then
        if d > 0 then
            local sel = songlist:GetSelectedSongNode()
            if onBack then onBack = false; songlist:Move(1)
            elseif sel ~= nil and sel.IsRandom then onBack = true
            else songlist:Move(1) end
        else
            if onBack then onBack = false
            elseif cur == 0 then songlist:Move(-1); onBack = true
            else songlist:Move(-1) end
        end
    else
        songlist:Move(d)
    end
    scroll = math.max(-MAX_SCROLL, math.min(MAX_SCROLL, scroll - stepTo(cursorIndex())))
    shared("Skip")
end

local function openFolder(node)
    local snap = snapshot()
    if not songlist:OpenFolder() then return false end
    path[#path + 1] = node.Title
    onBack = false
    -- where it was left, else past the back box onto the first entry
    if not folderFocus:restore(songlist, node) and pageShape() > 2 then songlist:Move(1) end
    refresh(true)
    startHop(snap, 1)
    return true
end

local function closeFolder()
    if songlist == nil or atRoot() then return false end
    local snap = snapshot()
    folderFocus:remember(songlist)
    if not songlist:CloseFolder() then return false end
    path[#path] = nil
    onBack = false
    refresh(true)
    startHop(snap, -1)
    return true
end

-- a random unlocked tower under the box: the camera goes to it, opening folders on the way
local function goRandom(node)
    local pick = songlist:GetRandomNodeInFolder(node, true)
    if pick == nil then return false end
    local uid = pick.UniqueId
    local snap = snapshot()
    local opened = false
    for _ = 1, 8 do
        local n = pageShape()
        local found, folder = nil, nil
        for k = 0, n - 1 do
            local c = songlist:GetSongNodeAtOffset(k)
            if c ~= nil and c.IsSong and c.UniqueId == uid then found = k; break end
            if folder == nil and c ~= nil and c.IsFolder and holds(c, uid) then folder = k end
        end
        if found ~= nil then
            onBack = false
            songlist:Move(found)
            break
        end
        if folder == nil then break end
        local f = songlist:GetSongNodeAtOffset(folder)
        songlist:Move(folder)
        if not songlist:OpenFolder() then break end
        path[#path + 1] = f.Title
        opened = true
    end
    if opened then
        refresh(true)
        startHop(snap, 1)
    else
        scroll = scroll - stepTo(cursorIndex())
    end
    return true
end

local function startEnter()
    state = "enter"
    T = 0
    previewStop()
end

local function startLeave()
    state = "leave"
    confirm = nil
    if onBack then onBack = false; stepTo(cursorIndex()) end
    previewStop()
end

-- a met condition unlocks (or buys) through confirm_dialog; else the panel shakes
local function tryUnlock()
    local info = chosen ~= nil and chosen.unlock or nil
    if info ~= nil and info.met and UnlockInfo.unlock(act.confirm_dialog, chosen.node, info, 0) then
        shared("Decide")
        unlockPending = true
    else
        shared("Error")
        refused = clock
    end
end

-- ==== Player ====
local function drawPlayer()
    local L, A = Layout.player, Animation.puchi
    NAMEPLATE:DrawPlayerNameplate(L.x, L.y, 255, 0)
    if chara ~= nil then
        chara:Update(CHARACTER.ANIM_MENU_NORMAL, true)
        chara:DrawAtAnchor(L.x + L.chara_dx, L.y + L.chara_dy, CHARACTER.ANIM_MENU_NORMAL, "bottom", 1, 1, 255)
    end
    local puchi = GetSaveFile(0):GetPuchichara()
    if puchi ~= nil and puchi.tx ~= nil and puchi.tx.Loaded then
        local frameW = math.floor(puchi.tx.Width / A.frames)
        local frame = math.floor(clock / A.frame_cycle_s * A.frames) % A.frames
        local bob = math.sin(2 * math.pi * clock / A.float_period_s) * A.float_px
        puchi.tx:SetScale(1, 1)
        puchi.tx:DrawRectAtAnchor(L.x + L.puchi_dx, L.y + bob, frame * frameW, 0, frameW, puchi.tx.Height, "bottom")
    end
    if modicons ~= nil then modicons:Draw(L.x, L.y + L.modicons_dy, 0, "menu", 255) end
end

-- ==== Stage callbacks ====
function draw()
    if tex.clouds == nil then return end
    local list, org, cam, picked = view()
    local rise = cameraRise() + hopRise()
    drawWorld(list, org, cam, picked, rise)
    drawModes(cameraRise())
    if state ~= "modes" and songlist == nil then
        text(fonts.notice, "Songlist is currently enumerating or unavailable.", Layout.notice[1], Layout.notice[2], "center", col.text)
    end
    local a = (state == "select") and 1 or (state == "modes" and 0 or boxAt(T))
    local listA = a * (1 - 0.7 * hopRise() / HOP.rise)
    drawList(list, org, cam, picked, listA)
    drawCrumb(a)
    drawPanel(a)
    drawPlayer()
    if confirm ~= nil then drawConfirm() end
    if sc ~= nil and state == "select" then
        local SC = Layout.shortcuts
        if confirm == nil then sc:drawHelper(SC.helper[1], SC.helper[2], a) end
        -- non-1x speed: no record
        sc:drawSpeed(SC.speed[1], SC.speed[2], chosen ~= nil and chosen.bpm or nil, a, skinString("TOWERSELECT_NOT_RECORDED", "Not recorded"))
    end
    for _, d in pairs(act) do
        if d ~= nil and d.IsActive then d:Draw() end
    end
    if sc ~= nil then sc:draw() end
end

local function updateModes(nav)
    if nav.right() then
        focus = focus % 3 + 1
        shared("Move")
    elseif nav.left() then
        focus = (focus - 2) % 3 + 1
        shared("Move")
    elseif nav.down ~= nil and nav.down() and focus ~= 3 then
        focus = 3
        shared("Move")
    elseif nav.up ~= nil and nav.up() and focus == 3 then
        focus = 1
        shared("Move")
    elseif nav.decide() then
        if focus == 1 then
            shared("Decide")
            startEnter()
        elseif focus == 2 then
            refused = clock
            shared("Error")
        else
            shared("Cancel")
            return Exit("title", nil, "tower_gate_back")
        end
    elseif nav.cancel() then
        shared("Cancel")
        return Exit("title", nil, "tower_gate_back")
    end
end

-- song select shortcuts; true when the help panel opens
local function shortcuts()
    if sc:pressed("help") then sc:open(); return true end
    if sc:pressed("auto_p1") then
        CONFIG:SetAutoStatus(0, not CONFIG:GetAutoStatus(0))
        shared("Decide")
    end
    for _, s in ipairs({ { "speed_down", -1 }, { "speed_up", 1 } }) do
        if sc:pressed(s[1]) then
            preview.speed = Shortcuts.stepSpeed(s[2])
            if preview.node ~= nil then preview.demo = math.floor(preview.node.DemoStart / preview.speed) end
        end
    end
    return false
end

local function updateSelect(nav)
    if shortcuts() then return end
    if songlist == nil then
        if nav.cancel() then shared("Cancel"); startLeave() end
        return
    end
    if hop ~= nil then holdDir = 0; return end
    -- held: the first repeat after hold_delay_s, then one every hold_repeat_s
    if holdDir ~= 0 then
        local still = (holdDir > 0 and (nav.rightPressing() or nav.downPressing())) or (holdDir < 0 and (nav.leftPressing() or nav.upPressing()))
        if not still then
            holdDir = 0
        else
            holdT = holdT - fps.deltaTime
            if holdT <= 0 then holdT = holdT + Animation.hold_repeat_s; move(holdDir) end
        end
    end
    if nav.right() or nav.down() then
        move(1); holdDir, holdT = 1, Animation.hold_delay_s
    elseif nav.left() or nav.up() then
        move(-1); holdDir, holdT = -1, Animation.hold_delay_s
    elseif nav.decide() then
        local e = entries[cur + 1]
        if e == nil then return end
        if e.toModes then
            shared("Cancel")
            startLeave()
        elseif e.kind == "tower" then
            if e.lock ~= nil then tryUnlock()
            else openConfirm(); shared("Decide") end
        elseif e.kind == "folder" then
            shared(openFolder(e.node) and "Decide" or "Error")
        elseif e.kind == "random" then
            shared(goRandom(e.node) and "Decide" or "Error")
        elseif e.kind == "back" then
            shared(closeFolder() and "Cancel" or "Error")
        end
    elseif nav.cancel() then
        shared("Cancel")
        if not closeFolder() then startLeave() end
    end
end

function update()
    local dt = fps.deltaTime
    clock = clock + dt
    if sc ~= nil then sc:tick() end
    scrollUpdate(dt)
    if hop ~= nil then
        hop.t = hop.t + dt
        if not hop.swapped and hop.t >= HOP.seconds / 2 then hop.swapped = true end
        if hop.t >= HOP.seconds then hop = nil end
    end
    if confirm ~= nil or state == "select" then
        -- a grayed or blurred tower plays no preview
        local node = (chosen ~= nil and not (chosen.lock ~= nil and chosen.lock > 0)) and chosen.node or nil
        previewFor(node)
    end
    previewUpdate(dt)

    local busy = false
    for _, d in pairs(act) do
        if d ~= nil and d.IsActive then d:Update(); busy = true end
    end
    if busy then holdDir = 0; return end
    -- after an unlock or a purchase: the tower may be open now
    if unlockPending then unlockPending = false; refresh() end
    if sc ~= nil and sc:update() then return end

    local nav = NavInput.p[1]
    if state == "enter" then
        local prev = T
        T = math.min(ENTER["end"], T + dt)
        if prev < ENTER.box[1] and T >= ENTER.box[1] then play("box") end
        if nav.decide() then T = ENTER["end"] end
        if T >= ENTER["end"] then state = "select" end
        return
    elseif state == "leave" then
        T = math.max(0, T - dt * ENTER.leave_speed)
        if T <= 0 then state = "modes" end
        return
    end
    if confirm ~= nil then
        holdDir = 0
        if updateConfirm() == "play" then
            backFromPlay = true
            return Exit("play", nil)
        end
        return
    end
    if state == "modes" then return updateModes(nav) end
    return updateSelect(nav)
end

local function loadTextures()
    local function t(path) local x = TEXTURE:CreateTexture(path); tex[#tex + 1] = x; return x end
    tex.skyBase = t("Textures/World/sky_base.png")
    tex.clouds = t("Textures/World/clouds.png")
    tex.trees = t("Textures/World/trees.png")
    for _, x in ipairs({ tex.skyBase, tex.clouds, tex.trees }) do x:SetWrapMode("repeat") end
    tex.marker = t("Textures/marker.png")
    tex.hover = t("Textures/Box/tag_hover.png")
    tex.ground = t("Textures/World/ground.png")
    tex.ground:SetWrapMode("repeat")
    tex.shadow = t("Textures/World/shadow.png")
    tex.paper = t("Textures/Modes/paper.png")
    tex.picture = t("Textures/Modes/picture.png")
    tex.infoBox = t("Textures/Box/info_box.png")
    tex.infoTint = t("Textures/Box/info_tint.png")
    tex.pills = { sweet = t("Textures/Box/pill_sweet.png"), spicy = t("Textures/Box/pill_spicy.png") }
    tex.fillSweet = t("Textures/Box/bar_fill_sweet.png")
    tex.fillSpicy = t("Textures/Box/bar_fill_spicy.png")
    tex.tick = t("Textures/Box/bar_tick.png")
    tex.tag = t("Textures/Box/tag.png")
    tex.tagSub = t("Textures/Box/tag_sub.png")
    tex.tagStrip = t("Textures/Box/tag_strip.png")
    tex.ranks = t("Textures/Badges/ranks.png")
    tex.assisted = t("Textures/Badges/assisted.png")
    tex.disc = t("Textures/icon_disc.png")
    tex.rainbow = t("Textures/icon_rainbow.png")
    tex.icons = { back = t("Textures/icon_back.png"), folder = t("Textures/icon_folder.png"), random = t("Textures/icon_random.png") }
    tex.digits, tex.digitFills = {}, {}
    for i = 0, 9 do
        tex.digits[i] = t("Textures/Digits/bar_" .. i .. ".png")
        tex.digitFills[i] = t("Textures/Digits/bar_fill_" .. i .. ".png")
    end
    tex.plus = t("Textures/Digits/bar_plus.png")
    tex.plusFill = t("Textures/Digits/bar_fill_plus.png")
    tex.planks = {
        title = t("Textures/Confirm/plank_title.png"),
        option = t("Textures/Confirm/plank_option.png"),
        rope = t("Textures/Confirm/rope.png"),
        knot = t("Textures/Confirm/knot.png"),
        frame = t("Textures/Confirm/frame.png"),
        veil = t("Textures/Confirm/veil.png"),
    }
    tex.buttons = {}
    for _, id in ipairs({ "back", "settings", "customize", "challenge" }) do
        tex.buttons[id] = t("Textures/Confirm/option_" .. id .. ".png")
    end
    tex.padlock = { [0] = t("Textures/Unlock/padlock_0.png"), [1] = t("Textures/Unlock/padlock_1.png") }
end

local function loadFonts()
    local F = Layout.fonts
    for key, size in pairs({ title = F.title, subtitle = F.subtitle, charter = F.charter, label = F.label,
        score = F.score, best = F.best, floorCount = F.floor_count, length = F.length, floorTotal = F.floor_total, percent = F.percent, tag = F.tag,
        row = F.row, rowName = F.row_name, rowSub = F.row_sub, crumb = F.crumb, crumbSub = F.crumb_sub,
        panelName = F.panel_name, panelLabel = F.panel_label, panelLine = F.panel_line, panelLineSmall = F.panel_line_small,
        panelStatus = F.panel_status, panelValue = F.panel_value,
        confirm = F.confirm, paperTitle = F.paper_title, paperText = F.paper_text, notice = F.notice }) do
        fonts[key] = TEXT:CreateGlyphCached(size)
    end
    local C = Layout.colors
    local function rgb(r, g, b) return COLOR:CreateColorFromRGBA(math.floor(r + 0.5), math.floor(g + 0.5), math.floor(b + 0.5), 255) end
    col.clear = COLOR:CreateColorFromRGBA(0, 0, 0, 0)
    col.text = Config.color(C.text)
    col.grey = Config.color(C.grey)
    col.paperInk = Config.color(C.paper_ink)
    col.sign = Config.color(CONF.sign_color)
    col.signOutline = Config.color(CONF.sign_outline_color)
    col.readyInk = Config.color(C.ready_ink)
    col.notMetInk = Config.color(C.not_met_ink)
    local u, b = WORLD.unchosen_shade, UNL.tint_blurred
    col.white = rgb(255, 255, 255)
    col.unchosen = rgb(255 * u, 255 * u, 255 * u)
    col.blurred = rgb(255 * b[1], 255 * b[2], 255 * b[3])
    col.blurredUnchosen = rgb(255 * b[1] * u, 255 * b[2] * u, 255 * b[3] * u)
    local k = MODES.unfocused_shade
    col.paperInkDim = rgb(C.paper_ink[1] * k, C.paper_ink[2] * k, C.paper_ink[3] * k)
end

function activate()
    CONFIG.PlayerCount = 1
    if not backFromPlay then CONFIG.SongSpeed = 20 end   -- may be changed by other modes; kept after a tower play

    clock, T, focus, state, refused = 0, 0, 1, "modes", -100
    if backFromPlay then state, T, backFromPlay = "select", ENTER["end"], false end
    scroll, scrollV, confirm, hop, base, vcur, holdDir = 0, 0, nil, nil, 0, 0, 0
    art = TowerArt.load()
    art:preload("Day")
    towerFit = {}
    preloadTowers()
    loadTextures()
    loadFonts()
    loadSounds()
    grey = GRADIENT:Create(Config.plain(Layout.colors.grey_ramp), 1)
    chara = CHARACTER:GetPlayerCharacter(0)
    if chara ~= nil then
        -- still pose: one update picks the first frame, no later updates
        chara:LoadAnimation(CHARACTER.ANIM_GAME_TOWER_CLIMBING)
        chara:SetAnimationCyclesFromBPM(CHARACTER.ANIM_GAME_TOWER_CLIMBING, 120)
        chara:ResetAnimationCounter(CHARACTER.ANIM_GAME_TOWER_CLIMBING)
        chara:Update(CHARACTER.ANIM_GAME_TOWER_CLIMBING)
        chara:LoadAnimation(CHARACTER.ANIM_MENU_NORMAL)
    end
    act.customize_dialog = ACTIVITY:GetActivity("customize_dialog")
    act.mod_select_dialog = ACTIVITY:GetActivity("mod_select_dialog")
    act.confirm_dialog = ACTIVITY:GetActivity("confirm_dialog")
    unlockPending = false
    modicons = ROACTIVITY:GetROActivity("modicons")
    if modicons ~= nil then modicons:Activate() end
    sc = Shortcuts.new{ ids = { "help", "auto_p1", "speed_down", "speed_up" }, nav = NavInput.p[1],
        disabled = function(id) return id == "auto_p1" and EM.on() end }
    refresh(true)
end

function deactivate()
    if sc ~= nil then sc:dispose(); sc = nil end
    previewStop()
    local ps = SHARED:GetSharedSound("presound")
    if ps ~= nil then ps:Stop() end
    SHARED:SetSharedString("presound_path", "")
    if chara ~= nil then
        pcall(function() chara:DisposeAnimation(CHARACTER.ANIM_GAME_TOWER_CLIMBING) end)
        pcall(function() chara:DisposeAnimation(CHARACTER.ANIM_MENU_NORMAL) end)
    end
    if modicons ~= nil then modicons:Deactivate(); modicons = nil end
    chara = nil
    if grey ~= nil then grey:Dispose(); grey = nil end
    if art ~= nil then art:dispose(); art = nil end
    for _, t in ipairs(tex) do pcall(function() t:Dispose() end) end
    tex = {}
    for _, s in ipairs(snd.planks or {}) do s:Dispose() end
    snd.planks = nil
    for _, s in pairs(snd) do s:Dispose() end
    snd = {}
    for _, f in pairs(fonts) do f:Dispose() end
    fonts = {}
    act = {}
    confirm, chosen, hop = nil, nil, nil
end

function onStart()
end

function afterSongEnum()
    local settings = GenerateSongListSettings()
    settings:SetTreeSongPredicate(function(node) return node:GetChart(5) ~= nil end)
    settings:SetTreeFolderPredicate(function(folder, depth) return depth == 0 and folder.Genre == "太鼓タワー" end)
    settings:SetMandatoryDifficultyList({ 5 })
    settings:SetExcludedGenreFolders({ "Favorite", "最近遊んだ曲", "SearchD", "SearchT" })
    settings.FlattenOpenedFolders = false
    settings.AppendMainRandomBox = true
    songlist = RequestSongList(settings)
    path, onBack = {}, false
    folderFocus:clear()
    preloadTowers()
    if tex.clouds ~= nil then refresh(true) end
end

function onDestroy()
end
