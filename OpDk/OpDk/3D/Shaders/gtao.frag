#version 300 es
precision highp float;
// half size: r how open the place is, g contact shadow, ba camera depth
//#screen_depth
//#surface_normal
uniform sampler2D uNormal;
uniform vec4 uAo;            // radius, directions, steps, 1 = on
uniform vec4 uTouch;         // length, steps, thickness, 1 = on
uniform vec4 uTurn;          // shift of the picture, number of the pattern
uniform vec3 uToSun, uR, uU, uF;
out vec4 frag;
const float PI = 3.14159265, HALF = 1.57079633;
vec3 placeAt(ivec2 p){
    p = clamp(p, ivec2(0), ivec2(uView.xy) - 1);
    float z = cameraDepth(texelFetch(uDepth, p, 0).r);
    vec2 at = ((vec2(p) + 0.5) / uView.xy * 2.0 - 1.0 - uTurn.xy) / uProj.xy;
    return vec3(uView.z > 0.5 ? at : at * z, z);
}
vec3 toView(vec3 v){ return vec3(dot(v, uR), dot(v, uU), dot(v, uF)); }
float openness(ivec2 p, vec3 P, vec3 N, vec2 noise){
    vec3 V = uView.z > 0.5 ? vec3(0.0, 0.0, -1.0) : normalize(-P);
    float reach = uAo.x * abs(uProj.x) * 0.5 * uView.x / (uView.z > 0.5 ? 1.0 : P.z);
    reach = min(reach, uView.y * 0.3);
    if (reach < 1.0) return 1.0;
    float sum = 0.0;
    int slices = int(uAo.y), steps = int(uAo.z);
    for (int s = 0; s < 4; s++) {
        if (s >= slices) break;
        float turn = PI * (float(s) + noise.x) / uAo.y;
        vec2 dir = vec2(cos(turn), sin(turn));
        vec3 D = vec3(dir.x * sign(uProj.x), dir.y * sign(uProj.y), 0.0);
        vec3 across = D - V * dot(D, V), axis = normalize(cross(across, V));
        vec3 flatN = N - axis * dot(N, axis);
        float size = max(length(flatN), 1e-4);
        float n = (dot(across, flatN) < 0.0 ? -1.0 : 1.0) * acos(clamp(dot(flatN, V) / size, -1.0, 1.0));
        float low1 = cos(n + HALF), low0 = cos(n - HALF), h1 = low1, h0 = low0;
        for (int i = 0; i < 6; i++) {
            if (i >= steps) break;
            float t = (float(i) + noise.y) / uAo.z;
            ivec2 off = ivec2(round(dir * max(t * t * reach, 1.0 + float(i))));
            vec3 a = placeAt(p + off) - P, b = placeAt(p - off) - P;
            float la = max(length(a), 1e-4), lb = max(length(b), 1e-4);
            float wa = clamp(2.0 - 2.0 * la / uAo.x, 0.0, 1.0), wb = clamp(2.0 - 2.0 * lb / uAo.x, 0.0, 1.0);
            // a flat place does not cover itself, also between texels
            wa *= smoothstep(0.01, 0.05, dot(a, N) / la); wb *= smoothstep(0.01, 0.05, dot(b, N) / lb);
            h1 = max(h1, mix(low1, dot(a, V) / la, wa));
            h0 = max(h0, mix(low0, dot(b, V) / lb, wb));
        }
        float a1 = n + clamp(acos(clamp(h1, -1.0, 1.0)) - n, -HALF, HALF), a0 = n + clamp(-acos(clamp(h0, -1.0, 1.0)) - n, -HALF, HALF);
        float c = cos(n), k = 2.0 * sin(n);
        sum += size * 0.25 * ((c + a0 * k - cos(2.0 * a0 - n)) + (c + a1 * k - cos(2.0 * a1 - n)));
    }
    return mix(1.0, clamp(sum / uAo.y, 0.03, 1.0), smoothstep(0.02, 0.1, dot(N, V)));   // no texels to go by at an outline
}
float contact(vec3 P, vec3 N, float noise){
    vec3 L = toView(uToSun);
    float up = dot(N, L);
    if (up <= 0.0) return 1.0;
    vec3 from = P + N * (0.01 + 0.003 * P.z);
    int steps = int(uTouch.y);
    for (int i = 0; i < 24; i++) {
        if (i >= steps) break;
        float t = (float(i) + noise) / uTouch.y;
        vec3 q = from + L * (t * uTouch.x);
        if (q.z < 0.01) break;
        vec2 at = (uView.z > 0.5 ? q.xy : q.xy / q.z) * uProj.xy + uTurn.xy;
        if (max(abs(at.x), abs(at.y)) >= 1.0) break;
        float under = q.z - cameraDepth(depthAt(ivec2((at * 0.5 + 0.5) * uView.xy)));
        if (under > 0.004 + 0.002 * q.z && under < uTouch.z) return smoothstep(0.6, 1.0, t);
    }
    return 1.0;
}
void main(){
    ivec2 p = min(ivec2(gl_FragCoord.xy) * 2, ivec2(uView.xy) - 1);
    float d = depthAt(p);
    if (d >= 1.0) { frag = vec4(1.0); return; }
    vec3 P = placeAt(p), N = toView(surfaceNormal(texelFetch(uNormal, p, 0)));
    // repeats every 4 x 4 texels, as wide as the blur
    ivec2 g = ivec2(gl_FragCoord.xy);
    vec2 noise = fract((vec2((((g.x + g.y) & 3) << 2) + (g.x & 3), ((g.y - g.x) & 3) * 4) + vec2(0.5, 2.0)) / 16.0 + uTurn.z * vec2(0.618034, 0.381966));
    float k = floor(clamp(P.z / uView.w, 0.0, 1.0) * 65535.0 + 0.5), h = floor(k / 256.0);
    frag = vec4(uAo.w > 0.5 ? openness(p, P, N, noise) : 1.0, uTouch.w > 0.5 ? contact(P, N, noise.x) : 1.0, h / 255.0, (k - h * 256.0) / 255.0);
}
