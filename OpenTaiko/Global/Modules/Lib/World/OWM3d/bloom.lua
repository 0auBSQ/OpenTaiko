---@diagnostic disable: undefined-global, undefined-field, lowercase-global, need-check-nil
-- OWM3d/bloom.lua: bloom from targets and linear passes

local floor, max, min = math.floor, math.max, math.min

local Bloom = {}
Bloom.__index = Bloom

-- uTex: the scene, sampled linear because the sizes differ
local FROM_SCENE = "#define uSrc uTex\n"
local FROM_TARGET = "uniform highp sampler2D uSrc;\n"

-- STEADY: bright samples count less, against flicker
Bloom.DOWN = [[
#ifdef FROM
vec3 S(vec2 p){
    vec3 c = min(textureLod(uSrc, p, 0.0).rgb, vec3(64.0));
    float m = max(c.r, max(c.g, c.b));
    return c * (max(m - FROM, 0.0) / max(m, 1e-4));
}
#else
vec3 S(vec2 p){ return min(textureLod(uSrc, p, 0.0).rgb, vec3(64.0)); }
#endif
#ifdef STEADY
float K(vec3 c){ return 1.0 / (1.0 + max(c.r, max(c.g, c.b))); }
#else
float K(vec3 c){ return 1.0; }
#endif
void main(){
    vec2 uv = gl_FragCoord.xy / uRes, t = 0.5 / uRes, size = vec2(textureSize(uSrc, 0));
    float mid = 4.0;
    if (size.x > uRes.x * 3.0){ t = 1.0 / size; mid = 0.0; }   // quarter size: four taps cover 4x4 pixels
    vec3 m = S(uv), a = S(uv - t), b = S(uv + vec2(t.x, -t.y)), c = S(uv + vec2(-t.x, t.y)), d = S(uv + t);
    vec4 w = vec4(K(a), K(b), K(c), K(d));
    float k = K(m) * mid;
    frag = vec4((m * k + a * w.x + b * w.y + c * w.z + d * w.w) / (k + w.x + w.y + w.z + w.w), 1.0);
}
]]

Bloom.UP = [[
uniform float uSpread;
vec3 S(vec2 p){ return textureLod(uSrc, p, 0.0).rgb; }
void main(){
    vec2 uv = gl_FragCoord.xy / uRes, t = 0.5 * uSpread / vec2(textureSize(uSrc, 0));
    vec3 c = S(uv - vec2(t.x * 2.0, 0.0)) + S(uv + vec2(t.x * 2.0, 0.0)) + S(uv - vec2(0.0, t.y * 2.0)) + S(uv + vec2(0.0, t.y * 2.0));
    c += 2.0 * (S(uv - t) + S(uv + t) + S(uv + vec2(t.x, -t.y)) + S(uv + vec2(-t.x, t.y)));
    frag = vec4(c / 12.0, 1.0);
}
]]

local MIN_SCALE = 0.01   -- limit of CreateTarget
local live = setmetatable({}, { __mode = "k" })   -- by scene: target and pass names allow one

-- opts: levels (6, low quality 4), amount (0.05) = light added in all, spread (1) = width
--   first (0.5, low quality 0.25) = size of the first level, 0.25 to 1
--     other sizes than 0.25 and 0.5 spread small points unevenly
--   format ("r11f"): "rgba16f" loses no light to rounding (r11f about 3%), twice the memory
--   from (0) = only light above this value glows
--   steady (true), tone = other keys for SetToneMap, or set them there
-- nil without engine support. A scene has one bloom, a new one replaces it
function Bloom.new(scene, opts)
    if scene.CreateTarget == nil or scene.SetToneMap == nil then return nil end
    opts = opts or {}
    if live[scene] then live[scene]:dispose() end
    local low = SCENE3D ~= nil and SCENE3D.GetQuality ~= nil and SCENE3D:GetQuality() == "low"
    local self = setmetatable({ scene = scene, targets = {}, passes = {} }, Bloom)
    local first = max(0.25, min(1, opts.first or (low and 0.25 or 0.5)))
    local levels = max(1, floor(opts.levels or (low and 4 or 6)))
    while levels > 1 and first * 0.5 ^ (levels - 1) < MIN_SCALE do levels = levels - 1 end
    self.levels = levels
    live[scene] = self
    self.amount = opts.amount or 0.05

    for i = 1, levels do
        self.targets[i] = scene:CreateTarget("bloom" .. i, { format = opts.format or "r11f", scale = first * 0.5 ^ (i - 1), filter = "linear" })
    end
    local function pass(name, t)
        t.phase, t.space = "final", "linear"
        scene:SetPostPass(name, t)
        self.passes[#self.passes + 1] = name
    end
    for i = 1, levels do
        if i == 1 then
            local steady = opts.steady ~= false and "#define STEADY\n" or ""
            if opts.from then steady = steady .. ("#define FROM float(%f)\n"):format(opts.from) end
            pass("bloomDown1", { source = FROM_SCENE .. steady .. Bloom.DOWN, output = "bloom1" })
        else
            pass("bloomDown" .. i, { source = FROM_TARGET .. Bloom.DOWN, output = "bloom" .. i, inputs = { uSrc = "bloom" .. (i - 1) } })
        end
    end
    for i = levels - 1, 1, -1 do
        pass("bloomUp" .. i, { source = FROM_TARGET .. Bloom.UP, output = "bloom" .. i, blend = "add",
            inputs = { uSrc = "bloom" .. (i + 1) }, uniforms = { uSpread = opts.spread or 1 } })
    end
    self:setAmount(self.amount)
    if opts.tone then self:setTone(opts.tone) end
    return self
end

-- keys of SetToneMap, the bloom ones are left out
function Bloom:setTone(tone)
    local t = {}
    for k, v in pairs(tone) do t[k] = v end
    t.bloom, t.bloomAmount = nil, nil
    self.scene:SetToneMap(t)
end

function Bloom:setAmount(amount)
    self.amount = amount
    if self.disposed then return end
    -- every level adds the whole picture once
    self.scene:SetToneMap({ bloom = "bloom1", bloomAmount = amount / self.levels })
end

function Bloom:setSpread(spread)
    if self.disposed then return end
    for i = 1, self.levels - 1 do self.scene:SetPassUniform("bloomUp" .. i, "uSpread", spread) end
end

-- the curve stays
function Bloom:dispose()
    if self.disposed then return end
    self.disposed = true
    live[self.scene] = nil
    self.scene:SetToneMap({ bloom = "" })
    for _, name in ipairs(self.passes) do self.scene:RemovePostPass(name) end
    for _, target in ipairs(self.targets) do target:Dispose() end
    self.targets, self.passes = {}, {}
end

return Bloom
