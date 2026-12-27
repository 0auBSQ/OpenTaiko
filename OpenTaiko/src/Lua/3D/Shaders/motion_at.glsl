// uv step of the texel p with the depth d since the last frame
// late: drawn after the prepass, moved by the camera alone
vec2 stepAt(ivec2 p, float d, out bool late){
    vec4 m = texelFetch(uMotion, p, 0);
    float z = d >= 1.0 ? 1e5 : cameraDepth(d);
    late = d < 1.0 && (m.z <= 0.0 || z < m.z * 0.99 - 0.02);
    if (!late) return m.xy;
    vec2 at = (vec2(p) + 0.5) / uView.xy * 2.0 - 1.0 - uWasView[4].xy, xy = at / uProj.xy * (uView.z > 0.5 ? 1.0 : z);
    vec3 r = uCam + uR * xy.x + uU * xy.y + uF * z - uWasView[0].xyz;
    float w = uView.z > 0.5 ? 1.0 : dot(r, uWasView[3].xyz);
    return w > 1e-4 ? (at - vec2(dot(r, uWasView[1].xyz) * uWasView[1].w, dot(r, uWasView[2].xyz) * uWasView[2].w) / w) * 0.5 : vec2(0.0);
}
