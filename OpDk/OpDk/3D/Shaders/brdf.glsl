// D and V carry the factor pi
float pow5(float x){ float y = x * x; return y * y * x; }
vec3 fresnel(vec3 f0, vec3 f90, float c){ return f0 + (f90 - f0) * pow5(1.0 - c); }
// a2: alpha squared
float dGgx(float nh, float a2){ float d = (nh * a2 - nh) * nh + 1.0; return a2 / (d * d); }
float smithK(float c, float a2){ return sqrt(c * c * (1.0 - a2) + a2); }
float vSmith(float nl, float nv, float a2){ return 0.5 / max(nl * smithK(nv, a2) + nv * smithK(nl, a2), 1e-5); }
float dGgxAniso(float th, float bh, float nh, float at, float ab){
    float a2 = at * ab; vec3 f = vec3(ab * th, at * bh, a2 * nh);
    float w = a2 / max(dot(f, f), 1e-9);
    return a2 * w * w;
}
float vSmithAniso(float tv, float bv, float tl, float bl, float nv, float nl, float at, float ab){
    return 0.5 / max(nl * length(vec3(at * tv, ab * bv, nv)) + nv * length(vec3(at * tl, ab * bl, nl)), 1e-5);
}
float dCharlie(float nh, float a){ float i = 1.0 / a; return (2.0 + i) * pow(max(1.0 - nh * nh, 0.0078125), i * 0.5) * 0.5; }
float vSheen(float nl, float nv){ return 1.0 / (4.0 * max(nl + nv - nl * nv, 1e-4)); }
