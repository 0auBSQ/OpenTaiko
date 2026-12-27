---@diagnostic disable: undefined-global, undefined-field, lowercase-global, need-check-nil
-- stone_lantern furniture: flame sprites in its light box and a point light
-- it.lit: saved with the room, off by default

local LT = {}

local ID = "stone_lantern"
local FRAMES = 6                         -- Textures/StoneLantern/fire_1.png .. fire_6.png
local FPS = 10
local FIRST_SPRITE = 4960                -- flame frame ids from here, then the glow
local GLOW_SPRITE = FIRST_SPRITE + FRAMES + 1
-- light box in model units (Japanese Stone Lamp by Flopsi): floor centre, flame and glow size
-- the glow starts under the floor, hidden by the stone, so it sorts behind the flame
local BOX = { x = 0.0, y = -0.06, z = -0.03 }
local FIRE_W, FIRE_H = 0.3, 0.28              -- frames are 56x52
local GLOW_W, GLOW_H, GLOW_DROP = 0.5, 0.56, 0.14
local BRIGHT = 1.35                      -- sprite tint
local LIGHT = { 1.0, 0.66, 0.32 }

local ctx = nil
local spritesFor = nil                   -- scene holding the registered sprites
local obj, objScene = nil, nil           -- one object for every flame
local clock = 0
local phases = {}                        -- placed lantern -> offset in the flame loop
local cos, sin, random, floor = math.cos, math.sin, math.random, math.floor

-- ctx: room(), scene(), propInstFor(it)
function LT.init(c) ctx = c end

-- kept over visits
local pictures = {}
local function picture(n)
    pictures[n] = pictures[n] or TEXTURE:CreateTexture("Textures/StoneLantern/" .. n .. ".png")
    return pictures[n]
end

local function registerSprites(scene)
    if spritesFor == scene then return true end
    local ok = pcall(function()
        for i = 1, FRAMES do
            scene:RegisterSpriteFromTexture(FIRST_SPRITE + i, picture("fire_" .. i))
        end
        scene:RegisterSpriteFromTexture(GLOW_SPRITE, picture("glow"))
    end)
    if ok then spritesFor = scene end
    return ok
end

local function eachLit(fn)
    if ctx == nil then return end
    local room = ctx.room()
    for _, it in ipairs(room and room.furniture or {}) do
        if it.id == ID and it.lit == true then
            local inst = ctx.propInstFor(it)
            if inst then fn(it, inst) end
        end
    end
end

function LT.tick(dt) clock = clock + dt end

-- model point -> world, through the instance pose
-- inst position is the model origin (Inst:setTransform already moved it off the anchor)
local function placer(inst)
    local yr = (inst.yaw or 0) * math.pi / 180
    local c, s, sc = cos(yr), sin(yr), inst.scale or 1
    return function(lx, ly, lz)
        return inst.x + sc * (c * lx + s * lz), inst.y + sc * ly, inst.z + sc * (-s * lx + c * lz)
    end, sc
end

-- each frame
function LT.draw()
    if ctx == nil then return end
    local scene = ctx.scene()
    if scene == nil then return end
    if objScene ~= scene then
        obj, objScene = scene:NewObject(), scene
        scene:ObjSetPass(obj, 1, 1, 1, 1, 255)
        scene:ObjSetCastShadow(obj, false)
        scene:ObjSetTint(obj, BRIGHT, BRIGHT, BRIGHT)
    end
    scene:ObjBegin(obj)
    if not registerSprites(scene) then return end
    eachLit(function(it, inst)
        local ok, at, sc = pcall(placer, inst)
        if not ok then return end
        local ph = phases[it]
        if ph == nil then ph = random() * FRAMES; phases[it] = ph end
        local frame = floor(clock * FPS + ph) % FRAMES + 1
        local x, y, z = at(BOX.x, BOX.y, BOX.z)
        local breathe = 1 + 0.05 * sin(clock * 7 + ph * 2.1)
        scene:ObjAddSprite(obj, x, y - GLOW_DROP * sc, z, GLOW_W * sc * breathe, GLOW_H * sc * breathe, GLOW_SPRITE, 1, 0)
        scene:ObjAddSprite(obj, x, y + 0.005, z, FIRE_W * sc, FIRE_H * sc, FIRST_SPRITE + frame, 1, 0)
    end)
end

-- lit lanterns' lights, added to the room's lights
function LT.lights()
    local out = {}
    eachLit(function(_, inst)
        local ok, at = pcall(placer, inst)
        if ok then
            local x, y, z = at(BOX.x, BOX.y + FIRE_H * 0.5, BOX.z)
            out[#out + 1] = { x = x, y = y, z = z, r = LIGHT[1], g = LIGHT[2], b = LIGHT[3],
                              intensity = 0.6, range = 3.5 }
        end
    end)
    return out
end

function LT.toggle(it) it.lit = not (it.lit == true) end

return LT
