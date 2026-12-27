// thin film colour (Belcour and Barla 2017)
const float PI = 3.14159265;
vec3 filmSense(float opd, vec3 shift){
    float ph = 2.0 * PI * opd * 1.0e-9;
    vec3 v = vec3(5.4856e-13, 4.4201e-13, 5.2481e-13), p = vec3(1.6810e6, 1.7953e6, 2.2084e6), r = vec3(4.3278e9, 9.3046e9, 6.6121e9);
    vec3 c = v * sqrt(2.0 * PI * r) * cos(p * ph + shift) * exp(-ph * ph * r);
    c.x += 9.7470e-14 * sqrt(2.0 * PI * 4.5282e9) * cos(2.2399e6 * ph + shift.x) * exp(-4.5282e9 * ph * ph);
    c /= 1.0685e-7;
    return mat3(3.2404542, -0.9692660, 0.0556434, -1.5371385, 1.8760108, -0.2040259, -0.4985314, 0.0415560, 1.0572252) * c;
}
vec3 filmF0(float film, float cosV, float thick, vec3 f0){
    float n = mix(1.0, film, smoothstep(0.0, 30.0, thick));
    float s2 = (1.0 - cosV * cosV) / (n * n), c2 = 1.0 - s2;
    if (c2 < 0.0) return vec3(1.0);
    c2 = sqrt(c2);
    float r0 = (n - 1.0) / (n + 1.0); r0 *= r0;
    float r12 = r0 + (1.0 - r0) * pow5(1.0 - cosV), t = 1.0 - r12;
    vec3 sf = sqrt(clamp(f0, 0.0, 0.9999)), base = (1.0 + sf) / (1.0 - sf);
    vec3 r1 = (base - n) / (base + n); r1 *= r1;
    vec3 r23 = r1 + (1.0 - r1) * pow5(1.0 - c2);
    vec3 ph = vec3(base.x < n ? PI : 0.0, base.y < n ? PI : 0.0, base.z < n ? PI : 0.0) + (n < 1.0 ? 0.0 : PI);
    float opd = 2.0 * n * thick * c2;
    vec3 r123 = clamp(r12 * r23, 1e-5, 0.9999), q = sqrt(r123), rs = t * t * r23 / (1.0 - r123);
    vec3 sum = r12 + rs, cm = rs - t;
    cm *= q; sum += cm * 2.0 * filmSense(opd, ph);
    cm *= q; sum += cm * 2.0 * filmSense(2.0 * opd, 2.0 * ph);
    return clamp(sum, 0.0, 1.0);
}
