<!-- guides/3d-materials.md -->

# 3D-Materialien und lineares Licht

Ein Material legt fest, wie eine Oberfläche einer 3D-Szene Licht aufnimmt: wie rau sie ist, ob sie aus Metall ist, welche Maps sie liest. Lineares Licht und eine Tonwertkurve lassen helle und dunkle Teile einer solchen Szene natürlich aussehen. Diese Anleitung richtet beides in einer Stage ein. Alle Schlüssel, Standardwerte und Grenzen stehen in [3D-Engine: Rasterizer-Welt](../api/3d.md).

## Bevor Sie beginnen

- Eine Stage, die eine 3D-Szene zeichnet. Das erste Beispiel in [3D-Engine: Rasterizer-Welt](../api/3d.md) ist eine, und [So funktionieren Module](../getting-started.md) erklärt Stages.
- Objekte aus einem Mesh, einem Modell, Quads oder Dreiecken. Sprites, Partikel und der Boden von ObjSetTerrainSplat nehmen kein Material an.
- Alles hier ist experimentell, wie der Rest der 3D-Engine. Testen Sie Ihre Stage nach einem Spielupdate erneut.

## Schritt 1: Das Licht einschalten

Einmal beim Laden:

```lua
scene:SetLighting(true)          -- von Materialien benötigt
scene:SetLinearLight(true)
scene:SetToneMap("neutral")      -- oder "aces", "agx"
scene:SetAmbient(0.25, 0.28, 0.35)
scene:SetSun(0.4, 0.8, -0.4, 2.2, 2.0, 1.7)
```

- `SetLinearLight(true)` addiert die Sonne, das Umgebungslicht und die Punktlichter so, wie echtes Licht es tut. Dieselben Zahlen ergeben ein blasseres Bild als zuvor; wählen Sie sie daher neu, zum Beispiel mit weniger Umgebungslicht.
- `SetToneMap` behält Licht über 1 und bringt es mit einer Kurve auf den Bildschirm, statt es abzuschneiden.
- `SetExposure(k)` macht das ganze Bild heller oder dunkler.
- Ohne Himmel-Shader füllen Sie den Canvas vor jedem Render.

Jeder der Aufrufe funktioniert für sich. Sie können Materialien ohne lineares Licht verwenden oder eine Kurve ohne Materialien.

## Schritt 2: Ein erstes Material erstellen

```lua
local red = scene:CreateMaterial{ color = {0.8, 0.1, 0.1}, roughness = 0.4 }
scene:ObjSetMaterial(id, red)
red:Set("roughness", 0.2)        -- ändert alle Objekte mit diesem Material
```

`roughness` reicht von 0 (scharfes Glanzlicht) bis 1 (matt). Setzen Sie `metalness` für Metall auf 1; dessen `color` färbt dann die Reflexionen. Ein Material kann beliebig vielen Objekten dienen.

Bei einem Modell ändert `ObjSetMaterial(id, material, part)` ein Teil, nach dem ersten Pose. Eine glTF-Datei mit Maps bringt ihre eigenen Materialien mit: Laden Sie sie, rufen Sie `model:Register(scene)` auf und posieren Sie das Modell.

## Schritt 3: Maps hinzufügen

Laden Sie jedes Bild mit seiner Art. Farben sind der Standard, alles andere ist `"data"`:

```lua
scene:LoadTexture(1, "wood.png")
scene:LoadTexture(2, "wood_normal.png", { kind = "data" })
scene:LoadTexture(3, "wood_orm.png", { kind = "data" })
local wood = scene:CreateMaterial{ colorMap = 1, normalMap = 2, ormMap = 3, metalness = 1 }
```

| Map | Kanäle | Art |
| --- | --- | --- |
| `colorMap` | Farbe, Alpha für Löcher | color |
| `normalMap` | Richtung, Grün nach oben (`normalGreenDown = true` für Maps mit Grün nach unten) | data |
| `ormMap` | Rot Occlusion, Grün Rauheit, Blau Metall | data |
| `emissiveMap` | Eigenlicht, braucht eine `emissive`-Farbe | color |

Die Zahlen multiplizieren die Map, daher ist `metalness` hier 1: Mit dem Standard 0 bewirkt der blaue Kanal nichts. Der Abschnitt [Materialien](../api/3d.md) enthält die übrigen Maps und eine JSON-Form, die ein Material und seine Bilder in Dateien hält.

## Schritt 4: Die Umgebung hinzufügen

Metall und glänzende Oberflächen brauchen etwas, das sie reflektieren können. SetEnvironment gibt ihnen ein Bild:

```lua
scene:SetEnvironment{ from = "gradient", top = {0.3, 0.5, 0.9}, horizon = {0.9, 0.85, 0.75}, bottom = {0.25, 0.22, 0.2} }
```

`from` kann auch `"image"` (ein Panorama von LoadTexture, am besten als `.hdr`), `"sky"` (Ihr Himmel-Shader) oder `"scene"` (was um einen Punkt herum steht) sein. Auf Materialien ersetzt das Bild auch das Umgebungslicht; `diffuse = 0` behält SetAmbient. Objekte ohne Material ändern sich nicht.

## Schritt 5: Code hinzufügen

Ein Material kann GLSL enthalten. Der Slot `surface` läuft für jeden Pixel vor dem Licht, und `params` sind Zahlen, die Sie aus Lua ändern können:

```lua
local striped = scene:CreateMaterial{
    color = {0.2, 0.5, 0.9},
    params = { uBands = 6 },
    code = { surface = "s.color *= 0.25 + 0.75 * step(0.5, fract(s.uv.y * uBands));" },
}
striped:Set("uBands", 10)              -- alle Objekte mit diesem Material
scene:ObjSetParam(id, "uBands", 3)     -- ein Objekt
```

Enthält der Code einen Fehler, wird das Material ohne ihn gezeichnet, und `scene:GetShaderError()` nennt den Slot und die Zeile. Farben im Code sind lineares Licht: Wandeln Sie eine am Bildschirm gewählte Farbe mit `toLinear(vec3)` um.

## Schritt 6: Alles hinter dem Ladebildschirm vorbereiten

Die Grafikkarte baut für jede neue Kombination von Funktionen einen Shader. Erledigen Sie das, bevor der Spieler die Szene sieht: Rufen Sie `scene:Warm()` auf, wenn alles eingerichtet ist, dann `scene:WarmProgress()` einmal pro Frame, bis es 1 zurückgibt. Rufen Sie währenddessen auch Render auf, denn der erste Render erstellt das Umgebungsbild. `scene:Warm(list)` lädt außerdem Modelldateien und sendet Texturen im Voraus.

## Der ganze Teil der Stage

Drei Kugeln auf einem Boden: Gold, roter Lack unter einer Klarlackschicht und Streifen aus Code. Es sind keine Dateien nötig.

```lua
-- Modules/Stages/materials_demo/Script.lua
local scene
local ready = false

-- Radius 1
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
    if ready then scene:Draw(0, 0) end   -- sonst das eigene Ladebild zeichnen
end

function onDestroy()
    if scene ~= nil then scene:Dispose() end
end
```

Shader, die `uTime` verwenden, brauchen außerdem `scene:SetTime(seconds)` einmal pro Frame.

## Was bei älteren Szenen bleibt

Es ändert sich nichts, solange Sie es nicht verlangen. Eine Szene ohne `SetLinearLight`, Tonwertkurve oder Belichtung wird wie bisher gezeichnet, ebenso ein Objekt ohne Material. Auch in einer solchen Szene können Sie einzelnen Objekten ein Material geben: Die Lichter der Szene werden für sie umgerechnet, sodass sie zum Rest passen.

Eine Ausnahme: Eine glTF-Datei mit Normal-, Metall- oder anderen Maps zeigt diese jetzt an. Laden Sie sie mit `MODEL:Load(path, { maps = false })`, um nur die Grundfarbe zu erhalten.

## Schwache und ältere Geräte

OpenGL ES 3.0 reicht für Materialien, lineares Licht und die Umgebung. Ihr Skript bleibt überall gleich, aber das Bild kann einfacher sein:

- `SCENE3D:GetCaps().hdr` false: Die Kurve und eine feste Belichtung funktionieren weiterhin. Farbtabellen, Bloom, automatische Belichtung und lineare Nachbearbeitungspässe entfallen.
- Unterhalb von OpenGL ES 3.0 oder nach einem Treiberfehler zeichnet der CPU-Rasterizer die Szene. Er zeigt `color`, `colorMap`, Eigenlicht und Deckkraft eines Materials, ohne lineares Licht, Kurve oder Umgebung.
- Bei niedriger 3D-Qualität sind Bilddateien höchstens 512 Pixel breit oder hoch, und die Umgebung ist 256 Pixel breit.

`SCENE3D:GetQuality()` nennt die Einstellung des Spielers. Lassen Sie bei `"low"` Schatten oder zusätzliche Schichten wie `clearcoat` selbst weg.

## Fehlerbehebung und Hinweise

- Ein Material sieht flach aus, ohne Licht oder Glanzlicht: `SetLighting(true)` fehlt, oder das Objekt hat `ObjSetLit(id, false)`.
- Metall ist fast schwarz: Es gibt keine Umgebung, daher reflektiert es nur die Farbe des Umgebungslichts und die Lichter.
- Erhebungen sehen eingedrückt statt erhaben aus: In der Normal Map zeigt Grün nach unten. Setzen Sie `normalGreenDown = true`.
- Eine Oberfläche sieht falsch rau oder dunkel aus, und das Log meldet, dass eine Map `kind = "data"` braucht: Laden Sie dieses Bild als Daten.
- Der Hintergrund ändert sich von Frame zu Frame: Der Canvas wird vor Render nicht gefüllt.
- Der Pathtracer liest die meisten Materialwerte, aber keinen Code. Siehe [3D-Engine: Raytracer-Welt](../api/3d-raytrace.md).
