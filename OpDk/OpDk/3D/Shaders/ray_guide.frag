#version 300 es
precision highp float;
precision highp int;
// where rays start, in a small picture
//#screen_depth
//#surface_normal
//#ray_guide
const float PUSHED = 8.0 / 16777216.0;   // PUSH of the prepass
uniform highp sampler2D uNormal, uMotion, uIds, uLastA, uLastB;
uniform vec4 uWasView[5];    // camera and time, right and x scale, up and y scale, ahead
uniform vec3 uWas;           // shift of the last picture, 1 = uLast is of the last frame
uniform vec4 uWasGrid;       // size of the last small picture, full size then
uniform int uOther;          // step of a guide of this frame, in uLastA and uLastB. 0 = none
layout(location=0) out highp vec4 oA;   // camera depth (0 = sky), normal, object and roughness
layout(location=1) out highp vec4 oB;   // step to the place in the last frame in texels, bits of its good texels, frames known
float thingAt(ivec2 p){ vec4 id = floor(texelFetch(uIds, p, 0) * 255.0 + 0.5); return mod(id.r + id.g * 256.0, 32768.0); }
// at an outline the far side of a closed shape can show through the pushed near side: take the near one
void nearSide(ivec2 f, float thing, inout float z, inout vec3 N, inout float rough){
    vec3 P = placeAt(f, z);
    float px = 2.0 * abs(uLens.y) / uFull.y * (uFull.z > 0.5 ? 1.0 : z);
    for (int i = 0; i < 4; i++) {
        ivec2 q = clamp(f + ivec2(i == 0 ? 1 : i == 1 ? -1 : 0, i == 2 ? 1 : i == 3 ? -1 : 0), ivec2(0), ivec2(uFull.xy) - 1);
        float d = depthAt(q);
        if (d >= 1.0 || thingAt(q) != thing) continue;
        vec4 t = texelFetch(uNormal, q, 0);
        vec3 M = surfaceNormal(t);
        if (dot(M, N) > 0.9) continue;
        vec3 Q = placeAt(q, surfaceDepth(q, cameraDepth(d - PUSHED), M));
        if (dot(Q - P, N) < 0.2 * px || dot(P - Q, M) > 0.3 * px) continue;
        vec3 from = placeAt(f, 0.0), D = placeAt(f, 1.0) - from;
        float at = dot(Q - from, M) / min(dot(D, M), -1e-4);
        if (at <= 0.0 || abs(at - z) > 0.2 * z) continue;
        z = at; N = M; rough = t.a;
        return;
    }
}
void main(){
    ivec2 p = ivec2(gl_FragCoord.xy), f = pixelAt(p);
    float d = depthAt(f);
    oA = vec4(0.0); oB = vec4(0.0, 0.0, 0.0, 1.0);
    if (d >= 1.0) return;
    vec4 nr = texelFetch(uNormal, f, 0);
    vec3 N = surfaceNormal(nr);
    float z = surfaceDepth(f, cameraDepth(d - PUSHED), N);
    float thing = thingAt(f), rough = nr.a;
    nearSide(f, thing, z, N, rough);
    oA = vec4(z, packGuide(N), thing * 256.0 + floor(rough * 255.0 + 0.5), 1.0);
    if (uWas.z < 0.5) {
        for (int i = 0; i < 4 && uOther > 0; i++) {
            ivec2 q = min(f / uOther + ivec2(i & 1, i >> 1), textureSize(uLastA, 0) - 1);
            vec4 h = texelFetch(uLastA, q, 0);
            if (h.x > 0.0 && floor(h.z / 256.0) == thing && dot(guideNormal(h.y), N) >= 0.7) oB.w = max(oB.w, texelFetch(uLastB, q, 0).w);
        }
        return;
    }
    vec2 at = ((vec2(f) + 0.5) * uWasGrid.zw / uFull.xy - (texelFetch(uMotion, f, 0).xy + (uLens.zw - uWas.xy) * 0.5) * uWasGrid.zw - 0.5) / float(uGrid.z);
    vec2 base = floor(at), k = at - base;
    vec3 P = placeAt(f, z);
    float near = 0.01 + 0.015 * z, good = 0.0, known = 0.0, all = 0.0;
    for (int i = 0; i < 4; i++) {
        ivec2 o = ivec2(i & 1, i >> 1), q = ivec2(base) + o;
        if (q.x < 0 || q.y < 0 || q.x >= int(uWasGrid.x) || q.y >= int(uWasGrid.y)) continue;
        vec4 was = texelFetch(uLastA, q, 0);
        if (was.x <= 0.0 || floor(was.z / 256.0) != thing || dot(guideNormal(was.y), N) < 0.7) continue;
        vec2 c = ((min(vec2(q * uGrid.z), uWasGrid.zw - 1.0) + 0.5) / uWasGrid.zw * 2.0 - 1.0 - uWas.xy) / vec2(uWasView[1].w, uWasView[2].w);
        if (uFull.z < 0.5) c *= was.x;
        vec3 there = uWasView[0].xyz + uWasView[1].xyz * c.x + uWasView[2].xyz * c.y + uWasView[3].xyz * was.x;
        if (abs(dot(there - P, N)) > near) continue;
        float w = (o.x == 1 ? k.x : 1.0 - k.x) * (o.y == 1 ? k.y : 1.0 - k.y) + 1e-4;
        good += float(1 << i); known += texelFetch(uLastB, q, 0).w * w; all += w;
    }
    if (all > 0.0) oB = vec4(at - vec2(p) * uWasGrid.zw / uFull.xy, good, min(floor(known / all + 0.5) + 1.0, 64.0));
}
