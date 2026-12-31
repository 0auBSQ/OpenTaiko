layout(std140) uniform Mat {
    vec4 mBase;             // linear rgb, opacity
    vec4 mPbr;              // roughness, metalness, occlusion strength, alpha cutoff
    vec4 mEmis;             // linear rgb * strength, normal scale (sign: green direction)
    vec4 mSpec;             // specular colour, specular
    vec4 mCoat;             // F0 of the ior, clearcoat, its roughness, normal scale
    vec4 mSheen;            // linear rgb, roughness
    vec4 mAniso;            // strength, cos, sin of the turn, height scale
    vec4 mIrid;             // strength, thickness min, max (nm), film ior
    vec4 mDetail;           // scale, colour strength, normal strength, 1 = two-channel normal map
    vec4 mLayA;             // layer of detail, detail normal, height, specular (-1 = none)
    vec4 mLayB;             // coat, coat normal, sheen, anisotropy
    vec4 mLayC;             // iridescence, thickness, bent normal, mask
    vec4 mUv[42];           // two rows per map; w of the first: uv set
    vec4 mGlass;            // transmission, ior, thickness, flow speed
    vec4 mDark;             // light lost per unit in the glass; layer of flow
    vec4 mMore;             // thickness, displacement scale, layers of displacement and transmission
};
