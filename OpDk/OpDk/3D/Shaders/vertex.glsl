// vertex layouts: floats, or 24 bytes packed
layout(location=0) in vec4 iPos;
layout(location=1) in vec2 iUV;
layout(location=2) in vec2 iUV2;      // float layout: x = shade
layout(location=3) in vec3 iNormal;
layout(location=4) in vec4 iColor;
uniform vec4 uUnpack;      // xyz offset, w step. w 0: float layout
uniform vec4 uUvUnpack;    // xy offset, z step, w 0 uv, 1 solid colour, 2 wide uv
uniform vec4 uUv2Unpack;   // xy offset, z step
uniform vec4 uShadeL;      // xyz light in model space, w 0: shade 1
#ifdef MOTION
#ifndef INSTANCED
layout(location=7) in vec3 iWas;      // place in the last frame
#endif
uniform int uWasOn;
bool gWas;                            // the vertex stage runs for the last frame
#endif
vec3 aPos, aNormal; vec2 aUV, aUV2; float aShade; vec4 aColor;
#ifdef TANGENTS
vec4 aTangent;
#endif
void unpackVertex(){
    if (uUnpack.w == 0.0){
        aPos = iPos.xyz; aUV = iUV; aUV2 = vec2(0.0); aShade = iUV2.x; aNormal = iNormal; aColor = vec4(1.0);
#if defined(MOTION) && !defined(INSTANCED)
        if (gWas && uWasOn == 1) aPos = iWas;
#endif
#ifdef LMAP
        aUV2 = iColor.xy;   // own buffer
#endif
#ifdef TANGENTS
        aTangent = vec4(0.0);
#endif
        return;
    }
    vec4 q = floor(iPos * 65535.0 + 0.5);
    aPos = uUnpack.xyz + q.xyz * uUnpack.w;
    vec2 a = floor(iUV * 65535.0 + 0.5), b = floor(iUV2 * 65535.0 + 0.5);
    aColor = iColor;
    aUV = uUvUnpack.xy + a * uUvUnpack.z;
    aUV2 = uUv2Unpack.xy + b * uUv2Unpack.z;
    if (uUvUnpack.w == 1.0){ vec3 c = floor(iColor.rgb * 255.0 + 0.5); aUV = vec2(c.r + c.g * 256.0, c.b); }
    else if (uUvUnpack.w == 2.0){ aUV = uUvUnpack.xy + a * (uUvUnpack.z * 65536.0) + b * uUvUnpack.z; aUV2 = vec2(0.0); }
    vec2 e = floor(iNormal.xy * 32767.0 + 0.5);
    float z = 32767.0 - abs(e.x) - abs(e.y);
    vec3 n = vec3(e, z);
    if (z < 0.0) n.xy = (32767.0 - abs(e.yx)) * vec2(e.x >= 0.0 ? 1.0 : -1.0, e.y >= 0.0 ? 1.0 : -1.0);
    n = normalize(n);
    aNormal = n;
    aShade = uShadeL.w == 0.0 ? 1.0 : 0.5 + 0.5 * abs(dot(n, uShadeL.xyz));
#ifdef TANGENTS
    float s = z < 0.0 ? -1.0 : 1.0, k = -1.0 / (s + n.z), m = n.x * n.y * k;
    vec3 t0 = vec3(1.0 + s * n.x * n.x * k, s * m, -s * n.x), t1 = vec3(m, s + n.y * n.y * k, -n.y);
    float w = mod(q.w, 32768.0) * (6.28318530718 / 32768.0);
    aTangent = vec4(t0 * cos(w) + t1 * sin(w), q.w >= 32768.0 ? -1.0 : 1.0);
    if (uUnpack.w < 0.0) aTangent = -aTangent;   // mirrored
#endif
}
