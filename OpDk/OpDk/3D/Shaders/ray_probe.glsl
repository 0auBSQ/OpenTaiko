// boxes of light probes, four vec4 a probe: red, green, blue, then 1 = counts and sweeps so far
#ifdef LIVE_BOUNCE
layout(std430, binding=2) buffer Probes { vec4 probe[]; };
#else
layout(std430, binding=2) readonly buffer Probes { vec4 probe[]; };
#endif
uniform int uBoxes;
uniform vec4 uBoxMin[4], uBoxStep[4], uBoxSize[4];   // w of the size: first probe
ivec3 boxSize(int b){ return ivec3(uBoxSize[b].xyz + 0.5); }
// light that a matte surface facing n gets at q; w 0: no probe there
vec4 probeAt(vec3 q, vec3 n){
    for (int b = 0; b < 4; b++) {
        if (b >= uBoxes) break;
        ivec3 size = boxSize(b);
        vec3 at = (q - uBoxMin[b].xyz) / max(uBoxStep[b].xyz, vec3(1e-6)), most = vec3(size - 1);
        if (any(lessThan(at, vec3(-0.5))) || any(greaterThan(at, most + 0.5))) continue;
        at = clamp(at, vec3(0.0), most);
        ivec3 i = min(ivec3(at), max(size - 2, ivec3(0)));
        vec3 f = at - vec3(i), sum = vec3(0.0); float all = 0.0;
        for (int c = 0; c < 8; c++) {
            ivec3 o = ivec3(c & 1, (c >> 1) & 1, c >> 2), j = i + o;
            if (any(greaterThanEqual(j, size))) continue;
            int k = (int(uBoxSize[b].w + 0.5) + j.x + size.x * (j.y + size.y * j.z)) * 4;
            if (probe[k + 3].x < 0.5) continue;
            vec3 g = mix(1.0 - f, f, vec3(o)); float w = max(g.x * g.y * g.z, 1e-5);
            sum += max(vec3(dot(probe[k].xyz, n) + probe[k].w, dot(probe[k + 1].xyz, n) + probe[k + 1].w, dot(probe[k + 2].xyz, n) + probe[k + 2].w), vec3(0.0)) * w;
            all += w;
        }
        if (all > 0.0) return vec4(sum / all, 1.0);
    }
    return vec4(0.0);
}
