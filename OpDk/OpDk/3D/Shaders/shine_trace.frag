#version 300 es
precision highp float;
// half size: light the mirrored ray finds in the last picture, times its share
//#screen_depth
//#surface_normal
uniform sampler2D uNormal;
uniform highp sampler2D uMotion, uSeen;
uniform vec4 uRay;           // length, thickness, steps, roughness without reflection
uniform vec4 uTurn;          // shift of the picture, number of the pattern, largest mip
uniform vec3 uR, uU, uF;
out vec4 frag;
vec3 placeAt(vec2 at, float z){
    at = (at / uView.xy * 2.0 - 1.0 - uTurn.xy) / uProj.xy;
    return vec3(uView.z > 0.5 ? at : at * z, z);
}
vec2 pixelOf(vec3 v){ return ((uView.z > 0.5 ? v.xy : v.xy / v.z) * uProj.xy + uTurn.xy) * 0.5 * uView.xy + 0.5 * uView.xy; }
vec3 toView(vec3 v){ return vec3(dot(v, uR), dot(v, uU), dot(v, uF)); }
float farAt(vec2 at){ float d = depthAt(ivec2(at)); return d >= 1.0 ? 1e6 : cameraDepth(d); }
void main(){
    frag = vec4(0.0);
    ivec2 p = min(ivec2(gl_FragCoord.xy) * 2, ivec2(uView.xy) - 1);
    float d = depthAt(p);
    if (d >= 1.0) return;
    vec4 s = texelFetch(uNormal, p, 0);
    float share = 1.0 - smoothstep(uRay.w * 0.6, uRay.w, s.a);
    if (share <= 0.0) return;
    bool flat_ = uView.z > 0.5;
    vec3 P = placeAt(vec2(p) + 0.5, cameraDepth(d)), N = toView(surfaceNormal(s)), V = flat_ ? vec3(0.0, 0.0, 1.0) : normalize(P);
    vec3 R = reflect(V, N);
    if (dot(R, N) <= 0.001) return;
    vec3 from = P + N * (0.002 + 0.002 * P.z);
    float len = uRay.x, near = max(0.02, P.z * 0.05);
    if (R.z < 0.0 && !flat_) len = min(len, (from.z - near) / -R.z);
    if (len <= 0.0) return;
    vec3 to = from + R * len;
    vec2 a = pixelOf(from), b = pixelOf(to), way = b - a;
    // up to the border of the picture
    float end = 1.0;
    if (way.x != 0.0) end = min(end, ((way.x > 0.0 ? uView.x : 0.0) - a.x) / way.x);
    if (way.y != 0.0) end = min(end, ((way.y > 0.0 ? uView.y : 0.0) - a.y) / way.y);
    float pixels = max(abs(way.x), abs(way.y)) * end;
    if (end <= 0.0 || pixels < 2.0) return;
    float ka = flat_ ? from.z : 1.0 / from.z, kb = flat_ ? to.z : 1.0 / to.z;
    ivec2 g = ivec2(gl_FragCoord.xy);
    float noise = fract((float((((g.x + g.y) & 3) << 2) + (g.x & 3)) + 0.5) / 16.0 + uTurn.z * 0.618034);
    float n = min(uRay.z, pixels), t0 = 0.0, z0 = from.z, hit = -1.0;
    for (int i = 0; i < 64; i++) {
        if (float(i) >= n) break;
        // closer steps at the start
        float k = (float(i) + 0.5 + 0.5 * noise) / n, t = max(k * sqrt(k) * end, end * float(i + 1) / pixels);
        float z1 = mix(ka, kb, t); if (!flat_) z1 = 1.0 / z1;
        float there = farAt(a + way * t);
        if (max(z0, z1) > there + 0.001 * there + 0.002 && min(z0, z1) < there + uRay.y) {
            float lo = t0, hi = t;
            for (int j = 0; j < 6; j++) {
                float m = (lo + hi) * 0.5, zm = mix(ka, kb, m); if (!flat_) zm = 1.0 / zm;
                if (zm > farAt(a + way * m) + 0.002) hi = m; else lo = m;
            }
            float zh = mix(ka, kb, hi); if (!flat_) zh = 1.0 / zh;
            if (abs(zh - farAt(a + way * hi)) < uRay.y) { hit = hi; break; }
        }
        t0 = t; z0 = z1;
    }
    if (hit < 0.0) return;
    vec2 at = a + way * hit;
    ivec2 q = clamp(ivec2(at), ivec2(0), ivec2(uView.xy) - 1);
    float z = cameraDepth(depthAt(q));
    vec3 H = placeAt(vec2(q) + 0.5, z);
    // no light from the back of a thing
    share *= smoothstep(-0.05, 0.1, -dot(R, toView(surfaceNormal(texelFetch(uNormal, q, 0)))));
    float gone = length(H - P);
    share *= 1.0 - smoothstep(0.7, 1.0, gone / uRay.x);
    vec2 uv = at / uView.xy, was = uv - uTurn.xy * 0.5 - texelFetch(uMotion, q, 0).xy;
    vec2 e = min(min(uv, 1.0 - uv), min(was, 1.0 - was));
    share *= smoothstep(0.0, 0.08, e.x) * smoothstep(0.0, 0.08, e.y);
    if (share <= 0.0) return;
    // wider with the distance on a rough surface
    float wide = s.a * s.a * gone * abs(uProj.x) * 0.25 * uView.x / (flat_ ? 1.0 : z);
    frag = vec4(textureLod(uSeen, was, clamp(log2(max(wide, 1.0)), 0.0, uTurn.w)).rgb, 1.0) * share;
}
