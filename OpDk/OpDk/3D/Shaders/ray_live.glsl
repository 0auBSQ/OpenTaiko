// rays of the normal picture: from the guide, or from light probes
uniform ivec2 uLive;   // rays per texel, number of the frame
uniform vec4 uHow;     // length, size of the light, roughness where reflections end, lamps
#ifndef LIVE_BOUNCE
//#ray_guide
uniform highp sampler2D uGuide;
layout(rgba16f, binding=0) writeonly uniform highp image2D uOut;
// texel of this invocation, among those with a ray in this frame
ivec2 texelNow(){
    ivec2 g = ivec2(gl_GlobalInvocationID.xy); int n = uLive.y;
    if (uGrid.w == 2) return ivec2(g.x * 2 + ((g.y + n) & 1), g.y);
    if (uGrid.w == 4) return g * 2 + ivec2(n & 1, (((n & 3) + 1) >> 1) & 1);
    return g;
}
#endif
void sides(vec3 w, out vec3 u, out vec3 v){ u = safeNorm(cross(abs(w.x) > 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0), w)); v = cross(w, u); }
void fresh(out Rec q, float len){ q.t = len; q.inst = -1; q.tri = -1; q.u = 0.0; q.v = 0.0; q.prim = -1; }
bool struck(Rec q){ return q.inst >= 0 || q.prim >= 0; }

// lamp i at q, without its shadow
bool lampSeen(int i, vec3 q, vec2 u, float size, out vec3 l, out float len, out vec3 c){
    vec4 v0 = top[uLightOff + i * LGT], v1 = top[uLightOff + i * LGT + 1], v2 = vec4(0.0), v3 = vec4(0.0);
    l = v0.xyz - q; len = length(l); c = vec3(0.0);
    if (len < 1e-4 || (v0.w > 0.0 && len >= v0.w)) return false;
    int kind = int(v1.w);
    if (kind != 0) { v2 = top[uLightOff + i * LGT + 2]; v3 = top[uLightOff + i * LGT + 3]; }
    if (kind == 2) {
        float x = v0.w > 0.0 ? len * len / (v0.w * v0.w) : 0.0, w = 1.0 - x * x;
        l += cross(v2.xyz, v3.xyz) * ((2.0 * u.x - 1.0) * v2.w) + v3.xyz * ((2.0 * u.y - 1.0) * v3.w); len = length(l);
        float k = len < 1e-4 ? 0.0 : -dot(v2.xyz, l) / len;
        if (k <= 0.0) return false;
        c = v1.xyz * (w * w * k * 4.0 * v2.w * v3.w / (PI * max(len * len, 1e-4)));
        l /= len;
        return true;
    }
    c = v1.xyz * lightFall(len * len, v0.w); l /= len;
    if (kind == 1) { float e = clamp(-dot(l, v2.xyz) * v2.w + v3.w, 0.0, 1.0); c *= e * e; }
    if (size > 0.0) {
        vec3 a, b; sides(l, a, b);
        float r = min(size, len * 0.5) * sqrt(u.x), t = 2.0 * PI * u.y;
        l = l * len + (a * cos(t) + b * sin(t)) * r; len = length(l); l /= len;
    }
    return true;
}
float bright(vec3 c){ return dot(c, vec3(0.2126, 0.7152, 0.0722)); }

#ifdef LIVE_HIT
//#ray_probe
uniform vec2 uHeld;    // first lamp the probes hold, share of the sun they leave
// light of a hit: seen without a shadow ray, light behind one. True: that ray goes from `from` along way
bool hitLight(Rec q, vec3 ro, vec3 rd, vec3 u, out vec3 seen, out vec3 light, out vec3 from, out vec3 way, out float len){
    light = vec3(0.0); way = vec3(0.0, 1.0, 0.0); len = 0.0;
    Hit h; fetchHit(q, ro, rd, h);
    Look m; resolve(h, m);
    vec3 face = dot(h.n, rd) > 0.0 ? -h.n : h.n, soft = dot(h.ns, face) < 0.0 ? -h.ns : h.ns, base = min(m.base, vec3(0.95));
    seen = m.glow; from = h.p + face * (rayEps(h.p) + 0.002);
    if (m.kind >= 3) return false;
    vec4 around = probeAt(h.p, soft);
    seen += base * mix(uAmb, around.rgb, around.w);
    float all = 0.0, pick = u.z;
    for (int i = 0; i <= uNumLight; i++) {   // one of them, by its share
        vec3 l, c; float far0 = NOHIT;
        if (i == uNumLight) { l = safeNorm(uSunDir); c = uSunCol * mix(1.0, uHeld.y, around.w); }
        else if (!lampSeen(i, h.p, u.xy, 0.0, l, far0, c)) continue;
        else if (float(i) >= uHeld.x) c *= 1.0 - around.w;
        c *= max(dot(soft, l), 0.0) * (dot(face, l) > 0.0 ? 1.0 : 0.0);
        float w = bright(c);
        if (w <= 0.0) continue;
        all += w;
        float k = w / all;
        if (pick < k) { light = c / w; way = l; len = far0 - 0.01; pick /= k; } else pick = (pick - k) / (1.0 - k);
    }
    light *= all * base;
    return all > 0.0;
}
#endif

#ifdef LIVE_BOUNCE
uniform ivec2 uTurn;    // first probe of the frame, number of probes
uniform float uQuick;   // least share of new light
shared vec3 sLight[64], sWay[64];
shared float sBad[64];
void main(){
    int at = (uTurn.x + int(gl_WorkGroupID.x)) % uTurn.y, me = int(gl_LocalInvocationIndex), b = 0;
    for (int i = 1; i < 4; i++) if (i < uBoxes && at >= int(uBoxSize[i].w + 0.5)) b = i;
    ivec3 size = boxSize(b); int k = at - int(uBoxSize[b].w + 0.5);
    vec3 ro = uBoxMin[b].xyz + uBoxStep[b].xyz * vec3(ivec3(k % size.x, (k / size.x) % size.y, k / (size.x * size.y)));
    pix = hashu(uint(at)); num = uint(uLive.y); draw(0);   // the same turn for all 64
    float s0 = sqrt(1.0 - ux.x), s1 = sqrt(ux.x), t0 = 2.0 * PI * uy.x, t1 = 2.0 * PI * uy.y;
    vec4 q0 = vec4(s0 * sin(t0), s0 * cos(t0), s1 * sin(t1), s1 * cos(t1));
    float z = 1.0 - (2.0 * float(me) + 1.0) / 64.0, a = float(me) * 2.39996323, s = sqrt(max(1.0 - z * z, 0.0));
    vec3 rd = vec3(s * cos(a), s * sin(a), z);
    rd = safeNorm(rd + 2.0 * cross(q0.xyz, cross(q0.xyz, rd) + q0.w * rd));
    pix = hashu(uint(at * 64 + me)); draw(1);
    vec3 way = rd, seen = vec3(0.0), light = vec3(0.0), from = ro; float bad = 0.0, len = uHow.x;
    bool shade = false;
    for (int turn = 0; turn < 2 + min(uBoxes, 0); turn++) {
        Rec q; fresh(q, len);
        walk(from, way, rayEps(from), shade, shade, q);
        bool hit = struck(q);
        if (shade) { if (!hit) seen += light; break; }
        if (!hit) {
            seen = uAmb;
#ifdef HAS_ENV
            if (uEnvP.z >= 0.0) seen = envAt(envUv(rd)) * uEnvP.w + uAmb * (1.0 - uEnvP.w);
#endif
            break;
        }
        if (q.t < 0.05) bad = 1.0;
#ifdef HAS_PRIM
        if (q.prim >= 0) {
            Hit h; fetchHit(q, ro, rd, h);
            if (top[uPrimOff + q.prim * PRM].x != 1.0 && dot(h.n, rd) > 0.0) bad = 1.0;   // from inside a solid shape
        }
#endif
        shade = hitLight(q, ro, rd, vec3(ux.xy, uy.x), seen, light, from, way, len);
        if (!shade) break;
    }
    sLight[me] = min(seen, vec3(64.0)); sWay[me] = rd; sBad[me] = bad;
    memoryBarrierShared(); barrier();
    if (me != 0) return;
    vec4 r = vec4(0.0), g = vec4(0.0), c = vec4(0.0); float worst = 0.0;
    for (int i = 0; i < 64; i++) {
        vec4 w = vec4(sWay[i] * 2.0, 1.0) / 64.0; vec3 l = sLight[i];
        r += w * l.r; g += w * l.g; c += w * l.b; worst += sBad[i];
    }
    k = at * 4;
    vec4 was = probe[k + 3];
    float share = max(1.0 / (was.y + 1.0), uQuick);
    probe[k] = mix(probe[k], r, share); probe[k + 1] = mix(probe[k + 1], g, share); probe[k + 2] = mix(probe[k + 2], c, share);
    probe[k + 3] = vec4(worst > (was.y < 0.5 ? 8.0 : was.x > 0.5 ? 10.0 : 5.0) ? 0.0 : 1.0, min(was.y + 1.0, 1000.0), 0.0, 0.0);
}
#else
void main(){
    ivec2 p = texelNow();
    if (p.x >= uGrid.x || p.y >= uGrid.y) return;
    vec4 g = texelFetch(uGuide, p, 0);
#ifdef LIVE_SHINE
    float rough = guideRough(g.z);
    if (g.x <= 0.0 || rough >= uHow.z) { imageStore(uOut, p, vec4(0.0)); return; }
#else
    if (g.x <= 0.0) { imageStore(uOut, p, vec4(1.0)); return; }
#endif
    vec3 N = guideNormal(g.y), P = placeAt(pixelAt(p), g.x), ro = P + N * (0.003 + 0.0015 * g.x), rd = N;
    pix = hashu(uint(p.y * 8192 + p.x));
    vec4 sum = vec4(0.0); int k = 0;
#ifdef LIVE_SHINE
    vec3 V = safeNorm(uFull.z > 0.5 ? -uAz : uFrom - P), seen = vec3(0.0), light = vec3(0.0), from = ro; float len = uHow.x, a2 = rough * rough; a2 *= a2;
    float share = 1.0 - smoothstep(uHow.z * 0.7, uHow.z, rough);
    bool shade = false;
    while (k < uLive.x) {
        if (!shade) {
            num = uint(uLive.y * uLive.x + k); draw(0);
            vec3 a, b; sides(N, a, b);
            float u = ux.z * 0.9, c = sqrt((1.0 - u) / (1.0 + (a2 - 1.0) * u)), s = sqrt(max(1.0 - c * c, 0.0)), t = 2.0 * PI * uy.z;   // without the far tail
            rd = reflect(-V, a * (s * cos(t)) + b * (s * sin(t)) + N * c);
            float up = dot(rd, N);
            if (up <= 0.0) rd -= N * (2.0 * up);
            from = ro; len = uHow.x;
        }
        Rec q; fresh(q, len);
        walk(from, rd, rayEps(from), shade, shade, q);
        bool hit = struck(q);
        if (shade) { if (!hit) seen += light; }
        else if (!hit) { k++; continue; }
        else {
            vec3 way; vec3 at;
            shade = hitLight(q, from, rd, vec3(ux.xy, uy.x), seen, light, at, way, len);
            if (shade) { from = at; rd = way; continue; }
        }
        shade = false; k++;
        float m = max(seen.r, max(seen.g, seen.b));
        sum += vec4(seen * (m > 16.0 ? 16.0 / m : 1.0), 1.0);
    }
    imageStore(uOut, p, sum * (share / float(uLive.x)));
#else
    float open = 0.0;
    for (; k < uLive.x; k++) {
        num = uint(uLive.y * uLive.x + k); draw(0);
        float len = uHow.x; bool past = false;
#ifdef LIVE_AO
        float z = 1.0 - 2.0 * ux.z, t = 2.0 * PI * uy.z, s = sqrt(max(1.0 - z * z, 0.0));
        rd = safeNorm(N * 1.001 + vec3(s * cos(t), s * sin(t), z)); len *= 0.5 + 0.5 * ux.w;
#endif
#ifdef LIVE_SUN
        vec3 L = safeNorm(uSunDir), a, b; sides(L, a, b);
        float w = uHow.y * sqrt(ux.z), t = 2.0 * PI * uy.z;
        rd = safeNorm(L + (a * cos(t) + b * sin(t)) * w);
        if (dot(N, L) <= 0.0) { open += 1.0; continue; }   // no sun there anyway
#endif
#ifdef LIVE_LAMP
        float all = 0.0, pick = uy.y; int most = int(uHow.w + 0.5); past = true;
        for (int i = 0; i < most; i++) {
            vec3 l, c; float far0;
            if (!lampSeen(i, P, vec2(ux.z, uy.z), uHow.y, l, far0, c)) continue;
            float w = bright(c) * max(dot(N, l), 0.0);
            if (w <= 0.0) continue;
            all += w;
            float q0 = w / all;
            if (pick < q0) { rd = l; len = far0 - 0.02; pick /= q0; } else pick = (pick - q0) / (1.0 - q0);
        }
        if (all <= 0.0) { open += 1.0; continue; }
#endif
#ifdef HAS_GLASS
        thru = true; vis = vec3(1.0);
#endif
        Rec q; fresh(q, len);
        walk(ro, rd, rayEps(ro), true, past, q);
#ifdef HAS_GLASS
        if (!struck(q)) open += clamp((vis.r + vis.g + vis.b) / 3.0, 0.0, 1.0);
#else
        if (!struck(q)) open += 1.0;
#endif
    }
    imageStore(uOut, p, vec4(open / float(uLive.x)));
#endif
}
#endif
