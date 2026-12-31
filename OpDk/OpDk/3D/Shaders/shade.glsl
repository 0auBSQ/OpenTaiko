// data of cascades and lamp shadows
#if defined(CASCADES) || defined(LAMP_SHADOWS)
layout(std140) uniform Shade {
    mat4 uCascadeVP[4];
    vec4 uCascadeP[4];      // texel in world units, filter radius in texels, depth in world units, usable edge
    vec4 uCascadeSet;       // cascades, blend, samples, 1/size
    vec4 uCascadeSoft;      // light size (0 = no contact hardening), widest radius in texels, search depth in world units
    vec4 uLampSet;          // lamps: 1/atlas, filter radius, widest radius (0 = no contact hardening), samples
    ivec4 uLampOf[16];      // first tile + 1 of light i
    mat4 uTileVP[64];
    vec4 uTileRect[64];     // corner and size in the atlas
    vec4 uTileP[64];        // lamp, w 1: six tiles
    vec4 uTileQ[64];        // texel at distance 1, depth = y + z / distance, light size
};
// a turn per pixel
vec2 shadeTurn(){
    float a = 6.2831853 * fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715))));
    return vec2(cos(a), sin(a));
}
const mat2 SHADE_STEP = mat2(-0.73736888, 0.67549029, -0.67549029, -0.73736888);   // golden angle
#endif
