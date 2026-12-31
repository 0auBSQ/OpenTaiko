uniform sampler2DArray uLut;            // layer 0: scale, bias, sheen share
vec4 lutAt(float nv, float r){ return textureLod(uLut, vec3(vec2(nv, r) * 0.984375 + 0.0078125, 0.0), 0.0); }
#ifdef ENV
uniform sampler2DArray uEnv;            // 0..6: roughness / 6, 7: diffuse
vec3 envAt(vec3 p){
    vec3 c = textureLod(uEnv, p, 0.0).rgb;
#ifdef ENV8
    c = toLinear(c);                    // no float targets: display values
#endif
    return c * uEnvP.z;
}
vec2 panoUv(vec3 d){
    d.xz = vec2(uEnvP.x * d.x - uEnvP.y * d.z, uEnvP.y * d.x + uEnvP.x * d.z);
    d.x = abs(d.x) + abs(d.z) < 1e-6 ? 1.0 : d.x;    // straight up or down
    return vec2(atan(d.z, d.x) * 0.15915494 + 0.5, acos(clamp(d.y, -1.0, 1.0)) * 0.31830989);
}
#ifdef ENVBOX
// direction from the picture's place to the wall that d hits
vec3 toWall(vec3 d){
    if (uEnvAt.w <= 0.0) return d;
    vec3 a = vWorld - uEnvBox0.xyz, b = uEnvBox1.xyz - vWorld;
    if (min(min(a.x, min(a.y, a.z)), min(b.x, min(b.y, b.z))) < -0.01) return d;
    vec3 s = vec3(d.x < 0.0 ? -1.0 : 1.0, d.y < 0.0 ? -1.0 : 1.0, d.z < 0.0 ? -1.0 : 1.0);
    vec3 t = max(mix(a, b, s * 0.5 + 0.5), vec3(0.0)) / max(abs(d), vec3(1e-6));
    vec3 v = vWorld + d * min(t.x, min(t.y, t.z)) - uEnvAt.xyz;
    float l = dot(v, v);
    return l > 1e-8 ? v * inversesqrt(l) : d;
}
#endif
vec3 envRough(vec3 d, float r){
    if (uEnvP.z <= 0.0) return flatLight();    // no picture
#ifdef ENVBOX
    d = toWall(d);
#endif
    float l = clamp(r, 0.0, 1.0) * 6.0, f = floor(l); vec2 u = panoUv(d);
#if defined(LMAP) || defined(PROBES)
    return mix(envAt(vec3(u, f)), envAt(vec3(u, f + 1.0)), l - f) * gDim;
#else
    return mix(envAt(vec3(u, f)), envAt(vec3(u, f + 1.0)), l - f);
#endif
}
vec3 envDiffuse(vec3 n){ return mix(uAmb, envAt(vec3(panoUv(n), 7.0)), uEnvP.w); }
#else
vec3 envRough(vec3 d, float r){ return flatLight(); }
vec3 envDiffuse(vec3 n){ return uAmb; }
#endif
// light from all around on a face N with the normal n
vec3 ambientLight(vec3 N, vec3 n){
#if defined(LMAP) || defined(PROBES)
    float share = 1.0;
#ifdef LMAP
    gAmb = pageLight(N, n);
#else
    share = PROBE_SHARE;
    gAmb = mix(envDiffuse(n), probeLight(n), share);
#endif
#if defined(ENV) && !defined(ENVBOX)
    // a dark corner must not reflect a bright sky
    if (uEnvP.z > 0.0) {
        const vec3 LUMA = vec3(0.2126, 0.7152, 0.0722);
        gDim = mix(1.0, min(dot(gAmb, LUMA) / max(dot(envAt(vec3(panoUv(n), 7.0)), LUMA), 1e-4), 1.0), share);
    }
#endif
    return gAmb;
#else
    return envDiffuse(n);
#endif
}
