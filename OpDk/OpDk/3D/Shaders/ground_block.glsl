// a terrain and its layers
layout(std140) uniform Ground {
    vec4 grGrid;            // cell, 1/width, 1/depth, least height
    vec4 grUse;             // height of one step, layers, layers read, blend
    vec4 grMore;            // last column, last row, weight maps, 1: colours in display values
    vec4 grMap[8];          // 1/size, places in the colour, normal and orm array, -1 none
    vec4 grTint[8];         // linear tint, normal scale
    vec4 grLook[8];         // roughness, metal, 1 steep + 2 rule + 4 height, painted channel or -1
    vec4 grSlope[8];        // scale and offset of the rise, of the fall. degrees
    vec4 grTall[8];         // the same by height
};
