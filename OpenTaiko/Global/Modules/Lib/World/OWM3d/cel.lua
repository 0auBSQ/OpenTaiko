local Cel = {}

function Cel.apply(scene, strength)
    scene:SetStyleHook("world", "globals", "uniform float uCel;")
    scene:SetStyleHook("world", "WorldSun", [=[
    float sd = max(dot(N, uSunDir), 0.0) * 3.0, sf = floor(sd);
    l = e * (uAmb + mix(sd / 3.0, (sf + smoothstep(0.30, 0.70, sd - sf)) / 3.0, uCel) * uSunCol * shf);
]=])
    scene:SetStyleHook("terrain", "globals", [=[
uniform float uCel;
float cel(float x){
    float s = x * 3.0, f = floor(s);
    return mix(x, (f + smoothstep(0.30, 0.70, s - f)) / 3.0, uCel);
}
]=])
    scene:SetStyleHook("terrain", "TerrainSun", [=[
    l = mix(uAmb * uTerr[4].rgb, sky, N.y * 0.5 + 0.5) + cel(ndl) * uSunCol * sh;
]=])
    scene:SetStyleUniform("uCel", math.max(0, math.min(1, strength or 0)))
end

return Cel
