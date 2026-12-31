// moves maps along the flow map
vec2 flowAt(){
#ifdef FLOW
    if (mDark.w >= 0.0) return layerAt(mDark.w, uvOf(20)).rg * 2.0 - 1.0;
#endif
    return vec2(0.0);
}
// two copies half a turn apart, each starts again while the other shows
vec4 flowTexture(sampler2D map, vec2 uv){
#ifdef FLOW
    vec2 way = flowAt() * mGlass.w * 2.0;
    float p = fract(uTime * 0.5), q = fract(p + 0.5);
    return mix(texture(map, uv - way * (p - 0.5)), texture(map, uv - way * (q - 0.5)), abs(2.0 * p - 1.0));
#else
    return texture(map, uv);
#endif
}
