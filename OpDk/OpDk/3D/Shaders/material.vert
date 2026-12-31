#version 300 es
//#frame
//#curve
//#vertex
//#skin
#ifdef DISPLACE
//#matblock
//#displace
#endif
#ifdef GROUND
//#ground_block
//#ground_vertex
out vec3 vGround; out vec3 vGroundN;
#endif
#ifdef TANGENTS
out vec4 vTangent;
#endif
#ifdef UV2
out vec2 vUV2;
#endif
#ifdef VCOLOR
out vec4 vColor;
uniform int uVColor;        // 0 color, 1 occlusion, 2 data
#endif
uniform mat4 uModel;
uniform mat3 uNormalMat;
#ifdef PROP_PEERS
uniform mat4 uPeerModel[PROP_PEERS];
uniform mat3 uPeerNormal[PROP_PEERS];
#endif
#ifdef INSTANCED
#ifdef SCATTER
//#plant
#else
//#instance
#endif
uniform float uObjAlpha;
flat out vec4 uObjTint; flat out vec4 uObjGlow; flat out vec4 vInstFlat;
#ifdef FADE
flat out float vFade;
#endif
#ifdef PROBES
flat out vec4 uProbe[3];
vec2 halves(float v){ float a = floor(v / 4096.0); return (vec2(a, v - a * 4096.0) - 2048.0) / 1023.5; }
// 3: w of r, g, b. 4 and 5: share, xyz against w in pairs
void instProbe(){
    vec2 a = halves(iInst4.y), b = halves(iInst4.z), c = halves(iInst5.x), d = halves(iInst5.y), e = halves(iInst5.z);
    uProbe[0] = vec4(a, b.x, 1.0) * iInst3.x; uProbe[1] = vec4(b.y, c, 1.0) * iInst3.y; uProbe[2] = vec4(d, e.x, 1.0) * iInst3.z;
}
#endif
#endif
#ifdef LMAP
out vec2 vLm;
#ifdef INSTANCED
#define uLmAt iInst3
#else
uniform vec4 uLmAt;         // offset, scale
#endif
#endif
out vec2 vUV; out float vShade; out float vCamZ; out vec3 vWorld; out vec3 vNormal;
// motion
#ifdef SCATTER
//#sway
#endif
#ifdef IMPOSTOR
//#card
#endif
struct Vertex { vec3 world; vec3 normal; vec2 uv; float shade; vec3 local; };
// slot params
// slot globals
void slotPosition(inout Vertex v){
// slot position
}
void main(){
#ifdef GROUND
    ivec2 p, q; float k;
    groundCorner(iPos.xy, p, q, k);
    aPos = groundPlace(p, q, k); aNormal = normalize(mix(groundNormal(p, int(iNode.z + 0.5)), groundNormal(q, 2 * int(iNode.z + 0.5)), k));
    aUV = aPos.xz * grGrid.yz; aUV2 = vec2(0.0); aShade = 1.0; aColor = vec4(1.0);
    vGround = aPos; vGroundN = aNormal;
#else
    unpackVertex();
#endif
#ifdef SKINNED
    skinVertex();
#endif
#ifdef DISPLACE
    displaceVertex();
#endif
#ifdef INSTANCED
    instShade();
#endif
    Vertex v; v.uv = aUV; v.shade = aShade; v.local = aPos;
#ifdef INSTANCED
    mat4 m = instModel(); mat3 nm = instNormal();
    uObjTint = vec4(instFlat() ? vec3(1.0) : instColor(), uObjAlpha); uObjGlow = vec4(iInst6.xyz, 0.0);
    vInstFlat = instFlat() ? vec4(instColor(), 1.0) : vec4(0.0);
#ifdef FADE
    vFade = iInst7.z;
#endif
#ifdef PROBES
    instProbe(); uObjGlow.w = iInst4.x;
#endif
#else
    mat4 m = uModel; mat3 nm = uNormalMat;
#endif
#ifdef PROP_PEERS
    if (gl_InstanceID > 0) { m = uPeerModel[gl_InstanceID - 1]; nm = uPeerNormal[gl_InstanceID - 1]; }
#endif
    v.world = (m * vec4(aPos, 1.0)).xyz; v.normal = nm * aNormal;
#ifdef IMPOSTOR
    v.world = cardPlace(m, uW.x > 0.5 ? vec4(uCam, 1.0) : vec4(-uF, 0.0));
#elif defined(SCATTER)
    sway(v.world, v.normal);
#endif
    slotPosition(v);
    vUV = v.uv; vShade = v.shade; vWorld = v.world; vNormal = v.normal;
#ifdef TANGENTS
    vTangent = vec4(mat3(m) * aTangent.xyz, determinant(mat3(m)) < 0.0 ? -aTangent.w : aTangent.w);
#endif
#ifdef UV2
    vUV2 = aUV2;
#endif
#ifdef LMAP
    vLm = aUV2 * uLmAt.z + uLmAt.xy;
#endif
#ifdef VCOLOR
    vColor = uVColor == 0 ? vec4(toLinear(aColor.rgb), aColor.a) : aColor;
#endif
    vec3 r = v.world - uCam; float cz = dot(r, uF);
    vCamZ = cz;
    gl_Position = vec4(dot(r, uR) * uSx, dot(r, uU) * uSy, uA * cz + uB, uW.x * cz + uW.y);
}
