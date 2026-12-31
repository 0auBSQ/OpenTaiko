#version 300 es
precision highp float;
// half size: wider on rough surfaces, within one surface
//#screen_depth
//#surface_normal
uniform sampler2D uNormal;
uniform highp sampler2D uTex;
uniform float uRough;        // roughness without reflection
out vec4 frag;
void main(){
    ivec2 g = ivec2(gl_FragCoord.xy), last = textureSize(uTex, 0) - 1, p = min(g * 2, ivec2(uView.xy) - 1);
    vec4 c = texelFetch(uTex, g, 0), s = texelFetch(uNormal, p, 0);
    frag = c;
    float d = depthAt(p);
    if (d >= 1.0 || s.a >= uRough) return;
    float z = cameraDepth(d), all = 1.0, side = 0.15 + 0.85 * smoothstep(0.02, 0.2, s.a);
    vec3 N = surfaceNormal(s);
    int far = 1 + int(s.a * 5.0);
    for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) {
        if (x == 0 && y == 0) continue;
        ivec2 q = clamp(g + ivec2(x, y) * far, ivec2(0), last), o = min(q * 2, ivec2(uView.xy) - 1);
        float dq = depthAt(o);
        if (dq >= 1.0) continue;
        vec4 t = texelFetch(uNormal, o, 0);
        float w = side * max(1.0 - abs(cameraDepth(dq) - z) / (0.05 * z + 1e-4), 0.0) * smoothstep(0.8, 0.98, dot(N, surfaceNormal(t))) * step(t.a, uRough);
        frag += texelFetch(uTex, q, 0) * w; all += w;
    }
    frag /= all;
}
