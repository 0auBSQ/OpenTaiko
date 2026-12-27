---@diagnostic disable: undefined-global, undefined-field, lowercase-global
-- My Room surface materials (values in data/furniture.json)

local A = require("assets")
local Look = require("look")

local Mat = { level = 0 }

local MAPS = 150            -- texture id -> its normal map as data

-- ==== data ====
local KEYS = { "model", "roughness", "metalness", "specular", "clearcoat", "clearcoatRoughness", "sheenRoughness",
               "normalScale", "thickness", "iridescence", "anisotropy", "color", "sheenColor", "specularColor", "alphaMode", "code" }

local function get(d, k) return JSONLOADER:JsonGet(d, k) end
local function hexColor(v)
    local r, g, b = tostring(v or ""):match("^(%x%x)(%x%x)(%x%x)$")
    return r and { tonumber(r, 16) / 255, tonumber(g, 16) / 255, tonumber(b, 16) / 255 } or nil
end
local function readInto(out, node)
    for _, k in ipairs(KEYS) do
        local v = get(node, k)
        if v ~= nil then out[k] = k:lower():find("color") and hexColor(v) or v end
    end
    local p = get(node, "params")
    for _, k in ipairs({ "uSteel", "uGold", "uShine" }) do
        local v = p and get(p, k)
        if v ~= nil then out.params = out.params or {}; out.params[k] = v end
    end
end

local doc = nil
local kinds, items, surfaces = {}, {}, {}
local function data()
    if doc == nil then
        local ok, d = pcall(function() return JSONLOADER:JsonParseFileAny("data/furniture.json") end)
        doc = ok and d or false
    end
    return doc or nil
end

-- values of a named look, `high` from that level up
local function kindOf(name)
    local k = kinds[name]
    if k then return k end
    k = { base = {}, high = {} }
    local list = data() and get(doc, "_materials")
    local node = list and get(list, name)
    if node then
        readInto(k.base, node)
        k.medium = get(node, "medium")
        local hi = get(node, "high")
        if hi then readInto(k.high, hi) end
    end
    kinds[name] = k
    return k
end

-- look of a name at a level; medium: fewer looks, fewer draws
local function nameAt(level, name)
    return name and level == 1 and kindOf(name).medium or name
end

-- an item's entries: { part (GLB material, nil = the rest), use, color }
local function entriesOf(id)
    id = tostring(id):match("^([^:]+)")
    local e = items[id]
    if e then return e end
    e = {}
    local node = data() and get(doc, id)
    local list = node and get(node, "materials")
    for i = 1, (list and JSONLOADER:JsonCount(list) or 0) do
        local n = get(list, i)
        e[#e + 1] = { part = get(n, "part"), use = get(n, "use"), color = hexColor(get(n, "color")) }
    end
    e.medium = node and get(node, "medium")
    e.smooth = node ~= nil and get(node, "smooth") == true
    items[id] = e
    return e
end

-- ==== material objects ====
-- GLSL, linear colours: metal by colour on models with one palette texture
local CODE = {
    palette = [[
        vec3 d = toDisplay(s.color);
        float hi = max(d.r, max(d.g, d.b)), lo = min(d.r, min(d.g, d.b)), sat = (hi - lo) / max(hi, 0.001);
        float steel = (1.0 - smoothstep(0.12, 0.2, sat)) * smoothstep(0.2, 0.34, hi) * uSteel;
        float gold = smoothstep(0.5, 0.6, sat) * smoothstep(0.6, 0.72, hi) * uGold;
        float m = max(steel, gold);
        s.metal = mix(s.metal, 0.6, m);
        s.roughness = mix(s.roughness, uShine, m);
    ]],
}

local function make(world, values)
    if world.scene.CreateMaterial == nil then return nil end
    local ok, m = pcall(function() return world.scene:CreateMaterial(values) end)
    if ok then return m end
    if debugLog then debugLog("my_room: material: " .. tostring(m)) end
    return nil
end

local function valuesOf(name)
    local k, v = kindOf(name), {}
    for key, x in pairs(k.base) do v[key] = x end
    if Mat.level >= 2 then for key, x in pairs(k.high) do v[key] = x end end
    if v.alphaMode == nil then v.alphaMode = "opaque" end
    if v.code then
        v.code = CODE[v.code] and { surface = CODE[v.code] } or nil
    end
    return v
end

local function look(world, name)
    local made = world._mats
    name = nameAt(Mat.level, name)
    if made[name] == nil then made[name] = make(world, valuesOf(name)) or false end
    return made[name] or nil
end

function Mat.setup(world, level)
    Mat.level = level or 0
    world._mats, world._dressed = {}, {}
    if world.scene.CreateMaterial == nil then Mat.level = 0 end
    -- file order: equal shaders side by side (drawn by material number)
    local order = Mat.level > 0 and data() and get(doc, "_materialOrder")
    for i = 1, (order and JSONLOADER:JsonCount(order) or 0) do look(world, get(order, i)) end
    world.surfaceMaterials = Mat.level > 0      -- the shell has its own materials
end

-- ==== models ====
-- shade with the normals of the file
function Mat.smooth(id) return entriesOf(id).smooth end

-- the parts of a model by look and colour, the largest group first: { use, color, parts = { index, material } }
-- taken = parts with an object of their own; one draw per group
local function groupsOf(model, id, level, taken)
    local list, by, out = entriesOf(id), {}, {}
    if #list == 0 or model.PartCount == nil then return out end
    for i = 0, model:PartCount() - 1 do
        local mi = model:PartMaterial(i)
        local name = mi >= 0 and model:MaterialName(mi) or ""
        local e = nil
        for _, x in ipairs(list) do if x.part == name or x.part == nil then e = x; break end end
        local use = level > 0 and nameAt(level, level == 1 and list.medium or (e and e.use)) or nil
        local color = e and e.color or nil
        if taken and taken[i] then taken[i].use = use
        else
            local key = tostring(use) .. (color and table.concat(color, ",") or "")
            local g = by[key]
            if g == nil then g = { use = use, color = color, parts = {} }; by[key] = g; out[#out + 1] = g end
            g.parts[#g.parts + 1] = { i, name }
        end
    end
    table.sort(out, function(x, y)
        if #x.parts ~= #y.parts then return #x.parts > #y.parts end
        return x.parts[1][1] < y.parts[1][1]
    end)
    return out
end

local function dress(world, obj, g)
    local m = g.use and look(world, g.use)
    if m then world.scene:ObjSetMaterial(obj, m); world._dressed[obj] = true end
    if g.color then world.scene:ObjSetColor(obj, g.color[1], g.color[2], g.color[3]) end
end

function Mat.has(world, obj) return world._dressed ~= nil and world._dressed[obj] == true end

-- after a model is added, before it is placed; plain = colours only (ghosts)
function Mat.model(world, inst, id, cat, plain)
    if inst == nil then return end
    local scene, taken, own, clear = world.scene, {}, {}, {}
    for _, p in ipairs(cat and cat.alphaParts or {}) do clear[p.material] = true end
    for _, p in ipairs(inst.parts) do taken[p.part] = p end
    for _, o in ipairs(inst.objs or {}) do world._dressed[o] = nil end
    local ok, err = pcall(function()
        local groups = groupsOf(inst.model, id, plain and 0 or Mat.level, taken)
        for _, p in pairs(taken) do
            -- not lit TV screens and see-through parts
            if p.use and not own[p.obj] and not (cat and cat.screenPart == p.material) and not clear[p.material] then
                own[p.obj] = true
                dress(world, p.obj, p)
            end
        end
        for n, g in ipairs(groups) do
            local obj = inst.obj
            -- glowing pieces: inst.parts stays as it is
            if n > 1 and cat and cat.emissivePart then break end
            if n > 1 then
                obj = scene:NewObject()
                scene:ObjSetLit(obj, world.lit)
                inst.objs[#inst.objs + 1] = obj
                for _, p in ipairs(g.parts) do inst.parts[#inst.parts + 1] = { part = p[1], obj = obj, material = p[2] } end
            end
            dress(world, obj, g)
        end
        if #groups > 1 then inst:pose() end
    end)
    if not ok and debugLog then debugLog("my_room: materials of " .. tostring(id) .. ": " .. tostring(err)) end
end

-- pose for ModelIcon: the same part colours
function Mat.iconPose(id)
    return function(scene, model, obj, anim)
        local groups = groupsOf(model, id, 0)
        for n, g in ipairs(groups) do
            local o = n > 1 and scene:NewObject() or obj
            if g.color then scene:ObjSetColor(o, g.color[1], g.color[2], g.color[3]) end
            if n > 1 then for _, p in ipairs(g.parts) do model:SetPartObject(p[1], o) end end
        end
        model:Pose(scene, obj, anim, 0, 0, 0, 0, 0, 1)
        for n, g in ipairs(groups) do
            if n > 1 then for _, p in ipairs(g.parts) do model:SetPartObject(p[1], -1) end end
        end
    end
end

-- ==== floor and walls ====
-- kind: "floor" | "wall"; id: flooring or paint key, nil = default; nil on low
function Mat.surface(world, kind, id)
    if Mat.level < 1 then return nil end
    id = tostring(id or "default"):match("^([^:]+)")
    local key = kind .. ":" .. id
    local made = world._mats
    if made[key] ~= nil then return made[key] or nil end
    local list = data() and get(doc, "_surfaces")
    local set = list and get(list, kind)
    local name = set and (get(set, id) or get(set, "default"))
    local v = name and valuesOf(name) or nil
    if v and v.normalScale then
        local tex = (kind == "floor") and (A.FLOORPAINT[id] or A.TEX.wood) or (A.WALLPAINT[id] or A.TEX.wall)
        local file = A.NORMAL_FILE[tex]
        local ok = file and pcall(function()
            assert(world.scene:LoadTexture(tex + MAPS, file, { kind = "data" }))
        end)
        if ok then v.normalMap, v.normalGreenDown = tex + MAPS, true else v.normalScale = nil end
    end
    local lit = v and kind == "floor" and Look.floor(v)
    made[key] = v and make(world, v) or false
    if lit then Look.floorMade(made[key]) end
    return made[key] or nil
end

-- one object per surface kind, filled by Room:buildMap; world._shell = { { obj, kind, id } }
-- walls take light in linear light only, like world.wallObj
function Mat.shellBegin(world)
    for _, s in ipairs(world._shell or {}) do world.scene:DeleteObject(s.obj) end
    world._shell = {}
    if Mat.level < 1 then return end
    -- skirts, frames
    for obj, name in pairs({ [world.wallObj] = "skirt", [world.prop3dObj] = "frame" }) do
        local m = look(world, name)
        if m then world.scene:ObjSetMaterial(obj, m) end
    end
    if world.linearLight then world.scene:ObjSetLit(world.prop3dObj, true) end
end
function Mat.shellObj(world, base, kind, id)
    local m = Mat.surface(world, kind, id)
    if m == nil then return base end
    id = tostring(id or "default"):match("^([^:]+)")
    for _, s in ipairs(world._shell) do if s.kind == kind and s.id == id then return s.obj end end
    local o = world.scene:NewObject()
    world.scene:ObjSetLit(o, kind == "floor" or world.linearLight == true)
    world.scene:ObjSetMaterial(o, m)
    world._shell[#world._shell + 1] = { obj = o, kind = kind, id = id }
    return o
end

return Mat
