#ifdef SHINE
uniform highp sampler2DArray uScreen;   // layer 0: r ambient occlusion, g contact shadow; 1: reflected light, share
vec4 screenTexel(int layer){ return texelFetch(uScreen, ivec3(min(ivec2(gl_FragCoord.xy), textureSize(uScreen, 0).xy - 1), layer), 0); }
vec4 screenShine(){ return screenTexel(1); }
#else
uniform highp sampler2D uScreen;   // r ambient occlusion, g contact shadow
vec4 screenTexel(int layer){ return texelFetch(uScreen, min(ivec2(gl_FragCoord.xy), textureSize(uScreen, 0) - 1), 0); }
#endif
uniform vec2 uScreenUse;           // how much of each
vec2 gScreen = vec2(1.0);
vec2 screenLight(){ return mix(vec2(1.0), screenTexel(0).rg, uScreenUse); }
