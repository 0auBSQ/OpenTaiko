#version 300 es
// SGSR 1 edge upscale, altered: OpenGL ES 3.0, integer texel reads, alpha kept
// Copyright (c) 2025, Qualcomm Innovation Center, Inc. All rights reserved.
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
uniform highp sampler2D uTex;
uniform vec2 uSize, uRes;   // source and target pixels
uniform float uSharp;       // 0 to 4
out vec4 frag;

const float THRESHOLD = 8.0 / 255.0;

float at(ivec2 p){ return texelFetch(uTex, clamp(p, ivec2(0), ivec2(uSize) - 1), 0).g; }
// the four texels around the corner n, in textureGather's order
vec4 gather(ivec2 n){
    ivec2 p = n - 1;
    return vec4(at(p + ivec2(0, 1)), at(p + ivec2(1, 1)), at(p + ivec2(1, 0)), at(p));
}
float fastLanczos2(float x){
    float wA = x - 4.0;
    float wB = x * wA - wA;
    wA *= wA;
    return wB * wA;
}
vec2 weightY(float dx, float dy, float c, float std){
    float x = (dx * dx + dy * dy) * 0.55 + clamp(abs(c) * std, 0.0, 1.0);
    float w = fastLanczos2(x);
    return vec2(w, w * c);
}
void main(){
    vec2 uv = gl_FragCoord.xy / uRes;
    vec4 color = textureLod(uTex, uv, 0.0);
    frag = color;
    vec2 imgCoord = uv * uSize + vec2(-0.5, 0.5);
    vec2 corner = floor(imgCoord), pl = imgCoord - corner;
    ivec2 n = ivec2(corner);
    vec4 left = gather(n);
    if (abs(left.z - left.y) + abs(color.g - left.y) + abs(color.g - left.z) <= THRESHOLD) return;

    n.x += 1;
    vec4 right = gather(n + ivec2(1, 0));
    vec4 upDown = vec4(gather(n + ivec2(0, -1)).wz, gather(n + ivec2(0, 1)).yx);
    float mean = (left.y + left.z + right.x + right.w) * 0.25;
    left -= mean; right -= mean; upDown -= mean;
    float centre = color.g - mean;
    float sum = dot(abs(left) + abs(right) + abs(upDown), vec4(1.0));
    float std = 2.181818 / max(sum, 1e-5);

    vec2 aWY = weightY(pl.x, pl.y + 1.0, upDown.x, std);
    aWY += weightY(pl.x - 1.0, pl.y + 1.0, upDown.y, std);
    aWY += weightY(pl.x - 1.0, pl.y - 2.0, upDown.z, std);
    aWY += weightY(pl.x, pl.y - 2.0, upDown.w, std);
    aWY += weightY(pl.x + 1.0, pl.y - 1.0, left.x, std);
    aWY += weightY(pl.x, pl.y - 1.0, left.y, std);
    aWY += weightY(pl.x, pl.y, left.z, std);
    aWY += weightY(pl.x + 1.0, pl.y, left.w, std);
    aWY += weightY(pl.x - 1.0, pl.y - 1.0, right.x, std);
    aWY += weightY(pl.x - 2.0, pl.y - 1.0, right.y, std);
    aWY += weightY(pl.x - 2.0, pl.y, right.z, std);
    aWY += weightY(pl.x - 1.0, pl.y, right.w, std);

    float maxY = max(max(left.y, left.z), max(right.x, right.w));
    float minY = min(min(left.y, left.z), min(right.x, right.w));
    float finalY = clamp(uSharp * aWY.y / aWY.x, minY, maxY);
    float delta = clamp(finalY - centre, -23.0 / 255.0, 23.0 / 255.0);
    frag = vec4(clamp(color.rgb + delta, 0.0, 1.0), color.a);
}
