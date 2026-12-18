---@diagnostic disable: undefined-global, undefined-field, lowercase-global, need-check-nil
-- OWM3d/core.lua: World scene and frame pipeline

local floor, sin, cos, pi = math.floor, math.sin, math.cos, math.pi

local Camera    = require("World.OWM3d.camera")
local Phys      = require("World.OWM3d.physics")
local Maps      = require("World.OWM3d.maps")
local Models    = require("World.OWM3d.models")
local Triggers  = require("World.OWM3d.triggers")
local Actors    = require("World.OWM3d.actors")
local DayNight  = require("World.OWM3d.daynight")
local Weather   = require("World.OWM3d.weather")
local Water     = require("World.OWM3d.water")
local Particles = require("World.OWM3d.particles")

local World = {}
World.__index = World

-- ==== Sky gradient (hour) ====
local function lerp(a, b, t) return a + (b - a) * t end
local function lerpRGB(a, b, t) return { lerp(a[1], b[1], t), lerp(a[2], b[2], t), lerp(a[3], b[3], t) } end
local SKY_KEYS = {
    { 0,  { 6, 8, 22 },    { 18, 16, 40 } },
    { 5,  { 14, 16, 40 },  { 60, 44, 70 } },
    { 7,  { 80, 110, 180 },{ 240, 150, 110 } },
    { 10, { 90, 140, 220 },{ 170, 200, 235 } },
    { 13, { 95, 150, 230 },{ 180, 205, 240 } },
    { 17, { 90, 130, 210 },{ 210, 180, 160 } },
    { 19, { 60, 60, 120 }, { 240, 130, 80 } },
    { 21, { 20, 22, 55 },  { 70, 50, 90 } },
    { 24, { 6, 8, 22 },    { 18, 16, 40 } },
}
local function skyAt(hour)
    for i = 1, #SKY_KEYS - 1 do
        local a, b = SKY_KEYS[i], SKY_KEYS[i + 1]
        if hour >= a[1] and hour <= b[1] then
            local t = (b[1] - a[1] > 0) and (hour - a[1]) / (b[1] - a[1]) or 0
            return lerpRGB(a[2], b[2], t), lerpRGB(a[3], b[3], t)
        end
    end
    return SKY_KEYS[1][2], SKY_KEYS[1][3]
end
World.skyAt = skyAt   -- used by daynight.lua and tests

-- ==== Construction ====
function World.new(o)
    o = o or {}
    local self = setmetatable({}, World)
    self.RW, self.RH = o.rw or 1280, o.rh or 720
    self.SW, self.SH = o.screenW or 1920, o.screenH or 1080
    self.gridW, self.gridH = o.gridW or 7, o.gridH or 7
    self.lit = o.lit ~= false

    local scene = SCENE3D:CreateScene(self.RW, self.RH)
    scene:SetMode("raster"); scene:SetLighting(self.lit); scene:SetThreads(8)
    if self.lit then
        scene:SetAmbient(0.40, 0.40, 0.46)
        scene:SetShadows(true)
    end
    scene:SetCameraNear(0.05)
    scene:SetFog(false, 0, 0, 0, 0, 0)
    self.scene = scene

    self.diorama = nil
    self.fogOn, self.fogNear, self.fogFar = true, 22, 120
    self.hour = o.hour                       -- nil = real local time

    -- ==== Layer objects ====
    local function obj(litFlag) local id = scene:NewObject(); scene:ObjSetLit(id, litFlag and self.lit or false); return id end
    self.floorObj  = obj(true)
    self.wallObj   = obj(true)
    self.roofObj   = obj(true)               -- separate: interiors hide roofs
    self.prop3dObj = obj(false)
    self._boxTarget = self.prop3dObj
    self.doorObj   = obj(true)
    self.gridObj   = obj(false); scene:ObjSetPass(self.gridObj, 1, 255, 255, 255, 42)
    self.ghostObj  = obj(false); scene:ObjSetPass(self.ghostObj, 1, 0, 0, 0, 150)
    self.hiliteObj = obj(false); scene:ObjSetPass(self.hiliteObj, 1, 80, 220, 120, 120)
    self.propObj   = obj(false); scene:ObjSetPass(self.propObj, 0, 0, 0, 0, 255)
    self.actorObj  = obj(false); scene:ObjSetPass(self.actorObj, 0, 0, 0, 0, 255)
    self.npcObj    = obj(false); scene:ObjSetPass(self.npcObj, 0, 0, 0, 0, 255)
    self.shadowObj = obj(false); scene:ObjSetPass(self.shadowObj, 1, 0, 0, 0, 150)
    self.bubbleObj = obj(false); scene:ObjSetPass(self.bubbleObj, 0, 0, 0, 0, 255)
    if scene.ObjSetCastShadow then scene:ObjSetCastShadow(self.bubbleObj, false) end
    self.markerObj = obj(false); scene:ObjSetPass(self.markerObj, 1, 255, 214, 110, 150)
    self.waterObj  = obj(false); scene:ObjSetPass(self.waterObj, 1, 255, 255, 255, 185)

    -- ==== Subsystems ====
    self.phys      = Phys.new(self)
    self.cam       = Camera.new(self, { yaw = o.yaw, pitch = o.pitch, fov = o.fov, dist = o.dist })
    self.models    = Models.new(self)
    self.triggers  = Triggers.new(self)
    self.actors    = Actors.new(self)
    self.maps      = Maps.new(self)
    self.weather   = Weather.new(self)
    self.water     = Water.new(self)
    self.particles = Particles.new(self)
    self.daynight  = DayNight.new(self)

    -- initial light = camera angles; daynight:update moves it after
    if self.lit then self:setLight(self.cam.canonYaw, self.cam.pitch) end
    self.cam:apply()
    return self
end

-- ==== Coordinates ====
-- cell (c, r) -> x = c..c+1, z = (gridH-1-r)..(gridH-r); 1 cell = 1 unit, +Y up
-- row 0 is the far side
function World:setGridSize(w, h) self.gridW, self.gridH = w, h end
function World:cellToWorld(c, r) return c + 0.5, (self.gridH - 1 - r) + 0.5 end
function World:worldToCell(wx, wz) return floor(wx), self.gridH - 1 - floor(wz) end
function World:footprintCenter(c, r, w, h) return c + w * 0.5, self.gridH - r - h * 0.5 end

function World:screenToCell(mx, my)
    local sx2, sy2 = self.SW / self.RW, self.SH / self.RH
    local best, bc, br = 1e18, nil, nil
    for r = 0, self.gridH - 1 do
        for c = 0, self.gridW - 1 do
            local wx, wz = self:cellToWorld(c, r)
            local px, py, depth = self.scene:WorldToScreen(wx, 0, wz)
            if depth > 0 then
                local dx, dy = px * sx2 - mx, py * sy2 - my
                local d = dx * dx + dy * dy
                if d < best then best, bc, br = d, c, r end
            end
        end
    end
    if best < (self.SW * 0.06) ^ 2 then return bc, br end
    return nil
end

function World:project(wx, wy, wz)
    local sx, sy, depth = self.scene:WorldToScreen(wx, wy, wz)
    return sx * (self.SW / self.RW), sy * (self.SH / self.RH), depth
end

-- sprite facing (1..4) from a world move, with hysteresis
local DIRV = { [1] = { -1, -1 }, [2] = { 1, -1 }, [3] = { 1, 1 }, [4] = { -1, 1 } }
function World:facingFromWorld(wx, wz, prev)
    if wx == 0 and wz == 0 then return prev or 2 end
    local yr = self.cam.yaw * pi / 180
    local sx = wx * cos(yr) - wz * sin(yr)
    local sy = wx * sin(yr) + wz * cos(yr)
    local mag = math.sqrt(sx * sx + sy * sy); if mag < 1e-5 then return prev or 2 end
    sx, sy = sx / mag, sy / mag
    if prev and DIRV[prev] then
        local pv = DIRV[prev]
        if (sx * pv[1] + sy * pv[2]) * 0.70710678 > 0.55 then return prev end
    end
    if sy >= 0 then return (sx >= 0) and 3 or 4
    else return (sx >= 0) and 2 or 1 end
end

-- ==== Shadow light ====
-- optional cache for stages owning scene settings
function World:setting(key, method, ...)
    local cache = self.settings
    if cache then
        local args = cache[key]
        if not args then args = {}; cache[key] = args end
        local changed = false
        for i = 1, select("#", ...) do
            local value = select(i, ...)
            if args[i] ~= value then args[i], changed = value, true end
        end
        if not changed then return end
    end
    method(self.scene, ...)
end

function World:setLight(yawDeg, pitchDeg)
    if self.settings then self.settings.sun, self.settings.ground = nil, nil end
    local yr = (yawDeg or self.cam.canonYaw) * pi / 180
    self.lightDx, self.lightDz = sin(yr), cos(yr)
    local el = (-(pitchDeg or self.cam.pitch)) * pi / 180
    self.lightInvTan = 1.0 / math.max(0.18, math.tan(el))
    self.scene:ObjSetTint(self.shadowObj, 0, 0, 0)
    self.scene:SetGroundSpriteLight(self.lightDx, self.lightDz, math.min(self.lightInvTan, 3.2))
    local ca = math.cos(el)
    self.scene:SetSun(-self.lightDx * ca, math.sin(el), -self.lightDz * ca, 0.85, 0.82, 0.72)
end

-- ==== Post and fog ====
function World:setDiorama(tilt, sat, vig, bloom)
    if tilt == nil then self.diorama = nil
    else self.diorama = { tilt = tilt or 2.2, sat = sat or 1.2, vig = vig or 0.28, bloom = bloom or 0.5 } end
end
function World:setFog(on, near, far)
    self.fogOn = on and true or false
    if near then self.fogNear = near end
    if far then self.fogFar = far end
end
function World:setTerrainLook(look) return require("World.OWM3d.terrain").setLook(self, look) end
function World:setGrassTile(tile) return require("World.OWM3d.terrain").setGrass(self, tile) end
-- soft: radius in shadow texels; fade: share of the half extent
function World:setShadowFilter(soft, fade)
    if self.scene.SetShadowFilter == nil then return false end
    self.scene:SetShadowFilter(soft or 0, fade or 0)
    return true
end
-- k: 0..1 (0 = smooth)
function World:setCelShade(k)
    if self.scene.SetStyleHook == nil then return false end
    require("World.OWM3d.cel").apply(self.scene, k)
    return true
end
-- post shader passthroughs (no-op without engine support)
function World:setPostShader(src) if self.scene.SetPostShader then self.scene:SetPostShader(src or "") end end
function World:setPostUniform(slot, a, b, c, d) if self.scene.SetPostUniform then self.scene:SetPostUniform(slot, a or 0, b or 0, c or 0, d or 0) end end

-- ==== Map registry ====
function World:registerMap(id, def) self.maps:register(id, def) end
function World:loadMap(id, spawnName) return self.maps:load(id, spawnName) end
function World:unloadMap() self.maps:unload() end
function World:currentMap() return self.maps.current end

-- ==== Texture pool ====
-- one id per name for the world's lifetime: re-registering replaces the pixels
function World:texIdFor(name)
    self.texPool = self.texPool or { ids = {}, next = 5000 }
    local id = self.texPool.ids[name]
    if id == nil then
        id = self.texPool.next
        self.texPool.next = id + 1
        self.texPool.ids[name] = id
    end
    return id
end

-- ==== Memory stats ====
function World:getMemoryStats()
    local s = { luaKB = math.floor(collectgarbage("count")) }
    if self.scene.GetMemoryStats then
        local tex, texBytes, sprites, objects, grass, particles = self.scene:GetMemoryStats()
        s.tex, s.texBytes, s.sprites, s.objects, s.grass, s.particles =
            tex, texBytes, sprites, objects, grass, particles
    end
    if self.phys and self.phys.w and self.phys.w.StaticTriCount then s.physTris = self.phys.w:StaticTriCount() end
    if self.models and self.models.cache then
        local n = 0
        for _ in pairs(self.models.cache) do n = n + 1 end
        s.models = n
    end
    if self.scene.GetRendererStats then s.renderer = self.scene:GetRendererStats() end
    return s
end

-- ==== Stage-exit disposal ====
function World:dispose()
    pcall(function() self.maps:unload() end)
    pcall(function() self.scene:Dispose() end)
    if MODEL and MODEL.PurgeCache then pcall(function() MODEL:PurgeCache() end) end
end

-- ==== Frame pipeline ====
-- per frame: update, render, blit
-- px, py, pz: player focus (triggers, camera collision)
function World:update(dt, px, py, pz)
    self.time = (self.time or 0) + dt
    if self.scene.SetTime then self.scene:SetTime(self.time) end
    self.models:update(dt)
    self.phys:step(dt)
    if px ~= nil then self.triggers:update(dt, px, py or 0, pz or 0) end
    if self.maps.current and self.maps.current.updateDoors then self.maps.current:updateDoors(dt, px, pz) end
    if self.settings then self.weather:update(dt, px, py, pz) end
    if self.lit then self.daynight:update(dt) end
    if not self.settings then self.weather:update(dt, px, py, pz) end
    self.particles:update(dt)
    self.cam:update(dt)
    if self.deferWater then self.waterDt = (self.waterDt or 0) + dt
    else self.water:update(dt) end
end

-- solid sky colour; nil restores the day sky
function World:setSolidSky(r, g, b)
    if r == nil then
        if self.solidSky ~= nil and self.daynight then self.daynight._skyInstalled = false end
        if self.blackSky then self.scene:SetBlackSky(false); self.blackSky = nil end
        self.solidSky = nil
        return
    end
    self.solidSky = { r, g, b }
    if self.scene.SetSkyShader then
        self.blackSky = self.gpuBlackSky and r == 0 and g == 0 and b == 0 and self.scene.SetBlackSky ~= nil
        if self.blackSky then self.scene:SetBlackSky(true)
        else pcall(function() self.scene:SetSkyShader("") end) end
    end
end

-- transparent clear: the scene draws over what the stage drew before blit()
-- falls back to black without ClearTransparent
function World:setTransparentSky()
    self.solidSky, self.blackSky = "none", nil
    if self.scene.SetSkyShader then pcall(function() self.scene:SetSkyShader("") end) end
end

function World:drawSky()
    if self.solidSky == "none" then
        self.curSky = { top = { 0, 0, 0 }, hor = { 0, 0, 0 } }
        if self.scene.ClearTransparent then self.scene:ClearTransparent()
        else self.scene:FillRect(0, 0, self.RW, self.RH, 0, 0, 0, 255) end
        return
    end
    if self.solidSky then
        local c = self.solidSky
        self.curSky = { top = c, hor = c }
        if self.blackSky and self.scene:SkyShaderActive() then return end
        self.scene:FillRect(0, 0, self.RW, self.RH, floor(c[1]), floor(c[2]), floor(c[3]), 255)
        return
    end
    local hour = self.hour
    if not hour then local t = os.date("*t"); hour = t.hour + t.min / 60 end
    local top, hor = skyAt(hour)
    self.curSky = { top = top, hor = hor }          -- fog and reflections read this on both paths
    local dn = self.daynight
    local pal = dn and dn.paletteHour == hour and dn.palette or require("World.OWM3d.sky").paletteAt(hour)
    if self.scene.SetSkyColors then
        self:setting("sky", self.scene.SetSkyColors, pal.hor[1], pal.hor[2], pal.hor[3], pal.zen[1], pal.zen[2], pal.zen[3])
    end
    -- GPU sky shader: skip the 2D bands
    if self.scene.SkyShaderActive and self.scene:SkyShaderActive() and self.daynight and self.daynight.sunX then
        local cover = 0.45 * (self.weather and self.weather.rain or 0)
        require("World.OWM3d.sky").update(self.scene, self.cam.fov, self.RW, self.RH,
            dn.sunX, dn.sunY, dn.sunZ, dn.dayF or 1, dn.nightF or 0, hour, cover, pal)
        return
    end
    local bands = 18; local bh = self.RH / bands
    for i = 0, bands - 1 do
        local f = i / (bands - 1)
        local c = lerpRGB(top, hor, f)
        self.scene:FillRect(0, floor(i * bh), self.RW, floor(bh) + 2, floor(c[1]), floor(c[2]), floor(c[3]), 255)
    end
end

function World:render()
    self:drawSky()
    if self.deferWater then
        if self.lastActorCount ~= self.actorCount then
            self.lastActorCount = self.actorCount
            self.actorRevision = (self.actorRevision or 0) + 1
        end
        self.water:update(self.waterDt or 0)
        self.waterDt = 0
    end
    local d = self.cam.dist or 0
    if self.fogOn and self.curSky then
        local h = self.curSky.hor
        local wf = self.weatherFogScale or 1   -- rain fog scale
        self:setting("SetFog", self.scene.SetFog, true, h[1], h[2], h[3], d + (self.fogNear or 24) * wf, d + (self.fogFar or 60) * wf)
    else
        self:setting("SetFog", self.scene.SetFog, false, 0, 0, 0, 0, 0)
    end
    if self.scene.SetDiorama then
        local g = self.diorama
        if g then self:setting("SetDiorama", self.scene.SetDiorama, true, g.tilt, g.sat, g.vig, g.bloom)
        else self:setting("SetDiorama", self.scene.SetDiorama, false, 0, 1, 0, 0) end
    end
    if self._grassTile and self.scene.GrassTileFocus then self.scene:GrassTileFocus(self.cam.tx, self.cam.tz) end
    if self.scene.SetShadowFocus then
        local f = self.shadowFocus   -- { x, y, z } from the stage; nil = camera target
        if f then self.scene:SetShadowFocus(f[1], f[2], f[3])
        else self.scene:SetShadowFocus(self.cam.tx, self.cam.ty, self.cam.tz) end
    end
    self.scene:Render()
    self.scene:Upload()
    -- print shader compile errors once
    if self.scene.GetShaderError then
        local err = self.scene:GetShaderError()
        if err ~= "" and err ~= self._lastShaderErr then
            self._lastShaderErr = err
            print("[OWM3d] shader error: " .. err)
        end
    end
end

function World:blit()
    self.scene:SetColor(1, 1, 1); self.scene:SetOpacity(1.0)
    self.scene:SetScale(self.SW / self.RW, self.SH / self.RH)
    self.scene:Draw(0, 0)
end

return World
