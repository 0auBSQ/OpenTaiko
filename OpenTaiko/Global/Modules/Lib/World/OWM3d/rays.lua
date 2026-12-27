---@diagnostic disable: undefined-global, undefined-field, lowercase-global, need-check-nil
-- OWM3d/rays.lua: light shafts from the sun shadow or the depth picture, as passes

local max, min, floor = math.max, math.min, math.floor

local Rays = {}
Rays.__index = Rays

-- walks the view ray through the shadow map. Gives the light, and the depth for the smoothing
Rays.MARCH = [[
uniform vec3 uSun;
uniform vec4 uAir;     // length, density, share seen across the sun, power toward it
float lit(vec3 wp){
    vec4 p = uLightVP * vec4(wp, 1.);
    vec3 q = p.xyz / p.w, e = abs(q);
    float edge = max(e.x, e.y);
    if (max(edge, e.z) >= 1.) return OUTSIDE;
    q = q * .5 + .5;
    return mix(q.z - .0008 <= textureLod(uShadow, q.xy, 0.).r ? 1. : 0., OUTSIDE, smoothstep(.8, 1., edge));
}
void main(){
    vec2 uv = gl_FragCoord.xy / uRes;
    float z = linearDepth(uv);
    vec3 at = worldPosition(uv), from = uOrtho > .5 ? at - uF * z : uCam, ray = at - from;
    float far = max(length(ray), 1e-4), len = min(far, uAir.x);
    ray /= far;
    ivec2 c = ivec2(gl_FragCoord.xy) & 3;   // 4x4 pattern, the smoothing covers one
    int b = c.x ^ c.y;
    float shift = (float(((b & 1) << 3) | ((c.y & 1) << 2) | (b & 2) | (c.y >> 1)) + .5) / 16.;
    float h = len / float(STEPS), sum = 0.;
    if (uShadowOn > .5) for (int i = 0; i < STEPS; i++){
        float s = (float(i) + shift) * h;
        sum += lit(from + ray * s) * exp(-uAir.y * s);
    }
    float seen = mix(uAir.z, 1., pow(max(dot(ray, uSun), 0.), uAir.w));
    frag = vec4(sum * h * uAir.y * seen, min(z / uAir.x, 1.), 0., 1.);
}
]]

Rays.SMOOTH = [[
uniform highp sampler2D uFrom;
void main(){
    ivec2 at = ivec2(gl_FragCoord.xy), most = textureSize(uFrom, 0) - 1;
    vec2 m = texelFetch(uFrom, at, 0).rg;
    vec2 sum = vec2(0.);
    for (int y = -2; y < 2; y++) for (int x = -2; x < 2; x++){
        vec2 v = texelFetch(uFrom, clamp(at + ivec2(x, y), ivec2(0), most), 0).rg;
        float w = max(1. - abs(v.g - m.g) / (.02 + m.g * .1), .001);
        sum += vec2(v.r, 1.) * w;
    }
    frag = vec4(sum.r / sum.g, m.g, 0., 1.);
}
]]

-- bright sky around the sun
Rays.SKY = [[
uniform vec3 uSun;
uniform float uSize;
vec2 sunAt(out float front){
    vec3 s = vec3(dot(uSun, uR), dot(uSun, uU), dot(uSun, uF));
    front = uOrtho > .5 ? 0. : smoothstep(.05, .3, s.z);
    return .5 + vec2(s.x, -s.y) / max(s.z, .05) * uProjection.z / uSceneRes;
}
void main(){
    vec2 uv = gl_FragCoord.xy / uRes; float front;
    vec2 d = (uv - sunAt(front)) * vec2(uSceneRes.x / uSceneRes.y, 1.);
    float open = step(.99999, textureLod(uDepth, uv, 0.).r);
    float k = dot(min(textureLod(uTex, uv, 0.).rgb, vec3(4.)), vec3(.3, .5, .2));
    frag = vec4(open * k * front * exp(-dot(d, d) / (uSize * uSize)), 1., 0., 1.);
}
]]
Rays.TOWARD = [[
uniform highp sampler2D uFrom;
uniform vec3 uSun;
uniform float uReach;
void main(){
    vec2 uv = gl_FragCoord.xy / uRes;
    vec3 s = vec3(dot(uSun, uR), dot(uSun, uU), dot(uSun, uF));
    vec2 sun = .5 + vec2(s.x, -s.y) / max(s.z, .05) * uProjection.z / uSceneRes, way = (sun - uv) * uReach / float(STEPS);
    float shift = fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(.06711056, .00583715)))), sum = 0., total = 0.;
    for (int i = 0; i < STEPS; i++){
        vec2 p = uv + way * (float(i) + shift);
        float w = 1. - float(i) / float(STEPS);
        if (all(lessThan(abs(p - .5), vec2(.5)))) sum += textureLod(uFrom, p, 0.).r * w;
        total += w;
    }
    frag = vec4(sum / total, 1., 0., 1.);
}
]]

Rays.SHOW = [[
uniform highp sampler2D uFrom;
uniform vec3 uColor;
uniform float uLong;     // depth 1 in the target
void main(){
    ivec2 at = ivec2(gl_FragCoord.xy);
    vec4 c = texelFetch(uTex, at, 0);
    float v;
#ifdef NEAREST_DEPTH
    // four texels around, the ones at another depth count little
    vec2 size = vec2(textureSize(uFrom, 0)), p = gl_FragCoord.xy / uRes * size - .5, f = fract(p);
    ivec2 b = ivec2(floor(p)), most = ivec2(size) - 1;
    float z = min(linearDepth(gl_FragCoord.xy / uRes) / uLong, 1.), sum = 0., total = 0.;
    for (int i = 0; i < 4; i++){
        ivec2 o = ivec2(i & 1, i >> 1);
        vec2 t = texelFetch(uFrom, clamp(b + o, ivec2(0), most), 0).rg, k = mix(1. - f, f, vec2(o));
        float w = k.x * k.y / (.01 + abs(t.g - z)) + 1e-5;
        sum += t.r * w; total += w;
    }
    v = sum / total;
#else
    v = textureLod(uFrom, gl_FragCoord.xy / uRes, 0.).r;
#endif
#ifdef DISPLAY
    c.rgb += uColor * v * (1. - min(c.rgb, vec3(1.)));   // never past white
#else
    c.rgb += uColor * v;
#endif
    frag = c;
}
]]
local STEPS = { low = 10, medium = 16, high = 24, ultra = 40 }
local live = setmetatable({}, { __mode = "k" })   -- by scene

-- opts: from ("shadow"), "sky" = around the sun on the screen, needs no shadow
--   color (the sun's), amount (1), steps and scale (by quality), linear (false) = the scene has linear light
--   shadow: length (40), density (0.03), side (0.15) = share seen across the sun, power (6), outside (0) = light beside the shadow map
--   sky: size (0.35) = glow around the sun in picture heights, reach (0.8) = length of the shafts
-- nil without engine support. A scene has one, a new one replaces it
function Rays.new(scene, opts)
    if scene.CreateTarget == nil then return nil end
    if live[scene] then live[scene]:dispose() end
    opts = opts or {}
    local quality = SCENE3D and SCENE3D.GetQuality and SCENE3D:GetQuality() or "high"
    local self = setmetatable({ scene = scene, targets = {}, passes = {}, opts = opts, sky = opts.from == "sky", amount = opts.amount or 1 }, Rays)
    live[scene] = self
    local scale = opts.scale or (quality == "low" and 0.25 or 0.5)
    local steps = max(2, min(128, floor(opts.steps or (STEPS[quality] or 24) * (self.sky and 2 or 1))))
    local space = opts.linear and "linear" or "display"
    self.length = max(opts.length or 40, 0.1)
    for i = 1, 2 do self.targets[i] = scene:CreateTarget("rays" .. i, { format = self.sky and "r16f" or "rg16f", scale = scale, filter = "linear" }) end
    local function pass(name, source, t)
        t.source, t.phase, t.space = source, "final", space
        scene:SetPostPass(name, t)
        self.passes[#self.passes + 1] = name
    end
    local head = "#define STEPS " .. steps .. "\n"
    if self.sky then
        pass("raysLight", Rays.SKY, { output = "rays1", uniforms = { uSun = { 0, 1, 0 }, uSize = opts.size or 0.35 } })
        pass("raysSpread", head .. Rays.TOWARD, { output = "rays2", inputs = { uFrom = "rays1" }, uniforms = { uSun = { 0, 1, 0 }, uReach = opts.reach or 0.8 } })
    else
        head = head .. string.format("#define OUTSIDE %.3f\n", opts.outside or 0)
        pass("raysLight", head .. Rays.MARCH, { output = "rays1",
            uniforms = { uSun = { 0, 1, 0 }, uAir = { self.length, max(opts.density or 0.03, 0), opts.side or 0.15, max(opts.power or 6, 0.1) } } })
        pass("raysSpread", Rays.SMOOTH, { output = "rays2", inputs = { uFrom = "rays1" } })
    end
    local show = (self.sky and "" or "#define NEAREST_DEPTH\n") .. (opts.linear and "" or "#define DISPLAY\n")
    pass("raysShow", show .. Rays.SHOW, { inputs = { uFrom = "rays2" }, uniforms = { uColor = { 0, 0, 0 }, uLong = self.length } })
    self:setSun(0, 1, 0, 1, 1, 1)
    return self
end

-- direction to the sun; r, g, b: its light, the colour unless opts.color is set
function Rays:setSun(x, y, z, r, g, b)
    if self.disposed then return end
    local l = math.sqrt(x * x + y * y + z * z)
    if l < 1e-6 then return end
    self.r, self.g, self.b = r or self.r, g or self.g, b or self.b
    self.scene:SetPassUniform("raysLight", "uSun", x / l, y / l, z / l)
    if self.sky then self.scene:SetPassUniform("raysSpread", "uSun", x / l, y / l, z / l) end
    self:setAmount(self.amount)
end

function Rays:setAmount(amount)
    self.amount = amount
    if self.disposed then return end
    local c = self.opts.color
    self.scene:SetPassUniform("raysShow", "uColor", (c and c[1] or self.r or 1) * amount, (c and c[2] or self.g or 1) * amount, (c and c[3] or self.b or 1) * amount)
end

function Rays:dispose()
    if self.disposed then return end
    self.disposed = true
    if live[self.scene] == self then live[self.scene] = nil end
    for _, name in ipairs(self.passes) do self.scene:RemovePostPass(name) end
    for _, target in ipairs(self.targets) do target:Dispose() end
    self.targets, self.passes = {}, {}
end

return Rays
