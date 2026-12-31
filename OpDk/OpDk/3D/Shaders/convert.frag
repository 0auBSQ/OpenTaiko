#version 300 es
precision highp float;
uniform highp sampler2D uTex;
uniform int uWay;   // 0 display to linear, 1 linear to display
out vec4 frag;
//#color
void main(){
    vec4 c = texelFetch(uTex, ivec2(gl_FragCoord.xy), 0);
    c.rgb = max(c.rgb, vec3(0.0));
    frag = vec4(uWay == 0 ? min(toLinear(c.rgb), vec3(uHdrMax)) : toDisplay(c.rgb), c.a);
}
