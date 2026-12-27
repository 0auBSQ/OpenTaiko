#version 300 es
layout(location=0) in vec4 iPos;
layout(location=1) in vec2 iUV;
layout(location=2) in vec2 iUV2;
uniform mat4 uLightVP, uModel;
uniform vec4 uUnpack, uUvUnpack;   // see vertex.glsl
out vec2 vUV;
// casters nearer than the near plane: clamped onto it
void main(){
    vec3 p = iPos.xyz; vUV = iUV;
    if (uUnpack.w != 0.0){
        p = uUnpack.xyz + floor(iPos.xyz * 65535.0 + 0.5) * uUnpack.w;
        vec2 a = floor(iUV * 65535.0 + 0.5), b = floor(iUV2 * 65535.0 + 0.5);
        vUV = uUvUnpack.w == 2.0 ? uUvUnpack.xy + a * (uUvUnpack.z * 65536.0) + b * uUvUnpack.z : uUvUnpack.xy + a * uUvUnpack.z;
    }
    gl_Position = uLightVP * uModel * vec4(p, 1.0); gl_Position.z = max(gl_Position.z, -1.0);
}