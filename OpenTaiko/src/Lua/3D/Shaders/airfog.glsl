// height fog, analytic along the view ray
// 0 colour, density; 1 ground, 1/height, start, most; 2 glow colour, power; 3 to the sun, glow share; 4 view direction, orthographic; 5 camera, share over the sky
#ifdef AIR_BLOCK
layout(std140) uniform Air {
    vec4 uAir[6];
#ifdef AIR_VOLUME
    vec4 uAirMore[2];
#endif
};
#else
uniform vec4 uAir[6];
#ifdef AIR_VOLUME
uniform vec4 uAirMore[2];
#endif
#endif
#ifdef AIR_VOLUME
// 0: 1/size of the picture, slices, 1/reach; 1: on, display values, start of the fog behind the grid
uniform highp sampler3D uAirGrid;       // light and share from the camera to a depth
// colour, share up to depth z of this pixel
vec4 airGrid(float z){
    float s = z * uAirMore[0].w;
    s = uAirMore[0].z * (uAir[4].w > 0.5 ? s : sqrt(max(s, 0.0)));
    vec4 v = textureLod(uAirGrid, vec3(gl_FragCoord.xy * uAirMore[0].xy, (s - 0.5) / uAirMore[0].z), 0.0) * clamp(s, 0.0, 1.0);
    v.rgb /= max(v.a, 1e-5);
    if (uAirMore[1].y > 0.5) v.rgb = mix(v.rgb * 12.92, 1.055 * pow(max(v.rgb, vec3(0.0031308)), vec3(1.0 / 2.4)) - 0.055, step(vec3(0.0031308), v.rgb));
    return v;
}
#endif
// density below y, summed from the ground; even under the ground
float airSum(float y){
    float h = y - uAir[1].x;
    return h <= 0.0 ? h : (1.0 - exp(-h * uAir[1].y)) / uAir[1].y;
}
// colour, share
vec4 airFog(vec3 wp){
    vec3 r = wp - uAir[5].xyz;
    if (uAir[4].w > 0.5) r = uAir[4].xyz * dot(r, uAir[4].xyz);
    float len = max(length(r), 1e-4);
    float start = uAir[1].z;
#ifdef AIR_VOLUME
    if (uAirMore[1].x > 0.5) start = uAirMore[1].z;
#endif
    float part = max(1.0 - start / len, 0.0);
    float y0 = wp.y - r.y * part, dy = wp.y - y0;
    // even under the ground: no difference of large numbers
    float mean = max(wp.y, y0) <= uAir[1].x ? 1.0 : abs(dy) > 0.02 ? (airSum(wp.y) - airSum(y0)) / dy : exp(-max((wp.y + y0) * 0.5 - uAir[1].x, 0.0) * uAir[1].y);
    float f = min(1.0 - exp(-uAir[0].w * mean * len * part), uAir[1].w);
    float g = pow(max(dot(r / len, uAir[3].xyz), 0.0), uAir[2].w) * uAir[3].w;
    vec4 a = vec4(mix(uAir[0].rgb, uAir[2].rgb, g), f);
#ifdef AIR_VOLUME
    if (uAirMore[1].x > 0.5) {
        vec4 n = airGrid(dot(wp - uAir[5].xyz, uAir[4].xyz));
        float left = 1.0 - n.w, share = n.w + left * a.w;
        a = vec4((n.rgb * n.w + a.rgb * (left * a.w)) / max(share, 1e-5), share);
    }
#endif
    return a;
}
vec3 addAir(vec3 col, vec3 wp){
    vec4 a = airFog(wp);
    return mix(col, a.rgb, a.w);
}
