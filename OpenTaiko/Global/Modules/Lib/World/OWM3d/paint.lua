local source = [=[
#version 300 es
precision highp float;
uniform highp sampler2D uDepth;
uniform highp sampler2D uTex;
uniform vec3 uProjection;
uniform vec3 uPaint;
uniform float uRoomInk;
out vec4 frag;

ivec2 last;
#ifdef PAINT_TAPS
vec2 pixel, centreUV;
vec4 tap(ivec2 p){
    return textureLod(uTex,(vec2(p)+.5)*pixel,0.);
}
float depthAt(ivec2 p){
    return textureLod(uDepth,(vec2(p)+.5)*pixel,0.).r;
}
vec3 colour(ivec2 p){
    return tap(p).rgb;
}
#else
float depthAt(ivec2 p){
    return texelFetch(uDepth, clamp(p, ivec2(0), last), 0).r;
}
vec3 colour(ivec2 p){
    return texelFetch(uTex, clamp(p, ivec2(0), last), 0).rgb;
}
#endif

float crease(vec2 slope){
    return 1.0 - dot(normalize(vec2(1.0, -slope.x)), normalize(vec2(1.0, slope.y)));
}
vec4 slopes(ivec2 p, int radius, float depth, float factor){
    ivec2 x = ivec2(radius,0), y = x.yx;
#ifdef PAINT_TAPS
    vec4 d;
    if (radius == 2){
        d = vec4(textureLodOffset(uDepth,centreUV,0.,ivec2(-2,0)).r, textureLodOffset(uDepth,centreUV,0.,ivec2(2,0)).r,
                 textureLodOffset(uDepth,centreUV,0.,ivec2(0,-2)).r, textureLodOffset(uDepth,centreUV,0.,ivec2(0,2)).r);
    } else d = vec4(depthAt(p-x), depthAt(p+x), depthAt(p-y), depthAt(p+y));
#else
    vec4 d = vec4(depthAt(p-x), depthAt(p+x), depthAt(p-y), depthAt(p+y));
#endif
    vec4 v = (d-depth)*(factor/float(radius));
    if (p.x < radius) v.x = -v.y;
    if (p.x+radius > last.x) v.y = -v.x;
    if (p.y < radius) v.z = -v.w;
    if (p.y+radius > last.y) v.w = -v.z;
    return v;
}
float lineAt(ivec2 p, int r, float depth, float factor, bool building, vec4 v){
    float front = max(v.x+v.y, v.z+v.w);
    if (uPaint.z > 0.0 && !building){

        vec2 slope = min(abs(v.xz),abs(v.yw))*step(v.xz*v.yw,vec2(0.0));
        vec2 jump = (v.xz+v.yw)/(1.0+.55*slope);
        front = max(jump.x,jump.y);
    }
    float weight = 1.0;
    if (uRoomInk > .5){

        vec2 nearSide = min(v.xz,v.yw);
        float inset = -min(nearSide.x,nearSide.y);
        weight = 1.0-.89*smoothstep(2.8,5.0,inset);
    }
    float edge = weight*smoothstep(2.8,6.0,front);
    if (!building || edge >= .99*weight) return edge;
    float fold = max(crease(v.xy),crease(v.zw));
    if (fold < .27) return edge;

    vec4 span = slopes(p,6*r,depth,factor);
    vec4 err = abs(span-v)/(1.0+abs(span));
    vec2 planar = 1.0-smoothstep(vec2(.18),vec2(.52),max(err.xz,err.yw));
    vec2 bend = min(vec2(crease(v.xy),crease(v.zw)),vec2(crease(span.xy),crease(span.zw)));
    vec2 foldInk = planar*smoothstep(vec2(.27),vec2(.74),bend);
    return max(edge,weight*.90*max(foldInk.x,foldInk.y));
}
vec4 sector(vec3 a, vec3 b, vec3 c, vec3 d){
    vec3 m = (a+b+c+d)*0.25;
    vec3 variance = (a*a+b*b+c*c+d*d)*0.25 - m*m;
    float w = 1.0 / (0.001 + max(0.0, dot(variance, vec3(0.30,0.58,0.12))));
    return vec4(m,1.0)*w;
}
float canopy(ivec2 p){
#ifdef PAINT_TAPS
    return step(abs(tap(p).a-251.0/255.0),.001);
#else
    return step(abs(texelFetch(uTex,clamp(p,ivec2(0),last),0).a-251.0/255.0),.001);
#endif
}
void main(){
    ivec2 p = ivec2(gl_FragCoord.xy);
    last = textureSize(uDepth, 0)-1;
#ifdef PAINT_TAPS
    pixel = 1.0/vec2(last+1);
    centreUV = gl_FragCoord.xy * pixel;
    vec4 src = tap(p);
#else
    vec4 src = texelFetch(uTex, p, 0);
#endif
    float depth = depthAt(p);
    if (depth >= 1.0){ frag = src; return; }
    bool crown = uPaint.x > 0.0 && abs(src.a-251.0/255.0) < .001;
    bool pine = uPaint.x > 0.0 && abs(src.a-252.0/255.0) < .001;
    bool boards = abs(src.a-253.0/255.0) < .001;
    bool marked = uPaint.x > 0.0 && abs(src.a-254.0/255.0) < .001;
    float z = uProjection.y / (depth*2.0 - 1.0 - uProjection.x);
    float fade = 1.0-smoothstep(48.0, 132.0, z);
    float ink = 0.0;
    if (uPaint.x > 0.0 && fade > 0.0){
        float factor = (-2.0*z/uProjection.y)*uProjection.z;
#ifdef PAINT_TAPS
        const int r = 2;
#else
        float width = uPaint.x*float(last.y+1)/1080.0;
        int r = int(ceil(width));
#endif
        vec4 v = slopes(p,r,depth,factor);
        ink = lineAt(p,r,depth,factor,marked,v);
#ifndef PAINT_TAPS
        float coverage = width-float(r-1);
        ink *= coverage;
        if (r > 1 && coverage < 1.0)
            ink += lineAt(p,r-1,depth,factor,marked,slopes(p,r-1,depth,factor))*(1.0-coverage);
#endif
        if (pine){
            float fold = max(crease(v.xy),crease(v.zw));
            ink = max(ink,.84*smoothstep(.14,.49,fold));
            fade = max(fade,1.0-smoothstep(85.0,148.0,z));
        }
        if (crown){
            ivec2 dx = ivec2(r,0), dy = dx.yx;
            float inside = canopy(p-dx)*canopy(p+dx)*canopy(p-dy)*canopy(p+dy);
            ink *= .72*(1.0-inside);
        }
        ink *= fade;
        if (boards) ink *= .17+.53*lineAt(p,3*r,depth,factor,false,slopes(p,3*r,depth,factor));
    }
    vec3 c = src.rgb;
    if (uPaint.y > 0.0 && ink < .95){
#ifdef PAINT_TAPS
#define COL(i,j) textureLodOffset(uTex,centreUV,0.,ivec2(i,j)).rgb
#else
#define COL(i,j) colour(p+ivec2(i,j))
#endif
        vec3 a = COL(-1,0), b = COL(1,0), l = COL(0,-1), h = COL(0,1);
        vec4 sum = sector(c,a,l,COL(-1,-1)) + sector(c,b,l,COL(1,-1))
                 + sector(c,a,h,COL(-1,1)) + sector(c,b,h,COL(1,1));
#undef COL
        vec3 delta = sum.rgb/sum.a-c;
        c += delta*uPaint.y*(1.0-smoothstep(.05,.20,length(delta)));
    }
    frag = vec4(mix(c, vec3(.035,.058,.155), ink),(boards || marked || pine || crown) ? 1.0 : src.a);
}
]=]
local taps = source:gsub("#version 300 es", "#version 300 es\n#define PAINT_TAPS")
return function(fast)
    return fast and taps or source
end
