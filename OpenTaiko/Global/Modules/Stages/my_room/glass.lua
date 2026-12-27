---@diagnostic disable: undefined-global, undefined-field, lowercase-global, need-check-nil
-- glass and lit screens of the room

local Glass = {}

local max, min, abs, floor, sin, cos = math.max, math.min, math.abs, math.floor, math.sin, math.cos

-- by quality. pictures: mirror pictures at once, shift: their size (0 full, 1 half)
-- least: smallest height on screen in pixels
-- half: a new picture every second frame while the camera stands
local LEVELS = {
    [0] = { pictures = 0 },
    [1] = { pictures = 1, shift = 1, least = 40, half = true, panes = true, tank = true, screens = true },
    [2] = { pictures = 2, shift = 0, least = 24, panes = true, tank = true, clear = true, screens = true, lamps = true },
    [3] = { pictures = 2, shift = 0, least = 16, panes = true, tank = true, clear = true, screens = true, lamps = true },
}

-- mirror.glb in model units; z: over 0.02 world units before its own glass (clip plane 0.02 behind)
local MIRROR = { id = "mirror", x = 0.188, y0 = 0.03, y1 = 0.858, z = -0.0222 }
local MIRROR_TINT = { 0.92, 0.97, 0.98 }
-- without a picture: floor below, room and sky above
local PLAIN_LOW, PLAIN_HIGH = { 0.44, 0.40, 0.36 }, { 0.56, 0.74, 0.77 }
-- fishtank.glb in model units: sand top and water top
local TANK = { id = "fishtank", y0 = 0.342, y1 = 1.312 }
local PANE = { day = 0.13, night = 0.06, tint = { 0.93, 0.97, 1.0 } }
local POSTER = 0.045
local ACTOR_TAG = 41           -- as in look.lua

-- two slanted streaks, at: along and up in units
local STREAKS = [[
float streaks(vec2 at, float move){
    float q = at.x + at.y * .55 + move;
    return smoothstep(.30, .33, q) * (1. - smoothstep(.52, .55, q)) + .6 * smoothstep(.60, .62, q) * (1. - smoothstep(.68, .70, q));
}
]]

local PICTURE = [[
    vec2 at = screenUv(), side = s.uv - .5, room = (.5 - abs(side)) * uSize.xy;
    float near = min(room.x, room.y), rim = 1. - smoothstep(uSize.z - .004, uSize.z, near);
    // offset at the cut edge
    if (rim > 0.) at += (room.x < room.y ? vec2(sign(side.x), 0.) : vec2(0., sign(side.y))) * rim * uSize.w;
    s.color = mirrorColor(uMirror, at) * uTint * (1. + .25 * rim) + .012 * rim;
    s.emissive = vec3(0.);
]]
local PLAIN = [[
    vec2 at = s.uv * uSize.xy; vec3 eye = normalize(uCam - vWorld);
    float up = 1. - s.uv.y, near = min(min(s.uv.x, 1. - s.uv.x) * uSize.x, min(s.uv.y, 1. - s.uv.y) * uSize.y);
    float rim = 1. - smoothstep(uSize.z - .004, uSize.z, near);
    s.color = mix(uLow, uHigh, up * up) + uHigh * (.35 * streaks(vec2(at.x, uSize.y - at.y), eye.x * .4 + .25) + .4 * rim);
    s.emissive = vec3(0.);
]]
local PANES = [[
    vec2 at = vec2(s.uv.x, 1. - s.uv.y) * uObjSize.xy; vec3 eye = normalize(uCam - vWorld);
    s.color = uSheen.rgb;
    s.opacity = uSheen.a * uObjSize.z * (.35 + streaks(at, eye.x * .6 + uObjSize.w));
]]
local SHELL = [[
    float open = 1. - abs(dot(s.normal, normalize(uCam - vWorld)));
    s.color *= .2;
    s.opacity = clamp(uObjTint.a * (.6 + 2.4 * open * open), 0., 1.);
]]
local SHELL_PLAIN = [[
    float open = 1. - abs(dot(s.normal, normalize(uCam - vWorld)));
    s.color = vec3(.42, .60, .62) * uDay;
    s.opacity = clamp(uObjTint.a * (.3 + 1.8 * open * open), 0., 1.);
]]
-- uBox: sand top, water top, lamp on
local WATER = [[
    float deep = clamp((uBox.y - vWorld.y) / max(uBox.y - uBox.x, 1e-3), 0., 1.);
    vec2 at = vec2(vWorld.x + vWorld.z, vWorld.y);
    float band = sin(at.x * 9. + sin(at.y * 7. + uTime * .9) * 1.4 + uTime * .5) * sin(at.x * 5.3 - at.y * 4. - uTime * .7);
    band = smoothstep(.45, .95, band) * (1. - deep);
    float top = smoothstep(.6, .9, s.normal.y), line = (1. - smoothstep(0., .035, uBox.y - vWorld.y)) * (1. - top);
    s.normal = normalize(s.normal + vec3(sin(vWorld.x * 23. + uTime * 1.7), 0., sin(vWorld.z * 19. - uTime * 1.3)) * .06 * top);
    s.color *= mix(vec3(.55, 1., 1.05), vec3(.12, .85, .85), deep);
    s.opacity = clamp(uObjTint.a * (.85 + .3 * deep + .4 * band + .7 * line), 0., 1.);
    s.emissive = s.color * (.25 * band + .3 * line) + uLamp * uBox.z * (.6 + .4 * (1. - deep) + .5 * band);
]]
-- own lamp, not ObjSetEmissive
local NO_GLOW = "    s.emissive -= s.color * uObjGlow.rgb;\n"
-- high and ultra: refraction; the copied scene has no see-through sprites
local CLEAR = [[
    vec2 bend = vec2(sin(vWorld.y * 14. + uTime * 1.3), sin((vWorld.x - vWorld.z) * 11. - uTime)) * .0011;
    s.color *= .25; s.emissive *= .3 + .3 * band;
    s.opacity = .65;
    seeThrough(exp(-uDark * clamp(waterDepth(), .1, 1.6)), sceneColor(sceneBehind(screenUv() + bend), 0.));
]]

-- ==== screens ====
local SCREENS = [[
float edges(vec2 at){ vec2 e = at * (1. - at); return clamp(pow(max(16. * e.x * e.y, 0.), .2), 0., 1.); }
float lines(float y, float n){ return 1. - .22 * (.5 - .5 * cos(y * n * 6.2832)) * (1. - smoothstep(.25, .5, fwidth(y * n))); }
float spot(vec2 at, vec2 mid, float size){ vec2 d = at - mid; return exp(-dot(d, d) / (size * size)); }
]]
-- tv.glb: screen 0.668 x 0.368 from y 0.078; uAt: place and scale, uFront: its side
local TV_CODE = [[
    vec3 d = (vWorld - uAt.xyz) / uAt.w;
    vec2 at = clamp(vec2(.5 + dot(d.xz, vec2(uFront.y, -uFront.x)) / .668, 1. - (d.y - .078) / .368), 0., 1.);
    if (dot(s.normal.xz, uFront) > .5) {
        float a = spot(at, vec2(.5 + .28 * sin(uTime * .8), .45 + .2 * cos(uTime * 1.1)), .32);
        float b = spot(at, vec2(.5 - .3 * cos(uTime * .5), .6 + .2 * sin(uTime * .7)), .22);
        s.color = (s.color * (1.7 + 1.5 * a + .8 * b) + .4 * a) * (.35 + .65 * edges(at)) * lines(at.y, 60.);
    } else s.color = uBack;
    s.emissive = vec3(0.);
]] .. NO_GLOW
local ARCADE_CODE = [[
    s.color *= 1.75 * (.4 + .6 * edges(s.uv)) * lines(s.uv.y, 72.) * (1. + .04 * sin(uTime * 23.) * sin(uTime * 3.1));
    s.emissive = vec3(0.);
]] .. NO_GLOW
local DESK_CODE = [[
    s.color = mix(uLow, uHigh, .6 * (1. - s.uv.y) + .5 * spot(s.uv, vec2(.7, .3), .4)) * (.5 + .5 * edges(s.uv));
    s.emissive = vec3(0.);
]]
-- screen of computer.glb in model units
local DESK = { x = 181.67, y0 = 68.67, y1 = 271.33, z = 4 }
local LAMPS = {
    computer = { at = { 0, 175, 260 }, r = 0.45, g = 0.68, b = 1.0, intensity = 0.30, range = 2.4 },
    arcade = { at = { 0.95, 1.7, 0 }, r = 1.0, g = 0.72, b = 0.62, intensity = 0.34, range = 2.6 },
    arcade_neon = { at = { 0.95, 1.7, 0 }, r = 0.35, g = 0.85, b = 1.0, intensity = 0.34, range = 2.6 },
    jukebox = { at = { 0, 0.85, 0.75 }, r = 1.0, g = 0.74, b = 0.45, intensity = 0.30, range = 2.4 },
}
local TANK_LAMP = { 0.03, 0.42, 0.80 }        -- linear
local TANK_DARK = { 1.5, 0.36, 0.08 }          -- light lost per unit of water

local world, scene = nil, nil
local level = 0
local set = LEVELS[0]
local mats = {}
local white = nil
local slots = {}               -- { tex, mat, obj, m, keep }
local plain = {}               -- objects of the mirrors without a picture
local mirrors = {}             -- { it, inst, obj, corners, nx, nz, cx, cy, cz, window, size }
local paneObjs = {}
local deskObj = nil            -- lit computer screens
local skyKey = nil
local flat = false             -- no mirrors: the model's own glass shows
local actors = nil             -- characters as a mirror shows them
Glass.addActors = nil          -- function(nx, nz, add): add(x, y, z, w, h, sprite) for each

local function dec(v) return v <= 0.04045 and v / 12.92 or ((v + 0.055) / 1.055) ^ 2.4 end
local function dec3(c, k) return { dec(c[1]) * (k or 1), dec(c[2]) * (k or 1), dec(c[3]) * (k or 1) } end

local function try(fn, ...)
    local ok, v = pcall(fn, ...)
    if ok then return v end
    if debugLog then debugLog("my_room glass: " .. tostring(v)) end
    return nil
end

local function material(name, values)
    if scene.CreateMaterial == nil then return nil end
    values.name = name
    return try(function() return scene:CreateMaterial(values) end)
end

local function newObject()
    local o = scene:NewObject()
    scene:ObjSetLit(o, false)
    if scene.ObjSetCastShadow then scene:ObjSetCastShadow(o, false) end
    return o
end

-- once after World.new; level 0..3
function Glass.setup(w, l)
    world, scene = w, w.scene
    level = max(0, min(3, l or 0))
    set = LEVELS[level]
    mats, slots, plain, mirrors, paneObjs, deskObj, skyKey, actors = {}, {}, {}, {}, {}, nil, nil, nil
    if scene.CreateMaterial == nil or scene.ObjSetMaterial == nil then return end
    flat = scene:GetMode() == "raster_cpu"
    white = world:texIdFor("glass_white")
    scene:RegisterTexture(white, { 0xffffff }, 1, 1)
    local size = { MIRROR.x * 2, MIRROR.y1 - MIRROR.y0, 0.02, 0.004 }
    -- color and opacity: only until the code is built
    mats.plain = material("mirror", { model = "unlit", alphaMode = "opaque", color = PLAIN_HIGH,
        params = { uSize = size, uLow = dec3(PLAIN_LOW), uHigh = dec3(PLAIN_HIGH) },
        code = { globals = STREAKS, surface = PLAIN } })
    if set.pictures > 0 and scene.RenderViewReflect and scene.SetReflectionGpu then
        scene:SetReflectionGpu(true)
        scene:SetReflectionScale(set.shift)
        for i = 1, set.pictures do
            local tex = world:texIdFor("mirror" .. i)
            scene:RegisterTexture(tex, { 0x304048 }, 1, 1)
            local mat = material("mirror" .. i, { model = "unlit", alphaMode = "opaque", color = PLAIN_HIGH,
                params = { uSize = size, uTint = dec3(MIRROR_TINT) }, textures = { uMirror = tex },
                code = { surface = PICTURE } })
            if mat then slots[#slots + 1] = { tex = tex, mat = mat, obj = newObject() } end
        end
    end
    if #slots > 0 then
        actors = newObject()
        scene:ObjSetVisible(actors, false)
        if scene.ObjSetStyleTag then scene:ObjSetStyleTag(actors, ACTOR_TAG) end
    end
    if set.panes then
        mats.pane = material("pane", { model = "unlit", alphaMode = "blend", opacity = 0.05,
            params = { uSheen = { 1, 1, 1, PANE.day }, uObjSize = { 1, 1, 1, 0 } },
            code = { globals = STREAKS, surface = PANES } })
    end
    if set.tank then
        -- medium: without lamps and reflections, uDay instead
        local kind = set.clear and "standard" or "unlit"
        mats.shell = material("tank glass", { model = kind, alphaMode = "blend", roughness = 0.06, specular = 1,
            params = { uDay = 1 }, code = { surface = set.clear and SHELL or SHELL_PLAIN } })
        mats.water = material("tank water", { model = kind, alphaMode = "blend", roughness = 0.12, specular = 0.6, ior = 1.33,
            params = { uBox = { 0, 1, 0 }, uLamp = TANK_LAMP, uDark = TANK_DARK, uDay = 1 },
            code = { surface = WATER .. (set.clear and CLEAR or "    s.color *= uDay * vec3(1.15, .92, .74); s.opacity *= .82;\n") .. NO_GLOW } })
    end
    if set.screens then
        mats.tv = material("tv", { model = "unlit", alphaMode = "opaque", params = { uAt = { 0, 0, 0, 1 }, uFront = { 0, 1 }, uBack = { 0.05, 0.06, 0.065 } },
            code = { globals = SCREENS, surface = TV_CODE } })
        mats.arcade = material("arcade screen", { model = "unlit", alphaMode = "opaque", code = { globals = SCREENS, surface = ARCADE_CODE } })
        mats.desk = material("computer screen", { model = "unlit", alphaMode = "opaque", color = { 0.3, 0.5, 0.75 },
            params = { uLow = dec3({ 0.16, 0.30, 0.52 }), uHigh = dec3({ 0.62, 0.84, 1.0 }) }, code = { globals = SCREENS, surface = DESK_CODE } })
        deskObj = newObject()
        if mats.desk then scene:ObjSetMaterial(deskObj, mats.desk) end
    end
end

-- ==== mirrors ====
-- model point -> world, through the instance pose
local function placer(inst)
    local yr = (inst.yaw or 0) * math.pi / 180
    local c, s, k = cos(yr), sin(yr), inst.scale or 1
    return function(x, y, z) return inst.x + k * (c * x + s * z), inst.y + k * y, inst.z + k * (-s * x + c * z) end, -s, -c
end

local function placeMirror(m)
    local inst = m.inst
    local at, nx, nz = placer(inst)
    local x, z = MIRROR.x, MIRROR.z
    local q = {}
    for i, p in ipairs({ { -x, MIRROR.y0 }, { x, MIRROR.y0 }, { x, MIRROR.y1 }, { -x, MIRROR.y1 } }) do
        q[i] = { at(p[1], p[2], z) }
    end
    m.corners, m.nx, m.nz = q, nx, nz
    m.cx, m.cy, m.cz = at(0, (MIRROR.y0 + MIRROR.y1) * 0.5, z)
end

local function fill(obj, m)
    scene:ObjBegin(obj)
    if m == nil then return end
    local a, b, c, d = m.corners[1], m.corners[2], m.corners[3], m.corners[4]
    scene:ObjAddQuadTex(obj, a[1], a[2], a[3], b[1], b[2], b[3], c[1], c[2], c[3], d[1], d[2], d[3], white, 1, 1, 1.0)
end

-- the part of the screen it covers, 0-1; nil when it cannot be seen
local function window(m)
    local x0, y0, x1, y1 = 1e9, 1e9, -1e9, -1e9
    for _, p in ipairs(m.corners) do
        local x, y, depth = scene:WorldToScreen(p[1], p[2], p[3])
        if depth <= 0.05 then return nil end
        x0, x1, y0, y1 = min(x0, x), max(x1, x), min(y0, y), max(y1, y)
    end
    local w, h = world.RW, world.RH
    x0, x1, y0, y1 = max(0, x0 - 12), min(w, x1 + 12), max(0, y0 - 12), min(h, y1 + 12)
    if x1 - x0 < 8 or y1 - y0 < set.least then return nil end
    return { x0 / w, y0 / h, x1 / w, y1 / h }, (x1 - x0) * (y1 - y0)
end

local function addActor(x, y, z, w, h, sprite) scene:ObjAddSprite(actors, x, y, z, -w, h, sprite, 1, 1) end

local function drawMirrors()
    if #slots == 0 or #mirrors == 0 then return end
    local ex, _, ez = scene:GetCameraPosition()
    local seen = {}
    for _, m in ipairs(mirrors) do
        local dx, dz = ex - m.cx, ez - m.cz
        m.window = nil
        if dx * m.nx + dz * m.nz > 0.05 then m.window, m.size = window(m) end
        if m.window then
            -- 1.4: no switching between mirrors of about one size
            for _, slot in ipairs(slots) do if slot.m == m then m.size = m.size * 1.4 end end
            seen[#seen + 1] = m
        end
    end
    table.sort(seen, function(a, b) return a.size > b.size end)
    local gpu = scene:GetReflectionGpu()
    local free = {}
    for i = 1, gpu and min(#slots, #seen) or 0 do free[seen[i]] = true end
    for _, slot in ipairs(slots) do if slot.m and free[slot.m] then free[slot.m] = nil; slot.keep = true else slot.keep = false end end
    for _, slot in ipairs(slots) do
        local m = slot.keep and slot.m or next(free)
        if m and not slot.keep then free[m] = nil end
        if m ~= slot.m then
            if slot.m then scene:ObjSetVisible(slot.m.obj, true) end
            slot.m = m
            fill(slot.obj, m)
        end
    end
    for _, slot in ipairs(slots) do
        if slot.m then scene:ObjSetVisible(slot.m.obj, false) end
    end
    local sky = world.curSky and world.curSky.hor or { 40, 50, 60 }
    for _, slot in ipairs(slots) do scene:ObjSetVisible(slot.obj, false) end
    for _, slot in ipairs(slots) do
        local m = slot.m
        if m then
            local r = m.window
            -- own frame hidden, the clip plane cuts it
            for _, o in ipairs(m.inst.objs) do scene:ObjSetVisible(o, false) end
            if actors and Glass.addActors then
                scene:ObjBegin(actors)
                Glass.addActors(m.nx, m.nz, addActor)
                scene:ObjSetVisible(world.actorObj, false)
                scene:ObjSetVisible(actors, true)
            end
            scene:SetReflectionWindow(r[1], r[2], r[3], r[4])
            scene:RenderViewReflect(slot.tex, m.cx, m.cy, m.cz, m.nx, 0, m.nz, floor(sky[1]), floor(sky[2]), floor(sky[3]))
            for _, o in ipairs(m.inst.objs) do scene:ObjSetVisible(o, true) end
            if actors then
                scene:ObjSetVisible(world.actorObj, true)
                scene:ObjSetVisible(actors, false)
            end
        end
    end
    scene:SetReflectionWindow(0, 0, 1, 1)
    for _, slot in ipairs(slots) do scene:ObjSetVisible(slot.obj, slot.m ~= nil) end
end

-- ==== after a rebuild ====
local function changedMirrors(room)
    mirrors = {}
    local n, had = 0, {}
    for _, slot in ipairs(slots) do
        if slot.m then had[slot.m.it] = slot end
        slot.m = nil
        fill(slot.obj, nil)
        scene:ObjSetMaterial(slot.obj, slot.mat)
    end
    for _, it in ipairs(not flat and room.furniture or {}) do
        local inst = it.id == MIRROR.id and world._propInst and world._propInst[it] or nil
        if inst then
            local m, slot = { it = it, inst = inst }, had[it]
            placeMirror(m)
            n = n + 1
            plain[n] = plain[n] or newObject()
            m.obj = plain[n]
            fill(m.obj, m)
            scene:ObjSetMaterial(m.obj, mats.plain)
            -- last picture until the next one
            if slot then slot.m = m; fill(slot.obj, m); scene:ObjSetVisible(slot.obj, true) end
            scene:ObjSetVisible(m.obj, slot == nil)
            mirrors[n] = m
        end
    end
    for i = n + 1, #plain do scene:ObjBegin(plain[i]) end
end

local function pane(n, f, y, d, w, h, share, move)
    local o = paneObjs[n] or newObject()
    paneObjs[n] = o
    local cx, cz, hw = f.ax + f.nx * d, f.az + f.nz * d, w * 0.5
    scene:ObjBegin(o)
    scene:ObjAddQuadTex(o, cx - f.tx * hw, y, cz - f.tz * hw, cx + f.tx * hw, y, cz + f.tz * hw,
        cx + f.tx * hw, y + h, cz + f.tz * hw, cx - f.tx * hw, y + h, cz - f.tz * hw, white, 1, 1, 1.0)
    scene:ObjSetMaterial(o, mats.pane)
    scene:ObjSetParam(o, "uObjSize", w, h, share, move)
end

local function changedPanes(room)
    if mats.pane == nil then return end
    local Room = require("room")
    local n, fy = 0, Room.FLOOR_Y
    for _, it in ipairs(room.wallItems or {}) do
        local cat = Room.CATALOG[it.id]
        if cat and cat.window then
            local f, w = room:wallItemFrame(it.id, it.c, it.r), (cat.wallW or 2) * 0.5
            for k = -1, 1, 2 do
                n = n + 1
                local g = { ax = f.ax + f.tx * w * 0.5 * k, az = f.az + f.tz * w * 0.5 * k, nx = f.nx, nz = f.nz, tx = f.tx, tz = f.tz }
                pane(n, g, fy + Room.WIN_Y0, -0.02, w, Room.WIN_Y1 - Room.WIN_Y0, 1, k * 0.06)
            end
        elseif cat and cat.picture then
            n = n + 1
            local f = room:wallItemFrame(it.id, it.c, it.r)
            pane(n, f, fy + Room.MOUNT_Y[Room.wallMountFor(it.id, it.mount)] + 0.07, 0.074, 0.66, 0.66, POSTER / PANE.day, 0)
        end
    end
    for i = n + 1, #paneObjs do scene:ObjBegin(paneObjs[i]) end
end

local function changedTanks(room)
    if mats.water == nil then return end
    for _, it in ipairs(room.furniture or {}) do
        local inst = it.id == TANK.id and world._propInst and world._propInst[it] or nil
        if inst then
            local at = placer(inst)
            local _, y0 = at(0, TANK.y0, 0)
            local _, y1 = at(0, TANK.y1, 0)
            for _, p in ipairs(inst.parts or {}) do
                if p.material == "Glass" and mats.shell then scene:ObjSetMaterial(p.obj, mats.shell)
                elseif p.material == "Water" then
                    scene:ObjSetMaterial(p.obj, mats.water)
                    scene:ObjSetParam(p.obj, "uBox", y0, y1, it.lit == true and 1 or 0)
                end
            end
        end
    end
end

local function changedScreens(room)
    if deskObj == nil then return end
    scene:ObjBegin(deskObj)
    if world._screenObj and mats.arcade then scene:ObjSetMaterial(world._screenObj, mats.arcade) end
    for _, it in ipairs(room.furniture or {}) do
        local inst = world._propInst and world._propInst[it] or nil
        if inst and it.id == "tv" and mats.tv then
            for _, p in ipairs(it.tvOn and inst.parts or {}) do
                if p.material == "metal" then
                    local _, nx, nz = placer(inst)
                    scene:ObjSetMaterial(p.obj, mats.tv)
                    scene:ObjSetParam(p.obj, "uFront", -nx, -nz)
                    scene:ObjSetParam(p.obj, "uAt", inst.x, inst.y, inst.z, inst.scale or 1)
                end
            end
        elseif inst and it.id == "computer" and mats.desk then
            local at = placer(inst)
            local x, q = DESK.x, {}
            for _, p in ipairs({ { x, DESK.y0 }, { -x, DESK.y0 }, { -x, DESK.y1 }, { x, DESK.y1 } }) do
                local n = #q
                q[n + 1], q[n + 2], q[n + 3] = at(p[1], p[2], DESK.z)
            end
            scene:ObjAddQuadTex(deskObj, q[1], q[2], q[3], q[4], q[5], q[6], q[7], q[8], q[9], q[10], q[11], q[12], white, 1, 1, 1.0)
        end
    end
end

-- lights of the screens, for the room's light list
function Glass.lights(w, room)
    local out = {}
    if not set.lamps or w ~= world then return out end
    for _, it in ipairs(room.furniture or {}) do
        local l, inst = LAMPS[it.id], world._propInst and world._propInst[it] or nil
        if l and inst then
            local x, y, z = placer(inst)(l.at[1], l.at[2], l.at[3])
            out[#out + 1] = { x = x, y = y, z = z, r = l.r, g = l.g, b = l.b, intensity = l.intensity, range = l.range }
        end
    end
    return out
end

-- camera of the last picture check; 1e9: draw the next one
local ex, ey, ez, sx, sy, skip = 1e9, 0, 0, 0, 0, false
local function redraw() ex, skip = 1e9, false end
Glass.redraw = redraw

-- after every rebuild of the room
function Glass.changed(w, room)
    if scene == nil or mats.plain == nil or room == nil then return end
    redraw()
    try(changedMirrors, room)
    try(changedPanes, room)
    try(changedTanks, room)
    try(changedScreens, room)
end

local function pictures()
    local ok, err = pcall(drawMirrors)
    if ok then return end
    -- no pictures from now on
    if debugLog then debugLog("my_room mirror: " .. tostring(err)) end
    for _, slot in ipairs(slots) do scene:ObjSetVisible(slot.obj, false) end
    if actors then
        scene:ObjSetVisible(world.actorObj, true)
        scene:ObjSetVisible(actors, false)
    end
    for _, m in ipairs(mirrors) do
        scene:ObjSetVisible(m.obj, true)
        for _, o in ipairs(m.inst.objs) do scene:ObjSetVisible(o, true) end
    end
    slots = {}
end

-- in units and pixels
local STILL, STILL_PX = 0.001, 0.05
local function still()
    if not set.half or #slots == 0 then return false end
    local x, y, z = scene:GetCameraPosition()
    local px, py = scene:WorldToScreen(0, 0, 0)
    local same = abs(x - ex) + abs(y - ey) + abs(z - ez) < STILL and abs(px - sx) + abs(py - sy) < STILL_PX
    ex, ey, ez, sx, sy = x, y, z, px, py
    skip = same and not skip
    return skip
end

-- each frame, before world:render
function Glass.draw(w, room)
    if scene == nil or mats.plain == nil then return end
    local sky, night = world.curSky, world.daynight and world.daynight.nightF or 0
    if sky then
        local h = sky.hor
        local key = floor(h[1]) * 65536 + floor(h[2]) * 256 + floor(h[3]) + night
        if key ~= skyKey then
            skyKey = key
            -- the sky in what has no picture
            local hor = { h[1] / 255, h[2] / 255, h[3] / 255 }
            local a, b, c = PLAIN_HIGH, PANE.tint, 1 - 0.6 * night
            mats.plain:Set("uHigh", dec3({ (a[1] * 2 + hor[1]) / 3, (a[2] * 2 + hor[2]) / 3, (a[3] * 2 + hor[3]) / 3 }, c))
            mats.plain:Set("uLow", dec3(PLAIN_LOW, c))
            for _, m in ipairs({ mats.water, mats.shell }) do m:Set("uDay", 0.62 - 0.3 * night) end
            if mats.pane then
                local v = dec3({ (b[1] * 2 + hor[1]) / 3, (b[2] * 2 + hor[2]) / 3, (b[3] * 2 + hor[3]) / 3 })
                mats.pane:Set("uSheen", { v[1], v[2], v[3], PANE.day + (PANE.night - PANE.day) * night })
            end
        end
    end
    if not still() then pictures() end
end

-- fallback to the cpu renderer
function Glass.drop()
    if scene == nil then return end
    flat = true
    for _, slot in ipairs(slots) do scene:ObjBegin(slot.obj) end
    slots = {}
end

function Glass.dispose()
    -- the scene frees the rest
    world, scene, mats, slots, plain, mirrors, paneObjs, deskObj, actors = nil, nil, {}, {}, {}, {}, {}, nil, nil
end

return Glass
