#ifdef GRID
uniform highp sampler2D uLightGrid;
int lightSlots(vec3 wp, out vec4 ga, out vec4 gb){
    ga = vec4(0.0); gb = vec4(0.0);
    if (uLightGridXf.w <= 0.0) return uNumLights;
    int n = int(uLightGridXf.w);
    ivec2 c = ivec2(floor((wp.xz - uLightGridXf.xy) * uLightGridXf.z));
    if (c.x < 0 || c.y < 0 || c.x >= n || c.y >= n) return uLightN.x;
    ga = texelFetch(uLightGrid, c, 0) * 255.0;
    if (ga.x < 0.5) return uLightN.x;
    if (ga.w > 0.5) gb = texelFetch(uLightGrid, ivec2(c.x, c.y + n), 0) * 255.0;
    return uLightN.x + 8;
}
#endif
// colour of lamp i at wp and the direction to it; false = out of range. The curve of lightFall (light.glsl)
bool lampAt(int i, vec3 wp, out vec3 L, out vec3 c){
    vec4 q = uLightPos[i], k = uLightCol[i];
    vec3 dp = q.xyz - wp; float d2 = dot(dp, dp), x = d2 * q.w, w = 1.0 - x * x;
    L = dp * inversesqrt(max(d2, 1e-8)); c = k.rgb * (w * w / (1.0 + d2 * k.w));
    return x < 1.0;
}
