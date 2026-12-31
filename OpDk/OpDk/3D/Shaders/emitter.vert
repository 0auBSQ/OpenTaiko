#version 300 es
// particles of emitters, one instance each. TRAIL: ribbon vertices
#ifdef TRAIL
layout(location=0) in vec3 aPos;
layout(location=1) in vec2 aUV;
layout(location=2) in vec4 aColor;
#else
layout(location=0) in vec4 aPos;       // centre, half the size
layout(location=1) in vec4 aDir;       // way it is drawn along, turn
layout(location=2) in vec4 aColor;
layout(location=3) in vec3 aFrame;     // frame, next, share of the next
uniform vec2 uGrid;                    // columns, rows
uniform sampler2D uTex;
uniform int uTextured;
#endif
uniform vec3 uCam, uR, uU, uF;
uniform float uSx, uSy, uA, uB;
uniform vec2 uW;             // clip w: 1 0 perspective, 0 1 orthographic
uniform int uLit;
uniform vec3 uSunCol, uAmb;
uniform int uNumLights; uniform vec4 uLightPosR[64]; uniform vec3 uLightCol[64];
out vec4 vUV; out float vMix; out vec4 vColor; out vec3 vLight; out float vCamZ; out vec3 vWorld;
// light from all sides
vec3 lightAt(vec3 wp){
    vec3 l = uAmb + uSunCol * 0.5;
    for (int i = 0; i < uNumLights; i++){
        vec3 dp = uLightPosR[i].xyz - wp; float range = uLightPosR[i].w, d2 = dot(dp, dp);
        if (range > 0.0 && d2 >= range * range) continue;
#ifdef LINEAR_LIGHT
        l += uLightCol[i] * (lightFall(d2, range) * 0.5);
#else
        float f = range > 0.0 ? 1.0 - sqrt(d2) / range : 1.0;
        l += uLightCol[i] * (range > 0.0 ? f * f * 0.7 : 0.6 / (d2 + 1.0));
#endif
    }
    return l;
}
void main(){
    vColor = aColor;
    vMix = 0.0;
#ifdef TRAIL
    vec3 wp = aPos;
    vUV = aUV.xyxy;
    vLight = uLit == 1 ? lightAt(wp) : vec3(1.0);
#else
    vec2 q = vec2(gl_VertexID & 1, gl_VertexID >> 1);
    vec2 c = q * 2.0 - 1.0;
    float ca = cos(aDir.w), sa = sin(aDir.w);
    vec3 side = uR * ca + uU * sa, up = uU * ca - uR * sa, wp = aPos.xyz;
    float len = length(aDir.xyz);
    bool along = false;
    if (len > 1e-6){
        vec3 d = aDir.xyz / len, v = uW.y > 0.5 ? uF : normalize(aPos.xyz - uCam), s = cross(v, d);
        float w = length(s);
        if (w > 1e-3){
            // the head stays at its place
            along = true;
            wp += s * (c.x * aPos.w / w) + d * (c.y * aPos.w + (q.y - 1.0) * len);
        }
    }
    if (!along) wp += (side * c.x + up * c.y) * aPos.w;
    vec2 uv = vec2(q.x, 1.0 - q.y);
    if (uGrid.x * uGrid.y > 1.0 && uTextured == 1){
        vec2 edge = 0.5 * uGrid / vec2(textureSize(uTex, 0));
        uv = mix(edge, 1.0 - edge, uv);
    }
    vec2 f = aFrame.xy, row = floor((f + 0.5) / uGrid.x);
    vec2 column = f - row * uGrid.x;
    vUV = vec4(vec2(column.x, row.x) + uv, vec2(column.y, row.y) + uv) / uGrid.xyxy;
    vMix = aFrame.z;
    vLight = uLit == 1 ? lightAt(aPos.xyz) : vec3(1.0);
#endif
    vWorld = wp;
    vec3 r = wp - uCam;
    float cz = dot(r, uF);
    vCamZ = cz;
    gl_Position = vec4(dot(r, uR) * uSx, dot(r, uU) * uSy, uA * cz + uB, uW.x * cz + uW.y);
}
