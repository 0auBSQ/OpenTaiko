---@diagnostic disable: undefined-global
-- SkipHint: "[Esc] - Skip" at the bottom of the result screens and of the reward pop-ups after them. Escape leaves both
-- for song select (the rewards are granted already). The two draw it at the same place, one at a time. It looks like
-- the "[Tab] - Show shortcuts" line of the select screens and uses its style.

local HERE = require("Core.Here")(...)
local Config = require("Core.Config")
local H = Config.load(HERE .. "Config/Shortcuts/layout.json").helper

local SkipHint = {}
SkipHint.__index = SkipHint

local X, BOTTOM = 960, 1050             -- centre and bottom of the box

local function label()
    local ok, s = pcall(function() return THEME:GetSkinString("REWARDS_SKIP_HINT") end)
    if not (ok and type(s) == "string" and s:sub(1, 1) ~= "[") then s = "Skip" end
    return "[Esc] - " .. s
end

-- the box fits the text, which depends on the language
local function makeBox(self)
    if self.box ~= nil then pcall(function() self.box:Dispose() end) end
    self.boxW = math.ceil(self.font:Measure(self.text)) + 2 * H.pad_x
    self.boxH = math.ceil(self.font.LineHeight) + 2 * H.pad_y
    self.box = CANVAS:CreateCanvas(self.boxW, self.boxH)
    self.box:ClearTransparent()
    local c = H.box_color
    self.box:FillRoundRect(0, 0, self.boxW, self.boxH, H.box_radius, c[1], c[2], c[3], H.box_alpha)
    self.box:Upload()
end

function SkipHint.new()
    local self = setmetatable({}, SkipHint)
    self.font = TEXT:CreateGlyphCached(H.font)
    self.ink = Config.color(H.text_color)
    self.outline = Config.color(H.outline_color)
    self.text = label()
    self.ms = 0
    makeBox(self)
    self:reset()
    return self
end

function SkipHint:draw()
    self.ms = self.ms + fps.deltaTime * 1000
    local pulse = 0.5 + 0.5 * math.sin(2 * math.pi * self.ms / H.pulse_ms)
    local a = H.opacity_min + (1 - H.opacity_min) * pulse
    local x, y = math.floor(X - self.boxW / 2), BOTTOM - self.boxH
    self.box:SetOpacity(a)
    self.box:Draw(x, y)
    self.font:Draw(self.text, X, y + self.boxH / 2, self.ink, self.outline, a, 1, 0, "center")
end

-- a result screen opens
function SkipHint:reset() self.popUpsShown = false end

-- on a result screen: not while a reward pop-up shows (it draws the line), nor once they are over (the screen fades
-- out to song select then)
function SkipHint:drawOnResults()
    local modal = ROACTIVITY:GetROActivity("modal")
    if modal ~= nil and modal.IsActive then self.popUpsShown = true end
    if not self.popUpsShown then self:draw() end
end

-- the language changed
function SkipHint:reload()
    self.text = label()
    makeBox(self)
end

function SkipHint:dispose() pcall(function() self.box:Dispose() end) end

return SkipHint
