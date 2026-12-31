uniform highp sampler2D uDepth;
uniform vec4 uProj;          // x and y scale of the clip space, depth terms
uniform vec4 uView;          // size, 1 = orthographic, far plane
float cameraDepth(float d){
    d = d * 2.0 - 1.0;
    return uView.z > 0.5 ? (d - uProj.w) / uProj.z : uProj.w / (d - uProj.z);
}
float depthAt(ivec2 p){ return texelFetch(uDepth, clamp(p, ivec2(0), ivec2(uView.xy) - 1), 0).r; }
