// shadow of a lamp out of the atlas
#ifdef LAMP_SHADOWS
uniform highp sampler2DShadow uLampCmp;
#ifdef SHADOW_CONTACT
uniform highp sampler2D uLampRaw;
#endif
// first tile + 1 of light i of the pass, 0 = none
int lampTile(int i){ return uLampOf[i >> 2][i & 3]; }
// L: unit vector to the lamp. N may be zero: no offset
float lampShadow(int tile, vec3 wp, vec3 N, vec3 L){
    if (tile <= 0) return 1.0;
    int t = tile - 1;
    vec3 lamp = uTileP[t].xyz, d = wp - lamp, a = abs(d);
    bool cube = uTileP[t].w > 0.5;
    float facing = clamp(dot(N, L), 0.0, 1.0), slope = sqrt(1.0 - facing * facing), r = uLampSet.y;
    float texel = uTileQ[t].x * (cube ? max(a.x, max(a.y, a.z)) : length(d));
    d += N * (texel * (0.4 + slope * (0.9 + 0.8 * r)));
    if (cube) {
        a = abs(d);
        t += a.x >= a.y && a.x >= a.z ? (d.x > 0.0 ? 0 : 1) : a.y >= a.z ? (d.y > 0.0 ? 2 : 3) : (d.z > 0.0 ? 4 : 5);
    }
    vec4 c = uTileVP[t] * vec4(lamp + d, 1.0);
    if (c.w <= 0.0) return 1.0;
    vec2 p = c.xy / c.w * 0.5 + 0.5;
    if (min(p.x, p.y) < 0.0 || max(p.x, p.y) > 1.0) return 1.0;
    vec4 at = uTileRect[t], k = uTileQ[t];
    vec2 lo = at.xy + 0.5 * uLampSet.x, hi = at.xy + at.zw - 0.5 * uLampSet.x, turn = shadeTurn();
    p = at.xy + p * at.zw;
    float depth = c.w * 1024.0;     // the matrices are scaled
    depth = max(depth - texel * (0.3 + 0.6 * slope), 0.001);
#ifdef SHADOW_CONTACT
    if (uLampSet.z > 0.0) {
        float z = k.y + k.z / depth, sum = 0.0, n = 0.0, wide = clamp(k.w / (k.x * depth), 1.0, uLampSet.z);
        vec2 s = turn;
        for (int i = 0; i < 8; i++) {
            float b = texelFetch(uLampRaw, ivec2(clamp(p + s * (sqrt((float(i) + 0.5) / 8.0) * wide * uLampSet.x), lo, hi) / uLampSet.x), 0).r;
            if (b < z) { sum += k.z / (b - k.y); n += 1.0; }
            s = SHADE_STEP * s;
        }
        if (n < 0.5) return 1.0;
        r = clamp(k.w * (depth * n / sum - 1.0) / (k.x * depth), 0.8, uLampSet.z);
        depth = max(depth - texel * max(r - uLampSet.y, 0.0) * min(slope / max(facing, 0.2), 3.0), 0.001);
    }
#endif
    float ref = k.y + k.z / depth, lit = 0.0;
    for (int i = 0; i < 12; i++) {
        if (float(i) >= uLampSet.w) break;
        lit += textureGrad(uLampCmp, vec3(clamp(p + turn * (sqrt((float(i) + 0.5) / uLampSet.w) * r * uLampSet.x), lo, hi), ref), vec2(0.0), vec2(0.0));   // textureLod: loops unrolled on Direct3D 11
        turn = SHADE_STEP * turn;
    }
    return lit / min(uLampSet.w, 12.0);
}
#endif
