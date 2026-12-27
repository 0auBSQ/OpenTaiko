
precision highp float;
#ifdef AIR_FOG
//#airfog
#endif
uniform highp int uTag;
uniform vec4 uBounds;
uniform mat4 uModel;
uniform float uWet;
vec3 shoulder(vec3 col);   // supplied by engine
in vec2 vUV; in float vShade; in float vCamZ; in vec3 vWorld; in vec3 vNormal;
uniform int uMode;            // 0 flat, 1 textured, 2 sprite, 3 screen-tex mirror, 5 splat, 6 solid colour in the vertex
uniform sampler2D uTex;
#ifdef TEX_ARRAY
uniform highp sampler2DArray uTexs;   // uMode 7: opaque pictures of one size
flat in highp float vLayer;
#endif
#ifdef INSTANCED
flat in vec3 uTint; flat in vec4 uFlatCol; flat in vec3 uEmissive;
#ifdef FADE
//#fade
#endif
#else
uniform vec3 uTint;
uniform vec4 uFlatCol;         // per-object flat albedo OVERRIDE (rgb; w>0.5 = active) - recolours a routed GLB part
uniform vec3 uEmissive;       // per-object emissive add: col += base * uEmissive (>1 feeds bloom)
#endif
uniform float uAlpha; uniform vec3 uFlat; uniform int uCutout;
uniform int uRsh;             // mirror/portal RTT is rendered at 1/2^uRsh res; sample by gl_FragCoord>>uRsh
uniform int uFog; uniform vec3 uFogCol; uniform float uFogStart; uniform float uFogInv;
uniform int uLit; uniform vec3 uSunDir, uSunCol, uAmb;
#ifdef COPY_LIGHT
flat in vec3 vAmb;            // from the probes, with the ambient
#define uAmb vAmb
#endif
uniform int uNumLights; uniform vec4 uLightPosR[64]; uniform vec3 uLightCol[64];
uniform vec3 uCam;            // eye (wetness specular); same value the VS binds
uniform float uTime;          // shader clock (ripple / custom post share it)
uniform vec3 uRipple;         // screen-tex distortion: amp(px), world freq, speed (x=0 off)
uniform int uRttFlip;         // 1 = the RTT came from a GPU FBO (bottom-up rows) - flip the sample
uniform vec4 uClip;           // reflection clip plane: discard when dot(wp,xyz)+w < 0 (w <= -9e29 = off)
uniform vec2 uFres;           // screen-tex fresnel: x = F0, y = 1 enable (0 = legacy shade reflectivity)
uniform vec3 uFlat2;          // screen-tex water deep colour (vShade lerps uFlat -> uFlat2 when enabled)
uniform int uDeepOn;          // 1 = uFlat2 depth tint active
uniform sampler2D uTex2, uTex3, uTex4, uSplat;   // terrain splat: 3 extra layers + the weight image
uniform vec2 uSplatSize;      // splat world coverage (world.xz -> splat uv)
uniform int uNormOn;          // 1 surface, 2 foliage
uniform sampler2D uNormTex;
uniform float uTexScale;      // world units -> layer uv repeats
uniform vec4 uUVAnim;         // textured surfaces: xy = uv scroll per second of uTime, z = wobble amplitude, w = its world frequency
out vec4 frag;
uniform vec3 uR;
uniform float uSprLit;
// uv of solid parts: red + 256 green, blue
vec3 solidOf(vec2 v){ vec2 r = floor(v + 0.5); float g = floor(r.x / 256.0); return vec3(r.x - g * 256.0, g, r.y) / 255.0; }
#ifdef SCREEN_AO
//#screen
#endif
// style globals
void styleSprite(vec3 base, float sh, inout vec3 l, inout bool direct){

}
void styleReceiver(vec3 N, vec3 wp, inout bool receive){
}
void styleSpriteFinish(vec3 base, float sh, vec3 l, inout vec3 col){
}
void styleWorldSun(vec3 base, vec3 N, vec3 wp, float shf, float e, vec3 detail, inout vec3 l){

}
void stylePoint(vec3 base, vec3 N, vec3 dir, vec3 color, float range, inout float falloff){

}
void styleUV(inout vec2 uv){

}
void styleMaterial(vec2 uv, inout vec3 base, inout vec3 N, inout vec3 detail, inout bool skipNormal){

}
void styleLit(vec3 base, vec3 N, float visibility, vec3 detail, inout vec3 col, inout bool skipWet){

}
void styleWet(vec3 base, vec3 N, vec3 detail, inout vec3 col){

}
void styleBeforeEmission(vec3 base, vec3 N, inout vec3 col){
}
void styleFinish(vec3 base, vec3 N, vec3 detail, inout vec3 col){

}
void styleOutput(vec2 uv, vec3 N, vec3 detail, inout vec4 color){

}
//#shade
//#lampshadow
#ifdef SHADOWS
#ifdef CASCADES
//#cascade
float sunShadow(vec3 wp, vec3 N){ return cascadeShadow(wp, N, uSunDir); }
#elif defined(EXT)
// EXT: filtered compares, fade toward the map border
uniform mat4 uLightVP; uniform highp sampler2DShadow uShadowCmp; uniform float uShadowTexel;
uniform vec3 uShadowF;        // radius (texels), fade (share of the half extent)
float sunShadow(vec3 wp, vec3 N){
    float facing = clamp(dot(N,uSunDir),0.0,1.0);
    float slope = sqrt(1.0-facing*facing);
    float offset = uShadowF.z > 0.0 ? uShadowF.z*(.28+slope*(.86+.76*uShadowF.x)) : .10;
    vec4 lp = uLightVP * vec4(wp + N * offset, 1.0);
    vec3 p = lp.xyz / lp.w * 0.5 + 0.5;
    vec2 e = abs(p.xy * 2.0 - 1.0);
    float edge = max(e.x, e.y);
    if (p.z > 1.0 || edge >= 1.0) return 1.0;
    float ndl = max(dot(N, uSunDir), 0.0);
    float bias = uShadowF.z > 0.0 ? uShadowF.z*(.19+.34*slope)/260.0 : max(0.00012, 0.0006 * (1.0 - ndl));
    float t = p.z - bias;
    float r = uShadowF.x * uShadowTexel;
    float sh = texture(uShadowCmp, vec3(p.xy + vec2(-0.75, -0.25) * r, t))
             + texture(uShadowCmp, vec3(p.xy + vec2( 0.25, -0.75) * r, t))
             + texture(uShadowCmp, vec3(p.xy + vec2( 0.75,  0.25) * r, t))
             + texture(uShadowCmp, vec3(p.xy + vec2(-0.25,  0.75) * r, t));
    sh *= 0.25;
    float fade = uShadowF.y > 0.0 ? clamp((edge - (1.0 - uShadowF.y)) / uShadowF.y, 0.0, 1.0) : 0.0;
    return mix(sh, 1.0, fade);
}
#else
uniform mat4 uLightVP; uniform sampler2D uShadow; uniform float uShadowTexel;
float sunShadow(vec3 wp, vec3 N){
    // NORMAL-OFFSET sampling (~1.6 shadow texels along the surface normal) carries most of the
    // acne fight, so the DEPTH bias can be ~5x smaller - the old 0.0008..0.0026 range was 0.2-0.7
    // world units of light-space depth, which pushed every contact shadow visibly away from the
    // object's base (the gap-between-object-and-shadow bug).
    vec3 wpo = wp + N * 0.10;
    vec4 lp = uLightVP * vec4(wpo, 1.0);
    vec3 p = lp.xyz / lp.w * 0.5 + 0.5;
    if (p.z > 1.0 || p.x < 0.0 || p.x > 1.0 || p.y < 0.0 || p.y > 1.0) return 1.0;   // outside the map -> lit (ASCII only! ANGLE rejects bytes>127 even in comments)
    float ndl = max(dot(N, uSunDir), 0.0);
    float bias = max(0.00012, 0.0006 * (1.0 - ndl)); float t = p.z - bias; float ts = uShadowTexel; float sh = 0.0;
    sh += step(t, texture(uShadow, p.xy + vec2(-0.5, -0.5) * ts).r);
    sh += step(t, texture(uShadow, p.xy + vec2( 0.5, -0.5) * ts).r);
    sh += step(t, texture(uShadow, p.xy + vec2(-0.5,  0.5) * ts).r);
    sh += step(t, texture(uShadow, p.xy + vec2( 0.5,  0.5) * ts).r);
    return sh * 0.25;
}
#endif
#endif
#ifdef EXT
uniform vec4 uFogSky[6];      // 0 horizon+switch, 1 zenith+rise, 2 below+band, 3 glow+focus, 4 glow dir+height fall, 5 terrain
vec3 fogColor(vec3 wp){
    if (uFogSky[0].w <= 0.0) return uFogCol;
    vec3 d = normalize(wp - uCam);
    vec3 c = mix(uFogSky[0].rgb, uFogSky[1].rgb, 1.0 - exp(-max(d.y, 0.0) * uFogSky[1].w));
    c = mix(uFogSky[2].rgb, c, smoothstep(-uFogSky[2].w, uFogSky[2].w, d.y));
    float g = max(dot(d.xz / max(length(d.xz), 1e-4), uFogSky[4].xz), 0.0);
    return c + uFogSky[3].rgb * (pow(g, uFogSky[3].w) * exp(-abs(d.y) * uFogSky[4].w));
}
uniform float uSprNear;       // dissolve distance, 0 = off
uniform highp sampler2D uLightGrid;   // per cell: light index + 1, 0 ends the list
uniform vec4 uLightGridXf;            // corner x, z; cells per unit; cells per side (0 = no grid)
uniform int uLightGlobal;             // leading unranged lights (in no cell)
int lightSlots(vec3 wp, out vec4 ga, out vec4 gb){
    ga = vec4(0.0); gb = vec4(0.0);
    if (uLightGridXf.w <= 0.0) return uNumLights;
    int n = int(uLightGridXf.w);
    ivec2 c = ivec2(floor((wp.xz - uLightGridXf.xy) * uLightGridXf.z));
    if (c.x < 0 || c.y < 0 || c.x >= n || c.y >= n) return uLightGlobal;
    ga = texelFetch(uLightGrid, c, 0) * 255.0;
    if (ga.x < 0.5) return uLightGlobal;
    if (ga.w > 0.5) gb = texelFetch(uLightGrid, ivec2(c.x, c.y + n), 0) * 255.0;   // more than four: second texel
    return uLightGlobal + 8;
}
// -1 = no more in the cell
int lightOf(int k, vec4 ga, vec4 gb){
    if (uLightGridXf.w <= 0.0 || k < uLightGlobal) return k;
    int j = k - uLightGlobal;
    float v = j == 0 ? ga.x : j == 1 ? ga.y : j == 2 ? ga.z : j == 3 ? ga.w : j == 4 ? gb.x : j == 5 ? gb.y : j == 6 ? gb.z : gb.w;
    return int(v + 0.5) - 1;
}
vec3 spriteShade(vec3 wp, vec3 base){
    float sh = 1.0;
    vec3 plain = vec3(1.0);
#ifdef SHADOWS
    sh = sunShadow(wp + vNormal + uSunDir * 0.6, vec3(0.0));   // vNormal: offset to its own caster
    plain = vec3(0.55 + 0.45 * sh);
#endif
#ifdef LINEAR_LIGHT
    vec3 unlit = toLinear(base * plain);
    base = toLinear(base);
    vec3 l = uAmb * 1.36 + uSunCol * (0.35 * sh);
#else
    vec3 l = uAmb * 1.15 + uSunCol * (0.62 * sh);
#endif
    bool direct = false;
    styleSprite(base,sh,l,direct);
    vec4 ga, gb; int ns = lightSlots(wp, ga, gb);
    for (int k = 0; k < ns; k++){
        int i = lightOf(k, ga, gb); if (i < 0) break;
        vec3 dp = uLightPosR[i].xyz - wp; float range = uLightPosR[i].w;
        float d2 = dot(dp, dp);
#ifdef LAMP_SHADOWS
        if (range > 0.0 && d2 >= range*range) continue;
        // in front of its own caster
        vec3 toLamp = dp * inversesqrt(max(d2, 1e-6));
        float dark = lampShadow(lampTile(i), wp + toLamp * min(0.8, 0.5 * sqrt(d2)), vec3(0.0), toLamp);
#else
        const float dark = 1.0;
#endif
#ifdef LINEAR_LIGHT
        if (range > 0.0 && d2 >= range*range) continue;
        l += uLightCol[i] * (lightFall(d2, range) * 0.61 * dark);
#else
        if (range > 0.0){
            if (d2 >= range*range) continue;
            float f = 1.0 - sqrt(d2)/range; l += uLightCol[i] * (f*f*0.8 * dark);
        } else l += uLightCol[i] * (0.8 / (d2 + 1.0) * dark);
#endif
    }
#ifdef LINEAR_LIGHT
    vec3 col = direct ? l : mix(unlit, base*l, uSprLit);
#else
    vec3 col = direct ? l : base*mix(plain, l, uSprLit);
#endif
    styleSpriteFinish(base,sh,l,col);
    return col;
}
#endif
vec3 lightAt(vec3 N, vec3 wp, vec3 base, vec3 detail, out float shf){
#ifdef LINEAR_LIGHT
    float e = max(vShade, 0.0);
#else
    float e = sqrt(max(vShade, 0.0));
#endif
#ifdef SHADOWS
    bool receive = true;
    styleReceiver(N,wp,receive);
    shf = receive ? sunShadow(wp,N) : 1.0;
#else
    shf = 1.0;
#endif
#ifdef SCREEN_AO
    shf *= gScreen.y;
#endif
    float ndl = max(dot(N, uSunDir), 0.0);
#ifdef EXT
    ndl = ndl * 3.0 / 3.0;
#endif
    vec3 l = e * (uAmb + ndl * uSunCol * shf);
    styleWorldSun(base,N,wp,shf,e,detail,l);
#ifdef EXT
    vec4 ga, gb; int ns = lightSlots(wp, ga, gb);
    for (int k = 0; k < ns; k++){
#ifdef ROOM
        int i = k;
        if (uLightGridXf.w > 0.0 && k >= uLightGlobal){
            i = int(ga.x + .5) - 1;
            if (i < 0) break;
            ga = vec4(ga.yzw,gb.x);
            gb = gb.yzwx;
        }
#else
        int i = lightOf(k, ga, gb); if (i < 0) break;
#endif
#else
    for (int i = 0; i < uNumLights; i++){
#endif
        vec3 dp = uLightPosR[i].xyz - wp; float range = uLightPosR[i].w;
        float d2 = dot(dp, dp);
#ifdef LAMP_SHADOWS
        if (range > 0.0 && d2 >= range*range) continue;
        vec3 toLamp = dp * inversesqrt(max(d2, 1e-6));
        if (dot(N, toLamp) <= 0.0) continue;
        float dark = lampShadow(lampTile(i), wp, N, toLamp);
#endif
        if (range > 0.0){
            if (d2 >= range*range) continue;
            float dl = max(sqrt(d2), 1e-4); float ndl = max(dot(N, dp/dl), 0.0); if (ndl <= 0.0) continue;
#ifdef LINEAR_LIGHT
            float falloff = lightFall(d2, range) * ndl;
#else
            float f = 1.0 - dl/range;
            float falloff = f*f*ndl;
#endif
#ifdef LAMP_SHADOWS
            falloff *= dark;
#endif
            stylePoint(base,N,dp/dl,uLightCol[i],range,falloff);
            l += uLightCol[i] * falloff;
        } else {
            float inv = inversesqrt(max(d2, 1e-6)); float ndl = max(dot(N, dp*inv), 0.0); if (ndl <= 0.0) continue;
            float falloff = ndl / (d2 + 1.0);
#ifdef LAMP_SHADOWS
            falloff *= dark;
#endif
            stylePoint(base,N,dp*inv,uLightCol[i],range,falloff);
            l += uLightCol[i] * falloff;
        }
    }
    return l;
}
void main(){
#ifdef FADE
    if (faded()) discard;
#endif
#ifndef ROOM_SOLIDS
    if (uClip.w > -8.9e29) { if (dot(vWorld, uClip.xyz) + uClip.w < 0.0) discard; }   // nested: with && Intel on Vulkan reads the wrong mips after it
    if (uMode == 3){   // screen-texture mirror: sample the RTT by screen pixel, blend over the base colour
        ivec2 ts = textureSize(uTex, 0);
        ivec2 fc = ivec2(int(gl_FragCoord.x) >> uRsh, int(gl_FragCoord.y) >> uRsh);
        if (uRttFlip == 1) fc.y = ts.y - 1 - fc.y;   // GPU-FBO capture: rows are bottom-up vs the CPU upload
        if (uRipple.x > 0.0){   // water: wobble the sample point with two crossed world-space waves
            vec2 ro = vec2(sin(vWorld.x * uRipple.y + uTime * uRipple.z) + sin(vWorld.z * uRipple.y * 1.31 + uTime * uRipple.z * 0.83),
                           cos(vWorld.z * uRipple.y + uTime * uRipple.z * 0.91) + cos(vWorld.x * uRipple.y * 1.73 + uTime * uRipple.z * 1.13));
            fc += ivec2(ro * uRipple.x);
        }
        ivec2 mp = clamp(fc, ivec2(0), ts - 1);
        vec3 m = texelFetch(uTex, mp, 0).rgb;
        // reflection amount: legacy = tint * per-vertex shade; fresnel mode = per-pixel Schlick
        // (grazing views mirror fully, top-down shows the water colour - the physical look)
#ifdef LINEAR_LIGHT
        m = toLinear(m);
        vec3 fm = toLinear(uTint * vShade);
#else
        vec3 fm = uTint * vShade;
#endif
        if (uFres.y > 0.5){
            vec3 Vv = normalize(uCam - vWorld);
            float cosT = max(dot(Vv, normalize(vNormal)), 0.0);
            float F = uFres.x + (1.0 - uFres.x) * pow(1.0 - cosT, 5.0);
#ifdef LINEAR_LIGHT
            fm = toLinear(uTint) * clamp(F * 1.15 + 0.08, 0.0, 1.0);
#else
            fm = uTint * clamp(F * 1.15 + 0.08, 0.0, 1.0);   // small floor so calm water still mirrors a touch
#endif
        }
        // base colour under the mirror: flat, or the depth tint (shallow uFlat -> deep uFlat2 by vShade)
        vec3 baseC = (uDeepOn == 1) ? mix(uFlat, uFlat2, clamp(vShade, 0.0, 1.0)) : uFlat;
#ifdef LINEAR_LIGHT
        baseC = toLinear(baseC);
#endif
        vec3 col = m * fm + baseC * (1.0 - fm);
        if (uFog == 1){ float f = clamp((vCamZ - uFogStart) * uFogInv, 0.0, 1.0); col = mix(col, uFogCol, f); }
#ifdef AIR_FOG
        col = addAir(col, vWorld);
#endif
        frag = vec4(col, uAlpha); return;
    }
    if (uMode == 2){ vec4 t = texture(uTex, vUV); vec4 c = vec4(t.rgb * uTint, t.a * uAlpha); if (uCutout == 1 && c.a < 0.5) discard;
#ifdef EXT
        if (uSprNear > 0.0 && vCamZ < uSprNear && (vCamZ / uSprNear - 0.33) * 1.5 <= fract(sin(dot(floor(gl_FragCoord.xy), vec2(12.9898, 78.233))) * 43758.5453)) discard;
        c.rgb = spriteShade(vWorld, c.rgb);
#else
#ifdef SHADOWS
        // sampled on its own sun-facing caster (vNormal: the offset to it), 0.6 toward the sun
        c.rgb *= (0.55 + 0.45 * sunShadow(vWorld + vNormal + uSunDir * 0.6, vec3(0.0)));
#endif
#ifdef LINEAR_LIGHT
        c.rgb = toLinear(c.rgb);
#endif
#endif
#ifdef EXT
        if (uFog == 1){ float f = clamp((vCamZ - uFogStart) * uFogInv, 0.0, 1.0); if (f > 0.0) c.rgb = mix(c.rgb, fogColor(vWorld), f); }
#else
        if (uFog == 1){ float f = clamp((vCamZ - uFogStart) * uFogInv, 0.0, 1.0); c.rgb = mix(c.rgb, uFogCol, f); }
#endif
#ifdef AIR_FOG
        c.rgb = addAir(c.rgb, vWorld);
#endif
        frag = c; return; }
#endif
    vec3 base;
    vec2 uv = vUV + uUVAnim.xy * uTime;   // scrolled and wobbled uv (ObjSetUVScroll / ObjSetUVWarp; 0 = vUV)
    if (uUVAnim.z > 0.0) uv += uUVAnim.z * vec2(sin(vWorld.z * uUVAnim.w + uTime * 1.3), cos(vWorld.x * uUVAnim.w + uTime * 1.1));
    styleUV(uv);
    if (uMode == 0){ base = uFlat; }
    else if (uMode == 6) base = solidOf(vUV) * uTint;
#ifdef ROOM_SOLIDS
    else base = texture(uTex, uv).rgb * uTint;
#else
    else if (uMode == 5){
        // TERRAIN SPLAT: blend the four layer textures per pixel by the (linear-filtered) weight
        // image - painted roads/beaches feather smoothly instead of cutting at quad edges
        vec2 luv = vWorld.xz * uTexScale;
        vec4 w = texture(uSplat, vWorld.xz / uSplatSize);
        float ws = max(w.r + w.g + w.b + w.a, 1e-4);
        base = (texture(uTex, luv).rgb * w.r + texture(uTex2, luv).rgb * w.g
              + texture(uTex3, luv).rgb * w.b + texture(uTex4, luv).rgb * w.a) / ws;
        base *= uTint;
    }
#ifdef TEX_ARRAY
    else if (uMode == 7) base = texture(uTexs, vec3(uv, vLayer)).rgb * uTint;
#endif
    else { vec4 t = texture(uTex, uv); if (t.a < 0.5) discard; base = t.rgb * uTint; }
#endif
    if (uFlatCol.a > 0.5) base = uFlatCol.rgb;   // flat albedo override: recolour a routed part (still shades)
    vec3 N = normalize(vNormal);
    bool skipNormal = false;
    vec3 detail = vec3(0.);
    styleMaterial(uv,base,N,detail,skipNormal);
    float relief = 1.0;
    if (!skipNormal && uNormOn == 1 && uMode == 1){
        // the normal map, turned onto the surface: the surface frame comes from the screen derivatives of
        // the position and the uv (the vertices carry no tangents); B runs down the image like the map's green
        vec3 m = texture(uNormTex, uv).rgb * 2.0 - 1.0;
        vec3 dp1 = dFdx(vWorld), dp2 = dFdy(vWorld); vec2 du1 = dFdx(uv), du2 = dFdy(uv);
        vec3 c2 = cross(dp2, N), c1 = cross(N, dp1);
        vec3 T = c2 * du1.x + c1 * du2.x, B = c2 * du1.y + c1 * du2.y;
        float k = inversesqrt(max(max(dot(T, T), dot(B, B)), 1e-20));
        T *= k; B *= k;
        vec3 Nm = normalize(T * m.x + B * m.y + N * m.z);
        // relief shade: a light fixed to the surface, from the image's upper left (the same on every wall)
        vec3 Ls = normalize(-0.35 * T - 0.45 * B + 0.82 * N);
        relief = clamp(dot(Nm, Ls) / max(dot(N, Ls), 0.2), 0.6, 1.4);
        N = Nm;
    }
    vec3 col;
    if (uLit == 1){
#ifdef SCREEN_AO
        gScreen = screenLight();
#endif
        float visibility;
#ifdef LINEAR_LIGHT
        base = toLinear(base);
        relief = relief * 2.0 - 1.0;   // halved below
#endif
        col = base * lightAt(N, vWorld, base, detail, visibility) * mix(1.0, relief, 0.5);
        bool skipWet = false;
        styleLit(base,N,visibility,detail,col,skipWet);
        if (!skipWet && uWet > 0.0){
            float wet = uWet * mix(0.25, 1.0, smoothstep(0.0, 0.8, N.y));
#ifdef LINEAR_LIGHT
            col *= 1.0 - 0.54 * wet;
#else
            col *= 1.0 - 0.30 * wet;
#endif
            vec3 H = normalize(normalize(uCam - vWorld) + uSunDir);
#ifdef LINEAR_LIGHT
            col += uSunCol * (pow(max(dot(N, H), 0.0), 48.0) * 0.46 * wet * visibility * max(vShade, 0.0));
#else
            col += uSunCol * (pow(max(dot(N, H), 0.0), 48.0) * 0.7 * wet * visibility * sqrt(max(vShade, 0.0)));
#endif
        }
        styleWet(base,N,detail,col);
    } else
#ifdef LINEAR_LIGHT
    { col = toLinear(base * vShade * relief); base = toLinear(base); }
#else
    col = base * vShade * relief;
#endif
    styleBeforeEmission(base,N,col);
    col += base * uEmissive;
    styleFinish(base,N,detail,col);
#ifdef EXT
    if (uFog == 1){ float f = clamp((vCamZ - uFogStart) * uFogInv, 0.0, 1.0); if (f > 0.0) col = mix(col, fogColor(vWorld), f); }
#else
    if (uFog == 1){ float f = clamp((vCamZ - uFogStart) * uFogInv, 0.0, 1.0); col = mix(col, uFogCol, f); }
#endif
#ifdef AIR_FOG
    col = addAir(col, vWorld);
#endif
    frag = vec4(col, uAlpha);
    styleOutput(uv,N,detail,frag);
}
