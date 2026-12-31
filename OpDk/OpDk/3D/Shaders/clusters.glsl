// blocks of the view with their lamps and decals, lists and values in one texture
layout(std140) uniform Clusters {
    vec4 uBlocks;           // blocks along x, y, z; 1: depth by log2
    vec4 uBlockZ;           // blocks per step of the depth, offset
    ivec4 uBlockAt;         // first texel of the blocks, lists, lamps, decals
    ivec4 uBlockN;          // x: lamps without a range, first in the texture
};
uniform highp sampler2D uBlockData;     // 1024 wide
uniform int uObjLayers;                 // bits of the object
vec4 blockTexel(int i){ return texelFetch(uBlockData, ivec2(i & 1023, i >> 10), 0); }
// first entry, lamps, decals
ivec3 blockOf(vec3 wp){
    vec3 r = wp - uCam; float z = dot(r, uF);
    vec2 q = vec2(dot(r, uR) * uSx, dot(r, uU) * uSy) / (uW.x * z + uW.y) * 0.5 + 0.5;
    float d = uBlocks.w > 0.5 ? log2(max(z, 1e-4)) : z;
    vec3 c = clamp(floor(vec3(q * uBlocks.xy, d * uBlockZ.x + uBlockZ.y)), vec3(0.0), uBlocks.xyz - 1.0);
    return ivec3(blockTexel(uBlockAt.x + int(c.x + uBlocks.x * (c.y + uBlocks.y * c.z))).xyz);
}
int blockEntry(int i){
    vec4 v = blockTexel(uBlockAt.y + (i >> 2)); int k = i & 3;
    return int(k < 2 ? (k == 0 ? v.x : v.y) : (k == 2 ? v.z : v.w));
}
// m: the mask in two halves of 16 bits
bool sharesLayer(vec2 m){ return (uint(uObjLayers) & (uint(m.x) | uint(m.y) << 16)) != 0u; }
