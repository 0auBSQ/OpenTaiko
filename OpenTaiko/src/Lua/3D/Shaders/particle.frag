#version 300 es
precision highp float;
#ifdef AIR_FOG
//#airfog
#endif
in vec2 vUV; in vec4 vColor; in float vCamZ;
#ifdef AIR_FOG
in vec3 vWorld;
#endif
uniform int uTextured; uniform sampler2D uTex;
uniform int uAdd;
#ifdef COLOR_OUT
uniform float uGain;   // on linear light
#endif
uniform int uFog; uniform vec3 uFogCol; uniform float uFogStart; uniform float uFogInv;
out vec4 frag;
void main(){
    vec4 c = vColor;
    if (uTextured == 1) { vec4 t = texture(uTex, vUV); c = vec4(t.rgb * vColor.rgb, t.a * vColor.a); }
#ifdef COLOR_OUT
    if (uGain != 1.0) c.rgb = toDisplay(toLinear(c.rgb) * uGain);
#endif
    if (uFog == 1){
        float f = clamp((vCamZ - uFogStart) * uFogInv, 0.0, 1.0);
        c.rgb = (uAdd == 1) ? c.rgb * (1.0 - f) : mix(c.rgb, uFogCol, f);
    }
#ifdef AIR_FOG
    vec4 a = airFog(vWorld);
    c.rgb = (uAdd == 1) ? c.rgb * (1.0 - a.w) : mix(c.rgb, a.rgb, a.w);
#endif
    frag = c;
}