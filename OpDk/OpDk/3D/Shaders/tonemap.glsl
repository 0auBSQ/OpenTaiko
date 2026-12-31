// linear in, linear out
#if TONE == 1
// Khronos PBR Neutral
vec3 toneCurve(vec3 c){
    float x = min(c.r, min(c.g, c.b));
    c -= x < 0.08 ? x - 6.25 * x * x : 0.04;
    float p = max(c.r, max(c.g, c.b));
    if (p < 0.76) return c;
    float n = 1.0 - 0.0576 / (p - 0.52);
    c *= n / p;
    return mix(c, vec3(n), 1.0 - 1.0 / (0.15 * (p - n) + 1.0));
}
#elif TONE == 2
// ACES, Hill fit
vec3 toneCurve(vec3 c){
    const mat3 A = mat3(0.59719, 0.07600, 0.02840, 0.35458, 0.90834, 0.13383, 0.04823, 0.01566, 0.83777);
    const mat3 B = mat3(1.60475, -0.10208, -0.00327, -0.53108, 1.10813, -0.07276, -0.07367, -0.00605, 1.07602);
    c = A * (c / 0.6);
    c = (c * (c + 0.0245786) - 0.000090537) / (c * (0.983729 * c + 0.4329510) + 0.238081);
    return clamp(B * c, 0.0, 1.0);
}
#elif TONE == 3
// AgX, polynomial fit
vec3 toneCurve(vec3 c){
    const mat3 A = mat3(0.842479062253094, 0.0423282422610123, 0.0423756549057051, 0.0784335999999992, 0.878468636469772, 0.0784336, 0.0792237451477643, 0.0791661274605434, 0.879142973793104);
    const mat3 B = mat3(1.19687900512017, -0.0528968517574562, -0.0529716355144438, -0.0980208811401368, 1.15190312990417, -0.0980434501171241, -0.0990297440797205, -0.0989611768448433, 1.15107367264116);
    c = clamp((log2(max(A * c, vec3(1e-10))) + 12.47393) / 16.5, 0.0, 1.0);
    vec3 a = c * c, b = a * a;
    c = 15.5 * b * a - 40.14 * b * c + 31.96 * b - 6.868 * a * c + 0.4298 * a + 0.1191 * c - 0.00232;
    return pow(max(B * c, vec3(0.0)), vec3(2.2));
}
#elif TONE == 4
// tone user
#else
vec3 toneCurve(vec3 c){ return c; }
#endif
