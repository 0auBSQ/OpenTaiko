#version 300 es
precision highp float;
// longest step of a tile, or of the 3 x 3 tiles around, in pixels
uniform highp sampler2D uTex;
uniform vec4 uBlur;          // uv step to pixels, longest, tile size; 0 = tiles around
out vec4 frag;
vec2 held(vec2 v){ float l = length(v); return l > uBlur.z ? v * (uBlur.z / l) : v; }
void main(){
    ivec2 p = ivec2(gl_FragCoord.xy), last = textureSize(uTex, 0) - 1;
    int k = int(uBlur.w);
    vec2 best = vec2(0.0); float most = 0.0;
    if (k == 0) {
        for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) {
            vec2 m = texelFetch(uTex, clamp(p + ivec2(x, y), ivec2(0), last), 0).xy;
            float l = dot(m, m);
            if (l > most) { most = l; best = m; }
        }
    } else {
        for (int y = 0; y < 64; y += 2) { if (y >= k) break; for (int x = 0; x < 64; x += 2) {
            if (x >= k) break;
            vec2 m = texelFetch(uTex, min(p * k + ivec2(x, y), last), 0).xy * uBlur.xy;
            float l = dot(m, m);
            if (l > most) { most = l; best = m; }
        } }
        best = held(best);
    }
    frag = vec4(best, 0.0, 1.0);
}
