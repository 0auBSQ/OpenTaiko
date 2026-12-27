---@diagnostic disable: undefined-global, undefined-field, lowercase-global, need-check-nil
-- OWM3d/air.lua: sky from the height of the sun, with sun, ambient and fog colours to match
-- single scattering in a round atmosphere, lengths in km

local Light = require("World.OWM3d.light")
local sin, cos, exp, sqrt, pi, max, min, floor = math.sin, math.cos, math.exp, math.sqrt, math.pi, math.max, math.min, math.floor

local Air = {}
Air.__index = Air

-- the same numbers in the shader and in inside() below
local GROUND, TOP, EYE = 6360, 6420, 0.3
local HR, HM = 8, 1.2                       -- height at which air and haze thin to 37 %
local RAYLEIGH = { 0.005802, 0.013558, 0.0331 }
local MIE, MIE_ALL = 0.003996, 0.00444      -- scattered, scattered and absorbed
local OZONE = { 0.00975, 0.028215, 0.001275 }   -- absorbed straight up, a layer at 25 km

-- uUser packing (8 slots), 0-2 as in sky.lua:
--   [0] camera forward xyz, tan(fov/2)      [4] night colour, size of the sun
--   [1] camera right xyz, aspect            [5] ground colour, strength of the sun
--   [2] camera up xyz, exposure             [6] blue, haze, lean of the haze toward the sun, disc
--   [3] to the sun xyz, ozone
Air.SOURCE = string.format([[
const float GROUND = %.1f, TOP = %.1f, EYE = %.3f, HR = %.3f, HM = %.3f, MIE = %.6f, MIE_ALL = %.6f;
const vec3 RAYLEIGH = vec3(%.6f, %.6f, %.6f), OZONE = vec3(%.6f, %.6f, %.6f);
]], GROUND, TOP, EYE, HR, HM, MIE, MIE_ALL, RAYLEIGH[1], RAYLEIGH[2], RAYLEIGH[3], OZONE[1], OZONE[2], OZONE[3]) .. [[
// air above a point toward a direction, in scale heights
float column(float x, float m){
    float c = sqrt(1.5707963 * x);
    if (m >= 0.) return c / ((c - 1.) * m + 1.);
    float low = x * sqrt(max(1. - m * m, 0.));
    return 2. * exp(min(x - low, 40.)) * sqrt(1.5707963 * low) - c / (1. - (c - 1.) * m);
}
// what is left of the sun's light at height h
vec3 sunLeft(float h, float m){
    float r = max(HR * exp(-h / HR) * column((GROUND + h) / HR, m), 0.), a = max(HM * exp(-h / HM) * column((GROUND + h) / HM, m), 0.);
    float q = (GROUND + h) / (GROUND + 25.), o = uUser[3].w * inversesqrt(max(1. - q * q * (1. - m * m), 1e-4));
    return exp(-min(RAYLEIGH * uUser[6].x * r + MIE_ALL * uUser[6].y * a + OZONE * o, vec3(60.)));
}
void main(){
    vec2 uv = gl_FragCoord.xy / uRes;
    vec3 dir = normalize(uUser[0].xyz + uUser[1].xyz * ((uv.x * 2. - 1.) * uUser[0].w * uUser[1].w) + uUser[2].xyz * ((1. - uv.y * 2.) * uUser[0].w));
    vec3 sun = normalize(uUser[3].xyz);
    vec3 d = normalize(vec3(dir.x, max(dir.y, .002), dir.z) + vec3(1e-6, 0., 0.));
    float r0 = GROUND + EYE, far = -r0 * d.y + sqrt(r0 * r0 * d.y * d.y + TOP * TOP - r0 * r0);
    float c = dot(d, sun), g = uUser[6].z;
    float air = .0596831 * (1. + c * c), haze = .1193662 * (1. - g * g) * (1. + c * c) / ((2. + g * g) * pow(max(1. + g * g - 2. * g * c, 1e-4), 1.5));
    vec3 sum = vec3(0.);
    float depthR = 0., depthM = 0., before = 0.;
    for (int i = 0; i < STEPS; i++){
        float next = float(i + 1) / float(STEPS), t0 = far * next * next, ds = t0 - before, s = before + ds * .5;
        before = t0;
        vec3 p = vec3(0., r0, 0.) + d * s;
        float r = length(p), h = r - GROUND, pr = exp(-h / HR), pm = exp(-h / HM);
        depthR += pr * ds; depthM += pm * ds;
        vec3 left = exp(-(RAYLEIGH * uUser[6].x * (depthR - pr * ds * .5) + MIE_ALL * uUser[6].y * (depthM - pm * ds * .5)));
        sum += left * sunLeft(h, dot(p, sun) / r) * (RAYLEIGH * uUser[6].x * pr * air + MIE * uUser[6].y * pm * haze) * ds;
    }
    vec3 col = sum * uUser[5].w + uUser[4].rgb;
    // under the horizon
    col = mix(col, col * uUser[5].rgb, smoothstep(0., -.12, dir.y));
    float edge = uUser[4].w;
    float disc = smoothstep(edge, edge + (1. - edge) * .35 + 1e-7, dot(dir, sun)) * step(-.01, dir.y);
    col += sunLeft(EYE, sun.y) * disc * uUser[6].w * uUser[5].w;
    col *= uUser[2].w;
#ifndef LINEAR_SKY
    col = 1. - exp(-col);
    col = mix(col * 12.92, 1.055 * pow(max(col, vec3(1e-6)), vec3(1. / 2.4)) - .055, step(vec3(.0031308), col));
#endif
    frag = vec4(col, 1.);
}
]]

-- ==== the same in Lua ====
local function column(x, m)
    local c = sqrt(1.5707963 * x)
    if m >= 0 then return c / ((c - 1) * m + 1) end
    local low = x * sqrt(max(1 - m * m, 0))
    return 2 * exp(min(x - low, 40)) * sqrt(1.5707963 * low) - c / (1 - (c - 1) * m)
end
local function sunLeft(o, h, m)
    local r = max(HR * exp(-h / HR) * column((GROUND + h) / HR, m), 0) * o.blue
    local a = max(HM * exp(-h / HM) * column((GROUND + h) / HM, m), 0) * o.haze * MIE_ALL
    local q = (GROUND + h) / (GROUND + 25)
    local z = o.ozone / sqrt(max(1 - q * q * (1 - m * m), 1e-4))
    return exp(-min(RAYLEIGH[1] * r + a + OZONE[1] * z, 60)), exp(-min(RAYLEIGH[2] * r + a + OZONE[2] * z, 60)), exp(-min(RAYLEIGH[3] * r + a + OZONE[3] * z, 60))
end
-- light of the sky toward (dx, dy, dz), before the exposure
local function inside(o, dx, dy, dz, sx, sy, sz)
    dy = max(dy, 0.002)
    local l = sqrt(dx * dx + dy * dy + dz * dz)
    dx, dy, dz = dx / l, dy / l, dz / l
    local r0, g = GROUND + EYE, o.lean
    local far = -r0 * dy + sqrt(r0 * r0 * dy * dy + TOP * TOP - r0 * r0)
    local c = dx * sx + dy * sy + dz * sz
    local air = 0.0596831 * (1 + c * c)
    local haze = 0.1193662 * (1 - g * g) * (1 + c * c) / ((2 + g * g) * max(1 + g * g - 2 * g * c, 1e-4) ^ 1.5)
    local r, gr, b, depthR, depthM, before, n = 0, 0, 0, 0, 0, 0, 16
    for i = 1, n do
        local t = far * (i / n) ^ 2
        local ds = t - before
        local s = before + ds * 0.5
        before = t
        local px, py, pz = dx * s, r0 + dy * s, dz * s
        local R = sqrt(px * px + py * py + pz * pz)
        local h = R - GROUND
        local pr, pm = exp(-h / HR), exp(-h / HM)
        depthR, depthM = depthR + pr * ds, depthM + pm * ds
        local vr, vm = (depthR - pr * ds * 0.5) * o.blue, (depthM - pm * ds * 0.5) * MIE_ALL * o.haze
        local tr, tg, tb = sunLeft(o, h, (px * sx + py * sy + pz * sz) / R)
        local kr, km = o.blue * pr * air * ds, MIE * o.haze * pm * haze * ds
        r = r + tr * exp(-RAYLEIGH[1] * vr - vm) * (RAYLEIGH[1] * kr + km)
        gr = gr + tg * exp(-RAYLEIGH[2] * vr - vm) * (RAYLEIGH[2] * kr + km)
        b = b + tb * exp(-RAYLEIGH[3] * vr - vm) * (RAYLEIGH[3] * kr + km)
    end
    return r * o.strength + o.night[1], gr * o.strength + o.night[2], b * o.strength + o.night[3]
end

local DEFAULTS = {
    exposure = 1, strength = 20, blue = 1, haze = 0.7, ozone = 1.2, lean = 0.8, disc = 1, size = 1.2,
    night = { 0.004, 0.007, 0.016 }, ground = { 0.35, 0.33, 0.3 },
}
local STEPS = { low = 8, medium = 12, high = 16, ultra = 28 }

local function withDefaults(opts)
    local o = {}
    for k, v in pairs(DEFAULTS) do o[k] = v end
    for k, v in pairs(opts or {}) do o[k] = v end
    o.lean = max(0, min(0.95, o.lean))
    return o
end
-- as the display shader ends
local function shown(v) return Light.enc(1 - exp(-max(v, 0))) end

-- colours for the sun at `height` degrees, nothing is sent to a scene. opts as in Air.new
-- sun, ambient: numbers for SetSun and SetAmbient. opts.numbers "linear" or "display": else as opts.linear
-- fog, horizon, zenith: display colours 0-1
function Air.colours(height, opts, out)
    local o = withDefaults(opts)
    out = out or {}
    local a = height * pi / 180
    local sx, sy, sz = 0, sin(a), cos(a)
    local k = o.exposure
    -- sun
    local r, g, b = sunLeft(o, EYE, sy)
    local up = max(0, min(1, (height + 1) / 3))       -- gone under the horizon
    local lit = o.strength / 20 * k * up * (o.sunLight or 1)
    local sun = { r * lit * 3, g * lit * 3, b * lit * 3 }
    -- light from the half dome, more from above
    local sky, all = { 0, 0, 0 }, 0
    for _, e in ipairs({ 8, 30, 60, 88 }) do
        local y = sin(e * pi / 180)
        local w = y * cos(e * pi / 180) + 0.02
        for t = 0, 3 do
            local x, z = sin(t * pi / 3) * sqrt(1 - y * y), cos(t * pi / 3) * sqrt(1 - y * y)
            local cr, cg, cb = inside(o, x, y, z, sx, sy, sz)
            sky[1], sky[2], sky[3], all = sky[1] + cr * w, sky[2] + cg * w, sky[3] + cb * w, all + w
        end
    end
    local m = k * (o.skyLight or 1) / all
    local amb = { sky[1] * m, sky[2] * m, sky[3] * m }
    local display = o.numbers == "display" or o.numbers == nil and not o.linear
    if display then
        -- display numbers: dark plus the sun at 0.75 looks as in linear light
        for i = 1, 3 do
            local d = Light.enc(min(amb[i], 1))
            sun[i] = (Light.enc(min(amb[i] + 0.75 * sun[i], 1.2)) - d) / 0.75
            amb[i] = d
        end
    end
    out.sun, out.ambient = sun, amb
    -- horizon, away from the sun and beside it
    local r1, g1, b1 = inside(o, 0, 0.03, -1, sx, sy, sz)
    local r2, g2, b2 = inside(o, 1, 0.03, 0, sx, sy, sz)
    out.horizon = { shown((r1 + r2) * 0.5 * k), shown((g1 + g2) * 0.5 * k), shown((b1 + b2) * 0.5 * k) }
    out.fog = out.horizon
    r1, g1, b1 = inside(o, 0, 1, 0, sx, sy, sz)
    out.zenith = { shown(r1 * k), shown(g1 * k), shown(b1 * k) }
    r1, g1, b1 = inside(o, 0, 0.05, 1, sx, sy, sz)
    out.glow = { shown(r1 * k), shown(g1 * k), shown(b1 * k) }
    return out
end

-- ==== on a scene ====
local live = setmetatable({}, { __mode = "k" })   -- by scene
-- opts: exposure (1), strength (20) = light of the sun, blue (1) and haze (0.7) = amount of clear air and haze, ozone (1.2) = less green at a low sun, lean (0.8) = haze toward the sun 0-0.95
--   disc (1) = brightness of the sun's disc, size (1.2) = its width in degrees, night, ground = linear colours, steps (by quality)
--   linear (false) = the scene has linear light, sunLight and skyLight (1) = factors on the numbers of sun and ambient
-- nil without engine support. A scene has one, a new one replaces it
function Air.new(scene, opts)
    if scene.SetSkyShader == nil or scene.SetSkyUniform == nil then return nil end
    if live[scene] then live[scene]:dispose() end
    local self = setmetatable({ scene = scene, opts = withDefaults(opts) }, Air)
    live[scene] = self
    self:install()
    self:setSun(45, 0)
    return self
end

function Air:install()
    local quality = SCENE3D and SCENE3D.GetQuality and SCENE3D:GetQuality() or "high"
    local steps = max(4, min(64, floor(self.opts.steps or STEPS[quality] or 16)))
    local source = "#define STEPS " .. steps .. "\n" .. (self.opts.linear and "#define LINEAR_SKY\n" or "") .. Air.SOURCE
    if self.scene.SetToneMap then self.scene:SetSkyShader(source, { opaque = true, space = self.opts.linear and "linear" or "display" })
    else self.scene:SetSkyShader(source) end
end

-- height over the horizon and turn in degrees (0 = +z, 90 = +x). The colours are in self.light
function Air:setSun(height, turn)
    local a, t = height * pi / 180, (turn or self.turn or 0) * pi / 180
    self.turn = turn or self.turn or 0
    self.x, self.y, self.z = sin(t) * cos(a), sin(a), cos(t) * cos(a)
    -- the colours change slowly: again after a twentieth of a degree
    if not self.light or math.abs(height - self.height) > 0.05 then
        self.height = height
        self.light = Air.colours(height, self.opts, self.light)
    end
    self.scene:SetSkyUniform(3, self.x, self.y, self.z, self.opts.ozone)
    return self.light
end

-- sends SetSun and SetAmbient. Fog colours: self.light.fog, 0-1
function Air:apply()
    local l = self.light
    self.scene:SetSun(self.x, max(self.y, 0.02), self.z, l.sun[1], l.sun[2], l.sun[3])
    self.scene:SetAmbient(l.ambient[1], l.ambient[2], l.ambient[3])
end

-- after the camera is set, each frame. aspect: width / height; fov nil = the scene's
function Air:update(aspect, fov)
    local scene, o = self.scene, self.opts
    local fx, fy, fz = scene:GetCameraForward()
    local rx, ry, rz = scene:GetCameraRight()
    local ux, uy, uz = scene:GetCameraUp()
    scene:SetSkyUniform(0, fx, fy, fz, math.tan((fov or scene:GetCameraFov()) * pi / 360))
    scene:SetSkyUniform(1, rx, ry, rz, aspect or scene.Width / scene.Height)
    scene:SetSkyUniform(2, ux, uy, uz, o.exposure)
    scene:SetSkyUniform(3, self.x, self.y, self.z, self.opts.ozone)
    scene:SetSkyUniform(4, o.night[1], o.night[2], o.night[3], cos(o.size * pi / 360))
    scene:SetSkyUniform(5, o.ground[1], o.ground[2], o.ground[3], o.strength)
    scene:SetSkyUniform(6, o.blue, o.haze, o.lean, o.disc)
end

function Air:dispose()
    if self.disposed then return end
    self.disposed = true
    self.scene:SetSkyShader("")
end

return Air
