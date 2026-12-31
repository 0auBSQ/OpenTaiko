#version 300 es
//#vertex
//#skin
uniform mat4 uModel;
#ifdef PROP_PEERS
uniform mat4 uPeerModel[PROP_PEERS];
uniform mat3 uPeerNormal[PROP_PEERS];
#endif
#ifdef INSTANCED
//#instance
flat out vec3 uTint; flat out vec4 uFlatCol; flat out vec3 uEmissive;
#ifdef FADE
flat out float vFade;
#endif
#ifdef COPY_LIGHT
flat out vec3 vAmb;
#endif
#endif
uniform vec4 uSpriteWind;
uniform vec2 uWindDir;
uniform mat3 uNormalMat;      // the model's inverse transpose (up to scale): normals stay perpendicular under any scale
uniform vec3 uCam, uR, uU, uF;
uniform float uSx, uSy, uA, uB;
uniform vec2 uW;             // clip w: 1 0 perspective, 0 1 orthographic
out vec2 vUV; out float vShade; out float vCamZ; out vec3 vWorld; out vec3 vNormal;
#ifdef TEX_ARRAY
flat out highp float vLayer;
#endif
uniform float uTime;
uniform highp int uTag;
#ifdef DEPTH_PASS
uniform mat4 uLightVP;
#endif
// style globals
void styleBend(inout vec3 wp, inout vec3 normal, inout float shade){
    if (uSpriteWind.x != 0.0){
        float sway = uSpriteWind.x * (1.0 - aUV.y) * sin(uSpriteWind.y + dot(wp.xz, vec2(0.23, 0.17)));
        wp.x += sway;
        normal.x -= sway;   // keep shadow sampling on the resting caster
    }
}
void main(){
    unpackVertex();
#ifdef SKINNED
    skinVertex();
#endif
#ifdef INSTANCED
    instShade();
    vec3 wp = (instModel() * vec4(aPos, 1.0)).xyz;
    vNormal = instNormal() * aNormal;
    uTint = instFlat() ? vec3(1.0) : instColor();
    uFlatCol = instFlat() ? vec4(instColor(), 1.0) : vec4(0.0);
    uEmissive = iInst6.xyz;
#ifdef FADE
    vFade = iInst7.z;
#endif
#ifdef COPY_LIGHT
    vAmb = iInst3.xyz;
#endif
#else
    vec3 wp = (uModel * vec4(aPos, 1.0)).xyz;
    vNormal = uNormalMat * aNormal;
#endif
    vUV = aUV; vShade = aShade;
#ifdef TEX_ARRAY
#ifdef INSTANCED
    vLayer = iInst7.y;
#else
    vLayer = iColor.x;
#endif
#endif
#ifdef PROP_PEERS
    if (gl_InstanceID > 0) {
        wp = (uPeerModel[gl_InstanceID - 1] * vec4(aPos, 1.0)).xyz;
        vNormal = uPeerNormal[gl_InstanceID - 1] * aNormal;
        // last row: another turn than the first copy, the shade light in its own space
        vec4 turn = vec4(uPeerModel[gl_InstanceID - 1][0].w, uPeerModel[gl_InstanceID - 1][1].w, uPeerModel[gl_InstanceID - 1][2].w, uPeerModel[gl_InstanceID - 1][3].w);
        if (turn.w == 0.0) vShade = 0.5 + 0.5 * abs(dot(aNormal, turn.xyz));
    }
#endif
#ifdef DEPTH_PASS
    vec3 rest = wp;
#endif
    styleBend(wp,vNormal,vShade);
    vWorld = wp;
#ifdef DEPTH_PASS
    // as depth.vert, plus the way the hook moved it
    gl_Position = uLightVP * uModel * vec4(aPos, 1.0) + uLightVP * vec4(wp - rest, 0.0);
    gl_Position.z = max(gl_Position.z, -1.0);
#else
    vec3 r = wp - uCam;
    float cx = dot(r, uR), cy = dot(r, uU), cz = dot(r, uF);
    vCamZ = cz;
    gl_Position = vec4(cx * uSx, cy * uSy, uA * cz + uB, uW.x * cz + uW.y);
#endif
}