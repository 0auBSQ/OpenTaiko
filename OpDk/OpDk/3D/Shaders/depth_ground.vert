#version 300 es
layout(location=0) in vec2 iPos;
//#ground_block
//#ground_vertex
uniform mat4 uLightVP, uModel;
// casters nearer than the near plane: clamped onto it
void main(){
    ivec2 p, q; float m;
    groundCorner(iPos, p, q, m);
    gl_Position = uLightVP * uModel * vec4(groundPlace(p, q, m), 1.0); gl_Position.z = max(gl_Position.z, -1.0);
}
