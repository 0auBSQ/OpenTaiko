#version 300 es
layout(location=0) in vec4 iPos;
#ifdef INSTANCED
layout(location=8) in vec4 iInst0;
layout(location=9) in vec4 iInst1;
layout(location=10) in vec4 iInst2;
#endif
uniform mat4 uLightVP, uModel;
uniform vec4 uUnpack;   // see vertex.glsl
// casters nearer than the near plane: clamped onto it
void main(){
    vec3 p = uUnpack.w == 0.0 ? iPos.xyz : uUnpack.xyz + floor(iPos.xyz * 65535.0 + 0.5) * uUnpack.w;
#ifdef INSTANCED
    mat4 m = transpose(mat4(iInst0, iInst1, iInst2, vec4(0.0, 0.0, 0.0, 1.0)));
#else
    mat4 m = uModel;
#endif
    gl_Position = uLightVP * m * vec4(p, 1.0); gl_Position.z = max(gl_Position.z, -1.0);
}