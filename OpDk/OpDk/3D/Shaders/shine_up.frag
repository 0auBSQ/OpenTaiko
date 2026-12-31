#version 300 es
precision highp float;
// full size: reflected light, share
//#screen_depth
//#surface_normal
uniform sampler2D uNormal;
uniform highp sampler2D uTex;
uniform vec2 uPower;         // share, roughness without reflection
out vec4 frag;
void main(){
    frag = vec4(0.0);
    ivec2 p = ivec2(gl_FragCoord.xy);
    float d = depthAt(p);
    vec4 s = texelFetch(uNormal, p, 0);
    if (d >= 1.0 || s.a >= uPower.y) return;
    float z = cameraDepth(d), all = 0.0;
    vec3 N = surfaceNormal(s);
    vec2 at = (gl_FragCoord.xy - 0.5) * 0.5, base = floor(at), f = at - base;
    ivec2 last = textureSize(uTex, 0) - 1;
    vec4 sum = vec4(0.0);
    for (int i = 0; i < 4; i++) {
        ivec2 o = ivec2(i & 1, i >> 1), q = clamp(ivec2(base) + o, ivec2(0), last), t = min(q * 2, ivec2(uView.xy) - 1);
        float dq = depthAt(t);
        if (dq >= 1.0) continue;
        float w = (o.x == 1 ? f.x : 1.0 - f.x) * (o.y == 1 ? f.y : 1.0 - f.y) + 0.01;
        w *= max(dot(N, surfaceNormal(texelFetch(uNormal, t, 0))), 0.0) / (0.01 + abs(cameraDepth(dq) - z) / max(z, 1e-3) * 10.0);
        sum += texelFetch(uTex, q, 0) * w; all += w;
    }
    if (all <= 1e-6 || sum.a <= 1e-5) return;
    frag = vec4(sum.rgb / sum.a, clamp(sum.a / all, 0.0, 1.0) * uPower.x);
}
