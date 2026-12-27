// above 0: the share of pixels to keep, below 0: the other pixels
flat in float vFade;
bool faded(){
    float n = fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715))));
    return vFade > 0.0 ? n >= vFade : vFade < 0.0 && n < -vFade;
}
