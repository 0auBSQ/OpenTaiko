// SGSR 2 depth clip, altered: OpenGL ES 3.0, slope of the surface allowed, nearest texel also given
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
// 1 at the edge of a nearer thing. spread: 1.37e-5 * tan(half the view angle) * diagonal in pixels
// depth step to the next texel on the same surface, 0 on a peak
float slopeAt(ivec2 p, ivec2 o, float d){
    float a = depthAt(p + o) - d, b = d - depthAt(p - o);
    return a * b <= 0.0 ? 0.0 : min(abs(a), abs(b));
}
float depthClip(ivec2 p, float spread, out ivec2 near, out float nearest){
    float q[4]; q[0] = 1.0; q[1] = 1.0; q[2] = 1.0; q[3] = 1.0;
    float inner = 1.0;
    near = p; nearest = 1.0;
    for (int y = -1; y <= 2; y++) for (int x = -1; x <= 2; x++) {
        ivec2 at = p + ivec2(x, y);
        float d = depthAt(at);
        int k = (x > 0 ? 1 : 0) + (y > 0 ? 2 : 0);
        q[k] = min(q[k], d);
        if (x >= 0 && x <= 1 && y >= 0 && y <= 1) inner = min(inner, d);
        if (x <= 1 && y <= 1 && d < nearest) { nearest = d; near = clamp(at, ivec2(0), ivec2(uView.xy) - 1); }
    }
    if (inner >= 1.0 - 1.0e-05) return 0.0;
    float apart = spread * (1.0 - inner) + 3.0 * (slopeAt(p, ivec2(1, 0), depthAt(p)) + slopeAt(p, ivec2(0, 1), depthAt(p))), w = 0.0;
    for (int k = 0; k < 4; k++) w += clamp(apart / (abs(inner - q[k]) + 1.19e-07), 0.0, 1.0);
    return clamp(1.0 - w * 0.25, 0.0, 1.0);
}
