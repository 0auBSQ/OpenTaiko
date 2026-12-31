#version 300 es
layout(location=0) in vec3 aCorner0;
layout(location=1) in vec3 aCorner1;
layout(location=2) in vec3 aCorner2;
layout(location=3) in vec3 aCorner3;
layout(location=4) in vec3 aNormal;
uniform mat4 uModel;
#ifdef CELL_DEPTH
uniform mat4 uLightVP;
#else
uniform mat3 uNormalMat;
uniform vec3 uCam, uR, uU, uF;
uniform float uSx, uSy, uA, uB;
uniform vec2 uW;             // clip w: 1 0 perspective, 0 1 orthographic
out float vCamZ; out vec3 vWorld; out vec3 vNormal;
#endif
void main(){
    // 012, 023
    int i = gl_VertexID;
    vec3 p = i == 0 || i == 3 ? aCorner0 : i == 1 ? aCorner1 : i == 5 ? aCorner3 : aCorner2;
#ifdef CELL_DEPTH
    gl_Position = uLightVP * uModel * vec4(p, 1.0);
    gl_Position.z = max(gl_Position.z, -1.0);
#else
    vWorld = (uModel * vec4(p, 1.0)).xyz;
    vNormal = uNormalMat * aNormal;
    vec3 r = vWorld - uCam;
    float cx = dot(r, uR), cy = dot(r, uU), cz = dot(r, uF);
    vCamZ = cz;
    gl_Position = vec4(cx * uSx, cy * uSy, uA * cz + uB, uW.x * cz + uW.y);
#endif
}
