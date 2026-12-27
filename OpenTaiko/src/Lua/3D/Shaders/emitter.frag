#version 300 es
precision highp float;
#ifdef AIR_FOG
//#airfog
#endif
in vec4 vUV; in float vMix; in vec4 vColor; in vec3 vLight; in float vCamZ; in vec3 vWorld;
uniform highp int uTextured; // 0 flat, 1 sprite, 2 soft sides
uniform sampler2D uTex;
uniform int uAdd;
uniform float uGain;         // on linear light
uniform highp sampler2D uSceneDepth;
uniform vec4 uSoft;          // 1 / distance (0 = off), depth terms, orthographic
uniform int uFog; uniform vec3 uFogCol; uniform float uFogStart; uniform float uFogInv;
out vec4 frag;
void main(){
    vec4 c = vColor;
    if (uTextured == 1){
        vec4 t = texture(uTex, vUV.xy);
        if (vMix > 0.0) t = mix(t, texture(uTex, vUV.zw), vMix);
        c *= t;
    } else if (uTextured == 2){ float x = vUV.x * 2.0 - 1.0; c.a *= 1.0 - x * x; }
    if (uSoft.x > 0.0){
        float d = texelFetch(uSceneDepth, ivec2(gl_FragCoord.xy), 0).r * 2.0 - 1.0;
        float z = uSoft.w > 0.5 ? (d - uSoft.z) / uSoft.y : uSoft.z / (d - uSoft.y);
        c.a *= clamp((z - vCamZ) * uSoft.x, 0.0, 1.0);
    }
#ifdef LINEAR_LIGHT
    c.rgb = toLinear(c.rgb) * vLight * uGain;
#else
    c.rgb *= vLight;
#ifdef COLOR_OUT
    if (uGain != 1.0) c.rgb = toDisplay(toLinear(c.rgb) * uGain);
#endif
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
