// the solid scene behind a blended material
#ifdef SCENE_COPY
uniform sampler2D uSceneDepth;
uniform sampler2D uSceneColor;          // with the sky, mips, values as uOut
#endif
vec3 gBehind = vec3(0.0);               // light from behind, with its own fog
vec2 screenUv(){ return gl_FragCoord.xy * uRes.zw; }
vec2 projectUv(vec3 world){
    vec3 r = world - uCam; float z = dot(r, uF);
    return vec2(dot(r, uR) * uSx, dot(r, uU) * uSy) / max(uW.x * z + uW.y, 1e-4) * 0.5 + 0.5;
}
// linear light and alpha. blur 0 to 1
vec4 sceneAt(vec2 uv, float blur){
#ifdef SCENE_COPY
    float l = clamp(blur, 0.0, 1.0) * 6.0;
    vec2 h = uRes.zw * (exp2(l) - 1.0) * 0.5;
    vec4 c = l < 0.01 ? textureLod(uSceneColor, uv, 0.0) : 0.25 * (textureLod(uSceneColor, uv + h, l) + textureLod(uSceneColor, uv - h, l)
        + textureLod(uSceneColor, uv + vec2(h.x, -h.y), l) + textureLod(uSceneColor, uv + vec2(-h.x, h.y), l));
    return uOut == 1 ? c : vec4(toLinear(c.rgb), c.a);
#else
    vec3 c = fogColor(vWorld);
#ifndef FOG_LIN
    c = toLinear(c);
#endif
    return vec4(c, 1.0);
#endif
}
vec3 sceneColor(vec2 uv, float blur){ return sceneAt(uv, blur).rgb; }
vec3 sceneColor(vec2 uv){ return sceneAt(uv, 0.0).rgb; }
// distance along the camera, large without a copy
float sceneDepth(vec2 uv){
#ifdef SCENE_COPY
    float d = textureLod(uSceneDepth, uv, 0.0).r * 2.0 - 1.0;
    return (d * uW.y - uB) / (uA - d * uW.x);
#else
    return 1e6;
#endif
}
// uv, or this pixel when something in front stands there
vec2 sceneBehind(vec2 uv){ return sceneDepth(uv) < vCamZ ? screenUv() : uv; }
// from the surface to the solid scene, along the view
float waterDepth(){ return max(sceneDepth(screenUv()) - vCamZ, 0.0) * (uW.x > 0.5 ? length(vWorld - uCam) / max(vCamZ, 1e-4) : 1.0); }
// adds light of the scene copy. The fog in front of the surface is in it already
void seeThrough(vec3 share, vec3 light){ gBehind += share * max(light - addFog(vec3(0.0), vWorld, vCamZ), vec3(0.0)); }
// a view texture, display values
vec3 mirrorColor(sampler2D map, vec2 uv){
    ivec2 size = textureSize(map, 0), last = size - 1;
    vec2 p = uv * vec2(size) - 0.5, f = fract(p); ivec2 a = ivec2(floor(p));
    vec3 c = mix(mix(texelFetch(map, clamp(a, ivec2(0), last), 0).rgb, texelFetch(map, clamp(a + ivec2(1, 0), ivec2(0), last), 0).rgb, f.x),
        mix(texelFetch(map, clamp(a + ivec2(0, 1), ivec2(0), last), 0).rgb, texelFetch(map, clamp(a + 1, ivec2(0), last), 0).rgb, f.x), f.y);
    return toLinear(c);
}
#if defined(TRANSMIT) && defined(SCENE_COPY)
void glassLight(inout Surface s){
    vec3 share = gDiff * s.transmission; vec2 uv = screenUv();
    float way = mGlass.z * layerAt(mLayC.y, uvOf(15)).g;
    if (way > 0.0) {
        uv = sceneBehind(projectUv(vWorld + refract(-gV, gN, 1.0 / mGlass.y) * way));
        share *= exp(-mDark.rgb * way);
    }
    vec4 c = sceneAt(uv, s.roughness * clamp(mGlass.y * 2.0 - 2.0, 0.0, 1.0) * log2(uRes.x) / 6.0);
    seeThrough(share, c.rgb);
    gDiff *= 1.0 - s.transmission;
    s.opacity *= 1.0 - 0.8 * s.transmission * (1.0 - c.a);
}
#endif
