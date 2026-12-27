#version 300 es
precision highp float;
// full size: of the four half size texels around, those at the depth of the pixel
//#screen_depth
uniform sampler2D uTex;
uniform vec2 uPower;         // of the occlusion, share of the contact shadow
out vec4 frag;
void main(){
    float d = depthAt(ivec2(gl_FragCoord.xy));
    if (d >= 1.0) { frag = vec4(1.0); return; }
    float z = cameraDepth(d);
    vec2 at = (gl_FragCoord.xy - 0.5) * 0.5, base = floor(at), f = at - base;
    ivec2 last = textureSize(uTex, 0) - 1;
    vec2 sum = vec2(0.0); float all = 0.0;
    for (int i = 0; i < 4; i++) {
        ivec2 o = ivec2(i & 1, i >> 1);
        vec4 t = texelFetch(uTex, clamp(ivec2(base) + o, ivec2(0), last), 0);
        float there = (t.b * 0.99609375 + t.a * 0.00389099) * uView.w;
        float w = (o.x == 1 ? f.x : 1.0 - f.x) * (o.y == 1 ? f.y : 1.0 - f.y) + 0.01;
        w /= 0.01 + abs(there - z) / max(z, 1e-3) * 10.0;
        sum += t.rg * w; all += w;
    }
    sum /= all;
    frag = vec4(pow(sum.x, uPower.x), 1.0 - (1.0 - sum.y) * uPower.y, 1.0, 1.0);
}
