#version 300 es
precision highp float;
in vec2 vUV; in float vCamZ; in vec3 vWorld; in vec3 vNormal;
uniform sampler2D uTex;
uniform int uMode, uCutout;   // as in world.frag
uniform float uAlpha, uTime, uSprNear;
uniform vec4 uUVAnim;
uniform vec3 uCam, uF;
uniform vec2 uW;
//#prepass
#ifdef FADE
//#fade
#endif
void main(){
#ifdef FADE
    if (faded()) discard;
#endif
    // the same holes as in world.frag
    if (uMode == 2){
        if (uCutout == 1 && texture(uTex, vUV).a * uAlpha < 0.5) discard;
        if (uSprNear > 0.0 && vCamZ < uSprNear && (vCamZ / uSprNear - 0.33) * 1.5 <= fract(sin(dot(floor(gl_FragCoord.xy), vec2(12.9898, 78.233))) * 43758.5453)) discard;
    } else if (uMode == 1){
        vec2 uv = vUV + uUVAnim.xy * uTime;
        if (uUVAnim.z > 0.0) uv += uUVAnim.z * vec2(sin(vWorld.z * uUVAnim.w + uTime * 1.3), cos(vWorld.x * uUVAnim.w + uTime * 1.1));
        if (texture(uTex, uv).a < 0.5) discard;
    }
    vec3 eye = uW.x > 0.5 ? uCam - vWorld : -uF, n = -uF;
    if (uMode != 2 && dot(vNormal, vNormal) > 1e-12) n = normalize(dot(vNormal, eye) < 0.0 ? -vNormal : vNormal);
    prepassOut(n, 1.0, vCamZ);
}
