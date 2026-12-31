#ifdef LINEAR_LIGHT
vec3 shoulder(vec3 col){
    if (uOut != 0) return col;   // left to the tone curve
    return min(col, vec3(0.604)) + 0.396 * (1.0 - exp(-max(col - 0.604, 0.0) / 0.396));
}
#else
vec3 shoulder(vec3 col){ return min(col, vec3(0.8)) + 0.2 * (1.0 - exp(-max(col - 0.8, 0.0) * 5.0)); }
#endif
