// the surface normal in a texel of the input "normal"
vec3 surfaceNormal(vec4 c){
    vec3 b = floor(c.rgb * 255.0 + 0.5);
    float y = floor(b.z / 16.0);
    vec2 e = vec2(b.x + (b.z - y * 16.0) * 256.0, b.y + y * 256.0) / 2047.5 - 1.0;
    vec3 n = vec3(e, 1.0 - abs(e.x) - abs(e.y));
    if (n.z < 0.0) n.xy = (1.0 - abs(e.yx)) * vec2(e.x >= 0.0 ? 1.0 : -1.0, e.y >= 0.0 ? 1.0 : -1.0);
    return normalize(n);
}
