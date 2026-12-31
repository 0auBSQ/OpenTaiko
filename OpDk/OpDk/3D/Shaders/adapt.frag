#version 300 es
precision highp float;
uniform highp sampler2D uTex;    // meter, read at its last level
uniform highp sampler2D uLast;
uniform vec4 uAuto;              // least, most, goal, share of the way
out vec4 frag;
// log2 of the exposure in two parts, one half float is too coarse for small steps
void main(){
    vec2 m = texelFetch(uTex, ivec2(0), 6).rg;
    vec2 last = texelFetch(uLast, ivec2(0), 0).rg;
    // nothing drawn: stay, or start at 1
    float want = m.y > 1e-4 ? log2(uAuto.z) - m.x / m.y : uAuto.w < 1.0 ? last.x + last.y : 0.0;
    want = clamp(want, log2(uAuto.x), log2(uAuto.y));
    float v = uAuto.w < 1.0 ? mix(last.x + last.y, want, uAuto.w) : want;
    float whole = floor(v * 16.0) / 16.0;
    frag = vec4(whole, v - whole, 0.0, 1.0);
}
