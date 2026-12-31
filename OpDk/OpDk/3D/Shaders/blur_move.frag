#version 300 es
precision highp float;
// blur along the motion
//#screen_depth
uniform highp sampler2D uMove, uTiles;
uniform sampler2D uTex;
uniform vec4 uBlur;          // uv step to pixels, longest, tile size
uniform vec2 uTake;          // samples, number of the pattern
out vec4 frag;
vec2 moveAt(ivec2 p){
    vec2 v = texelFetch(uMove, p, 0).xy * uBlur.xy; float l = length(v);
    return l > uBlur.z ? v * (uBlur.z / l) : v;
}
float farAt(ivec2 p){ float d = depthAt(p); return d >= 1.0 ? 1e5 : cameraDepth(d); }
void main(){
    ivec2 p = ivec2(gl_FragCoord.xy), last = ivec2(uView.xy) - 1;
    vec4 c = texelFetch(uTex, p, 0);
    float noise = fract(52.9829189 * fract(dot(gl_FragCoord.xy + uTake.y * 5.588238, vec2(0.06711056, 0.00583715))));
    // the borders of the tiles wander
    ivec2 tile = clamp(ivec2((gl_FragCoord.xy + (noise - 0.5) * 0.5 * uBlur.w) / uBlur.w), ivec2(0), textureSize(uTiles, 0) - 1);
    vec2 most = texelFetch(uTiles, tile, 0).xy, own = moveAt(p);
    float mine = length(own);
    if (dot(most, most) < 0.25) { frag = c; return; }
    float z = farAt(p), all = 0.0;
    vec4 sum = vec4(0.0);
    int n = int(uTake.x);
    for (int i = 0; i < 16; i++) {
        if (i >= n) break;
        vec2 d = ((i & 1) == 1 && mine > 0.5 ? own : most) * ((float(i) + noise) / uTake.x * 2.0 - 1.0);
        ivec2 q = ivec2(floor(gl_FragCoord.xy + d));
        if (q.x < 0 || q.y < 0 || q.x > last.x || q.y > last.y) continue;
        float far = length(d), zq = farAt(q), its = length(moveAt(q)), soft = 0.05 * min(z, zq) + 1e-3;
        float front = clamp(1.0 - (zq - z) / soft, 0.0, 1.0), back = clamp(1.0 - (z - zq) / soft, 0.0, 1.0);
        // a nearer thing passes over the pixel, or the pixel's own thing over what is behind
        float w = min(max(front * step(far, its + 0.5), back * step(far, mine + 0.5)), 1.0);
        sum += texelFetch(uTex, q, 0) * w; all += w;
    }
    // the rest of the time the pixel shows its own colour
    frag = (sum + c * max(uTake.x - all, 0.0)) / max(uTake.x, all);
}
