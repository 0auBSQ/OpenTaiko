#ifdef CASCADES
//#cascade
float sunShadow(vec3 wp, vec3 N){ return uShadowOn < 0.5 ? 1.0 : cascadeShadow(wp, N, uSunDir); }
#else
uniform highp sampler2DShadow uShadowCmp;
float sunShadow(vec3 wp, vec3 N){
    if (uShadowOn < 0.5) return 1.0;
    float facing = clamp(dot(N, uSunDir), 0.0, 1.0), slope = sqrt(1.0 - facing * facing);
    float offset = uShadowF.z > 0.0 ? uShadowF.z * (0.28 + slope * (0.86 + 0.76 * uShadowF.x)) : 0.10;
    vec3 p = (uLightVP * vec4(wp + N * offset, 1.0)).xyz * 0.5 + 0.5;
    vec2 e = abs(p.xy * 2.0 - 1.0);
    float edge = max(e.x, e.y);
    if (p.z > 1.0 || edge >= 1.0) return 1.0;
    float t = p.z - (uShadowF.z > 0.0 ? uShadowF.z * (0.19 + 0.34 * slope) / 260.0 : max(0.00012, 0.0006 * (1.0 - facing)));
    float r = max(uShadowF.x, 1.0) * uShadowTexel;
    float sh = textureLod(uShadowCmp, vec3(p.xy + vec2(-0.75, -0.25) * r, t), 0.0)
             + textureLod(uShadowCmp, vec3(p.xy + vec2( 0.25, -0.75) * r, t), 0.0)
             + textureLod(uShadowCmp, vec3(p.xy + vec2( 0.75,  0.25) * r, t), 0.0)
             + textureLod(uShadowCmp, vec3(p.xy + vec2(-0.25,  0.75) * r, t), 0.0);
    float fade = uShadowF.y > 0.0 ? clamp((edge - 1.0 + uShadowF.y) / uShadowF.y, 0.0, 1.0) : 0.0;
    return mix(sh * 0.25, 1.0, fade);
}
#endif
