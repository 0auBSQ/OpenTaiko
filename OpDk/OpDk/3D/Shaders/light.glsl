// 1 at the light, 0 at range r (0 = no range)
float lightFall(float d2, float r){
    if (r <= 0.0) return 1.0 / (d2 + 1.0);
    float x2 = d2 / (r * r), w = max(1.0 - x2 * x2, 0.0);
    return w * w / (1.0 + 32.0 * x2);
}
