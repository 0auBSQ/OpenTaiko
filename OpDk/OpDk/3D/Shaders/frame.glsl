precision highp float; precision highp int;
layout(std140) uniform View {
    vec3 uCam; float uTime;
    vec3 uR; float uSx;
    vec3 uU; float uSy;
    vec3 uF; float uA;
    vec4 uClip;
    vec3 uFogCol; float uB;
    vec4 uFogP;             // start, 1/length, on, wetness
    vec4 uFogSky[6];
    vec4 uRes;              // size, 1/size
    vec4 uW;                // perspective 1 0, orthographic 0 1
};
layout(std140) uniform Lights {
    vec3 uSunDir; float uShadowOn;
    vec3 uSunCol; float uShadowTexel;
    vec3 uAmb; int uNumLights;
    vec4 uShadowF;          // radius (texels), fade, step
    mat4 uLightVP;
    vec4 uEnvP;             // cos, sin of the turn, strength, diffuse share
    vec4 uLightGridXf;      // corner x, z; cells per unit; cells per side
    ivec4 uLightN;          // x: lights in no cell
    vec4 uLightPos[64];     // xyz, 1/range^2 (0 = no range)
    vec4 uLightCol[64];     // linear rgb, 32/range^2 (1 = no range)
};
