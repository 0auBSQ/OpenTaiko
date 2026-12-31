// lamps of one block. Six texels each:
// place, 1/range^2 | colour, flags (kind + 4 shadow, 8 image, 16 layers) | direction, shadow tile
// right, image layer | up | cone scale, cone offset, layer mask
#ifdef LAMP_SHADOWS
float lampShadow(int tile, vec3 wp, vec3 N, vec3 L);
#endif
#ifdef COOKIES
uniform sampler2DArray uCookies;
vec3 cookieAt(vec2 uv, float layer, float lod){ return toLinear(textureLod(uCookies, vec3(uv, layer), max(lod, 0.0)).rgb); }
#endif
#ifdef AREA
// angle between a and b times the axis it turns around
vec3 edgeOf(vec3 a, vec3 b){
    float x = dot(a, b), y = abs(x);
    float k = (1.57079545 + (0.90581351 + 0.02603229 * y) * y) / (1.0 + (1.21323886 + 0.28940100 * y) * y);
    if (x < 0.0) k = 3.14159265 * inversesqrt(max(1.0 - x * x, 1e-7)) - k;
    return cross(a, b) * k;
}
vec3 formOf(vec3 a, vec3 b, vec3 c, vec3 d){
    a = normalize(a); b = normalize(b); c = normalize(c); d = normalize(d);
    return (edgeOf(a, b) + edgeOf(b, c) + edgeOf(c, d) + edgeOf(d, a)) * 0.15915494;
}
// part above the horizon of a light of size l, z along the normal
float risen(float l, float z){ return max((l * l + z) / (l + 1.0), 0.0); }
#ifdef COOKIES
// a: corner of the picture, b: below it, d: right of it
vec3 areaImage(vec3 a, vec3 b, vec3 d, float layer){
    vec3 r = d - a, v = b - a, n = cross(r, v); float n2 = max(dot(n, n), 1e-12), rr = max(dot(r, r), 1e-12);
    vec3 p = n * (dot(n, a) / n2) - a, w = v - r * (dot(r, v) / rr);
    float t = dot(w, p) / max(dot(w, w), 1e-12), s = (dot(r, p) - dot(r, v) * t) / rr;
    vec2 size = vec2(textureSize(uCookies, 0).xy);
    float far = abs(dot(n, a)) / pow(n2, 0.75);
    return cookieAt(clamp(vec2(s, t), 0.0, 1.0), layer, log2(max(max(size.x, size.y) * far, 1.0)));
}
#endif
#ifdef SPEC
vec2 gShare;    // uLut at the view angle
// highlight of roughness r around N; layer 1 of uLut: the fitted matrix
vec3 areaShine(vec3 N, float r, vec3 a, vec3 b, vec3 c, vec3 d, float layer){
    float nv = min(abs(dot(N, gV)), 1.0);
    vec4 m = textureLod(uLut, vec3(vec2(sqrt(1.0 - nv), r) * 0.984375 + 0.0078125, 1.0), 0.0);
    vec3 T = unit(gV - N * dot(N, gV), unit(cross(vec3(0.0, 1.0, 0.0), N), vec3(1.0, 0.0, 0.0))), B = cross(N, T);
    vec3 X = T * m.x + N * m.y, Z = T * m.z + N * m.w;
    a = vec3(dot(X, a), dot(B, a), dot(Z, a)); b = vec3(dot(X, b), dot(B, b), dot(Z, b));
    c = vec3(dot(X, c), dot(B, c), dot(Z, c)); d = vec3(dot(X, d), dot(B, d), dot(Z, d));
    vec3 F = formOf(a, b, c, d), e = vec3(risen(length(F), F.z));
#ifdef COOKIES
    if (layer >= 0.0) e *= areaImage(a, b, d, layer);
#endif
    return e;
}
#endif
// to: from the point to the centre
vec3 areaLight(Surface s, int at, vec3 to, vec3 light, bool image, float sh){
    vec4 q = blockTexel(at + 3); vec3 u = blockTexel(at + 4).xyz;
    vec3 a = to - q.xyz + u, b = to - q.xyz - u, c = to + q.xyz - u, d = to + q.xyz + u;
    vec3 F = formOf(a, b, c, d); float l = length(F), layer = image ? q.w : -1.0;
    if (l < 1e-7) return vec3(0.0);
    vec3 shown = light;
#ifdef COOKIES
    if (image) shown *= areaImage(a, b, d, layer);
#endif
#ifdef SLOT_LIGHT
    return slotLight(s, F / l, shown * l, sh);
#else
    float z = dot(F, gN);
#if defined(THICK) && defined(FOLIAGE)
    vec3 r = gDiff * (risen(l, z) + gThru * risen(l, -z)) * shown;
#elif defined(THICK) && defined(SKIN)
    vec3 r = gDiff * l * thickLight(z / l) * shown;
#elif defined(THICK)
    vec3 r = gDiff * (gThin ? l * thickLight(z / l) : vec3(risen(l, z))) * shown;
#elif defined(FOLIAGE)
    vec3 r = gDiff * (risen(l, z) + 0.5 * risen(l, -z)) * shown;
#elif defined(SKIN)
    const vec3 W = vec3(0.35, 0.14, 0.09);
    vec3 r = gDiff * l * max((z / l + W) / ((1.0 + W) * (1.0 + W)), 0.0) * shown;
#else
    vec3 r = gDiff * risen(l, z) * shown;
#endif
#ifdef SPEC
    r += (gSpecA * (gShare.x + gShare.y) + gSpecB * gShare.y) * areaShine(gN, sqrt(sqrt(gA2)), a, b, c, d, layer) * light;
#ifdef SHEEN
    vec3 L = F / l; float nl = max(z / l, 0.0), nh = clamp((nl + gRawNV) * inversesqrt(max(2.0 + 2.0 * dot(gV, L), 1e-9)), 0.0, 1.0);
    r = r * gSheenK + s.sheen * (dCharlie(nh, gSheenA) * vSheen(nl, gNV) * nl * l) * shown;
#endif
#ifdef COAT
    r = r * (1.0 - gCoatF) + gCoatF * areaShine(gCoatN, sqrt(sqrt(gCoatA2)), a, b, c, d, layer) * light;
#endif
#endif
    return r * sh;
#endif
}
#endif
// foot: size of the pixel on the surface
void blockLamps(inout vec3 col, Surface s, vec3 wp, vec3 N0, float foot){
#if defined(AREA) && defined(SPEC)
    gShare = lutAt(gNV, sqrt(sqrt(gA2))).xy;
#endif
    ivec3 b = blockOf(wp);
    int n = uBlockN.x + b.y;
    for (int k = 0; k < n; k++) {
        int at = uBlockAt.z + 6 * (k < uBlockN.x ? k : blockEntry(b.x + k - uBlockN.x));
        vec4 q = blockTexel(at), c = blockTexel(at + 1);
        vec3 dp = q.xyz - wp; float d2 = dot(dp, dp), x = d2 * q.w, w = 1.0 - x * x;
        if (x >= 1.0) continue;
        int f = int(c.w + 0.5), kind = f & 3;
        vec4 cone = vec4(0.0), dir = vec4(0.0);
        if (kind == 1 || (f & 16) != 0) cone = blockTexel(at + 5);
        if ((f & 16) != 0 && !sharesLayer(cone.zw)) continue;
        if (kind != 0 || (f & 4) != 0) dir = blockTexel(at + 2);
        vec3 L = dp * inversesqrt(max(d2, 1e-8));
        float sh = 1.0;
#ifdef LMAP
        if ((f & 4) == 0) sh = pageShadow(q.xyz);
#endif
        if (kind == 1) {
            float e = clamp(-dot(L, dir.xyz) * cone.x + cone.y, 0.0, 1.0);
            if (e <= 0.0) continue;
            c.rgb *= e * e;
#ifdef COOKIES
            if ((f & 8) != 0) {
                vec4 r = blockTexel(at + 3); vec3 u = blockTexel(at + 4).xyz;
                float z = max(-dot(dp, dir.xyz), 1e-4);
                vec2 size = vec2(textureSize(uCookies, 0).xy);
                c.rgb *= cookieAt(0.5 - 0.5 * vec2(dot(dp, r.xyz), -dot(dp, u)) / z, r.w, log2(max(foot * 0.5 * max(size.x, size.y) * length(u) / z, 1e-6)));
            }
#endif
        }
        if (kind == 2 && dot(dp, dir.xyz) >= 0.0) continue;     // behind it
#ifdef LAMP_SHADOWS
#ifdef THICK
        if ((f & 4) != 0) sh = lampShadow(int(dir.w) + 1, wp, thickSide(N0, L), L);
#else
        if ((f & 4) != 0) sh = lampShadow(int(dir.w) + 1, wp, N0, L);
#endif
#endif
#ifdef AREA
        if (kind == 2) { col += areaLight(s, at, dp, c.rgb * (w * w), (f & 8) != 0, sh); continue; }
#endif
        c.rgb *= w * w / (1.0 + d2 * (q.w > 0.0 ? 32.0 * q.w : 1.0));
        col += slotLight(s, L, c.rgb, sh);
    }
}
