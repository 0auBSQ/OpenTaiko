#version 300 es
// height fog over the sky
precision highp float;
uniform vec2 uRes;
uniform vec3 uSkyR, uSkyU;    // half the picture at distance 1
#undef AIR_VOLUME
//#airfog
out vec4 frag;
void main(){
    vec2 p = gl_FragCoord.xy / uRes * 2.0 - 1.0;
    vec3 d = uAir[4].w > 0.5 ? uAir[4].xyz : normalize(uAir[4].xyz + uSkyR * p.x + uSkyU * p.y);
    vec4 a = airFog(uAir[5].xyz + d * 1e5);
    frag = vec4(a.rgb, a.w * uAir[5].w);
}
