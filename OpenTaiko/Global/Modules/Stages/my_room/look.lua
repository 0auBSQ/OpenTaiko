---@diagnostic disable: undefined-global, undefined-field, lowercase-global, need-check-nil
-- light of the room and the last picture steps

local Light = require("World.OWM3d.light")
local Bloom = require("World.OWM3d.bloom")

local Look = {}

local max, min, abs, floor = math.max, math.min, math.abs, math.floor
local rad, sin, cos = math.rad, math.sin, math.cos
local dec, enc = Light.dec, Light.enc

local LEVELS = { low = 0, medium = 1, high = 2, ultra = 3 }

-- by quality. tiles: lamp shadow tiles, 6 for a lamp
-- patch: windows with light on the floor
-- windows: lamps behind the windows. most: number of lamps
local BY_LEVEL = {
    [0] = { aa = "fxaa", soft = 0, most = 7 },
    { aa = "fxaa", soft = 1.2, hdr = true, patch = 2 },
    { aa = "fxaa", soft = 1.6, hdr = true, windows = true, tiles = 18, tileSize = 2048, perFrame = 8, lamps = 3, patch = 2,
      ao = { radius = 0.7, strength = 1.3, plain = true }, contact = { length = 0.22, thickness = 0.2, strength = 0.7, plain = true } },
    { aa = "fxaa", soft = 2.0, hdr = true, windows = true, tiles = 36, tileSize = 4096, perFrame = 16, lamps = 6, patch = 2, wide = true,
      ao = { radius = 0.8, strength = 1.4, plain = true }, contact = { length = 0.25, thickness = 0.2, strength = 0.8, plain = true } },
}

-- linear light by hour; yaw and el in degrees, towards the sun
-- lamp: ceiling lamp, point: other lamps, beam: light through the windows, night: 0-1
local KEYS = {
    { h = 0,    yaw = 70, el = 46, night = 1, sun = { 0.016, 0.022, 0.040 }, top = { 0.020, 0.025, 0.044 }, side = { 0.016, 0.020, 0.036 }, low = { 0.010, 0.011, 0.018 },
      lamp = 0, point = 5.5, beam = { 0.24, 0.36, 0.70 } },
    { h = 5,    yaw = 70, el = 46, night = 1, sun = { 0.016, 0.022, 0.040 }, top = { 0.020, 0.025, 0.044 }, side = { 0.016, 0.020, 0.036 }, low = { 0.010, 0.011, 0.018 },
      lamp = 0, point = 5.5, beam = { 0.24, 0.36, 0.70 } },
    { h = 6.5,  yaw = 52, el = 36, night = 0, sun = { 0.64, 0.42, 0.30 }, top = { 0.30, 0.32, 0.42 }, side = { 0.30, 0.28, 0.32 }, low = { 0.22, 0.16, 0.12 },
      lamp = 0.6, point = 3.2, beam = { 3.0, 1.9, 1.2 } },
    { h = 9,    yaw = 55, el = 44, night = 0, sun = { 0.93, 0.92, 0.91 }, top = { 0.39, 0.39, 0.40 }, side = { 0.34, 0.36, 0.40 }, low = { 0.28, 0.22, 0.17 },
      lamp = 0.6, point = 1.6, beam = { 4.0, 3.6, 2.8 } },
    { h = 16,   yaw = 59, el = 46, night = 0, sun = { 0.95, 0.93, 0.90 }, top = { 0.39, 0.39, 0.39 }, side = { 0.34, 0.36, 0.40 }, low = { 0.28, 0.22, 0.17 },
      lamp = 0.6, point = 1.6, beam = { 4.0, 3.5, 2.6 } },
    { h = 18.5, yaw = 54, el = 38, night = 0, sun = { 0.47, 0.32, 0.25 }, top = { 0.22, 0.20, 0.27 }, side = { 0.21, 0.20, 0.27 }, low = { 0.20, 0.12, 0.08 },
      lamp = 1.2, point = 3.6, beam = { 2.0, 1.0, 0.42 } },
    { h = 20.5, yaw = 64, el = 46, night = 1, sun = { 0.016, 0.022, 0.040 }, top = { 0.020, 0.025, 0.044 }, side = { 0.016, 0.020, 0.036 }, low = { 0.010, 0.011, 0.018 },
      lamp = 0, point = 5.5, beam = { 0.24, 0.36, 0.70 } },
    { h = 24,   yaw = 70, el = 46, night = 1, sun = { 0.016, 0.022, 0.040 }, top = { 0.020, 0.025, 0.044 }, side = { 0.016, 0.020, 0.036 }, low = { 0.010, 0.011, 0.018 },
      lamp = 0, point = 5.5, beam = { 0.24, 0.36, 0.70 } },
}
local LOW_SUN = 1.2              -- low by day: no light from the walls on the floor
local CEILING = { 1.0, 0.70, 0.40 }
local LOW_BOX = 0.4              -- low at night: share of the unlit boxes that stays
-- share of the day sun the floor gets from the walls
local FLOOR = { 0.34, 0.20, 0.10 }
local BLOOM, BLOOM_FROM = 0.4, 1.2
local SATURATION, CONTRAST, EXPOSURE = 1.07, 1.12, 1.16
local ACTOR_TAG = 41
local ACTOR_DARK = 0.1           -- players at night without a lamp, linear
local WINDOW_NIGHT = 0.4         -- share of the window lamps at night

local world, room, set = nil, nil, nil
local level = 1
local on = false                 -- linear light runs and this file owns the lights
local now = nil                  -- light of this hour
local sent = {}                  -- values last sent
local lamps = {}                 -- { key, def, light, range, shadow, c, k } of every lamp
local floors = {}                -- floor materials with window light
local bloom = nil
local all = 0                    -- ticks until perFrame counts again

function Look.level() return level end
function Look.on() return on end

local function readLevel()
    local ok, q = pcall(function() return SCENE3D:GetQuality() end)
    return ok and LEVELS[q] or 1
end

local function try(fn, ...)
    local ok, r = pcall(fn, ...)
    if not ok and debugLog then debugLog("my_room light: " .. tostring(r)) end
    return ok and r or nil
end

-- ==== light by hour ====
local function mix(a, b, t)
    if type(a) == "number" then return a + (b - a) * t end
    return { a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t, a[3] + (b[3] - a[3]) * t }
end
local function lightAt(hour)
    for i = 1, #KEYS - 1 do
        local a, b = KEYS[i], KEYS[i + 1]
        if hour <= b.h then
            local t, r = max(0, (hour - a.h) / (b.h - a.h)), {}
            t = t * t * (3 - 2 * t)
            for k in pairs(a) do r[k] = mix(a[k], b[k], t) end
            if level == 0 then for i = 1, 3 do r.sun[i] = r.sun[i] * LOW_SUN end end
            return r
        end
    end
    return KEYS[1]
end

-- ==== hooks ====
-- objects without a material: ambient by direction, rim light
-- tagged sprites: own colours by day, light of the room at night
local HOOKS = {
    { "world", "globals", "uniform vec3 uLookTop, uLookLow, uLookRim, uLookPic, uLookActor;" },
    { "world", "WorldSun", "l += e * (N.y > 0. ? N.y * uLookTop : -N.y * uLookLow);" },
    { "world", "Lit", [[
        float rim = 1. - max(dot(N, normalize(uCam - vWorld)), 0.);
        col += uLookRim * (.035 + .3 * rim * rim * rim * rim) * (.6 + .4 * N.y);
    ]] },
    -- the way back through toneCurve
    { "world", "SpriteFinish", "if (uTag == " .. ACTOR_TAG .. [[) {
        col = base * mix(vec3(1.), min(l + uLookActor.y, 1.), uLookActor.x);
        if (uLookPic.x > 0.) {
            col = pow(col, vec3(1. / uLookPic.y));
            col = max(mix(vec3(dot(col, vec3(.2126, .7152, .0722))), col, 1. / uLookPic.x), 0.) / uLookPic.z;
        }
    }]] },
}

-- ==== last picture steps ====
-- colours up to 1 unchanged, above towards white
-- 0: grade, 1: size of the picture, vignette, saturation, 2: contrast
local CURVE = [[
vec3 toneCurve(vec3 c){
    c *= uToneUser[0].rgb;
    vec2 d = gl_FragCoord.xy / uToneUser[1].xy - .5;
    c *= 1. - uToneUser[1].z * dot(d, d);
    c = max(mix(vec3(dot(c, vec3(.2126, .7152, .0722))), c, uToneUser[1].w), 0.);
    c = pow(c, vec3(uToneUser[2].x));
    float m = max(c.r, max(c.g, c.b));
    if (m <= 1.) return c;
    vec3 hue = c / m;
    return mix(hue, vec3(1.), 1. - 1. / (1. + .07 * (m - 1.)));
}
]]

-- low: the same steps in display values. 0: grade, contrast, 1: saturation, vignette
local GRADE = [[
void main(){
    ivec2 at = ivec2(gl_FragCoord.xy);
    vec3 c = texelFetch(uTex, at, 0).rgb * uUser[0].rgb;
    vec2 d = gl_FragCoord.xy / uRes - .5;
    c *= 1. - uUser[1].y * dot(d, d);
    c = max(mix(vec3(dot(c, vec3(.2126, .7152, .0722))), c, uUser[1].x), 0.);
    frag = vec4(min(pow(c, vec3(uUser[0].w)), 1.), 1.);
}
]]

local function setPicture(scene)
    local caps = try(function() return SCENE3D:GetCaps() end)
    if set.hdr and caps and caps.hdr and scene.SetToneMap then
        try(function()
            scene:SetToneMap({ curve = "custom", source = CURVE })
            scene:SetToneUniform(0, 1, 1, 1, 0)
            scene:SetToneUniform(1, world.RW, world.RH, 0.3, SATURATION)
            scene:SetToneUniform(2, CONTRAST, 0, 0, 0)
            bloom = Bloom.new(scene, { amount = BLOOM, levels = level > 1 and 6 or 3, first = level > 1 and 0.5 or 0.25, from = BLOOM_FROM })
        end)
        world:setDiorama(nil)
        Look.curve = true
    elseif level == 0 then
        world:setDiorama(nil)
        world:setPostShader(GRADE)
        scene:SetPostUniform(1, SATURATION, 0.14, 0, 0)
        Look.grade = true
    else
        world:setDiorama(0, 1.05, 0.2, 0.2)
    end
end

-- 16 bit colours: smoke gets a tint in the small float format
function Look.deepColour()
    if Look.curve then try(function() world.scene:SetToneMap({ alpha = true }) end) end
end

-- ==== setup ====
local function lampShadows(perFrame)
    try(function() world.scene:SetLampShadows({ tiles = set.tiles or 0, size = set.tileSize, perFrame = perFrame, softness = 2, contact = set.wide, lightSize = 0.12 }) end)
end

function Look.setup(w)
    world, level, on = w, readLevel(), false
    set, lamps, floors, sent, bloom, now, all = BY_LEVEL[level], {}, {}, {}, nil, nil, 0
    Look.curve, Look.grade = false, false
    local scene = world.scene
    if scene.CreateLight == nil or scene:GetMode() == "raster_cpu" or not world:setLinearLight(true) then
        world:setDiorama(2.0, 1.1, 0.22, 0.26)
        scene:SetAntialias(true)
        return
    end
    on = true
    world.daynight.interior = true
    setPicture(scene)
    for _, h in ipairs(level > 0 and HOOKS or {}) do try(function() scene:SetStyleHook(h[1], h[2], h[3]) end) end
    try(function() scene:ObjSetStyleTag(world.actorObj, ACTOR_TAG) end)
    world:setShadowFilter(set.soft, 0)
    lampShadows(set.perFrame)
    if set.ao then try(function() scene:SetAmbientOcclusion(set.ao) end) end
    if set.contact then try(function() scene:SetContactShadows(set.contact) end) end
    scene:SetAntialias(set.aa)
    Look.tick(0)
end

-- after the shell: lit walls, every lamp shadow in the next frame
function Look.shell(w, r)
    room = r
    if not on then return end
    local scene = w.scene
    scene:ObjSetLit(w.wallObj, true)
    if set.tiles then all = 2; lampShadows(set.tiles) end
    if level > 0 then scene:ObjSetCastShadow(w.prop3dObj, false) end   -- window bars, on each other
end

-- ==== lamps ====
local GAIN = { window = 0.25, item = 0.9, matrix = 0.35, tank = 0.5, tv = 0.9, lantern = 1.1, lamp = 1 }
local SHADOW = { lamp = 2, lantern = 3, tv = 4 }        -- order of the lamp shadows

local function lampNumbers(d)
    if d.kind == "window" then
        local b = now.beam
        return { b[1], b[2], b[3] }, GAIN.window * mix(1, WINDOW_NIGHT, now.night)
    end
    local c, k = nil, 0
    if d.kind == "ceiling" then c, k = { CEILING[1], CEILING[2], CEILING[3] }, now.lamp
    else c, k = { dec(d.r), dec(d.g), dec(d.b) }, (d.intensity or 1) * now.point * (GAIN[d.kind] or 1) end
    return c, k
end

local function clearLamps()
    for _, l in ipairs(lamps) do l.light:Dispose() end
    lamps = {}
end

local function sendLamp(l)
    local c, k = lampNumbers(l.def)
    if l.k and l.shadow == l.sent and abs(k - l.k) + abs(c[1] - l.c[1]) + abs(c[2] - l.c[2]) + abs(c[3] - l.c[3]) < 0.004 then return end
    l.c, l.k, l.sent = c, k, l.shadow
    l.light:Set({ color = c, intensity = k, shadow = l.shadow, range = k > 0 and l.range or 0.01 })
end

-- light through a window, from a place outside
local BEAM_OUT, BEAM_UP, BEAM_SIDE, BEAM = 3.2, 3.0, 1.1, 5
local function beamFrom(d)
    return { d.ax - d.nx * BEAM_OUT - d.nz * BEAM_SIDE, d.y - 0.1 + BEAM_UP, d.az - d.nz * BEAM_OUT + d.nx * BEAM_SIDE }
end
local function sendPatch()
    local c, s = now.beam, now.sun
    local k = max(0, min(1, (s[2] - 0.35) * 2))
    for _, m in ipairs(floors) do
        m:Set({ uPatch = { c[1] * BEAM, c[2] * BEAM, c[3] * BEAM }, uWalls = { FLOOR[1] * k, FLOOR[2] * k, FLOOR[3] * k } })
    end
end

-- code of the floor materials; furniture does not stop this light
-- src: place outside, on. at: window on the wall, way in. size: half width, sill, top, half bar
local PATCH = [[
float patchLight(vec3 to, vec4 src, vec4 at, vec4 size){
    if (src.w < .5) return 0.;
    vec3 d = to - src.xyz;
    float a = dot(src.xz - at.xy, at.zw), b = dot(to.xz - at.xy, at.zw);
    if (b < 0.) return 0.;
    vec3 q = src.xyz + d * (a / (a - b));
    float u = abs(dot(q.xz - at.xy, vec2(at.w, -at.z))), v = abs(q.y - .5 * (size.y + size.z)), soft = .008 + .01 * b;
    vec2 open = smoothstep(vec2(-soft), vec2(soft), vec2(size.x - u, .5 * (size.z - size.y) - v))
              * smoothstep(vec2(-soft), vec2(soft), vec2(u, v) - size.w);
    float far = dot(d, d);
    return open.x * open.y * max(-d.y, 0.) / (sqrt(far) * (1. + far * .125));
}
]]
local FRAME, BAR = 0.09, 0.035
local function clearPatches()
    for _, m in ipairs(floors) do m:Set({ uSrcA = { 0, 0, 0, 0 }, uSrcB = { 0, 0, 0, 0 } }) end
end
local function addPatch(n, d)
    local from, key = beamFrom(d), n == 1 and "A" or "B"
    for _, m in ipairs(floors) do
        m:Set({ ["uSrc" .. key] = { from[1], from[2], from[3], 1 }, ["uAt" .. key] = { d.ax, d.az, d.nx, d.nz } })
    end
end
-- values for a new floor material; the material comes back through Look.floorMade
function Look.floor(v)
    if not on or not set.patch or v.code then return false end
    local Room = require("room")
    v.params = { uPatch = { 0, 0, 0 }, uWalls = { 0, 0, 0 }, uSrcA = { 0, 0, 0, 0 }, uSrcB = { 0, 0, 0, 0 }, uAtA = { 0, 0, 0, 1 }, uAtB = { 0, 0, 0, 1 },
                 uWindow = { 1 - FRAME, Room.FLOOR_Y + Room.WIN_Y0 + FRAME, Room.FLOOR_Y + Room.WIN_Y1 - FRAME, BAR } }
    v.code = { globals = PATCH, surface = "s.emissive += s.color * (uWalls + uPatch * (patchLight(vWorld, uSrcA, uAtA, uWindow) + patchLight(vWorld, uSrcB, uAtB, uWindow)));" }
    return true
end
function Look.floorMade(m) if m then floors[#floors + 1] = m end end

-- list for the day cycle, empty while the lamps are held here
-- unchanged lamps keep their light object and its shadows
function Look.lights(list)
    if not on then return list end
    local order, old = {}, {}
    for _, l in ipairs(lamps) do old[l.key] = l end
    lamps = {}
    for i, d in ipairs(list) do order[i] = { d = d, k = d.kind == "ceiling" and 1 or SHADOW[d.kind] or 9, i = i } end
    table.sort(order, function(a, b) if a.k ~= b.k then return a.k < b.k end return a.i < b.i end)
    local shadows, patches, used = set.lamps or 0, 0, {}
    clearPatches()
    for _, o in ipairs(order) do
        local d = o.d
        if d.kind == "window" and patches < (set.patch or 0) then patches = patches + 1; addPatch(patches, d) end
        if (d.kind ~= "window" or set.windows) and #lamps < (set.most or 99) then
            local ceiling = d.kind == "ceiling"
            local range = ceiling and max(12, max(room.iw, room.ih) * 1.7) or (d.range or 6) * 1.35
            local shadow = o.k > 1 and o.k < 9 and shadows > 0
            if shadow then shadows = shadows - 1 end
            local key = ("%s %.2f %.2f %.2f %.2f"):format(d.kind, d.x, d.y, d.z, range)
            while used[key] do key = key .. "+" end
            used[key] = true
            local l = old[key]
            old[key] = nil
            if l == nil then l = { key = key, light = world.scene:CreateLight({ position = { d.x, d.y, d.z }, range = range }) } end
            l.def, l.shadow, l.range = d, shadow, range
            lamps[#lamps + 1] = l
            sendLamp(l)
        end
    end
    for _, l in pairs(old) do l.light:Dispose() end
    sendPatch()
    return {}
end

-- after any rebuild
function Look.changed(w, r)
    room = r
    if not on then return end
    -- lamp inside the model, matrix cubes in motion: no shadows
    for it, inst in pairs(w._propInst or {}) do
        if it.id == "floorlamp" or it.id == "stone_lantern" or it.id == "placeholder_matrix" then for _, o in ipairs(inst.objs) do w.scene:ObjSetCastShadow(o, false) end end
    end
end

-- ==== each frame ====
local function sendEnvironment(scene)
    if scene.SetEnvironment == nil or level == 0 then return end
    try(function()
        local e = { horizon = { enc(now.side[1]), enc(now.side[2]), enc(now.side[3]) }, top = { enc(now.top[1]), enc(now.top[2]), enc(now.top[3]) },
                    bottom = { enc(now.low[1]), enc(now.low[2]), enc(now.low[3]) } }
        if not sent.env then e.from, e.size, sent.env = "gradient", 256, true end
        scene:SetEnvironment(e)
    end)
end

local function sendHour(hour)
    local scene = world.scene
    now = lightAt(hour)
    local dn = world.daynight
    local night = dn.nightF or 0
    local day = (hour >= 6 and hour <= 19) and sin(math.pi * (hour - 6) / 13) or 0
    local dusk = (day > 0.03 and day < 0.45) and max(0, 1 - abs(day - 0.24) / 0.21) or 0
    local g = { 1 + 0.06 * dusk - 0.20 * night, 1 - 0.02 * dusk - 0.18 * night, 1 - 0.08 * dusk - 0.08 * night }
    local yr, el = rad(now.yaw), rad(now.el)
    local dx, dz, ca = sin(yr), cos(yr), cos(el)
    world.lightDx, world.lightDz, world.lightInvTan = dx, dz, 1 / math.tan(el)
    world.sunDir = { -dx * ca, sin(el), -dz * ca }
    scene:SetSun(-dx * ca, sin(el), -dz * ca, now.sun[1], now.sun[2], now.sun[3])
    scene:SetGroundSpriteLight(dx, dz, min(world.lightInvTan, 3.2))
    local s, t, b = now.side, now.top, now.low
    scene:SetAmbient(s[1], s[2], s[3])
    for i = 1, 3 do world.dispA[i] = enc(s[i]) * 0.55 end
    if scene.SetStyleUniform and level > 0 then
        scene:SetStyleUniform("uLookTop", t[1] - s[1], t[2] - s[2], t[3] - s[3])
        scene:SetStyleUniform("uLookLow", b[1] - s[1], b[2] - s[2], b[3] - s[3])
        scene:SetStyleUniform("uLookPic", Look.curve and SATURATION or 0, CONTRAST, EXPOSURE)
        scene:SetStyleUniform("uLookRim", t[1], t[2], t[3])
    end
    sendEnvironment(scene)
    -- low: the boxes stay unlit
    if level == 0 then
        local k = min(1, 0.55 + 0.6 * enc(s[2])) * mix(1, LOW_BOX, now.night)
        scene:ObjSetTint(world.prop3dObj, k, k, k)
    end
    if level > 0 then scene:SetStyleUniform("uLookActor", now.night, ACTOR_DARK, 0)
    else scene:ObjSetSpriteLight(world.actorObj, now.night * (1 - ACTOR_DARK)) end
    for _, l in ipairs(lamps) do sendLamp(l) end
    sendPatch()

    -- see-through things blend in linear light with a curve
    if Look.curve then scene:ObjSetPass(world.gridObj, 1, 255, 255, 255, Light.alpha(42, 1, 0.34 - 0.06 * night)) end
    if Look.curve then scene:SetToneUniform(0, g[1] * EXPOSURE, g[2] * EXPOSURE, g[3] * EXPOSURE, 0)
    elseif Look.grade then scene:SetPostUniform(0, (g[1] * EXPOSURE) ^ (1 / 2.2), (g[2] * EXPOSURE) ^ (1 / 2.2), (g[3] * EXPOSURE) ^ (1 / 2.2), CONTRAST)
    elseif scene.SetColorGrade then scene:SetColorGrade(1, g[1], g[2], g[3]) end
end

function Look.tick(dt)
    if not on then return end
    local scene = world.scene
    if scene:GetMode() == "raster_cpu" then Look.drop(); return end
    local dn = world.daynight
    local hour, night = dn.hour or 12, dn.nightF or 0
    if sent.hour == nil or abs(hour - sent.hour) > 0.03 or night ~= sent.night then
        sent.hour, sent.night = hour, night
        sendHour(hour)
    end
    for _, l in ipairs(lamps) do if l.def.live then sendLamp(l) end end
    if all > 0 then
        all = all - 1
        if all == 0 then lampShadows(set.perFrame) end
    end
end

-- fallback to the cpu renderer: display light
function Look.drop()
    if not on then return end
    on = false
    local scene = world.scene
    clearLamps()
    world.daynight.interior = nil
    world:setLinearLight(false)
    world:setPostShader(nil)
    world:setDiorama(2.0, 1.1, 0.22, 0.26)
    scene:ObjSetLit(world.wallObj, false)
    scene:ObjSetLit(world.prop3dObj, false)
    scene:ObjSetTint(world.prop3dObj, 1, 1, 1)
    scene:ObjSetSpriteLight(world.actorObj, 0)
    for _, w in ipairs(world._shell or {}) do scene:ObjSetLit(w.obj, w.kind == "floor") end
    for _, inst in pairs(room and room._wallGlb or {}) do
        for _, id in ipairs(inst.objs or {}) do scene:ObjSetLit(id, false) end
    end
    if Look.onDrop then Look.onDrop() end
end

function Look.dispose()
    -- the scene frees the lights
    world, room, on, now, bloom, lamps, floors = nil, nil, false, nil, nil, {}, {}
end

return Look
