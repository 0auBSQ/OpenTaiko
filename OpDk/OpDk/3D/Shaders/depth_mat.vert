#version 300 es
precision highp float; precision highp int;
//#vertex
//#skin
#ifdef DISPLACE
//#matblock
//#displace
#endif
uniform mat4 uLightVP, uModel;
uniform mat3 uNormalMat;
#ifdef INSTANCED
#ifdef SCATTER
//#plant
#else
//#instance
#endif
#endif
uniform vec4 uUvA, uUvB;    // rows of the colour map; w of the first: uv set
uniform float uTime;
#ifdef SCATTER
//#sway
#endif
#ifdef IMPOSTOR
//#card
uniform vec4 uCardEye;
#endif
#ifdef SLOT_POSITION
//#curve
uniform vec3 uCam, uR, uU, uF;
#endif
out vec2 vUV;
struct Vertex { vec3 world; vec3 normal; vec2 uv; float shade; vec3 local; };
// slot params
// slot globals
void slotPosition(inout Vertex v){
// slot position
}
void main(){
    unpackVertex();
#ifdef SKINNED
    skinVertex();
#endif
#ifdef DISPLACE
    displaceVertex();
#endif
    Vertex v; v.uv = aUV; v.shade = aShade; v.local = aPos;
#ifdef INSTANCED
    v.world = (instModel() * vec4(aPos, 1.0)).xyz; v.normal = instNormal() * aNormal;
#else
    v.world = (uModel * vec4(aPos, 1.0)).xyz; v.normal = uNormalMat * aNormal;
#endif
#ifdef IMPOSTOR
    v.world = cardPlace(instModel(), uCardEye);
#elif defined(SCATTER)
    sway(v.world, v.normal);
#endif
    slotPosition(v);
    vec3 p = vec3(uUvA.w > 0.5 ? aUV2 : v.uv, 1.0); vUV = vec2(dot(uUvA.xyz, p), dot(uUvB.xyz, p));
    gl_Position = uLightVP * vec4(v.world, 1.0);
    // casters nearer than the near plane: clamped onto it
    gl_Position.z = max(gl_Position.z, -1.0);
}
