#version 300 es
precision highp float;
// nothing drawn yet: the step of a point far away
uniform vec4 uProj;          // x and y scale of the clip space, depth terms
uniform vec4 uView;          // size, 1 = orthographic, far plane
uniform vec4 uWasView[5];    // camera and time, right and x scale, up and y scale, ahead; shift
uniform vec3 uR, uU, uF;
layout(location=0) out vec4 oNormal;
layout(location=1) out vec4 oMotion;
layout(location=2) out vec4 oId;
void main(){
    oNormal = vec4(0.0); oId = vec4(0.0);
    vec2 now = gl_FragCoord.xy / uView.xy * 2.0 - 1.0 - uWasView[4].xy, m = vec2(0.0);
    vec3 d = uR * (now.x / uProj.x) + uU * (now.y / uProj.y) + uF;
    float w = dot(d, uWasView[3].xyz);
    if (uView.z < 0.5 && w > 1e-4) m = (now - vec2(dot(d, uWasView[1].xyz) * uWasView[1].w, dot(d, uWasView[2].xyz) * uWasView[2].w) / w) * 0.5;
    oMotion = vec4(m, 0.0, 1.0);
}
