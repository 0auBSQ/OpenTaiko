#version 300 es
// volumetric fog over the opaque world and its background
precision highp float;
//#airfog
uniform highp sampler2D uSceneDepth;
uniform vec4 uDepthP;       // depth terms, orthographic, share over the background
out vec4 frag;
void main(){
    float d = texelFetch(uSceneDepth, ivec2(gl_FragCoord.xy), 0).r, e = d * 2.0 - 1.0;
    float z = uDepthP.z > 0.5 ? (e - uDepthP.y) / uDepthP.x : uDepthP.y / (e - uDepthP.x);
    frag = airGrid(z);
    if (d >= 1.0) frag.a *= uDepthP.w;
}
