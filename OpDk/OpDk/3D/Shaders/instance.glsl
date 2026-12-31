// per copy: 0-2 rows of the model matrix, 3-5 columns of the normal matrix with the colour in w,
// 6 glow and turn, 7 number, joints, fade. Turn + 64: the colour replaces the texture, + 128: 3-5 hold baked light
layout(location=8) in vec4 iInst0;
layout(location=9) in vec4 iInst1;
layout(location=10) in vec4 iInst2;
layout(location=11) in vec4 iInst3;
layout(location=12) in vec4 iInst4;
layout(location=13) in vec4 iInst5;
layout(location=14) in vec4 iInst6;
layout(location=15) in vec4 iInst7;
#ifdef PREPASS
flat out float vObjId;
#endif
#ifdef MOTION
layout(location=5) in vec4 iWas0;     // rows of the last frame
layout(location=6) in vec4 iWas1;
layout(location=7) in vec4 iWas2;
#endif
mat4 instModel(){
#ifdef MOTION
    if (gWas) return transpose(mat4(iWas0, iWas1, iWas2, vec4(0.0, 0.0, 0.0, 1.0)));
#endif
    return transpose(mat4(iInst0, iInst1, iInst2, vec4(0.0, 0.0, 0.0, 1.0)));
}
mat3 instNormal(){
    if (iInst6.w < 128.0) return mat3(iInst3.xyz, iInst4.xyz, iInst5.xyz);
    vec3 a = iInst0.xyz, b = iInst1.xyz, c = iInst2.xyz, x = cross(b, c);
    return transpose(mat3(x, cross(c, a), cross(a, b))) * (dot(a, x) < 0.0 ? -1.0 : 1.0);
}
vec3 instColor(){ return vec3(iInst3.w, iInst4.w, iInst5.w); }
bool instFlat(){ return mod(iInst6.w, 128.0) >= 64.0; }
// shade light turned with the copy (ModelPlacement.Light)
void instShade(){
#ifdef PREPASS
    vObjId = iInst7.x;
#endif
    if (uShadeL.w < 1.5) return;
    float turn = mod(iInst6.w, 64.0), c = cos(turn), s = sin(turn);
    aShade = 0.5 + 0.5 * abs(dot(aNormal, vec3(c * 0.35 - s * 0.45, 0.82, s * 0.35 + c * 0.45)));
}
