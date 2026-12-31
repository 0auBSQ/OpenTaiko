// light through a part: leaves, ears, wax
vec3 gThru;             // share that comes out on the other side
bool gThin;
void thickOf(float t){
    gThin = t > 0.0 || mMore.x > 0.0;
#ifdef FOLIAGE
    gThru = vec3(gThin ? exp(-t) : 0.5);
#elif defined(SKIN)
    gThru = gThin ? exp(-t * vec3(1.0, 3.0, 4.5)) : vec3(0.0);
#else
    gThru = vec3(gThin ? exp(-t) : 0.0);
#endif
}
// z: cosine to the light
vec3 thickLight(float z){
#ifdef FOLIAGE
    return max(z, 0.0) + gThru * max(-z, 0.0);
#elif defined(SKIN)
    const vec3 W = vec3(0.35, 0.14, 0.09);
    return max((z + W) / ((1.0 + W) * (1.0 + W)), 0.0) + gThru * max(-z, 0.0);
#else
    vec3 w = 0.5 * gThru;
    return max((z + w) / ((1.0 + w) * (1.0 + w)), 0.0) + w * max(-z, 0.0);
#endif
}
// the side towards the light, for its shadow
vec3 thickSide(vec3 N, vec3 L){ return gThin && dot(N, L) < 0.0 ? -N : N; }
