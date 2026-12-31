#version 300 es
// SGSR 2 two pass upscale, altered: OpenGL ES 3.0, mask, alpha kept, last frames dropped outside the picture
// Copyright (c) 2024, Qualcomm Innovation Center, Inc. All rights reserved.
//
// Redistribution and use in source and binary forms, with or without
// modification, are permitted provided that the following conditions are met:
//
// 1. Redistributions of source code must retain the above copyright notice,
//    this list of conditions and the following disclaimer.
//
// 2. Redistributions in binary form must reproduce the above copyright notice,
//    this list of conditions and the following disclaimer in the documentation
//    and/or other materials provided with the distribution.
//
// 3. Neither the name of the copyright holder nor the names of its contributors
//    may be used to endorse or promote products derived from this software
//    without specific prior written permission.
//
// THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
// AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
// IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE
// ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE
// LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR
// CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF
// SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS
// INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN
// CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE)
// ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE
// POSSIBILITY OF SUCH DAMAGE.
precision highp float;
uniform highp sampler2D uTex, uMove, uLast;
uniform vec4 uSizes;         // source and target pixels
uniform vec4 uJitter;        // pixels, share of a last value out of reach, weight of the last frames (0 = start afresh)
uniform vec2 uGrow;          // widths, how far the reach goes at rest
out vec4 frag;
float fastLanczos(float base){
    float y = base - 1.0, y2 = y * y;
    return (0.75 * y + y2) * y2;
}
void main(){
    vec2 uv = gl_FragCoord.xy / uSizes.zw, there = clamp(uv + uJitter.xy / uSizes.xy, vec2(0.0), vec2(1.0));
    ivec2 last = ivec2(uSizes.xy) - 1, p = min(ivec2(there * uSizes.xy), last);
    vec4 mda = texelFetch(uMove, p, 0);
    vec2 motion = mda.xy * 2.0, old = uv - mda.xy;
    bool afresh = uJitter.w <= 0.0 || old.x < 0.0 || old.y < 0.0 || old.x > 1.0 || old.y > 1.0;
    float depthfactor = max(mda.z, mda.w);
    vec3 history = textureLod(uLast, clamp(old, vec2(0.0), vec2(1.0)), 0.0).rgb;

    // upsample, and the box of the colours around
    float biasmax = uGrow.x, biasmin = max(1.0, 0.3 + 0.3 * biasmax);
    float kernelbias = mix(biasmax, biasmin, 0.25 * depthfactor) * 0.5, kernelbias2 = kernelbias * kernelbias;
    float len = length(motion * uSizes.zw);
    float curvebias = mix(-2.0, -3.0, clamp(len * 0.02, 0.0, 1.0));
    vec2 off = vec2(p) + 0.5 - uJitter.xy - uv * uSizes.xy;
    vec4 up = vec4(0.0);
    vec3 centre = vec3(0.0), var = vec3(0.0), low = vec3(1e9), high = vec3(-1e9);
    float all = 0.0;
    for (int i = 0; i < 5; i++) {
        ivec2 o = i == 0 ? ivec2(0) : i == 1 ? ivec2(1, 0) : i == 2 ? ivec2(-1, 0) : i == 3 ? ivec2(0, 1) : ivec2(0, -1);
        vec3 c = texelFetch(uTex, clamp(p + o, ivec2(0), last), 0).rgb;
        vec2 d = off + vec2(o);
        float dd = dot(d, d), w = fastLanczos(clamp(dd * kernelbias2, 0.0, 1.0)), b = exp(dd * curvebias);
        up += vec4(c * w, w);
        low = min(low, c); high = max(high, c);
        centre += c * b; var += c * c * b; all += b;
    }
    centre /= all;
    var = sqrt(abs(var / all - centre * centre));
    if (afresh || up.w < 0.01) up = vec4(centre, 0.0);   // no texel near enough
    else up.rgb = clamp(up.rgb / up.w, low - 0.075, high + 0.075);
    if (afresh) { frag = vec4(max(up.rgb, vec3(0.0)), textureLod(uTex, there, 0.0).a); return; }   // uLast may hold anything
    up.w = max(up.w, 0.0) / 3.0;

    float share = min(1.0 - depthfactor, uJitter.w);
    share = min(share, mix(share, up.w * 10.0, clamp(10.0 * len, 0.0, 1.0)));
    share = min(share, mix(share, up.w, clamp(len * 0.05, 0.0, 1.0)));
    vec3 box = var * mix(uGrow.y, 1.0, max(depthfactor, clamp(len * 0.05, 0.0, 1.0)));
    high = min(high, centre + box); low = max(low, centre - box);
    vec3 held = clamp(history, low, high);
    float start = len > 0.05 || mda.w > 0.0 ? 0.0 : uJitter.z;
    float keep = any(greaterThan(low, history)) || any(greaterThan(history, high)) ? start : 1.0;
    history = mix(held, history, keep);
    share = mix(min(share, 0.1), share, keep);
    float alpha = clamp(up.w / max(1.192e-07, share + up.w), 0.0, 1.0);
    frag = vec4(max(mix(history, up.rgb, alpha), vec3(0.0)), textureLod(uTex, there, 0.0).a);
}
