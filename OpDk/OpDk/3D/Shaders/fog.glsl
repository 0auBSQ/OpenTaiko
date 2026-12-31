#ifdef AIR_FOG
#define AIR_BLOCK
//#airfog
#endif
vec3 fogColor(vec3 wp){
#ifdef FOG_SKY
    vec3 d = normalize(wp - uCam);
    vec3 c = mix(uFogSky[0].rgb, uFogSky[1].rgb, 1.0 - exp(-max(d.y, 0.0) * uFogSky[1].w));
    c = mix(uFogSky[2].rgb, c, smoothstep(-uFogSky[2].w, uFogSky[2].w, d.y));
    float g = max(dot(d.xz / max(length(d.xz), 1e-4), uFogSky[4].xz), 0.0);
    return c + uFogSky[3].rgb * (pow(g, uFogSky[3].w) * exp(-abs(d.y) * uFogSky[4].w));
#else
    return uFogCol;
#endif
}
float fogAt(float z){ return uFogP.z * clamp((z - uFogP.x) * uFogP.y, 0.0, 1.0); }
// FOG_LIN: the scene has linear light, the fog colours are linear. Else both are mixed as display values, like old objects
vec3 addFog(vec3 col, vec3 wp, float z){
    float f = fogAt(z);
#ifdef AIR_FOG
    vec4 a = airFog(wp);
#ifdef FOG_LIN
    return mix(mix(col, fogColor(wp), f), a.rgb, a.w);
#else
    return toLinear(mix(mix(toDisplay(max(col, vec3(0.0))), fogColor(wp), f), a.rgb, a.w));
#endif
#endif
    if (f <= 0.0) return col;
#ifdef FOG_LIN
    return mix(col, fogColor(wp), f);
#else
    return toLinear(mix(toDisplay(max(col, vec3(0.0))), fogColor(wp), f));
#endif
}
// addFog and outColor in one, without the way back to linear
vec3 outFog(vec3 col, vec3 wp, float z){
#ifndef FOG_LIN
    if (uOut == 0) {
        float f = fogAt(z);
        col = toDisplay(col);
#ifdef AIR_FOG
        return addAir(mix(max(col, vec3(0.0)), fogColor(wp), f), wp);
#endif
        return f > 0.0 ? mix(max(col, vec3(0.0)), fogColor(wp), f) : col;
    }
#endif
    return outColor(addFog(col, wp, z));
}
