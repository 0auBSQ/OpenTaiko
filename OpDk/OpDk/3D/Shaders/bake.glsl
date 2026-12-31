#if defined(LMAP) || defined(ENVBOX)
layout(std140) uniform Bake {
    vec4 uLmP;              // x: 1 with a direction layer, y: layer with the shadows of lamps, 0 none
    vec4 uEnvBox0;          // corners of the room around the environment
    vec4 uEnvBox1;
    vec4 uEnvAt;            // where its picture was drawn, w: 1 with a room
    vec4 uShadedAt[3];      // lamps of that layer, w: 1 used
};
#endif
#ifdef LMAP
uniform sampler2DArray uLightmap;   // light, direction
in vec2 vLm;
// share of a live lamp that reaches the surface, walls counted
float pageShadow(vec3 lamp){
    if (uLmP.y < 0.5) return 1.0;
    for (int i = 0; i < 3; i++)
        if (uShadedAt[i].w > 0.5 && distance(uShadedAt[i].xyz, lamp) < 0.01) return min(textureLod(uLightmap, vec3(vLm, uLmP.y), 0.0)[i], 1.0);
    return 1.0;
}
// N face, m shaded normal, both on the side of the eye
vec3 pageLight(vec3 N, vec3 m){
    vec3 c = texture(uLightmap, vec3(vLm, 0.0)).rgb;
#if defined(NORMALMAP) || (defined(DETAIL) && defined(FRAME))
    if (uLmP.x > 0.5) {
        vec3 D = texture(uLightmap, vec3(vLm, 1.0)).rgb * 2.0 - 1.0;
        float n = dot(D, N), k = dot(D, m);
        if (n < 0.0) { n = -n; k = -k; }
        float most = max(n + 2.0 * (1.0 - min(length(D), 1.0)), 0.05);
        c *= max(k - n + most, 0.0) / most;
    }
#endif
    return c;
}
#endif
#ifdef PROBES
// xyz w for r, g, b; x: share against the light of the scene
#ifdef INSTANCED
flat in vec4 uProbe[3];
#define PROBE_SHARE uObjGlow.w
#else
uniform vec4 uProbe[4];
#define PROBE_SHARE uProbe[3].x
#endif
// never below 0. Linear while the light has little direction. Length of xyz: 0 to 2 w
float probeOne(vec4 p, vec3 m){
    float w = max(p.w, 0.0), len = length(p.xyz), r = min(len / max(2.0 * w, 1e-6), 1.0);
    float q = clamp(0.5 + 0.5 * dot(p.xyz, m) / max(len, 1e-6), 0.0, 1.0), a = (1.0 - r) / (1.0 + r);
    return w * (a + (1.0 - a) * (2.0 + 2.0 * r) * pow(q, 1.0 + 2.0 * r));
}
vec3 probeLight(vec3 m){ return vec3(probeOne(uProbe[0], m), probeOne(uProbe[1], m), probeOne(uProbe[2], m)); }
#endif
#if defined(LMAP) || defined(PROBES)
vec3 gAmb = vec3(0.0); float gDim = 1.0;    // stands in for a missing picture, share of the picture
vec3 flatLight(){ return gAmb; }
#else
vec3 flatLight(){ return uAmb; }
#endif
