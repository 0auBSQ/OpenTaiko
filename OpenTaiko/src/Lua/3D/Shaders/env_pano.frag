#version 300 es
precision highp float; precision highp int; precision highp sampler2DArray;
//#color
uniform sampler2DArray uFaces;          // +x -x +y -y +z -z, drawn with the bases of section 9
uniform mat3 uBasis[6];                 // right, up, forward
uniform vec2 uSize;
out vec4 frag;
void main(){
    vec2 a = gl_FragCoord.xy / uSize * vec2(6.28318531, 3.14159265) - vec2(3.14159265, 0.0);
    vec3 d = vec3(cos(a.x) * sin(a.y), cos(a.y), sin(a.x) * sin(a.y)), m = abs(d);
    int f = m.x > m.y && m.x > m.z ? (d.x > 0.0 ? 0 : 1) : m.y > m.z ? (d.y > 0.0 ? 2 : 3) : (d.z > 0.0 ? 4 : 5);
    vec3 q = d * uBasis[f];
    vec3 c = textureLod(uFaces, vec3(vec2(q.x, -q.y) / q.z * 0.5 + 0.5, float(f)), 0.0).rgb;
#ifdef ENV8
    frag = vec4(c, 1.0);
#else
    frag = vec4(min(toLinear(c), vec3(64512.0)), 1.0);
#endif
}
