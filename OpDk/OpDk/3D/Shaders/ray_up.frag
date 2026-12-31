#version 300 es
precision highp float;
precision highp int;
// the small picture at the size of the target, edges from depth and normal
//#screen_depth
//#surface_normal
//#ray_guide
uniform highp sampler2D uNormal, uGuide, uTex;
uniform vec4 uUp;            // strength, 0 occlusion 1 sun 2 lamps 3 reflections, pixels per texel of the target
out vec4 frag;
void main(){
    ivec2 f = min(ivec2(gl_FragCoord.xy) * int(uUp.z), ivec2(uFull.xy) - 1);
    float d = depthAt(f);
    bool shine = uUp.y > 2.5;
    if (d >= 1.0) { frag = vec4(shine ? 0.0 : 1.0); return; }
    vec3 N = surfaceNormal(texelFetch(uNormal, f, 0));
    float z = surfaceDepth(f, cameraDepth(d), N), far = 1.0 / (0.003 + 0.004 * z);
    vec3 P = placeAt(f, z);
    vec2 at = vec2(f) / float(uGrid.z), base = floor(at), k = at - base;
    vec4 sum = vec4(0.0); float all = 0.0;
    for (int i = 0; i < 4; i++) {
        ivec2 o = ivec2(i & 1, i >> 1), q = min(ivec2(base) + o, uGrid.xy - 1);
        vec4 h = texelFetch(uGuide, q, 0);
        if (h.x <= 0.0) continue;
        float w = (o.x == 1 ? k.x : 1.0 - k.x) * (o.y == 1 ? k.y : 1.0 - k.y) + 0.001;
        w *= exp(-abs(dot(placeAt(pixelAt(q), h.x) - P, N)) * far) * pow(max(dot(guideNormal(h.y), N), 0.0), 8.0) + 1e-5 / (1.0 + abs(h.x - z));
        sum += texelFetch(uTex, q, 0) * w; all += w;
    }
    vec4 c = all > 0.0 ? sum / all : vec4(shine ? 0.0 : 1.0);
    if (shine) { frag = max(c, vec4(0.0)) * uUp.x; return; }
    float v = clamp(c.r, 0.0, 1.0), part = 1.0 - (1.0 - v) * uUp.x;
    frag = uUp.y < 0.5 ? vec4(pow(v, uUp.x), 1.0, 1.0, 1.0) : uUp.y < 1.5 ? vec4(1.0, part, 1.0, 1.0) : vec4(1.0, 1.0, part, 0.0);
}
