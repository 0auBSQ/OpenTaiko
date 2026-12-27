#version 300 es
precision highp float; precision highp int;
//#color
uniform sampler2D uSrc;                 // panorama with mips, linear
uniform vec4 uRay[64];                  // direction around +z, mip level
uniform int uCount;
uniform vec2 uSize;                     // of the target
out vec4 frag;
vec2 pano(vec3 d){
    d.x = abs(d.x) + abs(d.z) < 1e-6 ? 1.0 : d.x;    // straight up or down
    return vec2(atan(d.z, d.x) * 0.15915494 + 0.5, acos(clamp(d.y, -1.0, 1.0)) * 0.31830989);
}
void main(){
    vec2 a = gl_FragCoord.xy / uSize * vec2(6.28318531, 3.14159265) - vec2(3.14159265, 0.0);
    vec3 n = vec3(cos(a.x) * sin(a.y), cos(a.y), sin(a.x) * sin(a.y));
    vec3 u = normalize(cross(abs(n.y) > 0.99 ? vec3(1.0, 0.0, 0.0) : vec3(0.0, 1.0, 0.0), n)), v = cross(n, u);
    vec4 sum = vec4(0.0);
    for (int i = 0; i < uCount; i++) {
        vec4 r = uRay[i];
        vec3 c = textureLod(uSrc, pano(u * r.x + v * r.y + n * r.z), r.w).rgb;
#if defined(ENV8) || defined(DECODE)    // display values in the source
        c = toLinear(c);
#endif
        sum += vec4(min(c, vec3(64.0)), 1.0) * r.z;
    }
    sum.rgb /= max(sum.w, 1e-4);
#ifdef ENV8
    sum.rgb = toDisplay(sum.rgb);
#endif
    frag = vec4(sum.rgb, 1.0);
}
