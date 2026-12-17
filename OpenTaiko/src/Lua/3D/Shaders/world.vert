#version 300 es
layout(location=0) in vec3 aPos;
layout(location=1) in vec2 aUV;
layout(location=2) in float aShade;
layout(location=3) in vec3 aNormal;
uniform mat4 uModel;
#ifdef PROP_PEERS
uniform mat4 uPeerModel[PROP_PEERS];
uniform mat3 uPeerNormal[PROP_PEERS];
#endif
uniform vec4 uSpriteWind;
uniform vec2 uWindDir;
uniform mat3 uNormalMat;      // the model's inverse transpose (up to scale): normals stay perpendicular under any scale
uniform vec3 uCam, uR, uU, uF;
uniform float uSx, uSy, uA, uB;
out vec2 vUV; out float vShade; out float vCamZ; out vec3 vWorld; out vec3 vNormal;
uniform float uTime;
uniform highp int uTag;
// style globals
void styleBend(inout vec3 wp, inout vec3 normal, inout float shade){
    if (uSpriteWind.x != 0.0){
        float sway = uSpriteWind.x * (1.0 - aUV.y) * sin(uSpriteWind.y + dot(wp.xz, vec2(0.23, 0.17)));
        wp.x += sway;
        normal.x -= sway;   // keep shadow sampling on the resting caster
    }
}
void main(){
    vUV = aUV; vShade = aShade;
    vec3 wp = (uModel * vec4(aPos, 1.0)).xyz;
    vNormal = uNormalMat * aNormal;
#ifdef PROP_PEERS
    if (gl_InstanceID > 0) {
        wp = (uPeerModel[gl_InstanceID - 1] * vec4(aPos, 1.0)).xyz;
        vNormal = uPeerNormal[gl_InstanceID - 1] * aNormal;
    }
#endif
    styleBend(wp,vNormal,vShade);
    vWorld = wp;
    vec3 r = wp - uCam;
    float cx = dot(r, uR), cy = dot(r, uU), cz = dot(r, uF);
    vCamZ = cz;
    gl_Position = vec4(cx * uSx, cy * uSy, uA * cz + uB, cz);
}