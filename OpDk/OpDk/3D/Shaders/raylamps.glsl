// share of the lamp light that arrives: blue, where alpha is 0
float screenLamps(){
#ifdef SHINE
    vec4 t = texelFetch(uScreen, ivec3(min(ivec2(gl_FragCoord.xy), textureSize(uScreen, 0).xy - 1), 0), 0);
#else
    vec4 t = texelFetch(uScreen, min(ivec2(gl_FragCoord.xy), textureSize(uScreen, 0) - 1), 0);
#endif
    return mix(t.b, 1.0, t.a);
}
