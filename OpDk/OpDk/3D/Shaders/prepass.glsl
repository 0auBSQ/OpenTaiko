layout(location=0) out vec4 oNormal;   // world normal, 12 bits per axis; roughness
layout(location=1) out vec4 oMotion;   // uv step since the last frame, camera depth
layout(location=2) out vec4 oId;
uniform vec4 uObjId;
#ifdef INSTANCED
flat in float vObjId;
#endif
#ifdef MOTION
in vec3 vWas; in vec3 vNow;   // clip x, y, w
#endif
vec3 packNormal(vec3 n){
    n /= abs(n.x) + abs(n.y) + abs(n.z);
    vec2 e = n.z >= 0.0 ? n.xy : (1.0 - abs(n.yx)) * vec2(n.x >= 0.0 ? 1.0 : -1.0, n.y >= 0.0 ? 1.0 : -1.0);
    vec2 q = floor(clamp(e * 0.5 + 0.5, 0.0, 1.0) * 4095.0 + 0.5), h = floor(q / 256.0);
    return vec3(q - h * 256.0, h.x + h.y * 16.0) / 255.0;
}
void prepassOut(vec3 n, float rough, float z){
    oNormal = vec4(packNormal(n), clamp(rough, 0.0, 1.0));
#ifdef INSTANCED
    oId = vec4(mod(floor(vObjId / vec3(1.0, 256.0, 65536.0)), 256.0) / 255.0, 1.0);
#else
    oId = uObjId;
#endif
    vec2 m = vec2(0.0);
#ifdef MOTION
    if (vWas.z > 1e-4 && vNow.z > 1e-4) m = (vNow.xy / vNow.z - vWas.xy / vWas.z) * 0.5;
#endif
    oMotion = vec4(m, z, 1.0);
}
