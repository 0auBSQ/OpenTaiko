#version 300 es
precision highp float;
// the picture joined with the earlier ones
//#screen_depth
uniform sampler2D uTex, uSolid, uLast;
uniform highp sampler2D uMotion;
uniform vec4 uWasView[5];    // camera and time, right and x scale, up and y scale, ahead; shift
uniform vec4 uJoin;          // share of the new picture, 1 = uSolid is there, 1 = uLast is there, 1 = values above 1
uniform vec3 uCam, uR, uU, uF;
out vec4 frag;
//#motion_at
vec3 squeeze(vec3 c){ return uJoin.w > 0.5 ? c / (1.0 + max(c.r, max(c.g, c.b))) : c; }
vec3 widen(vec3 c){ return uJoin.w > 0.5 ? c / max(1.0 - max(c.r, max(c.g, c.b)), 1e-3) : c; }
vec3 toYcc(vec3 c){ return vec3(dot(c, vec3(0.25, 0.5, 0.25)), dot(c, vec3(0.5, 0.0, -0.5)), dot(c, vec3(-0.25, 0.5, -0.25))); }
vec3 fromYcc(vec3 c){ float t = c.x - c.z; return vec3(t + c.y, c.x + c.z, t - c.y); }
vec4 newAt(ivec2 p){ return texelFetch(uTex, clamp(p, ivec2(0), ivec2(uView.xy) - 1), 0); }
// five samples in place of sixteen
vec4 lastAt(vec2 uv){
    vec2 at = uv * uView.xy, c = floor(at - 0.5) + 0.5, f = at - c;
    vec2 w0 = f * (-0.5 + f * (1.0 - 0.5 * f)), w1 = 1.0 + f * f * (-2.5 + 1.5 * f), w2 = f * (0.5 + f * (2.0 - 1.5 * f)), w3 = f * f * (-0.5 + 0.5 * f);
    vec2 w12 = w1 + w2, a = (c - 1.0) / uView.xy, b = (c + w2 / w12) / uView.xy, d = (c + 2.0) / uView.xy;
    vec4 s = vec4(0.0); float all = 0.0;
    vec3 k[5]; k[0] = vec3(b.x, a.y, w12.x * w0.y); k[1] = vec3(a.x, b.y, w0.x * w12.y); k[2] = vec3(b, w12.x * w12.y); k[3] = vec3(d.x, b.y, w3.x * w12.y); k[4] = vec3(b.x, d.y, w12.x * w3.y);
    for (int i = 0; i < 5; i++) { vec4 t = textureLod(uLast, k[i].xy, 0.0); s += vec4(squeeze(max(t.rgb, vec3(0.0))), t.a) * k[i].z; all += k[i].z; }
    return s / all;
}
void main(){
    ivec2 p = ivec2(gl_FragCoord.xy);
    vec4 c = newAt(p);
    vec3 now = toYcc(squeeze(c.rgb));
    // motion of the nearest point around
    ivec2 near = p; float d = 2.0;
    vec3 m1 = vec3(0.0), m2 = vec3(0.0);
    for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) {
        ivec2 q = p + ivec2(x, y);
        float e = depthAt(q);
        if (e < d) { d = e; near = clamp(q, ivec2(0), ivec2(uView.xy) - 1); }
        vec3 t = toYcc(squeeze(newAt(q).rgb));
        m1 += t; m2 += t * t;
    }
    bool late;
    vec2 uv = gl_FragCoord.xy / uView.xy, move = stepAt(near, d, late), old = uv - move;
    float share = late ? max(uJoin.x, 0.2) : uJoin.x;   // grass and water move by themselves
    if (uJoin.z < 0.5 || old.x < 0.0 || old.y < 0.0 || old.x > 1.0 || old.y > 1.0) { frag = c; return; }
    if (uJoin.y > 0.5) {
        vec3 o = abs(squeeze(c.rgb) - squeeze(texelFetch(uSolid, p, 0).rgb));
        share = mix(share, 0.4, clamp(max(o.r, max(o.g, o.b)) * 8.0, 0.0, 1.0));
    }
    vec4 h = lastAt(old);
    vec3 was = toYcc(h.rgb), mid = m1 / 9.0, wide = sqrt(max(m2 / 9.0 - mid * mid, vec3(0.0))) * 1.25 + 1e-4;
    vec3 off = was - mid, far = abs(off / wide);
    was = mid + off / max(max(far.x, max(far.y, far.z)), 1.0);
    share = mix(share, min(share * 2.5, 1.0), clamp(length(move * uView.xy) / 40.0, 0.0, 1.0));
    frag = vec4(widen(max(fromYcc(mix(was, now, share)), vec3(0.0))), clamp(mix(h.a, c.a, share), 0.0, 1.0));
}
