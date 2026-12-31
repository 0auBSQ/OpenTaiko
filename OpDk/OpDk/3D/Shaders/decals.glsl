// decals of one block. Six texels each: three rows from the world to the box (-0.5 to 0.5),
// layers of colour, normal, orm, alpha (-1 = none) | opacity, fade of depth, scale and offset of the angle | layer mask
uniform sampler2DArray uDecals;
// px, py: steps of the place to the next pixels
void applyDecals(inout Surface s, vec3 wp, vec3 px, vec3 py, vec3 N0){
    ivec3 b = blockOf(wp);
    for (int k = 0; k < b.z; k++) {
        int at = uBlockAt.w + 6 * blockEntry(b.x + b.y + k);
        vec4 r = blockTexel(at), u = blockTexel(at + 1), o = blockTexel(at + 2);
        vec3 p = vec3(dot(r.xyz, wp) + r.w, dot(u.xyz, wp) + u.w, dot(o.xyz, wp) + o.w);
        if (any(greaterThan(abs(p), vec3(0.5)))) continue;
        vec4 f = blockTexel(at + 4);
        if (!sharesLayer(blockTexel(at + 5).xy)) continue;
        float a = f.x * clamp((0.5 - abs(p.z)) * f.y, 0.0, 1.0) * clamp(dot(N0, normalize(o.xyz)) * f.z + f.w, 0.0, 1.0);
        if (a <= 0.0) continue;
        vec4 l = blockTexel(at + 3);
        vec2 uv = vec2(p.x + 0.5, 0.5 - p.y), dx = vec2(dot(r.xyz, px), -dot(u.xyz, px)), dy = vec2(dot(r.xyz, py), -dot(u.xyz, py));
        if (l.w >= 0.0) a *= textureGrad(uDecals, vec3(uv, l.w), dx, dy).a;
        if (l.x >= 0.0) s.color = mix(s.color, toLinear(textureGrad(uDecals, vec3(uv, l.x), dx, dy).rgb), a);
        if (l.y >= 0.0) {
            vec3 m = textureGrad(uDecals, vec3(uv, l.y), dx, dy).rgb * 2.0 - 1.0;
            vec3 T = unit(r.xyz - N0 * dot(N0, r.xyz), r.xyz), B = unit(u.xyz - N0 * dot(N0, u.xyz), u.xyz);
            s.normal = unit(mix(s.normal, unit(T * m.x + B * m.y + N0 * m.z, N0), a), N0);
        }
        if (l.z >= 0.0) {
            vec3 m = textureGrad(uDecals, vec3(uv, l.z), dx, dy).rgb;
            s.occlusion = mix(s.occlusion, m.r, a); s.roughness = mix(s.roughness, m.g, a); s.metal = mix(s.metal, m.b, a);
        }
    }
}
