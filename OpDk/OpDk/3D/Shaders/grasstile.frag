
// grass card colour (#version and SHADOWS added by the engine)
precision highp float;
#ifdef AIR_FOG
#undef AIR_VOLUME
//#airfog
#endif
vec3 shoulder(vec3 col);   // supplied by engine
in vec2 vUV; in vec3 vCol; in vec3 vLight; in vec4 vMisc; in float vCamZ; in vec3 vFog;
uniform sampler2D uAtlasTex;
uniform vec3 uCam;
uniform float uTime;
in vec3 vPoint, vGroundNormal;
uniform vec3 uAmb, uSunDir, uSunCol, uF;
uniform vec3 uRoots;
uniform vec4 uTerr[6];
in vec4 vSoil;
#ifdef ROOT_LIGHT
flat in vec4 vFill;
#endif
uniform vec4 uVegetation;
uniform vec4 uP[12];          // 1.w contrast, 4.z cut-out, 7 tip, 8 dry, 11 straw
uniform vec3 uAvgAtlas;
uniform int uFog; uniform vec3 uFogCol; uniform float uFogStart; uniform float uFogInv;
out vec4 frag;
#ifdef SHADOWS
in vec3 vSun;
#ifdef CASCADES
//#shade
//#cascade
float sunShadow(){ return cascadeShadow(vPoint, normalize(vGroundNormal), uSunDir); }
#else
in vec3 vShadowP;
uniform highp sampler2DShadow uShadowCmp; uniform float uShadowTexel;
uniform vec3 uShadowF;        // radius in texels, edge fade share
// terrain.frag's filter, per pixel
float sunShadow(){
    vec3 p = vShadowP;
    vec2 e = abs(p.xy * 2.0 - 1.0);
    float edge = max(e.x, e.y);
    if (p.z > 1.0 || edge >= 1.0) return 1.0;
    float r = uShadowF.x * uShadowTexel;
    float sh = texture(uShadowCmp, vec3(p.xy + vec2(-0.75, -0.25) * r, p.z))
             + texture(uShadowCmp, vec3(p.xy + vec2( 0.25, -0.75) * r, p.z))
             + texture(uShadowCmp, vec3(p.xy + vec2( 0.75,  0.25) * r, p.z))
             + texture(uShadowCmp, vec3(p.xy + vec2(-0.25,  0.75) * r, p.z));
    sh *= 0.25;
    float fade = uShadowF.y > 0.0 ? clamp((edge - (1.0 - uShadowF.y)) / uShadowF.y, 0.0, 1.0) : 0.0;
    return mix(sh, 1.0, fade);
}
#endif
#endif
// style globals
void styleCardAlpha(vec4 t, float y, inout float alpha){
    if (t.a < uP[4].z) discard;
}
void styleRoot(vec4 t, float y, vec3 n, float sh, inout vec3 col){
    vec3 amb = uAmb*mix(uTerr[4].rgb,uTerr[3].rgb,n.y*.5+.5);
    vec3 lit = amb + max(dot(n,uSunDir),0.0)*uSunCol*sh;
#ifdef LINEAR_LIGHT
    col = shoulder(toLinear(t.rgb)*(lit+vLight)*(1.0-.54*uRoots.z));
#else
    col = shoulder(t.rgb*(lit+vLight)*(1.0-.30*uRoots.z));
#endif
}
void styleCardCutout(vec4 t, float y){

}
void styleCard(vec4 t, vec3 g, float tip, float y, float sh, inout vec3 col){
    g *= mix(vec3(uP[7].w), uP[7].rgb, tip);
    vec3 li = vLight;
#ifdef SHADOWS
    li += vSun * sh;
#endif
#ifdef LINEAR_LIGHT
    col = shoulder(toLinear(g) * li * (1.0 + 0.22 * vMisc.y * y));
#else
    col = shoulder(g * li * (1.0 + 0.10 * vMisc.y * y));
#endif
}
void main(){
    vec4 t = texture(uAtlasTex, vUV);
#ifndef ROOT_LIGHT
    if (uRoots.x > .5)
#endif
    {
        float y = vMisc.x;
        float alpha = t.a;
        styleCardAlpha(t,y,alpha);
        vec3 n = vCol;
        float sh = vSoil.w;
#ifdef SHADOWS
        sh *= sunShadow();
#endif
        vec3 col = t.rgb;
#ifdef LINEAR_LIGHT
        col = toLinear(col);
#endif
        styleRoot(t,y,n,sh,col);
        if (uFog == 1) col = mix(col,vFog,clamp((vCamZ-uFogStart)*uFogInv,0.0,1.0));
#ifdef AIR_FOG
        col = addAir(col, vPoint);
#endif
        frag = vec4(col,alpha);
        return;
    }
#ifndef ROOT_LIGHT
    if (t.a < uP[4].z) discard;
    float y = vMisc.x;
    styleCardCutout(t,y);
    // atlas detail on the ground colour; flowers keep their own
    vec3 tinted = vCol * mix(vec3(1.0), t.rgb / max(uAvgAtlas, vec3(0.04)), uP[1].w);
    vec3 g = mix(tinted, t.rgb, max(uP[8].w, vMisc.z));
    // dry: straw colour, atlas luminance kept
    const vec3 LUM = vec3(0.299, 0.587, 0.114);
    vec3 straw = uP[11].rgb * mix(1.0, dot(t.rgb, LUM) / max(dot(uAvgAtlas, LUM), 0.04), uP[1].w);
    g = mix(g, straw, vMisc.w * (1.0 - vMisc.z));
    float tip = smoothstep(0.0, 0.9, y);
    float sh = 1.0;
#ifdef SHADOWS
    sh = sunShadow();
#endif
    vec3 col = g;
#ifdef LINEAR_LIGHT
    col = toLinear(col);
#endif
    styleCard(t,g,tip,y,sh,col);
    if (uFog == 1){ float f = clamp((vCamZ - uFogStart) * uFogInv, 0.0, 1.0); col = mix(col, vFog, f); }
#ifdef AIR_FOG
    col = addAir(col, vPoint);
#endif
    frag = vec4(col, 1.0);
#endif
}
