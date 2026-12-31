// height map moves the vertex along its normal, in model units
uniform highp sampler2DArray uLayers;
void displaceVertex(){
    if (mMore.z < 0.0 || uUvUnpack.w == 1.0) return;    // 1: the uv holds a colour
    vec4 a = mUv[36], b = mUv[37]; vec3 p = vec3(a.w > 0.5 ? aUV2 : aUV, 1.0);
    float h = textureLod(uLayers, vec3(dot(a.xyz, p), dot(b.xyz, p), mMore.z), 0.0).r * mMore.y;
    // a mirrored mesh keeps its normals
    bool turned = uUnpack.w < 0.0;
#ifdef SKINNED
    turned = (uSkin.z & 1) != 0;
#endif
    aPos += aNormal * (turned ? -h : h);
}
