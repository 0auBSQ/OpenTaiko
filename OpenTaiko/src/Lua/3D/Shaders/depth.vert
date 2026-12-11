#version 300 es
layout(location=0) in vec3 aPos;
uniform mat4 uLightVP, uModel;
// casters nearer than the near plane: clamped onto it
void main(){ gl_Position = uLightVP * uModel * vec4(aPos, 1.0); gl_Position.z = max(gl_Position.z, -1.0); }