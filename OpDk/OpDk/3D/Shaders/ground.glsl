// layers of a terrain, the strongest of a pixel are read
in vec3 vGround; in vec3 vGroundN;      // in the space of the map
uniform mat4 uModel;
uniform sampler2DArray uGrColor, uGrNormal, uGrOrm, uGrWeights;
float groundRamp(vec4 r, float v){ return clamp(v * r.x + r.y, 0.0, 1.0) * clamp(v * r.z + r.w, 0.0, 1.0); }
int groundFlags(int i){ return int(grLook[i].z + 0.5); }
struct GroundTexel { vec3 color; vec3 bump; vec4 orm; };
// planes: share of the view along x, y and z
GroundTexel groundRead(int i, vec3 planes, vec3 p, vec3 px, vec3 py){
    GroundTexel t = GroundTexel(vec3(0.0), vec3(0.0), vec4(0.0));
    for (int a = 0; a < 3; a++) {
        float w = a == 0 ? planes.x : (a == 1 ? planes.y : planes.z);
        if (w <= 0.0) continue;
        vec2 uv, dx, dy; vec3 T = vec3(1.0, 0.0, 0.0), B = vec3(0.0, 1.0, 0.0);
        if (a == 0) { uv = vec2(p.z, -p.y); dx = vec2(px.z, -px.y); dy = vec2(py.z, -py.y); T = vec3(0.0, 0.0, 1.0); }
        else if (a == 1) { uv = p.xz; dx = px.xz; dy = py.xz; B = vec3(0.0, 0.0, -1.0); }
        else { uv = vec2(p.x, -p.y); dx = vec2(px.x, -px.y); dy = vec2(py.x, -py.y); }
        float k = grMap[i].x; uv *= k; dx *= k; dy *= k;
        vec3 c = vec3(1.0); vec4 o = vec4(1.0);
        if (grMap[i].y >= 0.0) { c = textureGrad(uGrColor, vec3(uv, grMap[i].y), dx, dy).rgb; if (grMore.w > 0.5) c = toLinear(c); }
        if (grMap[i].z >= 0.0) { vec2 m = textureGrad(uGrNormal, vec3(uv, grMap[i].z), dx, dy).xy * 2.0 - 1.0; t.bump += w * (T * m.x * mCoat.w + B * m.y * mEmis.w); }
        if (grMap[i].w >= 0.0) o = textureGrad(uGrOrm, vec3(uv, grMap[i].w), dx, dy);
        t.color += w * c; t.orm += w * o;
    }
    return t;
}
// N0: normal in the world
void applyGround(inout Surface s, vec3 N0){
    vec3 p = vGround, px = dFdx(p), py = dFdy(p), n = unit(vGroundN, vec3(0.0, 1.0, 0.0));
    int count = int(grUse.y), maps = int(grMore.z);
    vec4 map[2]; map[0] = vec4(0.0); map[1] = vec4(0.0);
    vec2 at = p.xz * grGrid.yz, ax = px.xz * grGrid.yz, ay = py.xz * grGrid.yz;
    for (int i = 0; i < maps; i++) map[i] = textureGrad(uGrWeights, vec3(at, float(i)), ax, ay);

    // share of every layer
    float w[8]; float sum = 0.0, left = 1.0, slope = degrees(acos(clamp(n.y, -1.0, 1.0))); int first = -1;
    for (int i = 0; i < count; i++) {
        int c = int(grLook[i].w + 0.5);
        bool rule = (groundFlags(i) & 2) != 0;
        w[i] = grLook[i].w < 0.0 ? (rule ? 1.0 : 0.0) : map[c >> 2][c & 3];
        if (!rule) { sum += w[i]; if (first < 0) first = i; }
    }
    for (int i = count - 1; i >= 0; i--) {
        if ((groundFlags(i) & 2) == 0) { w[i] = sum > 0.0 ? w[i] / sum * left : 0.0; continue; }
        float k = groundRamp(grSlope[i], slope) * groundRamp(grTall[i], p.y) * w[i];
        w[i] = left * k; left *= 1.0 - k;
    }
    if (sum <= 0.0) w[max(first, 0)] += left;

    // the strongest four
    ivec4 id = ivec4(0); vec4 k = vec4(0.0); float next = 0.0;
    for (int i = 0; i < count; i++) {
        float v = w[i];
        if (v > k.x) { next = k.w; k = vec4(v, k.xyz); id = ivec4(i, id.xyz); }
        else if (v > k.y) { next = k.w; k = vec4(k.x, v, k.yz); id = ivec4(id.x, i, id.yz); }
        else if (v > k.z) { next = k.w; k = vec4(k.xy, v, k.z); id = ivec4(id.xy, i, id.z); }
        else if (v > k.w) { next = k.w; k.w = v; id.w = i; }
        else next = max(next, v);
    }
    int reads = int(grUse.z);
    if (reads < 4) { next = k.w; k.w = 0.0; }
    if (reads < 3) { next = k.z; k.z = 0.0; }
    if (reads < 2) { next = 0.0; k.y = 0.0; }
    // a layer comes and goes without a jump
    k = k.x > next ? max(k - next, 0.0) : vec4(1.0, 0.0, 0.0, 0.0);
    k /= k.x + k.y + k.z + k.w;

    vec3 side = abs(n);
    side -= min(side.x, min(side.y, side.z)); side *= side; side /= max(side.x + side.y + side.z, 1e-6);
    side *= step(0.02, side); side /= max(side.x + side.y + side.z, 1e-6);

    GroundTexel t[4]; vec4 q = vec4(0.0);
    for (int j = 0; j < 4; j++) {
        t[j] = GroundTexel(vec3(0.0), vec3(0.0), vec4(0.0));
        if (k[j] <= 0.0) continue;
        int i = id[j], flags = groundFlags(i);
        t[j] = groundRead(i, (flags & 1) != 0 ? side : vec3(0.0, 1.0, 0.0), p, px, py);
        q[j] = k[j] * (((flags & 4) != 0 ? t[j].orm.a : 0.5) + 0.02);
    }
    q = max(q - max(q.x, max(q.y, max(q.z, q.w))) * (1.0 - max(grUse.w, 0.02)), 0.0);
    q /= q.x + q.y + q.z + q.w;

    vec3 color = vec3(0.0), orm = vec3(0.0), bump = vec3(0.0);
    for (int j = 0; j < 4; j++) {
        if (q[j] <= 0.0) continue;
        int i = id[j];
        color += q[j] * t[j].color * grTint[i].rgb;
        orm += q[j] * vec3(t[j].orm.r, t[j].orm.g * grLook[i].x, t[j].orm.b * grLook[i].y);
        bump += q[j] * t[j].bump * grTint[i].w;
    }
    s.color *= color; s.occlusion *= 1.0 + mPbr.z * (orm.r - 1.0); s.roughness *= orm.g; s.metal = orm.b;
    vec3 d = normalize(uModel[0].xyz) * bump.x + normalize(uModel[1].xyz) * bump.y + normalize(uModel[2].xyz) * bump.z;
    s.normal = unit(N0 * sqrt(max(1.0 - dot(bump, bump), 0.01)) + d - N0 * dot(N0, d), N0);
}
