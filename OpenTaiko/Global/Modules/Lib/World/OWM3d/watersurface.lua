---@diagnostic disable: undefined-global, undefined-field, lowercase-global, need-check-nil
-- OWM3d/watersurface.lua: water as a material, sees the solid scene below it
-- water.lua holds the older planes of the map format

local Light = require("World.OWM3d.light")
local sin, cos, sqrt, pi, log, max, min, floor, ceil = math.sin, math.cos, math.sqrt, math.pi, math.log, math.max, math.min, math.floor, math.ceil

local Water = {}
Water.__index = Water

local TEX_FIRST = 9260         -- ids of the mirror pictures
local GRID = { low = 32, medium = 64, high = 96, ultra = 160 }

-- colours: display, 0-1. Lengths: world units
local DEFAULTS = {
    y = 0,
    shallow = { 0.55, 0.85, 0.8 },   -- white light after `clear` units of water
    deep = { 0.04, 0.2, 0.26 },      -- light the water itself sends back
    clear = 3,
    refraction = 0.25,
    roughness = 0.06, glint = 1,
    ripples = 0.12, rippleSize = 1.2, rippleSpeed = 0.6, rippleFade = 0.03,
    foam = { 0.95, 0.98, 1 }, foamWidth = 0.35, foamAmount = 1, foamScale = 3, crest = 0,
    edge = 0.04,                     -- depth over which the waterline fades in
    waves = {}, steep = 0.6,
    reflection = "sky", sky = { 0.6, 0.75, 0.9 }, distort = 0.35,
    flowSpeed = 0.5,
}

-- ==== shader ====
-- uWaveA to uWaveD: direction x wave number (xy), height, turns per second in radians. uWaveH: sideways reach
Water.POSITION = [[
    vec2 at = v.world.xz, side = vec2(0.); vec3 tilt = vec3(0., 1., 0.); float up = 0.;
    waveAt(uWaveA, uWaveH.x, at, side, up, tilt); waveAt(uWaveB, uWaveH.y, at, side, up, tilt);
    waveAt(uWaveC, uWaveH.z, at, side, up, tilt); waveAt(uWaveD, uWaveH.w, at, side, up, tilt);
    v.world += vec3(side.x, up, side.y); v.normal = tilt; v.shade = 1.;
]]
Water.GLOBALS = [[
void waveAt(vec4 w, float h, vec2 at, inout vec2 side, inout float up, inout vec3 tilt){
    float k = length(w.xy); if (k <= 0.) return;
    float p = dot(w.xy, at) - w.w * uTime, s = sin(p), c = cos(p);
    side += w.xy / k * (h * c); up += w.z * s;
    tilt += vec3(-w.x * w.z * c, -k * h * s, -w.y * w.z * c);
}
float spot(vec2 p){ p = fract(p * vec2(0.1031, 0.1147)); p += dot(p, p.yx + 33.33); return fract((p.x + p.y) * p.x); }
// noise and its slope
vec3 bumps(vec2 p){
    vec2 i = floor(p), f = p - i, u = f * f * f * (f * (f * 6. - 15.) + 10.), du = 30. * f * f * (f * (f - 2.) + 1.);
    float a = spot(i), b = spot(i + vec2(1., 0.)), c = spot(i + vec2(0., 1.)), d = spot(i + 1.);
    return vec3(a + (b - a) * u.x + (c - a) * u.y + (a - b - c + d) * u.x * u.y, du * (vec2(b - a, c - a) + (a - b - c + d) * u.yx));
}
vec2 rippleSlope(vec2 p, float t){
    vec2 s = bumps(p + vec2(t, .3 * t)).yz + bumps(p * 1.7 + vec2(-.7 * t, .6 * t)).yz * .7;
#ifdef FINE
    s += bumps(p * 3.9 + vec2(.5 * t, -t)).yz * .4 + bumps(p * 7.3 - vec2(1.1 * t, .4 * t)).yz * .2;
#endif
    return s;
}
]]
Water.SURFACE = [[
    vec3 toEye = uW.x > .5 ? uCam - vWorld : -uF * max(vCamZ, 1.), eye = normalize(toEye);
    vec2 at = vWorld.xz / uRipple.y; float t = uTime * uRipple.z / uRipple.y;
#ifdef FLOWING
    vec2 way = flowAt() * uWater.w * 2. / uRipple.y; float turn = fract(uTime * .5), other = fract(turn + .5);
    vec2 slope = mix(rippleSlope(at - way * (turn - .5), t), rippleSlope(at - way * (other - .5), t), abs(2. * turn - 1.));
    vec2 drift = way * uRipple.y * (turn - .5);
#else
    vec2 slope = rippleSlope(at, t), drift = vec2(0.);
#endif
    slope *= uRipple.x / (1. + uRipple.w * vCamZ);
    s.normal = normalize(s.normal - vec3(slope.x, 0., slope.y));
    // the solid scene behind this pixel, then behind the bent view
    float down = waterDepth() * abs(eye.y);
    vec3 shift = vec3(s.normal.x, 0., s.normal.z) * (uWater.x * min(down, 1.));
    vec2 uv = sceneBehind(screenUv() + projectUv(vWorld + shift) - projectUv(vWorld));
    float path = max(sceneDepth(uv) - vCamZ, 0.) * length(toEye) / max(vCamZ, 1e-4);
    float mirror = .02 + .98 * pow5(1. - clamp(dot(s.normal, eye), 0., 1.));
    vec3 through = exp(-min(uDark.rgb * path, vec3(60.))) * (1. - mirror);
    s.color = uDeep * (1. - exp(-min(uDark.w * path, 60.)));
    // foam
    float shore = 1. - smoothstep(0., max(uFoamLook.x, 1e-4), down), top = clamp((vWorld.y - uFoamLook.w) * uFoamLook.z, 0., 1.);
    vec2 fp = (vWorld.xz - drift) * uFoamLook.y;
    float web = bumps(fp + slope * 2. + vec2(uTime * .15, 0.)).x * .6 + bumps(fp * 2.3 - vec2(0., uTime * .2)).x * .4;
    float foam = smoothstep(0., .35, web - 1. + max(shore, top) * 1.1) * uFoam.w;
    s.color = mix(s.color, uFoam.rgb, foam); through *= 1. - foam; mirror *= 1. - foam;
    s.roughness = mix(s.roughness, .9, foam);
    s.occlusion = 1.;
#ifdef OWN_MIRROR
    s.specular = 0.;
    vec3 seen = uSky.rgb;
#if defined(PICTURE) && defined(SCENE_COPY)
    vec2 mv = screenUv() + projectUv(vWorld + vec3(s.normal.x, 0., s.normal.z) * uWater.z) - projectUv(vWorld);
    if (uSky.w > .5) mv.y = 1. - mv.y;
    seeThrough(vec3(mirror), mirrorColor(uMirror, mv));
#else
    s.emissive += seen * mirror;
#endif
#endif
    seeThrough(through, sceneColor(uv, 0.));
    s.opacity = smoothstep(0., uEdge, down) * uObjTint.a;
]]
-- the reflection is not the engine's: only the light spots are left
Water.LIGHT = [[
#ifdef SPEC
    vec3 mid = normalize(L + gV); float nl = max(dot(gN, L), 0.);
    float shine = dGgx(max(dot(gN, mid), 0.), gA2) * vSmith(nl, gNV, gA2) * nl * (.02 + .98 * pow5(1. - max(dot(gV, mid), 0.)));
    return standardLight(s, L, color * shadow) + color * shadow * (shine * uWater.y * (1. - smoothstep(.5, .9, s.roughness)));
#endif
]]

-- ==== values ====
local function dec(c) return { Light.dec(c[1]), Light.dec(c[2]), Light.dec(c[3]) } end

-- { length, height, turn = degrees (0 = +z, 90 = +x), speed (1 = as in deep water) }
local function waveValues(o)
    local list, reach, n = {}, { 0, 0, 0, 0 }, min(#o.waves, 4)
    for i = 1, 4 do
        local w = i <= n and o.waves[i]
        if w and (w.height or 0) > 0 and (w.length or 0) > 0 then
            local k, a = 2 * pi / w.length, (w.turn or 0) * pi / 180
            list[i] = { sin(a) * k, cos(a) * k, w.height, sqrt(9.81 * k) * (w.speed or 1) }
            reach[i] = min(max(o.steep, 0) * w.height, 0.9 / (n * k))   -- a crest must not fold over
        else list[i] = { 0, 0, 0, 0 } end
    end
    return list, reach
end

local function values(self)
    local o = self.opts
    local clear, s, f = max(o.clear, 0.01), dec(o.shallow), dec(o.foam)
    local waves, reach = waveValues(o)
    self.waveList, self.reach = waves, reach
    local sky = dec(o.sky)
    return {
        uDark = { -log(max(s[1], 1e-3)) / clear, -log(max(s[2], 1e-3)) / clear, -log(max(s[3], 1e-3)) / clear, 1 / clear },
        uDeep = dec(o.deep),
        uFoam = { f[1], f[2], f[3], o.foamAmount },
        uFoamLook = { o.foamWidth, o.foamScale, o.crest, o.y },
        uRipple = { o.ripples, max(o.rippleSize, 0.01), o.rippleSpeed, o.rippleFade },
        uWater = { o.refraction, o.glint, o.distort, o.flowSpeed },
        uSky = { sky[1], sky[2], sky[3], self.flip or 0 },
        uEdge = max(o.edge, 1e-4),
        uWaveA = waves[1], uWaveB = waves[2], uWaveC = waves[3], uWaveD = waves[4], uWaveH = reach,
    }
end

-- flat grid, uv 0-1 over the rectangle
local function grid(scene, r, y, cells, amp)
    local w, d = r[3] - r[1], r[4] - r[2]
    local nx, nz = max(1, min(cells, ceil(cells * w / max(w, d)))), max(1, min(cells, ceil(cells * d / max(w, d))))
    local v, ix, pack = {}, {}, string.pack
    for j = 0, nz do for i = 0, nx do
        v[#v + 1] = pack("<ffffffff", r[1] + w * i / nx, y, r[2] + d * j / nz, 0, 1, 0, i / nx, j / nz)
    end end
    for j = 0, nz - 1 do for i = 0, nx - 1 do
        local a = j * (nx + 1) + i
        local b, c, e = a + 1, a + nx + 1, a + nx + 2
        ix[#ix + 1] = pack("<I4I4I4I4I4I4", a, c, e, a, e, b)
    end end
    local mesh = scene:CreateMesh { attributes = { "position", "normal", "uv" }, count = #v, bounds = { r[1] - amp, y - amp, r[2] - amp, r[3] + amp, y + amp, r[4] + amp } }
    mesh:SetVertices(table.concat(v)); mesh:SetIndices(table.concat(ix))
    return mesh
end

-- ==== on a scene ====
-- opts: rect = {x0, z0, x1, z1} and y, or object = an object of yours that lies flat. The others: DEFAULTS above
--   waves = up to 4 of {length, height, turn, speed}; crest: foam per unit above y
--   reflection: "mirror" (scene:RenderViewReflect each frame), "environment" (scene:SetEnvironment, also its box) or "sky" (one colour)
--   flowMap: texture id, red and green = way along x and z; flowSpeed: units per second; cells: of the longer side
--   surface: more GLSL behind the own code; material: more keys for CreateMaterial
-- nil without engine support
function Water.new(scene, opts)
    if scene.CreateMaterial == nil or scene.CreateMesh == nil then return nil end
    local o = {}
    for k, v in pairs(DEFAULTS) do o[k] = v end
    for k, v in pairs(opts or {}) do o[k] = v end
    local self = setmetatable({ scene = scene, opts = o }, Water)
    local quality = SCENE3D and SCENE3D.GetQuality and SCENE3D:GetQuality() or "high"
    self.mirror = o.reflection == "mirror" and scene.RenderViewReflect ~= nil

    local define = (quality ~= "low" and "#define FINE\n" or "") .. (o.flowMap and "#define FLOWING\n" or "")
        .. (o.reflection ~= "environment" and "#define OWN_MIRROR\n" or "") .. (self.mirror and "#define PICTURE\n" or "")
    local keys = {
        name = "water", alphaMode = "blend", opacity = 0.8, color = o.deep, roughness = o.roughness, ior = 1.33, doubleSided = true,
        code = { globals = define .. Water.GLOBALS, surface = Water.SURFACE .. (o.surface or "") },
    }
    if o.reflection ~= "environment" then keys.code.light = Water.LIGHT end
    if #o.waves > 0 then keys.code.position = Water.POSITION end
    if o.flowMap then keys.flowMap = o.flowMap end
    if self.mirror then
        local used = Water.ids[scene] or {}
        Water.ids[scene] = used
        local id = o.texture or TEX_FIRST
        while not o.texture and used[id] do id = id + 1 end
        used[id] = true
        self.texture = id
        if scene.SetReflectionGpu then scene:SetReflectionGpu(true) end
        if o.mirrorScale and scene.SetReflectionScale then scene:SetReflectionScale(o.mirrorScale) end
        scene:RegisterTexture(id, { floor(o.sky[1] * 255) * 65536 + floor(o.sky[2] * 255) * 256 + floor(o.sky[3] * 255) }, 1, 1)
        keys.textures = { uMirror = id }
    end
    keys.params = values(self)
    for k, v in pairs(o.material or {}) do
        local own = keys[k]
        if (k == "params" or k == "textures" or k == "code") and type(own) == "table" and type(v) == "table" then
            for name, value in pairs(v) do own[name] = value end
        else keys[k] = v end
    end
    self.material = scene:CreateMaterial(keys)

    if o.object then self.object = o.object
    else
        local r, amp, short = o.rect or { -10, -10, 10, 10 }, 0, nil
        for i = 1, min(#o.waves, 4) do
            local w = o.waves[i]
            amp = amp + (w.height or 0)
            short = min(short or math.huge, w.length or math.huge)
        end
        local cells = 1
        if amp > 0 then cells = max(8, min(GRID[quality] or 96, ceil(max(r[3] - r[1], r[4] - r[2]) / short * 10))) end
        self.x, self.z = (r[1] + r[3]) / 2, (r[2] + r[4]) / 2
        self.mesh = grid(scene, r, o.y, floor(o.cells or cells), amp)
        self.object, self.own = scene:NewObject(), true
        scene:ObjSetMesh(self.object, self.mesh)
    end
    scene:ObjSetMaterial(self.object, self.material)
    return self
end
Water.ids = setmetatable({}, { __mode = "k" })

-- looks, live: every number and colour of DEFAULTS, also waves when it had some at the start
function Water:set(looks)
    for k, v in pairs(looks) do self.opts[k] = v end
    local keys = values(self)
    if looks.roughness then keys.roughness = looks.roughness end
    self.material:Set(keys)
end

-- instead of ObjSetVisible: a hidden surface draws no mirror picture
function Water:setVisible(on)
    self.hidden = not on
    self.scene:ObjSetVisible(self.object, on)
end

-- after the camera is set and before Render, each frame. Needed for "mirror" only
-- r, g, b: background of the mirror picture, 0-255
function Water:update(r, g, b)
    if not self.mirror or self.hidden or self.disposed then return end
    local scene, o = self.scene, self.opts
    local _, cy = scene:GetCameraPosition()
    if cy <= o.y then return end
    -- the water would cover its own picture
    scene:ObjSetVisible(self.object, false)
    scene:RenderViewReflect(self.texture, self.x or 0, o.y, self.z or 0, 0, 1, 0, floor(r or o.sky[1] * 255), floor(g or o.sky[2] * 255), floor(b or o.sky[3] * 255))
    scene:ObjSetVisible(self.object, true)
    -- the pictures of the CPU stand on their head
    local flip = scene.GetReflectionGpu and scene:GetReflectionGpu() and 0 or 1
    if flip ~= self.flip then
        self.flip = flip
        local sky = dec(o.sky)
        self.material:Set("uSky", { sky[1], sky[2], sky[3], flip })
    end
end

-- height of the waves at x, z. time: as given to scene:SetTime
function Water:heightAt(x, z, time)
    local y, px, pz = 0, x, z
    -- the point that the waves push to x, z
    for _ = 1, 3 do
        local sx, sz = 0, 0
        y = 0
        for i, w in ipairs(self.waveList) do
            local k = sqrt(w[1] * w[1] + w[2] * w[2])
            if k > 0 then
                local p = w[1] * px + w[2] * pz - w[4] * time
                sx, sz, y = sx + w[1] / k * self.reach[i] * cos(p), sz + w[2] / k * self.reach[i] * cos(p), y + w[3] * sin(p)
            end
        end
        px, pz = x - sx, z - sz
    end
    return self.opts.y + y
end

function Water:dispose()
    if self.disposed then return end
    self.disposed = true
    if self.own then self.scene:DeleteObject(self.object); self.mesh:Dispose() end
    self.material:Dispose()
    if self.texture then
        self.scene:UnregisterTexture(self.texture)
        Water.ids[self.scene][self.texture] = nil
    end
end

return Water
