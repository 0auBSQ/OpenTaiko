// quad of an impostor, turned to the eye
//#octa
flat out vec4 vCard0; flat out vec4 vCard1; flat out vec4 vCard2;   // columns of the matrix, times the radius; w: place among the views, 1 with a place of the eye
flat out vec3 vCardEye; out vec3 vCardPos;                          // in the space of the ball
// eye: a place, or with w 0 the way to it
vec3 cardPlace(mat4 m, vec4 eye){
    mat3 a = mat3(m) * uCardBall.w; vec3 centre = (m * vec4(uCardBall.xyz, 1.0)).xyz;
    vCard0 = vCard1 = vCard2 = vec4(0.0); vCardEye = vec3(0.0, 0.0, 1.0); vCardPos = vec3(0.0);
    if (abs(determinant(a)) < 1e-20) return centre;
    vec3 e = inverse(a) * (eye.w > 0.5 ? eye.xyz - centre : eye.xyz), d = normalize(e), r, u;
    cardAxes(d, r, u);
    vec2 g = cardGrid(d);
    float far = dot(e, e), k = eye.w < 0.5 ? 1.0 : far > 1.3 ? inversesqrt(1.0 - 1.0 / far) : 2.1;
    vCard0 = vec4(a[0], g.x); vCard1 = vec4(a[1], g.y); vCard2 = vec4(a[2], eye.w);
    vCardEye = eye.w > 0.5 ? e : d;
    vCardPos = (r * aPos.x + u * aPos.y) * k;
    return centre + a * vCardPos;
}
