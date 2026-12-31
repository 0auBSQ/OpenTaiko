
// grass cards around the player (#version and SHADOWS added by the engine)
precision highp float;
layout(location=0) in vec4 aI;        // x, z, r1, r2
uniform vec3 uCam, uR, uU, uF;
uniform float uSx, uSy, uA, uB, uTime;
uniform vec2 uW;             // clip w: 1 0 perspective, 0 1 orthographic
uniform vec3 uSide;           // uR without the camera's roll
uniform vec3 uRoots;
uniform bool uBounds;
uniform vec4 uMargin[16];
uniform float uPad;
#ifdef ROOT_LIGHT
flat out vec4 vFill;
uniform float uFogStart;
#endif
out vec4 vSoil;
out vec3 vPoint, vGroundNormal;
uniform vec4 uVegetation;    // gusts, unused, held flutter, clusters
uniform vec4 uTile;       // focus x, z, tile size, 1 / map size
uniform vec4 uField;      // last column, last row, 1 / cell size, ground uv per unit
uniform vec4 uSplatP;     // 1 / splat x, z, min weight, max slope
uniform vec4 uP[12];      // 0 density, 1 range, 2 size, 3 wind, 4 wind2, 5 kind, 6 atlas, 7 tip, 8 dry, 9 ground,
                          // 10 layer densities, 11 straw
uniform vec4 uCell[16];   // card width, height (world units)
uniform vec3 uAvgGround;
uniform vec4 uTerr[6];
uniform vec3 uSunDir, uSunCol, uAmb;
uniform int uNumLights; uniform vec4 uLightPosR[64]; uniform vec3 uLightCol[64];
uniform highp sampler2D uLightGrid;   // light index + 1 per slot, 0 ends
uniform vec4 uLightGridXf;            // corner x, z, cells per unit, cells per side (0 = off)
uniform int uLightGlobal;             // leading unranged lights
int lightSlots(vec3 wp, out vec4 ga, out vec4 gb){
    ga = vec4(0.0); gb = vec4(0.0);
    if (uLightGridXf.w <= 0.0) return uNumLights;
    int n = int(uLightGridXf.w);
    ivec2 c = ivec2(floor((wp.xz - uLightGridXf.xy) * uLightGridXf.z));
    if (c.x < 0 || c.y < 0 || c.x >= n || c.y >= n) return uLightGlobal;
    ga = texelFetch(uLightGrid, c, 0) * 255.0;
    if (ga.x < 0.5) return uLightGlobal;
    if (ga.w > 0.5) gb = texelFetch(uLightGrid, ivec2(c.x, c.y + n), 0) * 255.0;   // slots 4..7
    return uLightGlobal + 8;
}
// -1: no more
int lightOf(int k, vec4 ga, vec4 gb){
    if (uLightGridXf.w <= 0.0 || k < uLightGlobal) return k;
    int j = k - uLightGlobal;
    float v = j == 0 ? ga.x : j == 1 ? ga.y : j == 2 ? ga.z : j == 3 ? ga.w : j == 4 ? gb.x : j == 5 ? gb.y : j == 6 ? gb.z : gb.w;
    return int(v + 0.5) - 1;
}
uniform highp sampler2D uHeight;
uniform sampler2D uSplat, uGround, uTintMap, uMask;
#ifdef SHADOWS
uniform mat4 uLightVP;
uniform vec3 uShadowF;
out vec3 vSun;            // sun light, its shadow map taken per pixel
out vec3 vShadowP;        // shadow map uv, biased depth
#endif
out vec2 vUV; out vec3 vCol; out vec3 vLight; out vec4 vMisc; out float vCamZ;   // vMisc: card height, gust, flower, dry share
out vec3 vFog;
uniform vec3 uFogCol;
uniform vec4 uFogSky[6];      // 0 horizon, 1 zenith, 2 below, 3 glow, 4 glow dir, 5 high ground
vec3 fogColor(vec3 wp){
    if (uFogSky[0].w <= 0.0) return uFogCol;
    vec3 d = normalize(wp - uCam);
    vec3 c = mix(uFogSky[0].rgb, uFogSky[1].rgb, 1.0 - exp(-max(d.y, 0.0) * uFogSky[1].w));
    c = mix(uFogSky[2].rgb, c, smoothstep(-uFogSky[2].w, uFogSky[2].w, d.y));
    float g = max(dot(d.xz / max(length(d.xz), 1e-4), uFogSky[4].xz), 0.0);
    return c + uFogSky[3].rgb * (pow(g, uFogSky[3].w) * exp(-abs(d.y) * uFogSky[4].w));
}
const mat2 ROT = mat2(0.80, 0.60, -0.60, 0.80);
float hash(vec2 p){ return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float vnoise(vec2 p){
    vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}
// on the terrain mesh's two triangles per cell; n: that triangle's normal
float groundY(vec2 xz, out float slope, out vec3 n){
    vec2 f = clamp(xz * uField.z, vec2(0.0), uField.xy - 0.001);
    vec2 i = floor(f), t = f - i;
    ivec2 c = ivec2(i);
    float h00 = texelFetch(uHeight, c, 0).r, h11 = texelFetch(uHeight, c + ivec2(1, 1), 0).r;
    float h10 = texelFetch(uHeight, c + ivec2(1, 0), 0).r, h01 = texelFetch(uHeight, c + ivec2(0, 1), 0).r;
    slope = max(abs(h10 - h00), max(abs(h01 - h00), abs(h11 - h00))) * uField.z;
    vec2 g = (t.y >= t.x ? vec2(h11 - h01, h01 - h00) : vec2(h10 - h00, h11 - h10)) * uField.z;
    n = normalize(vec3(-g.x, 1.0, -g.y));
    return t.y >= t.x ? h00 + (h11 - h01) * t.x + (h01 - h00) * t.y : h00 + (h10 - h00) * t.x + (h11 - h10) * t.y;
}
void skipCard(){
    vSoil = vec4(0.0);
    gl_Position = vec4(2.0, 2.0, 2.0, 1.0); vUV = vec2(0.0); vCol = vec3(0.0); vLight = vec3(0.0); vMisc = vec4(0.0); vCamZ = 0.0; vFog = vec3(0.0);
#ifdef SHADOWS
    vSun = vec3(0.0); vShadowP = vec3(0.0);
#endif
}
// style globals
void styleCluster(float r1, float r2, float r3, float r4, inout vec2 xz){
}
void styleWind(vec2 xz, vec2 wd, float r2, float r3, float r4, out float gust, out float sway){
        vec2 wq = xz - wd * (uTime * uP[4].x);
        gust = vnoise(wq / max(uP[3].w, 1.0)) * 0.7 + vnoise(wq / max(uP[3].w * 0.37, 1.0) + 5.0) * 0.3;
        sway = (gust - 0.35) * uP[3].z + sin(uTime * (2.2 + r3 * 1.6) + r2 * 40.0) * uP[4].y;
}
void styleDensity(vec2 xz, float dist, float gw, float pn, inout float dens){

}
void styleCardSun(vec3 wp, vec3 gn, float sh, inout float gust, inout float diffuse){
    if (uRoots.x > .5) vCol = gn;
#ifdef ROOT_LIGHT
    vFill = vec4(0.);
#endif
}
void main(){
    float S = uTile.z;
    vec2 xz = uTile.xy + mod(aI.xy - uTile.xy + 0.5 * S, S) - 0.5 * S;
    float r1 = aI.z, r2 = aI.w;
    float r3 = fract(r2 * 61.37), r4 = fract(r2 * 157.31), r5 = fract(r1 * 97.13 + r2 * 31.7);
    float dist = length(xz - uTile.xy);
    float thr = 1.0 - smoothstep(uP[1].x, uP[1].y, dist);
    if (uBounds && uVegetation.w > .5 && thr <= r1){ skipCard(); return; }
    float slope; vec3 gn; float gy = groundY(xz, slope, gn);
    vec4 sw = textureLod(uSplat, xz * uSplatP.xy, 0.0);
    float gw = dot(sw, uP[10]) / max(sw.r + sw.g + sw.b + sw.a, 1e-4);   // layer densities
    vec4 mk = textureLod(uMask, xz * uTile.w, 0.0);
    vec3 mask = mk.rgb * 2.0;
    float present = smoothstep(uSplatP.z, min(uSplatP.z + 0.3, 1.0), gw) * (1.0 - smoothstep(uSplatP.w * 0.7, uSplatP.w, slope));
    if (uBounds && (present <= 0.0 || mask.r <= 0.0)){ skipCard(); return; }
    float ps = max(uP[0].w, 1.0);
    float pn = vnoise(xz / ps) * 0.6 + vnoise(xz / (ps * 0.34) + 17.0) * 0.4;
    // density over 1 fills the sparse patches
    float dens = present * min(mask.r, 1.0) * mix(uP[0].z, 1.0, smoothstep(0.30, 0.62, pn)) * max(gw, 1.0);
    styleDensity(xz,dist,gw,pn,dens);
    float k = clamp((thr * dens - r1) * 5.0, 0.0, 1.0);
    vSoil = vec4(0.0);
    if (k <= 0.0){ skipCard(); return; }
    if (uVegetation.w > .5){
        styleCluster(r1,r2,r3,r4,xz);
        gy = groundY(xz,slope,gn);
    }
    float fl = uP[5].x * mask.g * mk.a * (0.25 + 2.2 * smoothstep(0.50, 0.80, vnoise(xz / max(uP[5].y, 1.0) + 31.0)));
    bool flower = r3 < fl && uP[6].w > 0.5;
    float cell = flower ? uP[6].z + floor(r4 * uP[6].w) : floor(r4 * uP[6].z);
    vec2 cs = uCell[int(cell)].xy;
    float edgeK = mix(0.55, 1.0, smoothstep(uSplatP.z, min(uSplatP.z + 0.45, 1.0), gw));
    float grow = edgeK * (0.45 + 0.55 * k);   // rim tufts smaller, not flatter
    float w = cs.x * mix(uP[2].x, uP[2].y, r5) * grow;
    float h = cs.y * mix(uP[2].z, uP[2].w, fract(r5 * 7.77)) * mask.b * grow;
    float yaw = (r3 - 0.5) * 1.2;
    vec2 rh = normalize(uSide.xz + vec2(1e-5, 0.0));
    float cy = cos(yaw), sy = sin(yaw);
    vec3 right = vec3(rh.x * cy - rh.y * sy, 0.0, rh.x * sy + rh.y * cy);
    vec3 level = uR == uSide ? uU : uU * dot(uR, uSide) - uR * dot(uU, uSide);   // uU without the roll
    vec3 up = normalize(mix(vec3(0.0, 1.0, 0.0), level, uP[1].z));
    vec2 wd = uP[3].xy;
    float gust, sway;
    styleWind(xz,wd,r2,r3,r4,gust,sway);
    if (uBounds){
        // bounding sphere of the bent card, shared by all four corners
        vec3 stem = (up + vec3(wd.x,0.0,wd.y)*sway)*h;
        vec3 mid = vec3(xz.x,gy-.03,xz.y) + stem*.5 - uCam;
        float radius = .5*(abs(w)+length(stem))+.01;
        vec2 extent = (abs(vec2(dot(mid,uR),dot(mid,uU)))-radius)*abs(vec2(uSx,uSy));
        if (max(extent.x,extent.y) > uW.x*(dot(mid,uF)+radius)+uW.y){ skipCard(); return; }
    }
    float cx = float(gl_VertexID & 1), ct = float(gl_VertexID >> 1);
    bool flip = fract(r5 * 3.3) > 0.5;
    if (uPad > 0.0){
        // leave room for the filtered mip at the far edge
        float farZ = dot(vec3(xz.x, gy - 0.03, xz.y) - uCam,uF) + w + h * (1.0 + abs(sway));
        vec4 margin = uMargin[int(cell)];
        margin = max(vec4(0.),margin-((uW.x*max(farZ,0.0)+uW.y)*uPad)/max(vec2(.001),vec2(w,h)).xyxy);
        if (flip) margin.xz = margin.zx;
        cx = mix(margin.x,1.0-margin.z,cx);
        ct = mix(max(.05,margin.y),1.0-margin.w,ct);
    }
    vec3 wp = vec3(xz.x, gy - 0.03, xz.y) + right * ((cx - 0.5) * w) + up * (ct * h) + vec3(wd.x, 0.0, wd.y) * (sway * h * ct);
    float cols = uP[6].x, rows = uP[6].y;
    float col = mod(cell, cols), row = floor(cell / cols);
    float u = flip ? 1.0 - cx : cx;
    vUV = vec2((col + u) / cols, (row + 1.0 - ct) / rows);
    vCol = vec3(0.0);
    if (uP[8].w != 1.0 || uRoots.x > .5){
        vec2 luv = xz * uField.w;
        vec3 g1 = textureLod(uGround, luv, 3.0).rgb;
        vec3 g2 = textureLod(uGround, ROT * luv * uP[9].z, 1.0).rgb;
        vec3 ground = g1 * mix(vec3(1.0), clamp(g2 / max(uAvgGround, vec3(0.04)), 0.65, 1.4), uP[9].w);
        ground *= mix(vec3(1.0), textureLod(uTintMap, xz * uTile.w, 0.0).rgb * 2.0, uTerr[1].y);
        vSoil = vec4(ground,1.0);
        if (!uBounds || uRoots.x <= .5){
            float dry = smoothstep(0.55, 0.85, vnoise(xz / max(uP[5].z, 1.0) + 71.0)) * uP[5].w;
            vCol = ground * mix(vec3(1.0), uP[8].rgb, dry) * (0.90 + 0.20 * r5);
        }
    }
    float sh = 1.0;
    if (uTerr[5].x > 0.0){
        vec2 cp = (xz + uTerr[5].zw * uTime) / max(uTerr[5].y, 1.0);
        float cn = vnoise(cp) * 0.65 + vnoise(cp * 2.3 + 7.1) * 0.35;
        sh *= 1.0 - uTerr[5].x * smoothstep(0.42, 0.72, cn);
    }
    float diffuse = max(uSunDir.y, 0.0);
    styleCardSun(wp,gn,sh,gust,diffuse);
    vSoil.w = sh;
    vec3 sun = diffuse * uSunCol * sh;
#ifdef SHADOWS
    // the ground's sample: normal offset and slope bias of terrain.frag, light space linear across the card
    float facing = clamp(dot(gn,uSunDir),0.0,1.0);
    float incline = sqrt(1.0-facing*facing);
    float offset = uShadowF.z > 0.0 ? uShadowF.z*(.28+incline*(.86+.76*uShadowF.x)) : .10;
    vec4 lp = uLightVP * vec4(wp + gn * offset, 1.0);
    vShadowP = lp.xyz / lp.w * 0.5 + 0.5;
    vShadowP.z -= uShadowF.z > 0.0 ? uShadowF.z*(.19+.34*incline)/260.0 : max(0.00012, 0.0006 * (1.0 - max(dot(gn, uSunDir), 0.0)));
    vSun = sun; sun = vec3(0.0);
#endif
    vec3 l = uAmb * uTerr[3].rgb + sun;
    if (uRoots.x > .5) l = vec3(0.0);
    vec4 ga, gb; int ns = lightSlots(wp, ga, gb);
    for (int k = 0; k < ns; k++){
        int i = lightOf(k, ga, gb); if (i < 0) break;
        vec3 dp = uLightPosR[i].xyz - wp; float range = uLightPosR[i].w;
        float d2 = dot(dp, dp);
#ifdef LINEAR_LIGHT
        if (range > 0.0){
            if (d2 >= range * range) continue;
            float q = 0.35 + 0.65 * max(dp.y * inversesqrt(max(d2, 1e-6)), 0.0);
            l += uLightCol[i] * (lightFall(d2, range) * q * q);
        } else l += uLightCol[i] * (0.33 / (d2 + 1.0));
#else
        if (range > 0.0){
            if (d2 >= range * range) continue;
            float dl = max(sqrt(d2), 1e-4); float f = 1.0 - dl / range;
            l += uLightCol[i] * (f * f * (0.35 + 0.65 * max(dp.y / dl, 0.0)));
        } else l += uLightCol[i] * (0.6 / (d2 + 1.0));
#endif
    }
    vLight = l;
    vPoint = wp; vGroundNormal = gn;
    vMisc = vec4(ct, gust, flower ? 1.0 : 0.0, 1.0 - mk.a);
    vec3 r = wp - uCam;
    float px = dot(r, uR), py = dot(r, uU), pz = dot(r, uF);
    vCamZ = pz;
#ifdef ROOT_LIGHT
    vFog = pz + abs(w) + h*(1.0+abs(sway)*length(wd)) + .01 < uFogStart ? vec3(0.0) : fogColor(wp);
#else
    vFog = fogColor(wp);
#endif
    gl_Position = vec4(px * uSx, py * uSy, uA * pz + uB, uW.x * pz + uW.y);
}
