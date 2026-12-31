// three nearest views of an impostor, mixed
//#octa
flat in vec4 vCard0; flat in vec4 vCard1; flat in vec4 vCard2; flat in vec3 vCardEye; in vec3 vCardPos;
vec4 gCard;                 // colour, cover
vec2 cardView[3]; vec3 cardShare, cardRay; float cardLod;
void cardViews(){
    float last = uCard.x - 1.0;
    vec2 g = vec2(vCard0.w, vCard1.w) * last, b = min(floor(g), vec2(last - 1.0)), f = g - b;
    cardView[0] = b; cardView[1] = b + (f.x > f.y ? vec2(1.0, 0.0) : vec2(0.0, 1.0)); cardView[2] = b + 1.0;
    cardShare = vec3(1.0 - max(f.x, f.y), abs(f.x - f.y), min(f.x, f.y));
    cardRay = vCard2.w > 0.5 ? normalize(vCardPos - vCardEye) : -vCardEye;
    vec3 x = dFdx(vCardPos), y = dFdy(vCardPos);
    cardLod = log2(max(sqrt(max(dot(x, x), dot(y, y))) * 0.5 * uCard.z, 1e-6));
}
// place in the atlas of a point of the ball
vec2 cardUv(int i, vec3 p, vec3 r, vec3 u){
    float edge = 1.0 / uCard.z;
    return (cardView[i] + clamp(vec2(dot(p, r), dot(p, u)) * 0.5 + 0.5, edge, 1.0 - edge)) / uCard.x;
}
vec3 cardPoint(vec3 d, out vec3 r, out vec3 u, out float fall){
    cardAxes(d, r, u);
    fall = min(dot(cardRay, d), -0.2);
    return vCardPos - cardRay * (dot(vCardPos, d) / fall);
}
#ifdef CARD_DEPTH
void readCard(){
    cardViews();
    float cover = 0.0;
    for (int i = 0; i < 3; i++) {
        vec3 r, u; float fall;
        vec3 p = cardPoint(cardWay(cardView[i] / (uCard.x - 1.0)), r, u, fall);
        cover += textureLod(uTex, cardUv(i, p, r, u), cardLod).a * cardShare[i];
    }
    gCard = vec4(0.0, 0.0, 0.0, cover);
}
#else
uniform sampler2D uCardTex;   // normal and depth, times the cover
vec3 gWorld, gNormal;
void readCard(){
    cardViews();
    vec4 sum = vec4(0.0), more = vec4(0.0); vec3 at = vec3(0.0);
    for (int i = 0; i < 3; i++) {
        vec3 r, u; float fall;
        vec3 p = cardPoint(cardWay(cardView[i] / (uCard.x - 1.0)), r, u, fall);
        // once along the ray to the depth of the picture
        vec2 uv = cardUv(i, p, r, u);
        float cover = textureLod(uTex, uv, cardLod).a;
        if (cover > 0.02) p += cardRay * (clamp(textureLod(uCardTex, uv, cardLod).a / cover * 2.0 - 1.0, -1.0, 1.0) / fall);
        uv = cardUv(i, p, r, u);
        vec4 c = textureLod(uTex, uv, cardLod);
        sum += c * cardShare[i]; more += textureLod(uCardTex, uv, cardLod) * cardShare[i]; at += p * (c.a * cardShare[i]);
    }
    float whole = 1.0 / max(sum.a, 0.004);
    gCard = vec4(sum.rgb * whole, sum.a);
    mat3 a = mat3(vCard0.xyz, vCard1.xyz, vCard2.xyz), n = mat3(cross(a[1], a[2]), cross(a[2], a[0]), cross(a[0], a[1]));
    gNormal = normalize(n * (more.xyz * whole * 2.0 - 1.0) * (dot(n[0], a[0]) < 0.0 ? -1.0 : 1.0) + vec3(0.0, 1e-20, 0.0));
    gWorld = vWorld + (sum.a > 0.02 ? a * (at * whole - vCardPos) : vec3(0.0));
}
#endif
