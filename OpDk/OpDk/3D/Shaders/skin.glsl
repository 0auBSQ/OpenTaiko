// joints and morph targets, after vertex.glsl
#ifdef SKINNED
layout(location=5) in uvec4 iJoints;
layout(location=6) in vec4 iWeights;
uniform highp sampler2D uJoints;     // three texels per joint, the rows of its matrix; 256 joints per row
uniform highp usampler2D uShapes;    // triangles and vertices of flat parts, morph targets
uniform ivec4 uSkin;     // first joint, the same last frame, 1 mirrored + 2 normals of a stretched node, morph targets in use
uniform ivec4 uShape;    // first vertex, first triangle texel or -1, first morph texel, vertices per target
uniform vec2 uMorph[16]; // target, weight
#ifdef MOTION
#define SKIN_BASE (gWas ? uSkin.y : uSkin.x)
#else
#define SKIN_BASE uSkin.x
#endif
vec3 skinRest;           // before the joints
uvec4 shapeTexel(int i){ return texelFetch(uShapes, ivec2(i & 2047, i >> 11), 0); }
void skinRows(int base, uvec4 joint, vec4 weight, out vec4 a, out vec4 b, out vec4 c){
    a = vec4(0.0); b = vec4(0.0); c = vec4(0.0);
    for (int k = 0; k < 4; k++){
        float w = weight[k];
        if (w == 0.0) continue;
        int i = base + int(joint[k]);
        ivec2 at = ivec2((i & 255) * 3, i >> 8);
        a += w * texelFetch(uJoints, at, 0);
        b += w * texelFetch(uJoints, at + ivec2(1, 0), 0);
        c += w * texelFetch(uJoints, at + ivec2(2, 0), 0);
    }
}
vec3 skinPlace(int base, uvec4 joint, vec4 weight, vec3 p){
    vec4 a, b, c, q = vec4(p, 1.0);
    skinRows(base, joint, weight, a, b, c);
    return vec3(dot(a, q), dot(b, q), dot(c, q));
}
void skinMorph(int vertex, inout vec3 p, inout vec3 n){
    for (int k = 0; k < uSkin.w; k++){
        uvec4 d = shapeTexel(uShape.z + int(uMorph[k].x) * uShape.w + vertex);
        vec2 a = unpackHalf2x16(d.x), b = unpackHalf2x16(d.y), c = unpackHalf2x16(d.z);
        p += uMorph[k].y * vec3(a, b.x); n += uMorph[k].y * vec3(b.y, c);
    }
}
// a corner of a flat part
vec3 skinCorner(int base, int texel){
    uvec4 q = shapeTexel(texel), s = shapeTexel(texel + 1);
    vec3 p = uintBitsToFloat(q.xyz), n = vec3(0.0);
    skinMorph(int(q.w), p, n);
    return skinPlace(base, uvec4(s.x & 65535u, s.x >> 16, s.y & 65535u, s.y >> 16),
        vec4(float(s.z & 65535u), float(s.z >> 16), float(s.w & 65535u), float(s.w >> 16)) / 65535.0, p);
}
// this vertex with the joints from base on, in model space
vec3 skinnedAt(int base){
    vec3 p;
    if (uShape.y >= 0){
        int v = gl_VertexID - uShape.x;
        p = skinCorner(base, int(shapeTexel(uShape.y + v / 3)[v % 3]));
    } else p = skinPlace(base, iJoints, iWeights, skinRest);
    return (uSkin.z & 1) != 0 ? -p : p;
}
void skinVertex(){
    int base = SKIN_BASE;
    vec3 n = aNormal;
    skinRest = aPos;
    if (uShape.y >= 0){
        int v = gl_VertexID - uShape.x;
        ivec3 t = ivec3(shapeTexel(uShape.y + v / 3).xyz);
        vec3 a = skinCorner(base, t.x), b = skinCorner(base, t.y), c = skinCorner(base, t.z);
        aPos = v % 3 == 0 ? a : v % 3 == 1 ? b : c;
        n = cross(b - a, c - a);
    } else {
        skinMorph(gl_VertexID - uShape.x, skinRest, n);
        vec4 a, b, c, q = vec4(skinRest, 1.0);
        skinRows(base, iJoints, iWeights, a, b, c);
        aPos = vec3(dot(a, q), dot(b, q), dot(c, q));
        vec3 x = vec3(a.x, b.x, c.x), y = vec3(a.y, b.y, c.y), z = vec3(a.z, b.z, c.z);
        bool turned = false;
        if ((uSkin.z & 2) != 0){
            vec3 yz = cross(y, z);
            turned = dot(x, yz) < 0.0;
            n = (n.x * yz + n.y * cross(z, x) + n.z * cross(x, y)) * (turned ? -1.0 : 1.0);
        } else n = n.x * x + n.y * y + n.z * z;
#ifdef TANGENTS
        vec3 u = aTangent.x * x + aTangent.y * y + aTangent.z * z, o = dot(n, n) > 0.0 ? normalize(n) : vec3(0.0, 1.0, 0.0);
        u -= o * dot(o, u);
        aTangent = vec4(dot(u, u) > 0.0 ? normalize(u) : u, turned ? -aTangent.w : aTangent.w);
#endif
    }
    float size = max(abs(n.x), max(abs(n.y), abs(n.z)));
    aNormal = size > 0.0 ? normalize(n / size) : vec3(0.0, 1.0, 0.0);   // small models: the square may be zero
    aShade = uShadeL.w == 0.0 ? 1.0 : 0.5 + 0.5 * abs(dot(aNormal, uShadeL.xyz));
    if ((uSkin.z & 1) != 0){
        aPos = -aPos;
#ifdef TANGENTS
        aTangent = -aTangent;
#endif
    }
}
#endif
