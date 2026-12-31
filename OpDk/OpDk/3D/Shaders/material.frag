#version 300 es
#ifndef LINEAR_LIGHT
#define LINEAR_LIGHT
#endif
//#frame
precision highp sampler2D; precision highp sampler2DArray;
//#color
//#matblock
in vec2 vUV; in float vShade; in float vCamZ; in vec3 vWorld; in vec3 vNormal;
#ifdef TANGENTS
in vec4 vTangent;
#endif
#ifdef UV2
in vec2 vUV2;
#endif
#ifdef VCOLOR
in vec4 vColor;
uniform int uVColor;        // 0 color, 1 occlusion, 2 data
#endif
uniform sampler2D uTex;
#ifdef IMPOSTOR
//#impostor
#define vWorld gWorld
#define vNormal gNormal
#endif
#ifdef NORMALMAP
uniform sampler2D uNormTex;
#endif
#ifdef ORMMAP
uniform sampler2D uOrmTex;
#endif
#ifdef EMISMAP
uniform sampler2D uEmisTex;
#endif
#ifdef LAYERS
uniform sampler2DArray uLayers;
vec4 layerAt(float l, vec2 uv){ return l < 0.0 ? vec4(1.0) : texture(uLayers, vec3(uv, l)); }
#else
vec4 layerAt(float l, vec2 uv){ return vec4(1.0); }
#endif
#ifdef INSTANCED
flat in vec4 uObjTint; flat in vec4 uObjGlow; flat in vec4 vInstFlat;
#ifdef FADE
//#fade
#endif
#else
uniform vec4 uObjTint;      // linear, alpha
uniform vec4 uObjGlow;      // times the base colour
#endif
uniform vec4 uObjFlat;      // linear colour of a flat batch or the object's colour; w: 0 texture, 1 this, 2 packed in the uv (display)
uniform vec2 uDisp;         // 1: the base colour, emissive texture is in display values. x also for uObjFlat.w 2, never for 1
#ifdef PREPASS
//#prepass
#else
out vec4 frag;
#endif
struct Surface {
    vec3 color; float opacity;
    vec3 normal; float roughness; float metal; float occlusion;
    vec3 emissive;
    vec3 specularColor; float specular;
    float coat; float coatRoughness; vec3 coatNormal;
    vec3 sheen; float sheenRoughness;
    float aniso; vec3 anisoDir;
    float film; float filmThickness;
    vec2 uv; float shade;
    float transmission; float thickness; vec4 mask;
};
//#brdf
//#bake
//#env
//#fog
#ifdef LIT
//#shade
//#lampshadow
#ifdef SHADOWS
//#shadow
#endif
//#lights
#ifdef CLUSTERS
//#clusters
#endif
#ifdef SCREEN_AO
//#screen
//#raylamps
#endif
#endif
#ifdef FILM
//#film
#endif
// slot params
vec3 unit(vec3 v, vec3 other){ float d = dot(v, v); return d > 1e-20 ? v * inversesqrt(d) : other; }
vec3 solidOf(vec2 v){ vec2 r = floor(v + 0.5); float g = floor(r.x / 256.0); return vec3(r.x - g * 256.0, g, r.y) / 255.0; }
#ifdef GROUND
//#ground_block
//#ground
#endif
vec2 gUv;
#ifdef UVX
uniform vec4 uUVAnim;       // as in world.frag
#endif
vec2 uvOf(int k){
#ifdef UVX
    vec4 a = mUv[k * 2]; vec4 b = mUv[k * 2 + 1];
    vec3 p = vec3(gUv, 1.0);
#ifdef UV2
    if (a.w > 0.5) p.xy = vUV2;
#endif
    return vec2(dot(a.xyz, p), dot(b.xyz, p));
#else
    return gUv;
#endif
}
#ifdef SPEC
// light that leaves after more than one bounce between the facets
vec3 backLight(vec3 f0, vec3 fss, float ess){
    vec3 fav = min(f0 + (1.0 - f0) / 21.0, vec3(1.0));
    return fss * fav / (1.0 - (1.0 - ess) * fav) * (1.0 - ess);
}
// alpha squared raised where the normal turns within a pixel
float widen(float a2, vec3 N){
    vec3 x = dFdx(N), y = dFdy(N);
    return min(a2 + min(0.5 * (dot(x, x) + dot(y, y)), 0.18), 1.0);
}
#endif
// per pixel values shared by every light
vec3 gN, gV, gDiff, gSpecA, gSpecB, gCoatN, gT, gB; float gNV, gRawNV, gA2, gSmithV, gCoatA2, gCoatNV, gCoatF, gAt, gAb, gTV, gBV, gSheenA, gSheenK;
#if defined(FLOW) || defined(SLOT_SCENE)
//#flow
#endif
#if defined(TRANSMIT) || defined(SLOT_SCENE)
#define SEE_THROUGH
//#scenecopy
#endif
#ifdef THICK
//#thick
#endif
#if defined(BENT) && defined(SPEC)
//#bent
#endif
vec3 standardLight(Surface s, vec3 L, vec3 light){
#ifdef THICK
    float raw = dot(gN, L), nl = max(raw, 0.0);
    vec3 r = gDiff * thickLight(raw);
#elif defined(FOLIAGE)
    float raw = dot(gN, L), nl = max(raw, 0.0);
    vec3 r = gDiff * (nl + 0.5 * max(-raw, 0.0));
#elif defined(SKIN)
    float raw = dot(gN, L), nl = max(raw, 0.0);
    const vec3 W = vec3(0.35, 0.14, 0.09);
    vec3 r = gDiff * max((raw + W) / ((1.0 + W) * (1.0 + W)), 0.0);
#else
    float nl = max(dot(gN, L), 0.0);
    vec3 r = gDiff * nl;
#endif
#ifdef SPEC
    // the half vector is (V + L) * inv
    float inv = inversesqrt(max(2.0 + 2.0 * dot(gV, L), 1e-9)), vh = min(0.5 / inv, 1.0);
#if defined(ANISO) || defined(COAT)
    vec3 H = (gV + L) * inv;
#endif
#ifdef SHEEN
    r *= gSheenK;
#endif
    if (nl > 0.0) {
        float nh = clamp((nl + gRawNV) * inv, 0.0, 1.0);
#ifdef ANISO
        float dv = dGgxAniso(dot(gT, H), dot(gB, H), nh, gAt, gAb) * vSmithAniso(gTV, gBV, dot(gT, L), dot(gB, L), gNV, nl, gAt, gAb);
#else
        float dv = dGgx(nh, gA2) * 0.5 / max(nl * gSmithV + gNV * smithK(nl, gA2), 1e-5);
#endif
        vec3 f = (gSpecA + gSpecB * pow5(1.0 - vh)) * (dv * nl);
#ifdef SHEEN
        r += f * gSheenK + s.sheen * (dCharlie(nh, gSheenA) * vSheen(nl, gNV) * nl);
#else
        r += f;
#endif
    }
#ifdef COAT
    float cl = max(dot(gCoatN, L), 0.0), fc = s.coat * (0.04 + 0.96 * pow5(1.0 - vh));
    r = r * (1.0 - fc) + vec3(fc * dGgx(max(dot(gCoatN, H), 0.0), gCoatA2) * vSmith(cl, gCoatNV, gCoatA2) * cl);
#endif
#endif
    return r * light;
}
// slot globals
void slotSurface(inout Surface s){
// slot surface
}
#ifdef LIT
vec3 slotLight(Surface s, vec3 L, vec3 color, float shadow){
// slot light
    return standardLight(s, L, color * shadow);
}
#ifdef CLUSTERS
//#lamps
#endif
#ifdef DECALS
//#decals
#endif
#endif
#ifdef SLOT_OUTPUT
void slotOutput(Surface s, inout vec4 color){
// slot output
}
#endif
void main(){
#ifdef FADE
    if (faded()) discard;
#endif
#ifdef IMPOSTOR
    readCard();
#endif
    if (uClip.w > -8.9e29) { if (dot(vWorld, uClip.xyz) + uClip.w < 0.0) discard; }   // nested: with && Intel on Vulkan reads the wrong mips after it
    gUv = vUV;
#ifdef UVX
    gUv += uUVAnim.xy * uTime;
    if (uUVAnim.z > 0.0) gUv += uUVAnim.z * vec2(sin(vWorld.z * uUVAnim.w + uTime * 1.3), cos(vWorld.x * uUVAnim.w + uTime * 1.1));
#endif
    Surface s; s.uv = gUv; s.shade = vShade;
    vec3 toCam = uW.x > 0.5 ? uCam - vWorld : -uF, V = unit(toCam, -uF);
    vec3 N0 = unit(vNormal, -uF);
    // the side the eye sees, by the drawn face
    vec3 px = dFdx(vWorld), py = dFdy(vWorld), Ng = cross(px, py);
    float eye = dot(Ng, toCam) < 0.0 ? -1.0 : 1.0, turn = 1.0, hand = 1.0;   // hand: B against cross(N0, T)
#if !defined(ONESIDE) && !defined(IMPOSTOR)
#ifdef FOLIAGE
    // mirrored at the face, so a normal along it stays. -N0 would flip there by rounding
    vec3 seenN = unit(Ng, N0) * eye;
    float away = dot(N0, seenN);
    if (away < 0.0) { N0 = unit(N0 - seenN * (2.0 * away), -uF); hand = -1.0; if (away < -0.5) turn = -1.0; }
#else
    if (dot(N0, Ng) * eye < 0.0) { N0 = -N0; turn = hand = -1.0; }
#endif
#endif
#ifdef FRAME
    // T along u, B along -v; both turn with the normal
    vec3 T, B;
#ifdef TANGENTS
    T = vTangent.xyz * turn - N0 * dot(N0, vTangent.xyz * turn);
    T = unit(T, unit(cross(vec3(0.0, 1.0, 0.0), N0), vec3(1.0, 0.0, 0.0)));
    B = cross(N0, T) * (vTangent.w < 0.0 ? -hand : hand);
#else
    {
#if defined(UVX) && defined(NORMALMAP) && !defined(HEIGHT)
        vec2 fu = uvOf(1);
#else
        vec2 fu = vUV;
#endif
        vec2 du1 = dFdx(fu), du2 = dFdy(fu); vec3 c2 = cross(py, N0), c1 = cross(N0, px);
        T = c2 * du1.x + c1 * du2.x; B = -(c2 * du1.y + c1 * du2.y);
        float k = max(dot(T, T), dot(B, B)); k = k > 1e-30 ? eye * turn * inversesqrt(k) : 0.0; T *= k; B *= k;
    }
#endif
#endif
#ifdef HEIGHT
    if (mLayA.z >= 0.0) {
        vec3 vt = vec3(dot(V, T) * turn, -dot(V, B) * turn, max(dot(V, N0), 0.15));
        int n = int(mix(24.0, 8.0, vt.z));
        vec2 dx = dFdx(vUV), dy = dFdy(vUV), stepUv = -vt.xy / vt.z * mAniso.w / float(n);
        float h = 1.0, lay = 1.0, prev = 1.0, ds = 1.0 / float(n);
        for (int i = 0; i < 24; i++) {
            if (i >= n) break;
            h = textureGrad(uLayers, vec3(gUv, mLayA.z), dx, dy).r;
            if (h >= lay) break;
            prev = h - lay; gUv += stepUv; lay -= ds;
        }
        float over = h - lay; gUv -= stepUv * clamp(over / max(over - prev, 1e-4), 0.0, 1.0);
        s.uv = gUv;
    }
#endif
#ifdef IMPOSTOR
    vec4 t = gCard;
#elif defined(FLOW)
    vec4 t = flowTexture(uTex, uvOf(0));
#else
    vec4 t = texture(uTex, uvOf(0));
#endif
#ifdef CUTOUT
    if (t.a * mBase.a < mPbr.w) discard;
#endif
#ifdef DITHER
    if (t.a * mBase.a <= fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715))))) discard;
#endif
    vec3 tint = t.rgb;
    if (uObjFlat.w > 0.5) tint = uObjFlat.w > 1.5 ? solidOf(vUV) : uObjFlat.rgb;
    if (uDisp.x > 0.5) tint = toLinear(tint);
#ifdef INSTANCED
    if (vInstFlat.w > 0.5) tint = vInstFlat.rgb;
#endif
#ifdef LIT
    s.color = tint * mBase.rgb * uObjTint.rgb;
#else
    // unlit: display values are multiplied
    s.color = tint;
    if (any(notEqual(mBase.rgb * uObjTint.rgb, vec3(1.0)))) s.color = toLinear(toDisplay(tint) * toDisplay(mBase.rgb) * toDisplay(uObjTint.rgb));
#endif
    s.opacity = mBase.a * uObjTint.a;
    s.transmission = 0.0;
#ifdef TRANSMIT
    s.opacity /= 1.0 - 0.8 * mGlass.x;
    s.transmission = mGlass.x;
#ifdef LAYERS
    if (mMore.w >= 0.0) s.transmission *= layerAt(mMore.w, uvOf(19)).r;
#endif
#endif
#ifdef BLEND
    s.opacity *= t.a;
#endif
#ifdef VCOLOR
    if (uVColor == 0){ s.color *= vColor.rgb; s.opacity *= vColor.a; }
#endif
    s.roughness = mPbr.x; s.metal = mPbr.y; s.occlusion = 1.0;
#ifdef ORMMAP
    vec3 orm = texture(uOrmTex, uvOf(2)).rgb;
    s.occlusion = 1.0 + mPbr.z * (orm.r - 1.0); s.roughness *= orm.g; s.metal *= orm.b;
#endif
#ifdef VCOLOR
    if (uVColor == 1) s.occlusion *= vColor.r;
#endif
    s.emissive = mEmis.rgb;
#ifdef EMISMAP
#ifdef FLOW
    { vec3 q = flowTexture(uEmisTex, uvOf(3)).rgb;
#else
    { vec3 q = texture(uEmisTex, uvOf(3)).rgb;
#endif
      s.emissive *= uDisp.y > 0.5 ? toLinear(q) : q; }
#endif
#ifdef DETAIL
    s.color *= mix(vec3(1.0), toLinear(2.0 * layerAt(mLayA.x, uvOf(4) * mDetail.x).rgb), mLayA.x < 0.0 ? 0.0 : mDetail.y);
#endif
    float lost = 0.0;
    s.normal = N0;
#if defined(NORMALMAP) || (defined(DETAIL) && defined(FRAME))
    {
        vec3 m = vec3(0.0, 0.0, 1.0);
#ifdef NORMALMAP
#ifdef FLOW
        m = flowTexture(uNormTex, uvOf(1)).rgb * 2.0 - 1.0;
#else
        m = texture(uNormTex, uvOf(1)).rgb * 2.0 - 1.0;
#endif
        float r = min(length(m) + 0.008, 1.0);
        lost = min(2.0 * (1.0 - r * r) / (r * (3.0 - r * r)), 1.0);     // spread the mips averaged away
        if (mDetail.w > 0.5) { m.z = sqrt(max(1.0 - dot(m.xy, m.xy), 0.0)); lost = 0.0; }
        m.xy *= vec2(mCoat.w, mEmis.w);
#endif
#ifdef DETAIL
        if (mLayA.y >= 0.0) m.xy += (layerAt(mLayA.y, uvOf(5) * mDetail.x).xy * 2.0 - 1.0) * mDetail.z;
#endif
        s.normal = unit(T * m.x + B * m.y + N0 * m.z, N0);
    }
#endif
    s.specularColor = mSpec.rgb; s.specular = mSpec.a;
    s.coat = 0.0; s.coatRoughness = 0.0; s.coatNormal = N0; s.sheen = vec3(0.0); s.sheenRoughness = 1.0;
    s.aniso = 0.0; s.anisoDir = vec3(0.0); s.film = 0.0; s.filmThickness = 0.0;
    s.thickness = 0.0; s.mask = vec4(0.0);
#ifdef THICK
    s.thickness = mMore.x * layerAt(mLayC.y, uvOf(15)).g;
#endif
#ifdef MASKS
    if (mLayC.w >= 0.0) s.mask = layerAt(mLayC.w, uvOf(17));
#endif
#ifdef LAYERS
    if (mLayA.w >= 0.0) { vec4 q = layerAt(mLayA.w, uvOf(7)); s.specularColor *= toLinear(q.rgb); s.specular *= q.a; }
#endif
#ifdef COAT
    {
        vec4 q = layerAt(mLayB.x, uvOf(8)); s.coat = mCoat.y * q.r; s.coatRoughness = mCoat.z * q.g;
#if defined(LAYERS) && defined(FRAME)
        if (mLayB.y >= 0.0) { vec3 m = layerAt(mLayB.y, uvOf(9)).xyz * 2.0 - 1.0; s.coatNormal = unit(T * m.x + B * m.y * (mEmis.w * mCoat.w < 0.0 ? -1.0 : 1.0) + N0 * m.z, N0); }
#endif
    }
#endif
#ifdef SHEEN
    { vec4 q = layerAt(mLayB.z, uvOf(10)); s.sheen = mSheen.rgb * toLinear(q.rgb); s.sheenRoughness = mSheen.a * q.a; }
#endif
#ifdef ANISO
    {
        vec2 d = vec2(1.0, 0.0); s.aniso = mAniso.x;
        if (mLayB.w >= 0.0) { vec3 q = layerAt(mLayB.w, uvOf(11)).rgb; d = q.rg * 2.0 - 1.0; s.aniso *= q.b; }
        d = vec2(mAniso.y * d.x - mAniso.z * d.y, mAniso.z * d.x + mAniso.y * d.y);
        s.anisoDir = T * d.x + B * d.y;
    }
#endif
#ifdef FILM
    { vec4 q = layerAt(mLayC.x, uvOf(12)); s.film = mIrid.x * q.r; s.filmThickness = mix(mIrid.y, mIrid.z, q.g); }
#endif
#ifdef GROUND
    applyGround(s, N0);
#endif
    slotSurface(s);
#ifdef DECALS
    applyDecals(s, vWorld, px, py, N0);
#endif
#ifdef PREPASS
#ifdef SLOT_OUTPUT
    vec4 color = vec4(s.color, s.opacity);
    slotOutput(s, color);
#endif
#ifdef SHINE
    // the surface that reflects, as in the colour
    if (uFogP.w > 0.0) s.roughness = mix(s.roughness, min(s.roughness, 0.25), uFogP.w * mix(0.25, 1.0, smoothstep(0.0, 0.8, N0.y)));
#ifdef COAT
    if (s.coat > 0.5) { s.normal = s.coatNormal; s.roughness = s.coatRoughness; }
#endif
#endif
    vec3 seen = unit(s.normal, N0);
    prepassOut(dot(seen, toCam) < 0.0 && dot(N0, toCam) >= 0.0 ? N0 : seen, s.roughness, vCamZ);
#else
    vec3 col;
#ifdef LIT
    if (uFogP.w > 0.0) {
        float wet = uFogP.w * mix(0.25, 1.0, smoothstep(0.0, 0.8, N0.y));
        s.color *= 1.0 - 0.54 * wet; s.roughness = mix(s.roughness, min(s.roughness, 0.25), wet);
    }
    gN = unit(s.normal, N0); gV = V; gRawNV = dot(gN, V); gNV = max(abs(gRawNV), 1e-3);
    gDiff = s.color;
    float open = s.occlusion;   // of the diffuse light, a page has its own shadows
#ifdef SCREEN_AO
    gScreen = screenLight(); s.occlusion *= gScreen.x;
#ifndef LMAP
    open = s.occlusion;
#endif
#endif
#ifdef THICK
    thickOf(s.thickness);
#endif
#ifdef BENT
    // the open direction, turned with the normal map
    vec3 sky = gN;
    if (mLayC.z >= 0.0) {
        vec2 q = layerAt(mLayC.z, uvOf(16)).xy * 2.0 - 1.0; q.y *= mEmis.w * mCoat.w < 0.0 ? -1.0 : 1.0;
        sky = unit(gN - N0 + T * q.x + B * q.y + N0 * sqrt(max(1.0 - dot(q, q), 0.0)), gN);
    }
    vec3 amb = ambientLight(N0, sky), spec = vec3(0.0);
#else
    vec3 amb = ambientLight(N0, gN), spec = vec3(0.0);
#endif
#ifdef SPEC
    float rough = clamp(s.roughness, 0.045, 1.0), a = rough * rough;
    gA2 = widen(min(a * a + lost, 1.0), gN); rough = sqrt(sqrt(gA2));
    vec3 d0 = min(mCoat.x * s.specularColor, vec3(1.0)) * s.specular;
    vec3 f0 = mix(d0, s.color, s.metal); float f90 = mix(s.specular, 1.0, s.metal);
#ifdef FILM
    f0 = mix(f0, filmF0(mIrid.w, gNV, s.filmThickness, f0), s.film);
#endif
    vec4 g = lutAt(gNV, rough);
    float ess = g.x + g.y;
    vec3 more = 1.0 + min(f0, vec3(1.0)) * (1.0 / ess - 1.0);
    gSpecA = f0 * more; gSpecB = (f90 - f0) * more; gSmithV = smithK(gNV, gA2);
#ifdef FILM
    vec3 fss = f0 * g.x + f90 * g.y, fms = backLight(f0, fss, ess), off = fss + fms;
#else
    // two surfaces side by side: a share of metal must not lose light. Further bounces only for the metal
    vec3 off = d0 * g.x + s.specular * g.y, mss = s.color * g.x + g.y;
    vec3 fss = mix(off, mss, s.metal), fms = backLight(s.color, mss, ess) * s.metal;
#endif
    gDiff = s.color * (1.0 - s.metal) * max(1.0 - off, vec3(0.0));
    vec3 R = reflect(-V, gN);
#ifdef ANISO
    gT = unit(s.anisoDir - gN * dot(gN, s.anisoDir), unit(cross(vec3(0.0, 1.0, 0.0), gN), vec3(1.0, 0.0, 0.0))); gB = cross(gN, gT);
    float al = sqrt(gA2); gAt = mix(al, 1.0, s.aniso * s.aniso); gAb = al; gTV = dot(gT, V); gBV = dot(gB, V);
    vec3 bent = unit(mix(gN, unit(cross(cross(gB, V), gB), gN), s.aniso * (1.0 - rough * 0.5)), gN);
    R = reflect(-V, bent);
#endif
    float so = clamp(pow(gNV + s.occlusion, exp2(-16.0 * rough - 1.0)) - 1.0 + s.occlusion, 0.0, 1.0);
#ifdef BENT
    so *= bentShare(sky, gN, R, rough, s.occlusion);
#endif
    float hor = clamp(1.0 + dot(R, N0), 0.0, 1.0);
    spec = fss * envRough(mix(R, gN, gA2), rough) * (so * hor * hor) + fms * amb * s.occlusion;
#ifdef SHINE
    vec4 shine = screenShine();
#ifdef COAT
    if (s.coat <= 0.5)
#endif
    spec = mix(spec, fss * shine.rgb + fms * amb * s.occlusion, shine.a);
#endif
#endif
#ifdef TRANSMIT
#ifdef SCENE_COPY
    glassLight(s);
#else
    s.opacity *= 1.0 - 0.8 * s.transmission;
#endif
#endif
    col = gDiff * amb * open + spec;
#ifdef SHEEN
    gSheenA = max(s.sheenRoughness * s.sheenRoughness, 0.0049);
    float es = min(lutAt(gNV, s.sheenRoughness).z, 1.0);
    gSheenK = 1.0 - max(s.sheen.r, max(s.sheen.g, s.sheen.b)) * es;
#ifdef SEE_THROUGH
    gBehind *= gSheenK;
#endif
    col = col * gSheenK + s.sheen * envRough(gN, s.sheenRoughness) * (es * s.occlusion);
#endif
#ifdef COAT
    gCoatN = unit(s.coatNormal, N0); gCoatNV = max(abs(dot(gCoatN, V)), 1e-3);
    float cr = clamp(s.coatRoughness, 0.045, 1.0); gCoatA2 = widen(cr * cr * cr * cr, gCoatN); cr = sqrt(sqrt(gCoatA2));
    vec2 cg = lutAt(gCoatNV, cr).xy; gCoatF = s.coat * (0.04 * cg.x + cg.y);
#ifdef SEE_THROUGH
    gBehind *= 1.0 - gCoatF;
#endif
#ifdef SHINE
    if (s.coat > 0.5) col = col * (1.0 - gCoatF) + mix(envRough(reflect(-V, gCoatN), cr) * so, shine.rgb, shine.a) * gCoatF;
    else
#endif
    col = col * (1.0 - gCoatF) + envRough(reflect(-V, gCoatN), cr) * (gCoatF * so);
#endif
#if defined(SHADOWS) && defined(THICK)
    float sh = sunShadow(vWorld, thickSide(N0, uSunDir));
#elif defined(SHADOWS)
    float sh = sunShadow(vWorld, N0);
#else
    float sh = 1.0;
#endif
#ifdef SCREEN_AO
    sh *= gScreen.y;
#endif
    col += slotLight(s, uSunDir, uSunCol, sh);
#ifdef SCREEN_AO
    vec3 unlamped = col;
#endif
#ifdef CLUSTERS
    blockLamps(col, s, vWorld, N0, sqrt(length(px) * length(py)));
#else
    vec3 L, c;
#ifdef GRID
    vec4 ga, gb; int ns = lightSlots(vWorld, ga, gb);
    for (int k = 0; k < ns; k++) {
        int i = k, j = k - uLightN.x;
        if (uLightGridXf.w > 0.0 && j >= 0) {
            vec4 h = j < 4 ? ga : gb; j &= 3;
            i = int((j < 2 ? (j == 0 ? h.x : h.y) : (j == 2 ? h.z : h.w)) + 0.5) - 1; if (i < 0) break;
        }
#else
    for (int i = 0; i < uNumLights; i++) {
#endif
#ifdef LMAP
        if (lampAt(i, vWorld, L, c)) col += slotLight(s, L, c, pageShadow(uLightPos[i].xyz));
#else
        if (lampAt(i, vWorld, L, c)) col += slotLight(s, L, c, 1.0);
#endif
    }
#endif
#ifdef SCREEN_AO
    float lamps = screenLamps();
    if (lamps < 1.0) col = mix(unlamped, col, lamps);
#endif
#ifndef LMAP
    col *= max(s.shade, 0.0);
#endif
#else
    col = s.color;
    if (s.shade != 1.0) col = toLinear(toDisplay(col) * s.shade);
#endif
    vec3 glow = s.emissive + s.color * uObjGlow.rgb;
#ifdef COAT
    glow *= 1.0 - gCoatF;
#endif
    col += glow;
#ifndef BLEND
    s.opacity = uObjTint.a;
#endif
#ifdef SLOT_OUTPUT
    vec4 color = vec4(addFog(col, vWorld, vCamZ), s.opacity);
#ifdef SEE_THROUGH
    color.rgb += gBehind;
#endif
    slotOutput(s, color);
    frag = vec4(outColor(color.rgb), color.a);
#elif defined(SEE_THROUGH)
    frag = vec4(outColor(addFog(col, vWorld, vCamZ) + gBehind), s.opacity);
#else
    frag = vec4(outFog(col, vWorld, vCamZ), s.opacity);
#endif
#endif
}
