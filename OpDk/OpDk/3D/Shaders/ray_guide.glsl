uniform ivec4 uGrid;   // size of the small picture, its step in pixels, one of so many texels a frame
uniform vec4 uLens;    // slope per clip unit, shift of the picture
uniform vec4 uFull;    // full size, 1 = orthographic
uniform vec3 uFrom, uAx, uAy, uAz;
ivec2 pixelAt(ivec2 p){ return min(p * uGrid.z, ivec2(uFull.xy) - 1); }
// world place of a full size pixel at camera depth z
vec3 placeAt(ivec2 px, float z){
    vec2 at = ((vec2(px) + 0.5) / uFull.xy * 2.0 - 1.0 - uLens.zw) * uLens.xy;
    if (uFull.z < 0.5) at *= z;
    return uFrom + uAx * at.x + uAy * at.y + uAz * z;
}
// depth of the surface: the prepass draws it farther by its slope in a pixel
float surfaceDepth(ivec2 px, float z, vec3 N){
    vec2 at = ((vec2(px) + 0.5) / uFull.xy * 2.0 - 1.0 - uLens.zw) * uLens.xy, one = 2.0 * uLens.xy / uFull.xy;
    vec3 D = uFull.z > 0.5 ? uAz : uAx * at.x + uAy * at.y + uAz;
    float face = max(abs(dot(N, D)), 0.03 * length(D)), side = max(abs(dot(N, uAx) * one.x), abs(dot(N, uAy) * one.y)) / face;
    return z - (uFull.z > 0.5 ? side : z * min(side, 0.2));
}
// a normal in 23 bits
float packGuide(vec3 n){
    n /= abs(n.x) + abs(n.y) + abs(n.z);
    vec2 e = n.z >= 0.0 ? n.xy : (1.0 - abs(n.yx)) * vec2(n.x >= 0.0 ? 1.0 : -1.0, n.y >= 0.0 ? 1.0 : -1.0);
    vec2 q = floor(clamp(e * 0.5 + 0.5, 0.0, 1.0) * vec2(2047.0, 4095.0) + 0.5);
    return q.x * 4096.0 + q.y;
}
vec3 guideNormal(float v){
    float x = floor(v / 4096.0);
    vec2 e = vec2(x / 2047.0, (v - x * 4096.0) / 4095.0) * 2.0 - 1.0;
    vec3 n = vec3(e, 1.0 - abs(e.x) - abs(e.y));
    if (n.z < 0.0) n.xy = (1.0 - abs(e.yx)) * vec2(e.x >= 0.0 ? 1.0 : -1.0, e.y >= 0.0 ? 1.0 : -1.0);
    return normalize(n);
}
float guideRough(float v){ return (v - floor(v / 256.0) * 256.0) / 255.0; }
// texel p has a ray in frame n
bool tracedIn(ivec2 p, int n){
    if (uGrid.w == 2) return ((p.x + p.y + n) & 1) == 0;
    if (uGrid.w == 4) { int k = n & 3; return (p.x & 1) == (k & 1) && (p.y & 1) == (((k + 1) >> 1) & 1); }
    return true;
}
