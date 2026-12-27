// per plant: place and size, turn, square root of the colour and rank
layout(location=8) in vec4 iPlant0;
layout(location=9) in vec4 iPlant1;
layout(location=10) in vec4 iPlant2;
layout(std140) uniform Scatter {
    vec4 uScRange;      // start, end, widths of the fades in front of them
    vec4 uScEnd;        // end of all levels, its fade, share of the plants that end earlier, points
    vec4 uScWind;       // direction x z, strength, speed
    vec4 uScSway;       // gusts, flutter, height of a plant, 1: bends by its colour
    vec4 uScPoint[16];  // place, radius
    vec4 uScWas[16];    // the same in the last frame
};
#ifdef PREPASS
flat out float vObjId;
#endif
const vec4 iInst6 = vec4(0.0);
float plantFade, plantSize;
#define iInst7 vec4(0.0, 0.0, plantFade, 0.0)
// a plant shows in one level, near a border in two
void plantRange(){
    plantFade = 0.0; plantSize = iPlant0.w;
#ifdef FADE
    float d = distance(iPlant0.xyz, uCam), fade = uScEnd.y, own = uScEnd.x * (1.0 - uScEnd.z * iPlant2.w);
    // the end of the plant stays clear of the borders
    if (uScRange.w > 0.0 && own > uScRange.y - uScRange.w && own - fade < uScRange.y) own = uScRange.y - uScRange.w;
    if (uScRange.z > 0.0 && own > uScRange.x - uScRange.z && own - fade < uScRange.x) own = uScRange.x - uScRange.z;
    if (d >= own || d >= uScRange.y || d < uScRange.x - uScRange.z) plantSize = 0.0;
    else if (d > own - fade) plantFade = max((own - d) / fade, 0.001);
    else if (d > uScRange.y - uScRange.w) plantFade = max((uScRange.y - d) / uScRange.w, 0.001);
    else if (d < uScRange.x) plantFade = -(uScRange.x - d) / uScRange.z;
#endif
}
mat3 plantTurn(){
    vec4 q = normalize(iPlant1); vec3 d = q.xyz * 2.0, s = q.xyz * d; float xy = q.x * d.y, xz = q.x * d.z, yz = q.y * d.z; vec3 w = q.w * d;
    return mat3(1.0 - s.y - s.z, xy + w.z, xz - w.y, xy - w.z, 1.0 - s.x - s.z, yz + w.x, xz + w.y, yz - w.x, 1.0 - s.x - s.y);
}
mat4 instModel(){
    plantRange();
    mat3 r = plantTurn() * plantSize;
    return mat4(vec4(r[0], 0.0), vec4(r[1], 0.0), vec4(r[2], 0.0), vec4(iPlant0.xyz, 1.0)) * uModel;
}
mat3 instNormal(){ return plantTurn() * uNormalMat; }
vec3 instColor(){ return iPlant2.rgb * iPlant2.rgb; }
bool instFlat(){ return false; }
void instShade(){
#ifdef PREPASS
    vObjId = 0.0;
#endif
    if (uShadeL.w > 1.5) aShade = 0.5 + 0.5 * abs(dot(normalize(instNormal() * aNormal), vec3(0.35, 0.82, 0.45)));
}
