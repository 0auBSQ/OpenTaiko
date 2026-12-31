#version 300 es
precision highp float;
uniform highp sampler2D uTex;   // scene, linear
out vec4 frag;
// weighted log2 brightness of 4x4 samples, and the weight; empty canvas has none
void main(){
    vec2 s = vec2(1.0 / 64.0), c = floor(gl_FragCoord.xy) * s;
    float sum = 0.0, cover = 0.0;
    for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++){
        vec4 v = textureLod(uTex, c + (vec2(float(x), float(y)) + 0.5) * 0.25 * s, 0.0);
        float l = dot(v.rgb, vec3(0.2126, 0.7152, 0.0722)), a = v.a > 0.0 ? min(v.a, 1.0) : 0.0;
        cover += a;
        sum += a * log2(l > 1e-4 ? min(l, 65000.0) : 1e-4);   // also for a value that is no number
    }
    vec2 p = gl_FragCoord.xy * s * 2.0 - 1.0;
    float w = 1.0 - 0.75 * min(dot(p, p) * 0.5, 1.0);     // the middle counts more
    frag = vec4(sum / 16.0 * w, cover / 16.0 * w, 0.0, 1.0);
}
