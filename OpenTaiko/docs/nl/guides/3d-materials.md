<!-- guides/3d-materials.md -->

# 3D-materialen en lineair licht

Een materiaal bepaalt hoe een oppervlak van een 3D-scène licht opneemt: hoe ruw het is, of het metaal is, welke maps het leest. Lineair licht en een tooncurve laten lichte en donkere delen van zo'n scène er natuurlijk uitzien. Deze handleiding stelt ze in een stage in. Elke sleutel, standaardwaarde en grens staat in [3D-engine: rasterizerwereld](../api/3d.md).

## Voordat je begint

- Een stage die een 3D-scène tekent. Het eerste voorbeeld van [3D-engine: rasterizerwereld](../api/3d.md) is er een, en [Hoe modules werken](../getting-started.md) legt stages uit.
- Objecten die uit een mesh, een model, quads of driehoeken bestaan. Sprites, deeltjes en de grond van ObjSetTerrainSplat nemen geen materiaal.
- Alles hier is experimenteel, net als de rest van de 3D-engine. Test je stage opnieuw na een update van het spel.

## Stap 1: Schakel het licht in

Doe dit eenmaal, tijdens het laden:

```lua
scene:SetLighting(true)          -- materialen hebben dit nodig
scene:SetLinearLight(true)
scene:SetToneMap("neutral")      -- of "aces", "agx"
scene:SetAmbient(0.25, 0.28, 0.35)
scene:SetSun(0.4, 0.8, -0.4, 2.2, 2.0, 1.7)
```

- `SetLinearLight(true)` telt de zon, het omgevingslicht en de puntlichten op zoals echt licht dat doet. Dezelfde getallen geven een bleker beeld dan voorheen, dus kies ze opnieuw, bijvoorbeeld met minder omgevingslicht.
- `SetToneMap` behoudt licht boven 1 en brengt het met een curve naar het scherm in plaats van het af te kappen.
- `SetExposure(k)` maakt het hele beeld lichter of donkerder.
- Vul zonder luchtshader het canvas vóór elke Render.

Elk van de aanroepen werkt op zichzelf. Je kunt materialen gebruiken zonder lineair licht, of een curve zonder materialen.

## Stap 2: Maak een eerste materiaal

```lua
local red = scene:CreateMaterial{ color = {0.8, 0.1, 0.1}, roughness = 0.4 }
scene:ObjSetMaterial(id, red)
red:Set("roughness", 0.2)        -- elk object ermee verandert
```

`roughness` gaat van 0 (scherpe glans) tot 1 (mat). Zet `metalness` op 1 voor metaal; de `color` ervan tint dan de reflecties. Eén materiaal kan voor elk aantal objecten dienen.

Bij een model wijzigt `ObjSetMaterial(id, material, part)` één onderdeel, na de eerste Pose. Een glTF-bestand met maps brengt zijn eigen materialen mee: laad het, roep `model:Register(scene)` aan en poseer het.

## Stap 3: Voeg maps toe

Laad elke afbeelding met haar soort. Kleuren zijn de standaard, al het andere is `"data"`:

```lua
scene:LoadTexture(1, "wood.png")
scene:LoadTexture(2, "wood_normal.png", { kind = "data" })
scene:LoadTexture(3, "wood_orm.png", { kind = "data" })
local wood = scene:CreateMaterial{ colorMap = 1, normalMap = 2, ormMap = 3, metalness = 1 }
```

| Map | Kanalen | Soort |
| --- | --- | --- |
| `colorMap` | kleur, alfa voor gaten | color |
| `normalMap` | richting, groen omhoog (`normalGreenDown = true` voor maps met groen omlaag) | data |
| `ormMap` | rood occlusie, groen ruwheid, blauw metaal | data |
| `emissiveMap` | eigen licht, heeft een `emissive`-kleur nodig | color |

De getallen vermenigvuldigen de map, daarom is `metalness` hier 1: met de standaardwaarde 0 doet het blauwe kanaal niets. De sectie [Materialen](../api/3d.md) beschrijft de andere maps, en een JSON-vorm die een materiaal en zijn afbeeldingen in bestanden bewaart.

## Stap 4: Voeg de omgeving toe

Metaal en glanzende oppervlakken hebben iets nodig om te reflecteren. SetEnvironment geeft ze een beeld:

```lua
scene:SetEnvironment{ from = "gradient", top = {0.3, 0.5, 0.9}, horizon = {0.9, 0.85, 0.75}, bottom = {0.25, 0.22, 0.2} }
```

`from` kan ook `"image"` zijn (een panorama uit LoadTexture, het best als `.hdr`), `"sky"` (je luchtshader) of `"scene"` (wat rond een punt staat). Op materialen vervangt het beeld ook het omgevingslicht; `diffuse = 0` behoudt SetAmbient. Objecten zonder materiaal veranderen niet.

## Stap 5: Voeg code toe

Een materiaal kan GLSL bevatten. Het slot `surface` draait voor elke pixel vóór het licht, en `params` zijn getallen die je vanuit Lua kunt wijzigen:

```lua
local striped = scene:CreateMaterial{
    color = {0.2, 0.5, 0.9},
    params = { uBands = 6 },
    code = { surface = "s.color *= 0.25 + 0.75 * step(0.5, fract(s.uv.y * uBands));" },
}
striped:Set("uBands", 10)              -- alle objecten met dit materiaal
scene:ObjSetParam(id, "uBands", 3)     -- één object
```

Als er een fout in de code zit, wordt het materiaal zonder de code getekend en noemt `scene:GetShaderError()` het slot en de regel. Kleuren in de code zijn lineair licht: zet een kleur die je op het scherm hebt gekozen om met `toLinear(vec3)`.

## Stap 6: Bereid het voor achter het laadscherm

De videokaart bouwt een shader voor elke nieuwe combinatie van functies. Doe dat voordat de speler de scène ziet: roep `scene:Warm()` aan als alles is ingesteld, en daarna `scene:WarmProgress()` eenmaal per frame tot het 1 teruggeeft. Render intussen ook, want de eerste Render maakt het omgevingsbeeld. `scene:Warm(list)` laadt ook modelbestanden en stuurt texturen vooraf op.

## Het hele stagedeel

Drie ballen op een vloer: goud, rode lak onder een blanke laklaag, en strepen uit code. Er zijn geen bestanden voor nodig.

```lua
-- Modules/Stages/materials_demo/Script.lua
local scene
local ready = false

-- straal 1
local function sphere(sides, rings)
    local v, ix = {}, {}
    for i = 0, sides do
        for j = 0, rings do
            local a, b = i / sides * 2 * math.pi, j / rings * math.pi
            local x, y, z = math.sin(b) * math.cos(a), math.cos(b), math.sin(b) * math.sin(a)
            v[#v + 1] = string.pack("<ffffffff", x, y, z, x, y, z, i / sides, j / rings)
            if i < sides and j < rings then
                local k = i * (rings + 1) + j
                ix[#ix + 1] = string.pack("<I4I4I4I4I4I4", k, k + rings + 1, k + 1, k + rings + 1, k + rings + 2, k + 1)
            end
        end
    end
    local mesh = scene:CreateMesh{ attributes = {"position", "normal", "uv"}, count = #v }
    mesh:SetVertices(table.concat(v))
    mesh:SetIndices(table.concat(ix))
    return mesh
end

local function ball(mesh, x, material)
    local id = scene:NewObject()
    scene:ObjSetMesh(id, mesh)
    scene:ObjSetTransform16(id, 1, 0, 0, x, 0, 1, 0, 1, 0, 0, 1, 0, 0, 0, 0, 1)
    scene:ObjSetMaterial(id, scene:CreateMaterial(material))
end

function onStart()
    scene = SCENE3D:CreateScene(1280, 720)
    scene:SetCameraPosition(0, 2.6, -7)
    scene:SetCameraAngles(0, -13)
    scene:SetCameraFov(50)

    scene:SetLighting(true)
    scene:SetLinearLight(true)
    scene:SetToneMap("neutral")
    scene:SetAmbient(0.25, 0.28, 0.35)
    scene:SetSun(0.4, 0.8, -0.4, 2.2, 2.0, 1.7)
    scene:SetShadows(true)
    scene:SetShadowFocus(0, 0, 0)
    scene:SetShadowArea(10)
    scene:SetEnvironment{ from = "gradient", top = {0.3, 0.5, 0.9}, horizon = {0.9, 0.85, 0.75}, bottom = {0.25, 0.22, 0.2} }

    scene:RegisterTexture(1, {0x9A9A9A, 0x6E6E6E, 0x6E6E6E, 0x9A9A9A}, 2, 2)
    local floor = scene:NewObject()
    scene:ObjAddQuadTex(floor, -6,0,-6,  -6,0,6,  6,0,6,  6,0,-6,  1, 6, 6, 1.0)
    scene:ObjSetMaterial(floor, scene:CreateMaterial{ roughness = 0.7 })

    local mesh = sphere(48, 24)
    ball(mesh, -2.4, { color = {1, 0.77, 0.34}, metalness = 1, roughness = 0.25 })
    ball(mesh, 0, { color = {0.7, 0.05, 0.05}, roughness = 0.6, clearcoat = 1 })
    ball(mesh, 2.4, {
        color = {0.2, 0.5, 0.9}, roughness = 0.5,
        params = { uBands = 6 },
        code = { surface = "s.color *= 0.25 + 0.75 * step(0.5, fract(s.uv.y * uBands));" },
    })

    scene:Warm()
end

function update(timestamp)
    if INPUT:Pressed("Cancel") or INPUT:KeyboardPressed("Escape") then
        return Exit("title", nil)
    end
end

function draw()
    scene:FillRect(0, 0, 1280, 720, 120, 165, 215, 255)
    scene:Render()
    scene:Upload()
    ready = ready or scene:WarmProgress() == 1
    if ready then scene:Draw(0, 0) end   -- teken anders je laadafbeelding
end

function onDestroy()
    if scene ~= nil then scene:Dispose() end
end
```

Shaders die `uTime` gebruiken, hebben ook eenmaal per frame `scene:SetTime(seconds)` nodig.

## Wat oudere scènes behouden

Er verandert niets tot je erom vraagt. Een scène zonder `SetLinearLight`, tooncurve of exposure wordt getekend als voorheen, en een object zonder materiaal ook. In zo'n scène kun je losse objecten nog steeds een materiaal geven: de lichten van de scène worden voor die objecten omgezet, zodat ze bij de rest passen.

Eén uitzondering: een glTF-bestand met normal maps, metaalmaps of andere maps toont die nu. Laad het met `MODEL:Load(path, { maps = false })` om alleen de basiskleur te krijgen.

## Zwakke en oudere apparaten

OpenGL ES 3.0 is genoeg voor materialen, lineair licht en de omgeving. Je script blijft overal hetzelfde, maar het beeld kan eenvoudiger zijn:

- `SCENE3D:GetCaps().hdr` false: de curve en een vaste exposure werken nog. Kleurentabellen, bloom, automatische exposure en lineaire nabewerkingspassen worden weggelaten.
- Onder OpenGL ES 3.0, of na een driverfout, tekent de CPU-rasterizer de scène. Die toont `color`, `colorMap`, eigen licht en dekking van een materiaal, zonder lineair licht, curve of omgeving.
- Bij lage 3D-kwaliteit zijn afbeeldingsbestanden hoogstens 512 pixels breed of hoog en is de omgeving 256 pixels breed.

`SCENE3D:GetQuality()` geeft de instelling van de speler. Laat bij `"low"` zelf schaduwen of extra lagen zoals `clearcoat` weg.

## Probleemoplossing en opmerkingen

- Een materiaal ziet er vlak uit, zonder licht of glans: `SetLighting(true)` ontbreekt, of het object heeft `ObjSetLit(id, false)`.
- Metaal is bijna zwart: er is geen omgeving, dus het reflecteert alleen de omgevingskleur en de lichten.
- Reliëf lijkt ingedrukt in plaats van verhoogd: in de normal map wijst groen omlaag. Stel `normalGreenDown = true` in.
- Een oppervlak lijkt verkeerd ruw of donker en het log zegt dat een map `kind = "data"` nodig heeft: laad die afbeelding als data.
- De achtergrond verandert van frame tot frame: het canvas wordt niet gevuld vóór Render.
- De path tracer leest de meeste materiaalwaarden maar geen code. Zie [3D-engine: raytracerwereld](../api/3d-raytrace.md).
