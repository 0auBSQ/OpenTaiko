---@diagnostic disable: undefined-global, lowercase-global, need-check-nil
-- SimpleUI slider: click/drag, or Left/Right when focused
--   ui:slider{ x=, y=, w=, min=0, max=100, step=1, value=50, showValue=true, onChange=function(v) end }
-- the number draws right of the track, outside w; valueW = n keeps n px of w for it, valueRight = true ends it there

local Widget = require("UI.SimpleUI.widget")
local U      = require("UI.SimpleUI.util")
local Shape  = require("UI.SimpleUI.shape")

local Slider = setmetatable({}, { __index = Widget })
Slider.__index = Slider

-- a drag moves the value nearly every frame: its tick plays at most this often (s), not on each step
local DRAG_TICK_S = 0.06

function Slider.new(o)
    o = o or {}
    o.w = o.w or 420; o.h = o.h or 46
    local self = Widget.new(o)
    setmetatable(self, Slider)
    self.min = o.min or 0
    self.max = o.max or 100
    self.step = o.step or 1
    self.navStep = o.navStep   -- key/pad step (nil: the snap step)
    self.value = o.value or self.min
    self.valueW = o.valueW or 0
    self.valueRight = o.valueRight == true
    if o.showValue == nil or o.showValue == true then
        self.showValue = function (sl) return tostring(math.floor(sl.value)) end
    else
        self.showValue = o.showValue
    end
    return self
end

-- track width (w less valueW)
function Slider:trackW() return self.w - self.valueW end

function Slider:_snap(v)
    v = U.clamp(v, self.min, self.max)
    if self.step and self.step > 0 then v = self.min + math.floor((v - self.min) / self.step + 0.5) * self.step end
    return U.clamp(v, self.min, self.max)
end

function Slider:_frac() return (self.max > self.min) and (self.value - self.min) / (self.max - self.min) or 0 end

-- noSfx: onChange runs, the tick doesn't play
function Slider:setValue(v, silent, noSfx)
    local nv = self:_snap(v)
    if nv == self.value then return false end
    self.value = nv
    if not silent then
        if self.onChange and self.onChange(self.value, self) then return end
        if not noSfx then self:playSfx("move") end
    end
    return true
end

-- no click sound; Decide goes to onDecide()
function Slider:onActivate() end

-- only the track takes the mouse
function Slider:hitTest(px, py)
    return U.pointInRoundRect(px, py, self.x, self.y, self:trackW(), self.h, self:radius())
end

function Slider:restyle()
    self:resolveStyle()
    local c = self.eff.colors
    local th = math.floor(self.h * 0.5)          -- track height
    local ow = math.max(3, self.eff.outlineWidth - 1)
    local m = 4
    self._trackH = th
    self._trackR = math.floor(th * 0.5)          -- knob travel and fill span: [x+R, x+w-R]
    self._ow = ow
    self._m = m
    local w = self:trackW()
    self:bakeShared("_track", "slider.track", w + 2 * m, th + 2 * m, function(track)
        Shape.panel(track, m, m, w, th, { radius = th * 0.5, outline = { col = c.outline, width = ow }, top = c.track, bottom = U.shade(c.track, 0.92) })
    end, { m = m }, th, ow)
    -- fill: two pieces baked once
    --   _capL: left cap, radius = track interior radius
    --   _mid: flat gradient strip, scaled horizontally to the knob
    self._fillH = math.max(2, th - 2 * ow)
    self._capW = math.ceil(self._fillH * 0.5)
    local capW, fillH = self._capW, self._fillH
    self:bakeShared("_capL", "slider.cap", capW, fillH, function(cap)
        Shape.fillFillBar(cap, 0, 0, capW, fillH, fillH * 0.5, c.primary, c.primary2)
    end)
    local STRIP = 8
    self:bakeShared("_mid", "slider.mid", STRIP, fillH, function(mid)
        Shape.fillRoundGradient(mid, 0, 0, STRIP, fillH, 0, c.primary, c.primary2)
    end, { w = STRIP })
    -- knob and tintable pip
    local kd = self.h  -- knob diameter
    self:bakeShared("_knob", "slider.knob", kd + 2 * m, kd + 2 * m, function(knob)
        Shape.fillRoundAA(knob, m, m, kd, kd, kd * 0.5, c.outline)
        Shape.fillRound(knob, m + ow, m + ow, kd - 2 * ow, kd - 2 * ow, (kd - 2 * ow) * 0.5, c.surface)
    end, { m = m, d = kd }, ow)
    local pipd = math.max(2, math.floor(kd * 0.30))
    self:bakeShared("_pip", "slider.pip", pipd + 2 * m, pipd + 2 * m, function(pip)
        Shape.fillRound(pip, m, m, pipd, pipd, pipd * 0.5, { 255, 255, 255, 255 })
    end, { m = m, d = pipd })
    -- ring around the track only
    local fw = self.w
    self.w = w
    self:bakeRing()
    self.w = fw
end

local function step(self, dir) self:setValue(self.value + dir * (self.navStep or self.step)) end
Widget.editable(Slider, step)

function Slider:update(ctx)
    Widget.update(self, ctx)
    local R = self._trackR
    local capturing, silence = self.capturing, false
    -- losing focus ends the capture quietly (no cancel)
    if not self.focused then capturing = false; silence = true end
    self._tickWait = math.max(0, (self._tickWait or 0) - (ctx.dt or 0))
    if self.pressed and ctx.mPressing then
        capturing = true
        self._dragging = true
        local frac = (ctx.mx - (self.x + R)) / math.max(1, self:trackW() - 2 * R)
        local tick = self._tickWait == 0
        if self:setValue(self.min + U.clamp(frac, 0, 1) * (self.max - self.min), false, not tick) then
            silence = true
            if tick then self._tickWait = DRAG_TICK_S end
        end
    elseif self._dragging then
        -- the edit mode of a drag ends with it, so Cancel isn't needed to leave it
        self._dragging = false
        capturing = false; silence = true
    elseif ctx.mPressing then
        capturing = false
    end
    self:setCapturing(capturing, silence)
end

function Slider:draw()
    if not self.visible then return end
    local s = self._scaleCur
    local tw = self:trackW()
    local cy = math.floor(self.y + self.h * 0.5)
    local R = self._trackR
    if self._ring and self._hiCur > 0.01 then self:drawPiece(self._ring, self.x + tw * 0.5, cy, 1, self._hiCur) end
    self:drawPiece(self._track, self.x + tw * 0.5, cy, 1, 1)
    -- fill: fixed cap + mid strip scaled to the knob (no per-frame bake)
    local frac = self:_frac()
    local kx = self.x + R + frac * (tw - 2 * R)
    local top = cy - math.floor(self._fillH * 0.5)
    local capX = self.x + self._ow
    local cap = self._capL.canvas
    cap:SetColor(1, 1, 1); cap:SetOpacity(1); cap:SetScale(1, 1)
    cap:Draw(math.floor(capX), top)
    local midStart = capX + self._capW - 2          -- 2 px overlap with the cap (no seam)
    local midW = kx - midStart
    if midW > 0 then
        local mid = self._mid.canvas
        mid:SetColor(1, 1, 1); mid:SetOpacity(1)
        mid:SetScale(midW / self._mid.w, 1)
        mid:Draw(math.floor(midStart), top)
        mid:SetScale(1, 1)
    end
    local pipColor = self._hiCapCur > 0.01
        and U.lerpColor(self.eff.colors.primary, self.eff.colors.accent, self._hiCapCur)
        or self.eff.colors.primary
    self:drawPiece(self._knob, kx, cy, s, 1)
    local pip = self._pip.canvas
    pip:SetColor(pipColor[1] / 255, pipColor[2] / 255, pipColor[3] / 255); pip:SetOpacity((pipColor[4] or 255) / 255)
    pip:SetScale(s, s)
    pip:DrawAtAnchor(math.floor(kx), cy, "center")
    pip:SetColor(1, 1, 1); pip:SetScale(1, 1)
    if self.showValue then
        local sz = self.eff.font.small
        local y = cy - math.floor(self.mgr:textHeight(sz) * 0.5) + self.mgr:textNudge(sz)
        local textColor = self._hiCapCur > 0.01
            and U.lerpColor(self.eff.colors.text, self.eff.colors.primary2, self._hiCapCur)
            or self.eff.colors.text
        -- glyph draw (value changes per frame)
        local maxW = self.valueW > 0 and (self.valueW - 18 + 50) or nil
        local text, x = self:showValue(), self.x + tw + 18
        if self.valueRight then x = math.max(x, self.x + self.w - self.mgr:measureText(sz, text)) end
        self.mgr:drawText(sz, text, math.floor(x), y, textColor, 1, 1, maxW)
    end
end

return Slider
