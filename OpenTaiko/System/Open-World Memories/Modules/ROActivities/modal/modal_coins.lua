---@diagnostic disable: undefined-global, undefined-field, need-check-nil
-- coin reward (amount > 0) and coin payment (amount < 0) around the coin purse
-- the first decide during the coins skips to the end, the next one closes

local Fx = require("modal_fx")
local CoinBox = require("CoinBox")
local Config = require("Core.Config")
local Layout = Config.load("Config/layout.json")
local Animation = Config.load("Config/animation.json")

local M = {}
M.__index = M

local L = Layout.coins
local T = Animation.coins
local BAG_CX, BAG_CY = L.bag_cx, L.bag_cy       -- coin purse rest centre
local BAG_W, BAG_H = L.bag_w, L.bag_h
local SLOT_X, SLOT_Y = L.slot_x, L.slot_y       -- coin slot centre in coin_purse.png
local BAG_FROM_X = -BAG_W                -- off screen left
local SLIDE_DUR = T.slide_s
local POUR_START = T.pour_start_s
local COIN_GAP, COIN_FALL = T.coin_gap_s, T.coin_fall_s
local COIN_FLY = T.coin_fly_s            -- spent coin flight time
local FLY_VX, FLY_VY, FLY_G = T.fly_vx, T.fly_vy, T.fly_gravity
local COIN_SIZE = L.coin_size            -- purse coin icon (44px) scaled up
local PURSE_W = L.purse_w
local OVERLAY = L.overlay_opacity
local HEADER_Y = L.header_y
local FADE_OUT = T.fade_out_s

-- burst options: motion from animation.json, colour from layout.json
local function sparks(motion, color)
    return { speed = motion.speed, size = motion.size, life = motion.life_s, color = color, gravity = motion.gravity }
end

local floor, min, max, cos, ceil = math.floor, math.min, math.max, math.cos, math.ceil

function M.new(A)
    local self = setmetatable({}, M)
    self.A = A
    self.purse = CoinBox.new{ w = PURSE_W, sfx = A.sfx.jingle }
    self.sparks = Fx.pool(A.tex.star, "add")
    self.tl = Fx.timeline()
    return self
end

local function splitCoins(amount)
    if amount <= 0 then return {} end
    local n = max(T.coins_min, min(T.coins_max, ceil(amount / T.coin_value)))
    if amount < T.coins_min then n = amount end
    local base, rest, values = floor(amount / n), amount % n, {}
    for i = 1, n do values[i] = base + (i <= rest and 1 or 0) end
    return values
end

-- amount > 0 gained, < 0 spent; total: balance after
function M:start(amount, total)
    amount = floor(tonumber(amount) or 0)
    self.spend = amount < 0
    amount = math.abs(amount)
    total = floor(tonumber(total) or (self.spend and 0 or amount))
    self.amount, self.total = amount, total
    self.header = LANG:GetString(self.spend and "MODAL_TITLE_SPEND" or "MODAL_TITLE_COIN")
    self.t, self.done, self.closing, self.closeT = 0, false, false, 0
    self.bagX, self.squashT, self.hopT, self.shakeT = BAG_FROM_X, 10, 10, 10
    self.coins = {}
    self.landed, self.remaining = 0, amount
    self.sparks:clear()
    self.purse:show(self.spend and (total + amount) or (total - amount))
    self.purse:setBonus(self.spend and -amount or amount)
    self.purse.x, self.purse.y = self.bagX - PURSE_W / 2, BAG_CY - BAG_H / 2 - L.purse_above

    local tl = self.tl
    tl.cues = {}
    tl:reset()
    tl:at(0, function() self.A:play("slide") end)
    local values = splitCoins(amount)
    for i, v in ipairs(values) do
        local at = POUR_START + (i - 1) * COIN_GAP
        tl:at(at, function()
            self.coins[#self.coins + 1] = { t0 = at, value = v, x = self:slotX() + (i % 3 - 1) * L.coin_spread_x, landed = false, i = i }
            if self.spend then self:leave(self.coins[#self.coins]) end
        end)
    end
    local lastStep = POUR_START + (#values - 1) * COIN_GAP
    self.lastLand = lastStep + (self.spend and COIN_FLY or COIN_FALL)
    tl:at((self.spend and lastStep + T.spend_end_s or self.lastLand + T.gain_end_s), function() self:finish(true) end)
end

function M:slotX() return self.bagX - BAG_W / 2 + SLOT_X end
function M:slotY() return BAG_CY - BAG_H / 2 + SLOT_Y end

-- a gained coin reaches the slot
function M:land(c)
    if c.landed then return end
    c.landed = true
    self.landed = self.landed + 1
    self.remaining = max(0, self.remaining - c.value)
    self.purse:add(c.value)
    self.purse:setBonus(self.remaining)
    self.squashT = 0
    self.A:play(c.i % 2 == 0 and "coin_alt" or "coin")
    self.sparks:burst(self:slotX(), self:slotY(), T.land_sparks.count, sparks(T.land_sparks, L.land_sparks_color))
end

-- spent coin leaves the slot; counted at once
function M:leave(c)
    if c.landed then return end
    c.landed = true
    self.landed = self.landed + 1
    self.remaining = max(0, self.remaining - c.value)
    self.purse:add(-c.value)
    self.purse:setBonus(-self.remaining)
    self.squashT, self.shakeT = 0, 0
    self.A:play(c.i % 2 == 0 and "coin_alt" or "coin")
    self.sparks:burst(self:slotX(), self:slotY(), T.leave_sparks.count, sparks(T.leave_sparks, L.leave_sparks_color))
end

-- all coins done: fanfare or till
function M:finish(withFanfare)
    if self.done then return end
    self.done = true
    self.remaining = 0
    self.purse.balance = self.total
    self.purse:setBonus(nil)
    if not withFanfare then return end
    if self.spend then
        self.A:play("pay")
        self.shakeT = 0
    else
        self.A:play("jingle")
        self.hopT = 0
        self.sparks:burst(BAG_CX, BAG_CY - L.finish_sparks_above, T.finish_sparks.count, sparks(T.finish_sparks, L.finish_sparks_color))
    end
end

function M:skip()
    for _, c in ipairs(self.coins) do c.landed = true end
    self.tl:jump(self.lastLand + 1)
    self.bagX = BAG_CX
    self.purse.rolling = self.total
    self:finish(false)
end

-- returns true once the closing fade is over
function M:update(dt, decide)
    if self.closing then
        self.closeT = self.closeT + dt
        self.purse:update(dt)
        return self.closeT >= FADE_OUT
    end
    self.t = self.t + dt
    self.tl:advance(dt)
    self.bagX = Fx.lerp(BAG_FROM_X, BAG_CX, Fx.outBack(Fx.span(self.t, 0, SLIDE_DUR), T.slide_overshoot))
    self.purse.x = self.bagX - PURSE_W / 2
    self.squashT, self.hopT, self.shakeT = self.squashT + dt, self.hopT + dt, self.shakeT + dt
    if not self.spend then
        for _, c in ipairs(self.coins) do
            if not c.landed and self.tl.t >= c.t0 + COIN_FALL then self:land(c) end
        end
    end
    self.purse:update(dt)
    self.sparks:update(dt)
    if decide then
        if self.done then
            self.closing = true
            self.purse:hide()
            self.A:play("close")
        else
            self:skip()
        end
    end
    return false
end

function M:draw()
    local A = self.A
    local fade = self.closing and (1 - Fx.span(self.closeT, 0, FADE_OUT)) or Fx.span(self.t, 0, T.fade_in_s)
    Fx.fill(A.fillCv, L.overlay_color, OVERLAY * fade)
    A.fontHeader:Draw(self.header, L.header_x, HEADER_Y, nil, nil, fade, 1, 0, "center")

    local squash = Fx.hump(Fx.span(self.squashT, 0, T.squash_s))
    local hop = Fx.hump(Fx.span(self.hopT, 0, T.hop_s))
    local shakeX = Fx.shake(T.shake_px, self.shakeT, T.shake_s)
    local py = BAG_CY - hop * T.hop_px
    Fx.draw(A.tex.coin_purse, self.bagX + shakeX, py + BAG_H / 2 * T.squash_y * squash, { sx = 1 + T.squash_x * squash, sy = 1 - T.squash_y * squash, opacity = fade })

    self.purse:draw()

    local slotY = self:slotY()
    for _, c in ipairs(self.coins) do
        if self.spend then
            -- spent coin flight, gone off screen
            local ft = self.tl.t - c.t0
            if ft >= 0 and ft < COIN_FLY and not self.done then
                local x = c.x + FLY_VX * ft + (c.i % 3 - 1) * T.fly_spread_vx * ft
                local y = slotY - FLY_VY * ft + 0.5 * FLY_G * ft * ft
                local spin = T.spin_min + T.spin_range * math.abs(cos(ft * T.fly_spin_freq + c.i))
                local gone = Fx.span(ft, COIN_FLY - T.vanish_s, T.vanish_s)
                if y < L.offscreen_y then self.purse:drawCoin(x, y, COIN_SIZE * spin, COIN_SIZE, fade * (1 - gone)) end
            end
        elseif not c.landed then
            local k = Fx.span(self.tl.t, c.t0, COIN_FALL)
            local y = Fx.lerp(L.coin_fall_from_y, slotY, Fx.inQuad(k))
            local spin = T.spin_min + T.spin_range * math.abs(cos(k * T.fall_spin_freq + c.i))
            local sink = k > T.sink_from and (1 - (k - T.sink_from) / T.sink_span) or 1
            self.purse:drawCoin(c.x, y, COIN_SIZE * spin, COIN_SIZE * sink, fade)
        end
    end
    self.sparks:draw(fade)
end

function M:stop()
    self.purse:hide()
    self.coins = {}
    self.sparks:clear()
end

function M:dispose()
    self.purse:dispose()
end

return M
