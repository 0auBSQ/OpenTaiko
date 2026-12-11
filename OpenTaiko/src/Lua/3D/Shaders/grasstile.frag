
// grass card colour (#version and SHADOWS added by the engine)
precision highp float;
in vec2 vUV; in vec3 vCol; in vec3 vLight; in vec4 vMisc; in float vCamZ; in vec3 vFog;
uniform sampler2D uAtlasTex;
uniform vec4 uP[12];          // 1.w contrast, 4.z cut-out, 7 tip, 8 dry, 11 straw
uniform vec3 uAvgAtlas;
uniform int uFog; uniform vec3 uFogCol; uniform float uFogStart; uniform float uFogInv;
out vec4 frag;
#ifdef SHADOWS
in vec3 vSun; in vec3 vShadowP;
uniform highp sampler2DShadow uShadowCmp; uniform float uShadowTexel;
uniform vec2 uShadowF;        // radius in texels, edge fade share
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
void main(){
    vec4 t = texture(uAtlasTex, vUV);
    if (t.a < uP[4].z) discard;
    float y = vMisc.x;
    // atlas detail on the ground colour; flowers keep their own
    vec3 tinted = vCol * mix(vec3(1.0), t.rgb / max(uAvgAtlas, vec3(0.04)), uP[1].w);
    vec3 g = mix(tinted, t.rgb, max(uP[8].w, vMisc.z));
    // dry: straw colour, atlas luminance kept
    const vec3 LUM = vec3(0.299, 0.587, 0.114);
    vec3 straw = uP[11].rgb * mix(1.0, dot(t.rgb, LUM) / max(dot(uAvgAtlas, LUM), 0.04), uP[1].w);
    g = mix(g, straw, vMisc.w * (1.0 - vMisc.z));
    g *= mix(vec3(uP[7].w), uP[7].rgb, smoothstep(0.0, 0.9, y));
    vec3 li = vLight;
#ifdef SHADOWS
    li += vSun * sunShadow();
#endif
    vec3 col = g * li * (1.0 + 0.10 * vMisc.y * y);
    col = min(col, vec3(0.8)) + 0.2 * (1.0 - exp(-max(col - 0.8, 0.0) * 5.0));   // terrain's shoulder
    if (uFog == 1){ float f = clamp((vCamZ - uFogStart) * uFogInv, 0.0, 1.0); col = mix(col, vFog, f); }
    frag = vec4(col, 1.0);
}
