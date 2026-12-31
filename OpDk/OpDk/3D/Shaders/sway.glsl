// wind, and points that push plants aside
void sway(inout vec3 world, vec3 normal){
    vec3 root = iPlant0.xyz;
    float tall = max(uScSway.z * plantSize, 1e-4), bend = clamp((world.y - root.y) / tall, 0.0, 1.0), leaf = 1.0;
    if (uScSway.w > 0.5) { bend = aColor.r; leaf = aColor.g; } else bend *= bend;
    if (uScWind.z > 0.0) {
        float t = uTime * uScWind.w, own = iPlant2.w * 6.2831853, gust = sin(dot(root.xz, uScWind.xy) * 0.35 - t * 1.7) * 0.5 + 0.5;
        float lean = min(uScWind.z * (0.3 + uScSway.x * gust * gust + 0.2 * sin(t * 2.3 + own)) * 0.6, 0.9) * bend;
        vec3 at = (world - root) * (4.0 / tall);
        world.xz += uScWind.xy * (lean * tall); world.y -= lean * lean * 0.5 * tall;
        world += normal * (sin(t * 9.0 + own + at.x + at.y + at.z) * min(uScWind.z * uScSway.y, 2.0) * leaf * bend * 0.04 * tall);
    }
    int points = int(uScEnd.w + 0.5);
    for (int i = 0; i < 16; i++) {
        if (i >= points) break;
        vec4 p = uScPoint[i];
#ifdef MOTION
        if (gWas) p = uScWas[i];
#endif
        vec3 d = root - p.xyz; float l = length(d.xz);
        if (l >= p.w || abs(d.y) >= p.w * 2.0) continue;
        float push = 1.0 - l / p.w; push *= (2.0 - push) * bend * tall;
        world.xz += (l > 1e-4 ? d.xz / l : uScWind.xy) * (push * 0.8); world.y -= push * 0.6;
    }
}
