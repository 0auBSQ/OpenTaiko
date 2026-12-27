---@diagnostic disable: undefined-global, undefined-field, lowercase-global, need-check-nil
-- OWM3d/light.lua: display light numbers to linear ones
-- same formula as Lua3DScene.LightConvert.cs

local abs, floor = math.abs, math.floor

local Light = {}

-- sRGB curve, extended above 1
local function dec(x)
    if x < 0.04045 then return x / 12.92 end
    return ((x + 0.055) / 1.055) ^ 2.4
end
local function enc(x)
    if x < 0.0031308 then return x * 12.92 end
    return 1.055 * x ^ (1 / 2.4) - 0.055
end
Light.dec, Light.enc = dec, enc

-- a surface at dot(N, sun) = 0.75 keeps its brightness
local function sun(a, s)
    local d = dec(a)
    return d, (dec(a + 0.75 * s) - d) / 0.75
end

-- display ambient and sun -> linear ambient and sun
function Light.sun(ar, ag, ab, sr, sg, sb)
    ar, sr = sun(ar, sr)
    ag, sg = sun(ag, sg)
    ab, sb = sun(ab, sb)
    return ar, ag, ab, sr, sg, sb
end

-- lamp colour, intensity, display ambient -> linear colour at intensity 1; the range stays
function Light.point(r, g, b, k, ar, ag, ab)
    return dec(ar + r * k) - dec(ar), dec(ag + g * k) - dec(ag), dec(ab + b * k) - dec(ab)
end

-- glow of a lit or unlit object
function Light.glow(r, g, b, lit)
    local base = lit and 0.6 or 1
    local d = dec(base)
    return dec(base + r) - d, dec(base + g) - d, dec(base + b) - d
end

-- overlay alpha 0-255 for a scene that blends in linear (HDR target)
-- c, b: display brightness of the overlay and of what is behind it (0.5)
function Light.alpha(a, c, b)
    b = b or 0.5
    if abs(c - b) < 0.02 then return a end
    local back = dec(b)
    return floor(255 * (dec(b + (c - b) * a / 255) - back) / (dec(c) - back) + 0.5)
end

return Light
