#version 300 es
precision highp float;
// half size, 4 x 4 texels of about the same depth
uniform sampler2D uTex;
out vec4 frag;
float far(vec4 t){ return t.b * 0.99609375 + t.a * 0.00389099; }
void main(){
    ivec2 p = ivec2(gl_FragCoord.xy), last = textureSize(uTex, 0) - 1;
    vec4 c = texelFetch(uTex, p, 0);
    float z = far(c), all = 1.0;
    vec2 sum = c.rg;
    for (int y = -2; y < 2; y++) for (int x = -2; x < 2; x++) {
        if (x == 0 && y == 0) continue;
        vec4 t = texelFetch(uTex, clamp(p + ivec2(x, y), ivec2(0), last), 0);
        float w = max(1.0 - abs(far(t) - z) / (0.03 * z + 1e-5), 0.0);
        sum += t.rg * w; all += w;
    }
    frag = vec4(sum / all, c.ba);
}
