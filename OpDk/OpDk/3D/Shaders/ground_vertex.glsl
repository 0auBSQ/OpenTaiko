// one block of the terrain grid. Ground.Corner is the same on the CPU
layout(location=8) in vec4 iNode;       // column, row, step, range of its level
uniform highp usampler2D uGrHeights;
uniform vec4 uGrEye;                    // x, z, squared height over the map | distance for all, below 0: none
float groundHeight(ivec2 p){ return grGrid.w + float(texelFetch(uGrHeights, p, 0).r) * grUse.x; }
vec3 groundNormal(ivec2 p, int k){
    ivec2 a = max(p - k, ivec2(0)), b = min(p + k, ivec2(grMore.xy));
    vec2 run = vec2(b - a) * grGrid.x;
    return normalize(vec3((groundHeight(ivec2(a.x, p.y)) - groundHeight(ivec2(b.x, p.y))) / run.x, 1.0,
        (groundHeight(ivec2(p.x, a.y)) - groundHeight(ivec2(p.x, b.y))) / run.y));
}
// p: this level, q: the next one, m: from p to q
void groundCorner(vec2 corner, out ivec2 p, out ivec2 q, out float m){
    ivec2 at = ivec2(corner + 0.5), from = ivec2(iNode.xy + 0.5), last = ivec2(grMore.xy);
    int k = int(iNode.z + 0.5);
    p = min(from + at * k, last); q = min(from + at / 2 * 2 * k, last);
    vec2 away = vec2(p) * grGrid.x - uGrEye.xy;
    float d = uGrEye.w < 0.0 ? sqrt(dot(away, away) + uGrEye.z) : uGrEye.w;
    m = clamp((d / iNode.w - 0.83) / 0.14, 0.0, 1.0);
}
vec3 groundPlace(ivec2 p, ivec2 q, float m){
    vec2 g = mix(vec2(p), vec2(q), m) * grGrid.x;
    return vec3(g.x, mix(groundHeight(p), groundHeight(q), m), g.y);
}
