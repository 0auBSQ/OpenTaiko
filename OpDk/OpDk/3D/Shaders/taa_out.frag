#version 300 es
precision highp float;
uniform sampler2D uTex;
uniform float uSharp;
out vec4 frag;
void main(){
    ivec2 p = ivec2(gl_FragCoord.xy), last = textureSize(uTex, 0) - 1;
    vec4 c = texelFetch(uTex, p, 0);
    vec3 a = texelFetch(uTex, clamp(p + ivec2(1, 0), ivec2(0), last), 0).rgb, b = texelFetch(uTex, clamp(p - ivec2(1, 0), ivec2(0), last), 0).rgb;
    vec3 d = texelFetch(uTex, clamp(p + ivec2(0, 1), ivec2(0), last), 0).rgb, e = texelFetch(uTex, clamp(p - ivec2(0, 1), ivec2(0), last), 0).rgb;
    vec3 low = min(c.rgb, min(min(a, b), min(d, e))), high = max(c.rgb, max(max(a, b), max(d, e)));
    frag = vec4(clamp(c.rgb + (c.rgb - (a + b + d + e) * 0.25) * uSharp, low, high), c.a);
}
