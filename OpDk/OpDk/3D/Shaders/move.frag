#version 300 es
precision highp float;
// xy uv step since the last frame, z edge of a nearer thing, w how little the last frames count
//#screen_depth
uniform highp sampler2D uMotion;
uniform sampler2D uTex, uSolid;
uniform vec4 uWasView[5];    // camera and time, right and x scale, up and y scale, ahead; shift
uniform vec3 uCam, uR, uU, uF;
uniform vec4 uMask;          // spread of the depth clip, 1 = uSolid is there, 1 = values above 1
uniform int uKind;           // 0 the world, 1 viewmodels over a cleared depth, 2 sprites on the finished picture
out vec4 frag;
//#motion_at
//#depth_clip
vec3 squeeze(vec3 c){ return uMask.z > 0.5 ? c / (1.0 + max(c.r, max(c.g, c.b))) : c; }
float changed(ivec2 p){
    vec3 o = abs(squeeze(texelFetch(uTex, p, 0).rgb) - squeeze(texelFetch(uSolid, p, 0).rgb));
    return clamp(max(o.r, max(o.g, o.b)) * 8.0, 0.0, 1.0) * 0.8;
}
void main(){
    ivec2 p = ivec2(gl_FragCoord.xy);
    if (uKind == 1) {
        if (depthAt(p) >= 1.0) discard;
        frag = vec4(0.0, 0.0, 0.0, 0.5);
        return;
    }
    if (uKind == 2) {
        float o = changed(p);
        if (o < 0.02) discard;
        frag = vec4(o);
        return;
    }
    ivec2 near; float d; bool late;
    float edge = depthClip(p, uMask.x, near, d);
    vec2 m = stepAt(near, d, late);
    float mask = late ? 0.35 : 0.0;
    if (uMask.y > 0.5) mask = max(mask, changed(p));
    frag = vec4(m, uView.z > 0.5 ? 0.0 : edge, mask);
}
