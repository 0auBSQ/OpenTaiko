// sun shadow out of the cascades
#ifdef CASCADES
uniform highp sampler2DArrayShadow uCascadeCmp;
#ifdef SHADOW_CONTACT
uniform highp sampler2DArray uCascadeRaw;
#endif
// e: place in the map, 1 and more = outside
float cascadeAt(int c, vec3 wp, vec3 N, vec3 toSun, vec2 turn, out float e){
    vec4 k = uCascadeP[c];
    float facing = clamp(dot(N, toSun), 0.0, 1.0), slope = sqrt(1.0 - facing * facing), r = k.y;
    vec3 p = (uCascadeVP[c] * vec4(wp + N * (k.x * (0.28 + slope * (0.86 + 0.76 * r))), 1.0)).xyz * 0.5 + 0.5;
    vec2 q = abs(p.xy * 2.0 - 1.0);
    e = max(q.x, q.y) / k.w;
    if (e >= 1.0 || p.z >= 1.0) { e = max(e, 1.0); return 1.0; }
    float t = p.z - k.x * (0.19 + 0.34 * slope) / k.z;
#ifdef SHADOW_CONTACT
    if (uCascadeSoft.x > 0.0) {
        float wide = clamp(uCascadeSoft.x * uCascadeSoft.z / k.x, 1.0, uCascadeSoft.y), sum = 0.0, n = 0.0;
        vec2 d = turn;
        for (int i = 0; i < 12; i++) {
            float z = texelFetch(uCascadeRaw, ivec3(ivec2((p.xy + d * sqrt((float(i) + 0.5) / 12.0) * wide * uCascadeSet.w) / uCascadeSet.w), c), 0).r;
            if (z < t) { sum += z; n += 1.0; }
            d = SHADE_STEP * d;
        }
        if (n < 0.5) return 1.0;
        r = clamp(uCascadeSoft.x * (t - sum / n) * k.z / k.x, 0.8, uCascadeSoft.y);
        t -= k.x * max(r - k.y, 0.0) * min(slope / max(facing, 0.2), 3.0) / k.z;
    }
#endif
    float lit = 0.0;
    for (int i = 0; i < 16; i++) {
        if (float(i) >= uCascadeSet.z) break;
        lit += textureGrad(uCascadeCmp, vec4(p.xy + turn * (sqrt((float(i) + 0.5) / uCascadeSet.z) * r * uCascadeSet.w), float(c), t), vec2(0.0), vec2(0.0));
        turn = SHADE_STEP * turn;
    }
    return lit / uCascadeSet.z;
}
// N may be zero: no offset. Lit past the last map
float cascadeShadow(vec3 wp, vec3 N, vec3 toSun){
    vec2 turn = shadeTurn();
    float left = 1.0, sum = 0.0;
    for (int c = 0; c < 4; c++) {
        if (float(c) >= uCascadeSet.x) break;
        float e, sh = cascadeAt(c, wp, N, toSun, turn, e);
        if (e >= 1.0) continue;
        float w = left * clamp((1.0 - e) / uCascadeSet.y, 0.0, 1.0);
        sum += w * sh; left -= w;
        if (left < 0.002) break;
    }
    return sum + left;
}
#endif
