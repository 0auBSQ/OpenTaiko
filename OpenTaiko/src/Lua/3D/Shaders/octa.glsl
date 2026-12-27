// views of an impostor on a square, up is y
uniform vec4 uCard;         // views per side, 1: upper half only, pixels per view
uniform vec4 uCardBall;     // centre, radius
vec2 cardSign(vec2 v){ return vec2(v.x >= 0.0 ? 1.0 : -1.0, v.y >= 0.0 ? 1.0 : -1.0); }
vec2 cardGrid(vec3 d){
    if (uCard.y > 0.5) d.y = max(d.y, 0.001);
    d /= abs(d.x) + abs(d.y) + abs(d.z);
    vec2 e = uCard.y > 0.5 ? vec2(d.x + d.z, d.z - d.x) : d.y >= 0.0 ? d.xz : (1.0 - abs(d.zx)) * cardSign(d.xz);
    return e * 0.5 + 0.5;
}
vec3 cardWay(vec2 g){
    g = g * 2.0 - 1.0;
    vec3 d;
    if (uCard.y > 0.5) { d.xz = vec2(g.x - g.y, g.x + g.y) * 0.5; d.y = 1.0 - abs(d.x) - abs(d.z); }
    else { d = vec3(g.x, 1.0 - abs(g.x) - abs(g.y), g.y); if (d.y < 0.0) d.xz = (1.0 - abs(d.zx)) * cardSign(d.xz); }
    return normalize(d);
}
// right and up of the view from d
void cardAxes(vec3 d, out vec3 r, out vec3 u){
    r = abs(d.y) > 0.9999 ? vec3(1.0, 0.0, 0.0) : normalize(vec3(d.z, 0.0, -d.x)); u = cross(d, r);
}
