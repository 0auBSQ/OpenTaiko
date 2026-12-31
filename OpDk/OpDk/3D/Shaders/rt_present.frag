#version 300 es
precision highp float;
uniform highp sampler2D uSumR, uSumG, uSumB, uSumN;
uniform int uStep;
uniform float uExposure;
//#curve
#ifdef TONE
//#tonemap
#endif
out vec4 frag;
vec4 total(ivec2 p){ return vec4(texelFetch(uSumR,p,0).r, texelFetch(uSumG,p,0).r, texelFetch(uSumB,p,0).r, texelFetch(uSumN,p,0).r); }   // radiance sum, samples in it
void main(){
    ivec2 p = ivec2(gl_FragCoord.xy);
    vec4 a = total(p);
    if (a.a < 0.5) a = total(p / uStep * uStep);   // skipped by a moving pass: show the pixel it traced
    vec3 c = a.rgb / max(a.a, 1.0) * uExposure;
#ifdef COST
    c = pow(c / (1.0 + c), vec3(1.0/2.2));   // back to the colours the kernel wrote
#elif defined(TONE)
    c = toDisplay(clamp(toneCurve(c), 0.0, 1.0));
#elif defined(LINEAR_LIGHT)
    c = toDisplay(clamp(c, 0.0, 1.0));
#else
    c = c / (1.0 + c);                       // Reinhard tonemap (matches CPU Out)
    c = pow(max(c, vec3(0.0)), vec3(1.0/2.2));
#endif
    frag = vec4(c, 1.0);
}