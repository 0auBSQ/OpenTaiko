#version 300 es
precision highp float;
uniform highp sampler2D uTex;                 // scene, linear
uniform highp sampler2D uBloom, uMeter, uTable;
uniform vec2 uRes;
uniform vec4 uTone;                           // exposure, bloom share, blocks of the table, table share
out vec4 frag;
//#color
#ifdef TABLE
// blocks of red and green side by side, blue to the right
vec3 table(vec3 c){
    float n = uTone.z, b = c.b * (n - 1.0), z = floor(b);
    vec2 p = vec2((c.r * (n - 1.0) + 0.5) / (n * n), (c.g * (n - 1.0) + 0.5) / n);
    vec3 lo = textureLod(uTable, p + vec2(z / n, 0.0), 0.0).rgb;
    vec3 hi = textureLod(uTable, p + vec2(min(z + 1.0, n - 1.0) / n, 0.0), 0.0).rgb;
    return mix(lo, hi, b - z);
}
#endif
void main(){
    vec4 s = texelFetch(uTex, ivec2(gl_FragCoord.xy), 0);
    vec3 c = s.rgb;
#ifdef BLOOM
    c += texture(uBloom, gl_FragCoord.xy / uRes).rgb * uTone.y;
#endif
    c *= uTone.x;
#ifdef METER
    vec2 meter = texelFetch(uMeter, ivec2(0), 0).rg;   // log2 in two parts
    c *= exp2(meter.r + meter.g);
#endif
    c = clamp(toDisplay(toneCurve(c)), 0.0, 1.0);
#ifdef TABLE
    c = mix(c, table(c), uTone.w);
#endif
    // dither below one 8-bit step
    c += (fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715)))) - 0.5) * (0.8 / 255.0);
    frag = vec4(c, s.a);
}
