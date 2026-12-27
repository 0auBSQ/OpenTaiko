---@diagnostic disable: undefined-global, undefined-field, lowercase-global, need-check-nil
-- OWM3d/focus.lua: depth of field with round highlights, as passes

local max, min, floor = math.max, math.min, math.floor

local Focus = {}
Focus.__index = Focus

-- blur radius as a share of the largest one; below 0 in front of the sharp zone
local RADIUS = [[
uniform vec4 uFocus;     // distance, half the sharp zone, strength, largest radius in picture heights
float blurAt(float z){
    float d = z - uFocus.x;
    d = sign(d) * max(abs(d) - uFocus.y, 0.);
    return clamp(d / max(z, 1e-3) * uFocus.z, -1., 1.);
}
]]

-- small picture, blur in alpha (0.5 = sharp)
Focus.SMALL = RADIUS .. [[
void main(){
    vec2 uv = gl_FragCoord.xy / uRes, t = .25 / uRes;
    vec3 c = textureLod(uTex, uv - t, 0.).rgb + textureLod(uTex, uv + t, 0.).rgb + textureLod(uTex, uv + vec2(t.x, -t.y), 0.).rgb + textureLod(uTex, uv + vec2(-t.x, t.y), 0.).rgb;
    frag = vec4(min(c * .25, vec3(64.)), blurAt(linearDepth(uv)) * .5 + .5);
}
]]

-- samples on a disc. One counts when its own blur reaches this pixel
Focus.GATHER = RADIUS .. [[
uniform highp sampler2D uFrom;
uniform float uBright;
float weight(vec3 c){ return 1. + uBright * dot(c, vec3(.3, .5, .2)); }
void main(){
    vec2 uv = gl_FragCoord.xy / uRes;
    vec4 mid = textureLod(uFrom, uv, 0.);
    float own = mid.a * 2. - 1., most = uFocus.w * uRes.y, w = weight(mid.rgb), sum = w, front = 0.;
    vec3 c = mid.rgb * w;
    for (int i = 0; i < SAMPLES; i++){
        float r = sqrt((float(i) + .5) / float(SAMPLES)), a = float(i) * 2.39996323;
        vec4 s = textureLod(uFrom, uv + vec2(cos(a), sin(a)) * r * uFocus.w * vec2(uRes.y / uRes.x, 1.), 0.);
        float k = s.a * 2. - 1., size = abs(k);
        if (k > own) size = min(size, abs(own) * 2.);   // what lies behind does not spread over it
        float near = smoothstep(r * most - 1., r * most + 1., size * most);
        w = weight(s.rgb) * near;
        c += s.rgb * w;
        sum += w;
        front += k < min(own, 0.) - .05 ? near : 0.;
    }
    frag = vec4(c / sum, min(front / float(SAMPLES) * 1.25, 1.));
}
]]

Focus.SHOW = RADIUS .. [[
uniform highp sampler2D uFrom;
void main(){
    vec4 c = texelFetch(uTex, ivec2(gl_FragCoord.xy), 0), b = textureLod(uFrom, gl_FragCoord.xy / uRes, 0.);
    float px = abs(blurAt(linearDepth(gl_FragCoord.xy / uRes))) * uFocus.w * uRes.y;
    frag = vec4(mix(c.rgb, b.rgb, max(smoothstep(.4, 2., px), b.a)), c.a);
}
]]

local SAMPLES = { low = 14, medium = 24, high = 40, ultra = 72 }
local live = setmetatable({}, { __mode = "k" })   -- by scene

-- opts: distance (10), zone (1) = sharp depth around it, strength (1) = how fast the blur grows
--   size (0.012) = largest radius in picture heights, bright (2) = weight of bright points, 0 = none
--   samples and scale (by quality), linear (false) = the scene has linear light
-- nil without engine support. A scene has one, a new one replaces it
function Focus.new(scene, opts)
    if scene.CreateTarget == nil then return nil end
    if live[scene] then live[scene]:dispose() end
    opts = opts or {}
    local quality = SCENE3D and SCENE3D.GetQuality and SCENE3D:GetQuality() or "high"
    local self = setmetatable({ scene = scene, targets = {}, passes = {} }, Focus)
    live[scene] = self
    self.distance, self.zone, self.strength, self.size = opts.distance or 10, opts.zone or 1, opts.strength or 1, opts.size or 0.012
    local scale, space = opts.scale or (quality == "low" and 0.25 or 0.5), opts.linear and "linear" or "display"
    for i = 1, 2 do self.targets[i] = scene:CreateTarget("focus" .. i, { format = opts.linear and "rgba16f" or "rgba8", scale = scale, filter = "linear" }) end
    local function pass(name, source, t)
        t.source, t.phase, t.space = source, "final", space
        t.uniforms = t.uniforms or {}
        t.uniforms.uFocus = self:numbers()
        scene:SetPostPass(name, t)
        self.passes[#self.passes + 1] = name
    end
    local samples = max(4, min(256, floor(opts.samples or SAMPLES[quality] or 40)))
    pass("focusSmall", Focus.SMALL, { output = "focus1" })
    pass("focusGather", "#define SAMPLES " .. samples .. "\n" .. Focus.GATHER,
        { output = "focus2", inputs = { uFrom = "focus1" }, uniforms = { uBright = opts.bright or 2 } })
    pass("focusShow", Focus.SHOW, { inputs = { uFrom = "focus2" } })
    return self
end

function Focus:numbers() return { max(self.distance, 0.01), max(self.zone, 0) * 0.5, max(self.strength, 0), max(self.size, 0) } end

-- nil keeps a value
function Focus:set(distance, zone, strength, size)
    self.distance, self.zone, self.strength, self.size = distance or self.distance, zone or self.zone, strength or self.strength, size or self.size
    if self.disposed then return end
    local n = self:numbers()
    for _, name in ipairs(self.passes) do self.scene:SetPassUniform(name, "uFocus", n[1], n[2], n[3], n[4]) end
end

-- sharp at a point of the world, after the camera is set
function Focus:lookAt(x, y, z)
    local cx, cy, cz = self.scene:GetCameraPosition()
    local fx, fy, fz = self.scene:GetCameraForward()
    self:set((x - cx) * fx + (y - cy) * fy + (z - cz) * fz)
end

function Focus:dispose()
    if self.disposed then return end
    self.disposed = true
    if live[self.scene] == self then live[self.scene] = nil end
    for _, name in ipairs(self.passes) do self.scene:RemovePostPass(name) end
    for _, target in ipairs(self.targets) do target:Dispose() end
    self.targets, self.passes = {}, {}
end

return Focus
