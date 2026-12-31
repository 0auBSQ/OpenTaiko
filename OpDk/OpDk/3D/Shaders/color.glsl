//#curve
uniform int uOut;          // target holds: 0 display, 1 linear; 2 = exposure, curve and encode here; 3 display above white
uniform float uHdrMax;
#ifdef TONE
//#tonemap
uniform float uExposure;
#endif
// LINEAR_LIGHT: c is linear, else display
vec3 outColor(vec3 c){
#ifndef LINEAR_LIGHT
    if (uOut == 0) return clamp(c, vec3(0.0), vec3(uHdrMax));
    c = toLinear(c);
#endif
    c = clamp(c, vec3(0.0), vec3(uHdrMax));
    if (uOut == 1) return c;
#ifdef TONE
    if (uOut == 2) c = toneCurve(c * uExposure);
#endif
    return toDisplay(c);
}
