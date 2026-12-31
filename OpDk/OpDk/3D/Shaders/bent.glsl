// share of the reflection cone (2) in the open cone (1), d: cosine between them
float coneShare(float c1, float c2, float d){
    float a = acos(clamp(c1, -1.0, 1.0)), b = acos(clamp(c2, -1.0, 1.0)), r = acos(clamp(d, -1.0, 1.0)), low = abs(a - b);
    return 1.0 - smoothstep(low, max(a + b, low + 1e-3), r);
}
// loss of a reflection R by an open direction other than the normal
float bentShare(vec3 open, vec3 N, vec3 R, float rough, float ao){
    float c1 = sqrt(clamp(1.0 - ao, 0.0, 1.0)), c2 = exp2(-3.32193 * rough * rough);
    return clamp(coneShare(c1, c2, dot(open, R)) / max(coneShare(c1, c2, dot(N, R)), 0.05), 0.0, 1.0);
}
