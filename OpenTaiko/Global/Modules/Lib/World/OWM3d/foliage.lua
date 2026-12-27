---@diagnostic disable: undefined-global, undefined-field, lowercase-global, need-check-nil
-- OWM3d/foliage.lua: grass, bushes and trees for scene:CreateScatter

local sin, cos, sqrt, pi = math.sin, math.cos, math.sqrt, math.pi
local pack = string.pack

local Foliage = {}

local DEFAULTS = {
    grass = { blades = 7, steps = 3, height = 0.5, width = 0.05, spread = 0.22, bow = 0.25, root = { 0.16, 0.24, 0.08 }, tip = { 0.42, 0.62, 0.2 } },
    bush  = { leaves = 90, leaf = 0.2, height = 0.9, wide = 1.1, inner = { 0.22, 0.34, 0.13 }, outer = { 0.46, 0.64, 0.26 } },
    tree  = { leaves = 260, leaf = 0.42, height = 5, trunk = 0.16, crown = 0.62, wide = 2.8, sides = 6, bark = { 0.4, 0.31, 0.23 }, inner = { 0.2, 0.33, 0.12 }, outer = { 0.44, 0.63, 0.25 } },
}
Foliage.defaults = DEFAULTS

local function merged(kind, values)
    local t = {}
    for k, v in pairs(DEFAULTS[kind]) do t[k] = v end
    for k, v in pairs(values or {}) do t[k] = v end
    return t
end
-- own chance, the same plant for the same seed
local function chance(seed)
    local r = (seed or 1) * 7919 % 2147483647
    return function() r = (r * 48271) % 2147483647; return r / 2147483647 end
end
local function mix(a, b, k) return { a[1] + (b[1] - a[1]) * k, a[2] + (b[2] - a[2]) * k, a[3] + (b[3] - a[3]) * k } end

-- ==== Mesh building ====
local function shape() return { v = {}, i = {} } end
local function corner(s, x, y, z, nx, ny, nz, c)
    local l = 1 / sqrt(nx * nx + ny * ny + nz * nz)
    local function byte(k) return math.floor(math.max(0, math.min(1, c[k])) * 255 + 0.5) end
    s.v[#s.v + 1] = pack("<ffffffBBBB", x, y, z, nx * l, ny * l, nz * l, byte(1), byte(2), byte(3), 255)
    return #s.v - 1
end
-- both sides with one normal
local function face(s, a, b, c)
    s.i[#s.i + 1] = pack("<I4I4I4I4I4I4", a, b, c, a, c, b)
end
local function finish(scene, s)
    local mesh = scene:CreateMesh { attributes = { "position", "normal", "color" }, count = #s.v }
    mesh:SetVertices(table.concat(s.v))
    mesh:SetIndices(table.concat(s.i))
    return mesh
end

local function leaves(s, rnd, n, size, cx, cy, cz, rx, ry, rz, inner, outer)
    for _ = 1, n do
        -- in a ball, more near its skin
        local up, a, r = rnd() * 2 - 1, rnd() * 2 * pi, rnd() ^ 0.4
        local flat = sqrt(1 - up * up)
        local nx, ny, nz = flat * cos(a), up, flat * sin(a)
        local x, y, z = cx + nx * r * rx, cy + ny * r * ry, cz + nz * r * rz
        local b, d = rnd() * 2 * pi, rnd() * 1.6 - 0.8
        local ux, uy, uz = cos(b) * size * 0.5, d * size * 0.5, sin(b) * size * 0.5
        local wx, wy, wz = -sin(b) * size * 0.28, 0.12 * size, cos(b) * size * 0.28
        local c = mix(inner, outer, r * r * (0.65 + 0.35 * ny) * (0.8 + 0.2 * rnd()))
        ny = ny + 0.35
        local p = corner(s, x - ux, y - uy, z - uz, nx, ny, nz, c)
        corner(s, x + wx, y + wy, z + wz, nx, ny, nz, c)
        corner(s, x + ux, y + uy, z + uz, nx, ny, nz, c)
        corner(s, x - wx, y + wy, z - wz, nx, ny, nz, c)
        face(s, p, p + 1, p + 2); face(s, p, p + 2, p + 3)
    end
end

-- ==== Plants ====
-- detail 0 to 1: share of the blades or leaves, the rest gets wider
function Foliage.grass(scene, values, detail)
    local o, s = merged("grass", values), shape()
    local rnd, n = chance(o.seed), math.max(2, math.floor(o.blades * (detail or 1) + 0.5))
    local steps, width = (detail or 1) < 0.7 and 1 or o.steps, o.width * sqrt(o.blades / n)
    for _ = 1, n do
        local a, d, turn = rnd() * 2 * pi, sqrt(rnd()) * o.spread, rnd() * pi
        local x, z, h, bow = cos(a) * d, sin(a) * d, o.height * (0.65 + 0.35 * rnd()), o.bow * (0.4 + rnd()) * o.height
        local wx, wz, bx, bz = cos(turn) * width * 0.5, sin(turn) * width * 0.5, cos(a) * bow, sin(a) * bow
        local last
        for i = 0, steps - 1 do
            local k = i / steps
            local w, c = 1 - k * 0.55, mix(o.root, o.tip, k)
            local px, pz = x + bx * k * k, z + bz * k * k
            local p = corner(s, px - wx * w, h * k, pz - wz * w, bx * 0.5, 1, bz * 0.5, c)
            corner(s, px + wx * w, h * k, pz + wz * w, bx * 0.5, 1, bz * 0.5, c)
            if last then face(s, last, p, last + 1); face(s, last + 1, p, p + 1) end
            last = p
        end
        local p = corner(s, x + bx, h, z + bz, bx * 0.5, 1, bz * 0.5, o.tip)
        face(s, last, p, last + 1)
    end
    return finish(scene, s)
end
function Foliage.bush(scene, values, detail)
    local o, s = merged("bush", values), shape()
    local n = math.max(6, math.floor(o.leaves * (detail or 1)))
    leaves(s, chance(o.seed), n, o.leaf * sqrt(o.leaves / n), 0, o.height * 0.5, 0, o.wide * 0.5, o.height * 0.48, o.wide * 0.5, o.inner, o.outer)
    return finish(scene, s)
end
function Foliage.tree(scene, values, detail)
    local o, s = merged("tree", values), shape()
    local n, low = math.max(20, math.floor(o.leaves * (detail or 1))), o.height * (1 - o.crown)
    local sides, top = (detail or 1) < 0.7 and 4 or o.sides, low + o.height * o.crown * 0.55
    for j = 0, 1 do for i = 0, sides do
        local a, r = i / sides * 2 * pi, o.trunk * (j == 0 and 1 or 0.35)
        local p = corner(s, cos(a) * r, j * top, sin(a) * r, cos(a), 0.05, sin(a), o.bark)
        if j == 1 and i > 0 then
            local q = p - sides - 1
            face(s, q - 1, p - 1, q); face(s, q, p - 1, p)
        end
    end end
    local rnd, high = chance(o.seed), o.height * o.crown
    local size, r = o.leaf * sqrt(o.leaves / n), o.wide * 0.5
    local third = math.floor(n / 3)
    leaves(s, rnd, n - 2 * third, size, 0, low + high * 0.62, 0, r * 0.8, high * 0.38, r * 0.8, o.inner, o.outer)
    leaves(s, rnd, third, size, r * 0.35, low + high * 0.36, r * 0.15, r * 0.65, high * 0.3, r * 0.65, o.inner, o.outer)
    leaves(s, rnd, third, size, -r * 0.3, low + high * 0.4, -r * 0.25, r * 0.65, high * 0.3, r * 0.65, o.inner, o.outer)
    return finish(scene, s)
end

function Foliage.material(scene, values)
    local t = { model = "foliage", vertexColor = "color", roughness = 0.85, specular = 0.3, doubleSided = false }
    for k, v in pairs(values or {}) do t[k] = v end
    return scene:CreateMaterial(t)
end

-- ==== Scatter ====
-- distances: end of each level. far: with pictures as the last level
local KINDS = {
    grass = { ends = { 0.35, 1 }, details = { 1, 0.45 }, scale = { 0.7, 1.2 }, tint = { { 0.85, 0.9, 0.8 }, { 1, 1, 0.9 } }, wind = 0.4, distance = 60, thin = 0.6, shadows = false, lean = 6 },
    bush  = { ends = { 0.3, 1 }, details = { 1, 0.4 }, scale = { 0.7, 1.3 }, tint = { { 0.85, 0.9, 0.8 }, { 1, 1, 0.9 } }, wind = { strength = 0.15, flutter = 1 }, distance = 90 },
    tree  = { ends = { 0.12, 0.3 }, details = { 1, 0.45 }, far = true, scale = { 0.75, 1.3 }, tint = { { 0.8, 0.88, 0.78 }, { 1, 1, 0.9 } }, wind = { strength = 0.12, flutter = 1.2 }, distance = 300 },
}
Foliage.kinds = KINDS
local OWN = { ends = true, details = true, far = true }

-- plant: values of Foliage.grass, bush or tree. values: keys of CreateScatter, over the ones of the kind
-- returns the scatter and what belongs to it, for Foliage.free
function Foliage.scatter(scene, kind, values, plant)
    local k, t = KINDS[kind], {}
    if not k then error("Foliage.scatter: unknown kind '" .. tostring(kind) .. "'", 2) end
    for key, v in pairs(k) do if not OWN[key] then t[key] = v end end
    for key, v in pairs(values or {}) do t[key] = v end
    local parts = { meshes = {} }
    if not (t.material or t.model) then parts.own = Foliage.material(scene); t.material = parts.own end   -- a model has its own
    if not (t.lods or t.mesh or t.model) then
        t.lods = {}
        for i, detail in ipairs(k.details) do
            local mesh = Foliage[kind](scene, plant, detail)
            parts.meshes[i] = mesh
            t.lods[#t.lods + 1] = mesh; t.lods[#t.lods + 1] = t.distance * k.ends[i]
        end
        if k.far then
            parts.far = scene:CreateImpostor(parts.meshes[1], { material = t.material })
            t.lods[#t.lods + 1] = parts.far; t.lods[#t.lods + 1] = t.distance
        end
    end
    parts.scatter = scene:CreateScatter(t)
    return parts.scatter, parts
end
function Foliage.free(parts)
    parts.scatter:Dispose()
    if parts.far then parts.far:Dispose() end
    for _, mesh in ipairs(parts.meshes) do mesh:Dispose() end
    if parts.own then parts.own:Dispose() end
end

return Foliage
