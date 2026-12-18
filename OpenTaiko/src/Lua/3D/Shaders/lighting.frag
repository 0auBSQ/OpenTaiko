vec3 shoulder(vec3 col){ return min(col, vec3(0.8)) + 0.2 * (1.0 - exp(-max(col - 0.8, 0.0) * 5.0)); }
