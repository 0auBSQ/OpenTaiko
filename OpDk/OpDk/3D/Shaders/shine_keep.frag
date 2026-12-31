#version 300 es
precision highp float;
// the picture for the reflections of the next frame, linear
//#curve
uniform highp sampler2D uTex;
uniform vec2 uRes;
uniform float uDisplay;      // 1 = display values
out vec4 frag;
void main(){
    vec3 c = max(textureLod(uTex, gl_FragCoord.xy / uRes, 0.0).rgb, vec3(0.0));
    frag = vec4(min(uDisplay > 0.5 ? toLinear(c) : c, vec3(64.0)), 1.0);
}
