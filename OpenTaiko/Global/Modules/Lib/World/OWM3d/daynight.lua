---@diagnostic disable: undefined-global, undefined-field, lowercase-global, need-check-nil
-- OWM3d/daynight.lua: day/night cycle and scheduled point lights

local sin, cos, pi, max, min, abs = math.sin, math.cos, math.pi, math.max, math.min, math.abs

local SWAP_FADE = 0.25          -- game hours on each side of the sun-moon switch

local DayNight = {}
DayNight.__index = DayNight

function DayNight.new(world)
    local self = setmetatable({}, DayNight)
    self.world = world
    self.hour = world.hour or 12
    self.cycleSpeed = 0            -- game-hours per real second (0 = follow world.hour / clock)
    self.lightDefs = nil           -- current map's light defs
    self._lightsDirty = true
    self._nightF = -1              -- last applied night factor
    self._flicker = false
    self._t = 0
    return self
end

function DayNight:setHour(h) self.hour = h % 24; self.world.hour = self.hour; self.clockHour = nil; self._lightsDirty = true end
-- secondsPerDay: real seconds per 24h; 0/nil follows world.hour or the clock
function DayNight:enableCycle(secondsPerDay)
    self.cycleSpeed = (secondsPerDay and secondsPerDay > 0) and (24 / secondsPerDay) or 0
end

-- map light list (nil on unload)
-- flicker > 0 or live = true: rebuild every frame (live: owner writes the colour)
function DayNight:setLights(defs)
    self.lightDefs = defs
    self._lightGrid = nil
    self._flicker = false
    for _, l in ipairs(defs or {}) do if l.live or (not self.freezeFlicker and (l.flicker or 0) > 0) then self._flicker = true end end
    self._lightsDirty = true
end

-- 0 = day, 1 = night
local function nightFactor(hour)
    if hour >= 6 and hour <= 19 then
        local d = sin(pi * (hour - 6) / 13)
        return 1 - min(1, d * 3.2)
    end
    return 1
end
DayNight.nightFactor = nightFactor

-- projected edge at the shadow radius, in shadow texels
local function stableDirection(self, yaw, el, hour, dt)
    local last = self.lastHour
    self.lastHour = hour
    if self.shadowSize and last and abs(hour - last) <= dt * 0.04 and el > 0.38 then
        local half = self.world.shadowHalf or 48
        local limit = 0.4 * (2 * half / self.shadowSize)
        local dy, de = yaw - self.yaw, el - self.el
        local shift = half * de / sin(el)
        if (half * dy)^2 + shift^2 < limit^2 then return self.yaw, self.el end
    end
    self.yaw, self.el = yaw, el
    return yaw, el
end

local CELL, CELL_MARGIN = 96, 4

local function lightCell(pos, current)
    if current and pos >= current * CELL - CELL_MARGIN and pos <= (current + 1) * CELL + CELL_MARGIN then
        return current
    end
    return math.floor(pos / CELL)
end

-- target cells touched by each light, in authored order
local function lightGrid(defs, reach)
    local grid = { reach = reach, radius = reach }
    for i, l in ipairs(defs) do
        local r = reach + (l.range or 6)
        grid.radius = max(grid.radius, r)
        for x = math.floor((l.x - r) / CELL), math.floor((l.x + r) / CELL) do
            local dx = max(0, x * CELL - l.x, l.x - (x + 1) * CELL)
            local col = grid[x]
            if not col then col = {}; grid[x] = col end
            for z = math.floor((l.z - r) / CELL), math.floor((l.z + r) / CELL) do
                local dz = max(0, z * CELL - l.z, l.z - (z + 1) * CELL)
                if dx * dx + dz * dz <= r * r then
                    local cell = col[z]
                    if not cell then cell = {}; col[z] = cell end
                    cell[#cell + 1] = i
                end
            end
        end
    end
    return grid
end

-- distance to the retained cell, including the widest light
function DayNight:lightDistance(x, z)
    local g = self._lightGrid
    if not g then return nil end
    local dx = max(0, g.x * CELL - x, x - (g.x + 1) * CELL)
    local dz = max(0, g.z * CELL - z, z - (g.z + 1) * CELL)
    return math.sqrt(dx * dx + dz * dz) - g.radius
end

local function intensity(self, l, i)
    local it, fl = l.intensity or 1, l.flicker or 0
    if fl > 0 and not self.freezeFlicker then
        local w = sin(self._t * 9.1 + i * 2.3) * 0.6 + sin(self._t * 23.7 + i * 5.1) * 0.4
        it = it * (1 + fl * 0.35 * w)
    end
    return it
end

-- linear lamps are converted over the ambient: send them again when it or their factor moved
local function ambientMoved(self)
    if not self.world.linearLight then return false end
    local a, was, tune = self.world.dispA, self.lampA, self.world.lightTune
    return not was or was.point ~= (tune and tune.point) or max(abs(a[1] - was[1]), abs(a[2] - was[2]), abs(a[3] - was[3])) > 0.01
end
local function keepAmbient(self)
    if not self.world.linearLight then return end
    local a, was, tune = self.world.dispA, self.lampA or {}, self.world.lightTune
    was[1], was[2], was[3], was.point = a[1], a[2], a[3], tune and tune.point
    self.lampA = was
end

local function indexedLights(self, scene, lampsOn)
    local cam, grid, prof = self.world.cam, self._lightGrid, self.prof
    local x, z = lightCell(cam.tx, grid and grid.x), lightCell(cam.tz, grid and grid.z)
    if not grid or grid.reach ~= self.lightReach or grid.x ~= x or grid.z ~= z or self._lampsOn ~= lampsOn or ambientMoved(self) then
        if prof then prof.start("lightIndex") end
        if not grid or grid.reach ~= self.lightReach then
            grid = lightGrid(self.lightDefs, self.lightReach)
            self._lightGrid = grid
        end
        grid.x, grid.z, grid.live = x, z, {}
        local slot = 0
        keepAmbient(self)
        scene:ClearLights()
        for _, i in ipairs(grid[x] and grid[x][z] or {}) do
            local l = self.lightDefs[i]
            if not l.nightOnly or lampsOn then
                local r, g, b, k = self.world:lampNumbers(l.r, l.g, l.b, intensity(self, l, i))
                scene:AddLightRanged(l.x, l.y, l.z, r, g, b, k, l.range or 6)
                if l.live or ((l.flicker or 0) > 0 and not self.freezeFlicker) then grid.live[slot] = i end
                slot = slot + 1
            end
        end
        self._lampsOn, self._lightsDirty = lampsOn, false
        if prof then prof.count("lightAdds", slot); prof.stop("lightIndex") end
    elseif next(grid.live) then
        if prof then prof.start("flicker") end
        for slot, i in pairs(grid.live) do
            local l = self.lightDefs[i]
            scene:SetLightColor(slot, self.world:lampNumbers(l.r, l.g, l.b, intensity(self, l, i)))
            if prof then prof.count("lightUpdates") end
        end
        if prof then prof.stop("flicker") end
    end
end

function DayNight:update(dt)
    local world = self.world
    self._t = self._t + dt
    if self.cycleSpeed > 0 then
        self.hour = (self.hour + dt * self.cycleSpeed) % 24
        world.hour = self.hour
    elseif world.hour ~= nil and world.hour ~= self.clockHour then
        self.hour = world.hour
    elseif world.hour == nil or self._t >= self.clockNext then
        local t = os.date("*t")
        self.hour = t.hour + t.min / 60
        world.hour, self.clockHour, self.clockNext = self.hour, self.hour, self._t + 5   -- read again after 5 s
    end
    local hour = self.hour
    local scene = world.scene
    -- stage overrides: colours { r, g, b }, nil = defaults
    if self.prepareLook then self:prepareLook(hour) end
    local look = self.look
    local pal = require("World.OWM3d.sky").paletteAt(hour, self.palette)
    self.palette, self.paletteHour = pal, hour

    local daylight = 0
    if hour >= 6 and hour <= 19 then daylight = max(0, sin(pi * (hour - 6) / 13)) end
    local nightF = nightFactor(hour)

    -- ==== Sun and moon ====
    -- azimuth east to west; the moon reuses the arc
    local prog = (hour >= 6 and hour <= 19) and (hour - 6) / 13 or ((hour > 19 and hour - 19 or hour + 5) / 11)
    local yawDeg = 55 + prog * 110                       -- oblique: shadows keep their shape
    local elDeg = 14 + ((daylight > 0) and daylight or 0.35) * 48
    local yr, el = yawDeg * pi / 180, elDeg * pi / 180
    self.sunX, self.sunY, self.sunZ = -sin(yr) * cos(el), sin(el), -cos(yr) * cos(el)
    yr, el = stableDirection(self, yr, el, hour, dt)
    local dx, dz = sin(yr), cos(yr)
    -- sun colour from sky.paletteAt (same keys as the sky)
    local sr, sg, sb
    if daylight > 0 then
        local dim = (0.25 + 0.75 * min(1, daylight * 2.5)) * 0.92
        sr, sg, sb = pal.sun[1] * dim, pal.sun[2] * dim * 0.92, pal.sun[3] * dim * 0.82
        local color = look and look.daySun
        if color then sr, sg, sb = sr * color[1], sg * color[2], sb * color[3] end
    else
        sr, sg, sb = 0.13, 0.15, 0.24                    -- moonlight (keeps the shadow map on)
        local color = look and look.moon
        if color then sr, sg, sb = color[1], color[2], color[3] end
    end
    -- sun to moon at 19:00 and 6:00: the light fades to 0 around the switch, so its jump in direction casts no visible shadow
    local swap = min(abs(hour - 19), abs(hour - 6), abs(hour + 24 - 19), abs(hour - 24 - 6))
    local fade = min(1, swap / SWAP_FADE)
    fade = fade * fade * (3 - 2 * fade)
    sr, sg, sb = sr * fade, sg * fade, sb * fade
    local rain = world.weather and world.weather.rain or 0
    local direct = 1 - 0.6 * rain * rain
    local ca = cos(el)
    world.lightDx, world.lightDz = dx, dz
    world.lightInvTan = 1.0 / max(0.18, math.tan(el))

    -- ==== Ambient (tinted by sky zenith) ====
    local zen = pal.zen
    local ar = (0.42 - 0.25 * nightF) * (0.85 + 0.5 * zen[1])
    local ag = (0.42 - 0.24 * nightF) * (0.85 + 0.4 * zen[2])
    local ab = (0.47 - 0.20 * nightF) * (0.85 + 0.35 * zen[3])
    if look then
        local d, n = look.dayAmb, look.nightAmb
        if d then ar, ag, ab = ar * d[1], ag * d[2], ab * d[3] end
        if n then ar, ag, ab = ar + (n[1] - ar) * nightF, ag + (n[2] - ag) * nightF, ab + (n[3] - ab) * nightF end
    end

    if world.air and not self.interior then
        -- the picture has the real height, shadows keep the one above
        -- at night the sun goes on under the horizon, from 165 to 55 degrees
        local turn = (hour < 6 or hour > 19) and 165 + prog * 250 or yawDeg
        local l = world.air:setSun(daylight > 0 and 62 * daylight or -35 * sin(pi * prog), turn + 180)
        local a = l.ambient
        ar, ag, ab = max(a[1], ar * nightF * 0.8), max(a[2], ag * nightF * 0.8), max(a[3], ab * nightF * 0.8)
        if daylight > 0 then sr, sg, sb = l.sun[1] * fade, l.sun[2] * fade, l.sun[3] * fade end
    end

    if not self.interior then
        sr, sg, sb = sr * direct, sg * direct, sb * direct
        ar, ag, ab, sr, sg, sb = world:lightNumbers(ar, ag, ab, sr, sg, sb, nightF)
        world:setting("sun", scene.SetSun, -dx * ca, sin(el), -dz * ca, sr, sg, sb)
        local rays, air = world.rays, world.air or self
        if rays and rays.sky then rays:setSun(air.x or self.sunX, air.y or self.sunY, air.z or self.sunZ, sr, sg, sb)
        elseif rays then rays:setSun(-dx * ca, sin(el), -dz * ca, sr, sg, sb) end
        world:setting("ground", scene.SetGroundSpriteLight, dx, dz, min(world.lightInvTan, 3.2))
        if world.shadowObj then world:setting("shadowTint", scene.ObjSetTint, world.shadowObj, 0, 0, 0) end
    end

    self.dayF = min(1, daylight * 2.2)
    self.nightF = nightF
    if not self._skyInstalled and scene.SetSkyShader and not world.solidSky then
        self._skyInstalled = true
        if world.air then world.air:install() else require("World.OWM3d.sky").install(scene) end
    end

    if not self.interior then world:setting("ambient", scene.SetAmbient, ar, ag, ab) end

    -- ==== Colour grade ====
    if not self.interior and scene.SetColorGrade then
        local duskW = 0
        if daylight > 0.03 and daylight < 0.45 then duskW = 1 - math.abs(daylight - 0.24) / 0.21 end
        duskW = max(0, min(1, duskW))
        if look and look.duskGrade then duskW = duskW * look.duskGrade end
        local exp = 1.0 - 0.22 * nightF
        local gr = 1.0 + 0.10 * duskW - 0.16 * nightF
        local gg = 1.0 - 0.02 * duskW - 0.09 * nightF
        local gb = 1.0 - 0.12 * duskW + 0.13 * nightF
        if look then
            local exposure = look.nightExposure
            if exposure then exp = 1.0 - (1.0 - exposure) * nightF end
            local g = look.nightGrade
            if g then
                gr = 1.0 + 0.10 * duskW + (g[1] - 1.0) * nightF
                gg = 1.0 - 0.02 * duskW + (g[2] - 1.0) * nightF
                gb = 1.0 - 0.12 * duskW + (g[3] - 1.0) * nightF
            end
        end
        local weather = world.weather
        if weather and weather.applyGrade then exp, gr, gg, gb = weather:applyGrade(exp, gr, gg, gb) end
        world:setting("grade", scene.SetColorGrade, exp, gr, gg, gb)
    end

    -- ==== Point lights ====
    local lampsOn = nightF > 0.35
    if self.lightReach and not self.interior and self.lightDefs and scene.SetLightColor
        and world.cam and world.cam.tx and world.cam.tz then
        if self.prof then self.prof.start("lights") end
        indexedLights(self, scene, lampsOn)
        if self.prof then self.prof.stop("lights") end
    elseif self._lightGrid or self._lightsDirty or self._flicker or (lampsOn ~= self._lampsOn) or ambientMoved(self) then
        self._lightGrid = nil
        self._lightsDirty = false
        self._lampsOn = lampsOn
        local prof = self.prof
        if prof then prof.start("lights") end
        keepAmbient(self)
        scene:ClearLights()
        for i, l in ipairs(self.lightDefs or {}) do
            if not l.nightOnly or lampsOn then
                local r, g, b, k = world:lampNumbers(l.r, l.g, l.b, intensity(self, l, i))
                scene:AddLightRanged(l.x, l.y, l.z, r, g, b, k, l.range or 6)
                if prof then prof.count("lightAdds") end
            end
        end
        if prof then prof.stop("lights") end
    end
    self._nightF = nightF
end

return DayNight
