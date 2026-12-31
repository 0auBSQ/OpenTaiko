#version 300 es
precision highp float;
#ifdef AIR_FOG
#undef AIR_VOLUME
//#airfog
#endif
in vec2 vUV; in float vShade; in float vCamZ;
uniform sampler2D uTex;
uniform vec3 uSunCol, uAmb, uSunDir, uCam, uF;
uniform float uTime;
in vec3 vPoint;
uniform int uFog; uniform vec3 uFogCol; uniform float uFogStart; uniform float uFogInv;
out vec4 frag;
// style globals
void styleBlade(vec3 base, vec3 li, inout vec3 col){
}
void main(){
    vec4 t = texture(uTex, vUV);
    if (t.a < 0.5) discard;
#ifdef LINEAR_LIGHT
    float q = 0.35 + 0.45 * (1.0 - vUV.y);
    vec3 li = uAmb + uSunCol * (q * q);
    vec3 col = toLinear(t.rgb * vShade) * li;
    t.rgb = toLinear(t.rgb);
#else
    vec3 li = uAmb + uSunCol * (0.35 + 0.45 * (1.0 - vUV.y));   // tips catch more sun
    vec3 col = t.rgb * vShade * li;
#endif
    styleBlade(t.rgb,li,col);
    if (uFog == 1){ float f = clamp((vCamZ - uFogStart) * uFogInv, 0.0, 1.0); col = mix(col, uFogCol, f); }
#ifdef AIR_FOG
    col = addAir(col, vPoint);
#endif
    frag = vec4(col, 1.0);
}