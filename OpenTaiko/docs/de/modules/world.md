<!-- modules/world.md -->

# World <span class="badge-exp">Experimentell</span>

## World.OWM3d

Die 3D-Welt-Engine hinter Mein Zimmer und den Story-Szenen des mitgelieferten Skins, aufgebaut auf der [Rasterizer-Welt](../api/3d.md) und der [Physik](../api/3d-physics.md) der Engine. Sie macht aus Kartendaten einen begehbaren Ort: Raster- oder Heightmap-Terrain mit passender Kollision, glTF-Modelle, Figuren, die kollidieren und gleiten, eine Kamera, die nicht durch Wände schneidet, Trigger, einen Tag-Nacht-Zyklus, Wetter und Wasser.

<div class="callout">
OWM3d ist experimentell, wie die 3D-Engine, auf der es aufsetzt: Seine Funktionen, sein Kartenformat und seine Standardwerte können sich zwischen Versionen ohne Übergangsfrist ändern. Testen Sie einen Skin, der es verwendet, nach jedem Update erneut.
</div>

`require("World.OWM3d")` gibt eine Fassade mit den Teilen zurück, die eine Stage selbst erzeugt:

| Feld | Was es ist |
| --- | --- |
| `World` | Die Welt (`World.OWM3d.core`): `World.new{ rw, rh, screenW, screenH, gridW, gridH, lit, hour, yaw, pitch, fov, dist }` erzeugt eine Szene und jedes Subsystem. |
| `Camera` | Die Kamera-Rigs (`iso`, `interior`, `orbit` oder eine Tabelle aus `yaw`, `pitch`, `fov`, `dist`), Folgen, Umkreisen und Zoomen sowie der Kollisionsausleger (aus bis `world.cam.collide = true`). |
| `Json` | Der Leser für Kartendateien: `Json.loadMap(dir)` liest `<dir>/map.json` in einfache Lua-Tabellen, mit angewendeten Standardwerten. |
| `IsoMap` | Rasterkarten: die Böden, Rampen, Wände und Gebäude eines Zellrasters, mit denselben Dreiecken als Kollision. |
| `Terrain` | Heightmap-Karten: ein Mesh aus einem Höhenfeld, Splat-Texturierung und Gras. |
| `NPC` | Figuren, die um einen Heimatpunkt herumwandern oder stehen bleiben. `setTalking(true)` hält sie an, `faceTowards(x, z, world)` dreht sie zum Spieler. |
| `ModelIcon` | Ein Vorschaubild eines 3D-Modells, einmal in eine kleine Szene gerendert und dann wie eine Textur gezeichnet (Katalog- und Ladensymbole). |
| `Light` | Wandelt Lichtzahlen in Anzeigewerten in lineare für SetLinearLight um: `Light.sun`, `Light.point` und `Light.glow`. |
| `Bloom` | Leuchten heller Stellen, siehe Tonwertkurve und Belichtung auf [der Seite zum Rasterizer](../api/3d.md). |
| `Rays`, `Focus`, `Air` | Lichtstrahlen, Tiefenschärfe und ein Himmel, siehe Nebel und Himmel. |
| `Water` | Wasser, das die Szene darunter zeigt, siehe Wasser. |
| `Foliage` | Pflanzen für CreateScatter, siehe Pflanzen. |
| `version` | Die Versionsnummer der Fassade (1). |

Eine mit `World.new` erzeugte Welt trägt den Rest als Felder: `world.phys` (benannte Collider-Gruppen, Character-Controller, Raycasts), `world.models` (Modellinstanzen), `world.triggers` (Volumen, die Gruppen umschalten, das Kamera-Rig wechseln, teleportieren, die Karte wechseln oder eine Funktion ausführen), `world.particles`, `world.weather` (`clear`, `rain`, `storm`, `snow`, `sakura`, `embers`), `world.water`, `world.daynight` und `world.cam`. Jeder Teil ist auch ein eigenes Modul, `World.OWM3d.<part>`; `phys` ist `World.OWM3d.physics` und `cam` ist `World.OWM3d.camera`.

```lua
local OWM = require("World.OWM3d")
local world, last = nil, 0

function onStart()
    world = OWM.World.new{ rw = 1280, rh = 720, screenW = 1920, screenH = 1080, lit = true }
    world:registerMap("plaza", { type = "folder", dir = "maps/plaza" })
    world:loadMap("plaza", "default")
end

function update(ts)
    local dt = (ts - last) / 1000; last = ts
    world:update(dt, px, py, pz)   -- Position des Spielers, für Trigger, Türen und Wetter; world.cam:follow(x, y, z) bewegt die Kamera
end

function draw()
    world:render()
    world:blit()
end
```

Kartenordner, Modelle und Texturen sind Dateien der Stage: Relative Pfade werden gegen den Ordner der aufrufenden Stage aufgelöst. Rufen Sie `world:dispose()` auf, wenn die Stage mit der Welt fertig ist.

### Methoden einer Welt

| Methode | Beschreibung |
| --- | --- |
| `world:registerMap(id, def)`, `world:loadMap(id, spawn)`, `world:unloadMap()`, `world:currentMap()` | Karten nach Namen. Eine Karte ohne `sky.hour` folgt der Uhr des PCs, `hour` von `World.new` gilt bis zum ersten loadMap. |
| `world.daynight:setHour(hour)  -> nil` | Tageszeit, 0 bis 24. |
| `world:setLight(yaw, pitch)  -> nil` | Richtung der Sonne in Grad, für eine Welt ohne Tageszyklus. |
| `world:setLinearLight(on)  -> boolean` | SetLinearLight mit umgerechneten Lichtern der Welt. Direkt nach `World.new` aufrufen. |
| `world:glow(r, g, b, lit)`, `world:lampNumbers(r, g, b, k)  -> numbers` | Anzeigewerte Ihrer eigenen Leuchtflächen und Lampen als Zahlen für die Szene. |
| `world:setFog(on, near, far)  -> nil` | Distanznebel in der Farbe des Horizonts. |
| `world:setSolidSky(r, g, b)  -> nil` | Eine Farbe (0-255) für den Himmel, nil bringt den Tageshimmel zurück. |
| `world:setTransparentSky()  -> nil` | Zeichnet über das, was die Stage vor `blit` gezeichnet hat. |
| `world:setDiorama(tilt, sat, vig, bloom)  -> nil` | SetDiorama der Szene, nil schaltet es aus. |
| `world:setShadowFilter(soft, fade)`, `world:setCelShade(k)  -> boolean` | Weiche Schattenkanten; Licht in Stufen, Stärke `k` 0 bis 1. |
| `world:setPostShader(src)`, `world:setPostUniform(slot, a, b, c, d)  -> nil` | Dieselben Aufrufe der Szene. |
| `world:project(x, y, z)  -> x, y, depth` | Bildschirmposition eines Punkts. |
| `world:screenToCell(mx, my)  -> c, r` | Rasterzelle, die einer Bildschirmposition am nächsten liegt, nil, wenn keine nah genug ist. |
| `world:cellToWorld(c, r)`, `world:worldToCell(x, z)`, `world:footprintCenter(c, r, w, h)` | Rasterzellen und Weltpositionen. `world:setGridSize(w, h)` setzt das Raster. |
| `world:texIdFor(name)  -> number` | Eine eigene Textur-ID für jeden Namen. |
| `world:getMemoryStats()  -> table` | Lua-Speicher, Texturen, Objekte und Physikdreiecke. |

| Kamera und Trigger | Beschreibung |
| --- | --- |
| `world.cam:follow(x, y, z, k)`, `world.cam:setTarget(x, y, z)  -> nil` | Bewegt sich mit Geschwindigkeit `k` (8) auf einen Punkt zu, oder sofort. |
| `world.cam:setRig(rig)`, `world.cam:blendRig(rig, seconds)  -> nil` | Wechselt das Rig sofort oder über eine Zeit. |
| `world.cam:orbit(yaw, pitch)`, `world.cam:zoom(d)`, `world.cam:setYaw(yaw)`, `world.cam:setPitch(pitch)  -> nil` | Drehen und zoomen. |
| `world.triggers:interactHere(x, y, z)  -> trigger` | Der `"interact"`-Trigger an dieser Stelle oder nil. `world.triggers:fire(trigger)` führt ihn aus. |

### Nebel und Himmel

Diese Methoden einer Welt sind aus, bis sie aufgerufen werden, und nil schaltet sie wieder aus. Sie brauchen Unterstützung durch die Engine: Ohne sie geben die Nebelmethoden false und die anderen nil zurück. Die Teile lassen sich auch auf einer Szene ohne Welt verwenden.

| Methode | Beschreibung |
| --- | --- |
| `world:setHeightFog(values)  -> boolean` | SetHeightFog der Szene, siehe [die Seite zum Rasterizer](../api/3d.md). |
| `world:setVolumetricFog(values)  -> boolean` | SetVolumetricFog der Szene. |
| `world:setRays(opts)  -> rays` | Lichtstrahlen. Der Tageszyklus bewegt die Sonne. |
| `world:setFocus(opts)  -> focus` | Tiefenschärfe. Ohne `distance` folgt sie dem Kameraziel. |
| `world:setAir(opts)  -> air` | Himmel nach dem Sonnenstand. Der Tageszyklus übernimmt sein Licht. |

Eine Szene hat je ein rays, focus und air: Ein weiteres ersetzt das vorige. Übergeben Sie `linear = true` an `new`, wenn die Szene lineares Licht hat. Die Methoden der Welt tun das selbst, wenn Sie `world:setLinearLight(true)` vorher aufrufen.

| Methode | Beschreibung |
| --- | --- |
| `OWM.Rays.new(scene, opts)  -> rays` | Strahlen aus dem Sonnenschatten oder vom hellen Himmel auf dem Bildschirm. |
| `rays:setSun(x, y, z, r, g, b)  -> nil` | Richtung zur Sonne und ihr Licht. |
| `rays:setAmount(amount)  -> nil` | Stärke, 0 für keine. |
| `OWM.Focus.new(scene, opts)  -> focus` | Tiefenschärfe mit runden Glanzlichtern. |
| `focus:set(distance, zone, strength, size)  -> nil` | Ändert Werte, nil lässt einen Wert, wie er ist. |
| `focus:lookAt(x, y, z)  -> nil` | Scharf an einem Punkt. Aufrufen, nachdem die Kamera gesetzt ist. |
| `OWM.Air.new(scene, opts)  -> air` | Installiert den Himmel-Shader. |
| `air:setSun(height, turn)  -> light` | Grad über dem Horizont und rundherum (0 = +z, 90 = +x). |
| `air:apply()  -> nil` | Sendet SetSun und SetAmbient. |
| `air:update([aspect [, fov]])  -> nil` | Jeden Frame aufrufen, nachdem die Kamera gesetzt ist. |
| `OWM.Air.colours(height, opts)  -> light` | Nur die Zahlen, ohne Szene. |
| `rays:dispose()`, `focus:dispose()`, `air:dispose()  -> nil` | Entfernt es. |

`light` enthält `sun` und `ambient` (Zahlen für SetSun und SetAmbient) sowie die Farben 0-1 `fog`, `horizon`, `zenith` und `glow` (neben der Sonne).

```lua
local air = OWM.Air.new(scene, {})
local light = air:setSun(12, 90); air:apply()
scene:SetHeightFog { color = light.fog, sunColor = light.glow }
scene:SetEnvironment { from = "sky" }
-- jeden Frame
air:update(scene.Width / scene.Height)
```

| Option von Rays | Standard | Beschreibung |
| --- | --- | --- |
| `from` | `"shadow"` | `"shadow"` braucht SetShadows und die Sonne, `"sky"` braucht einen Himmel-Shader. |
| `color`, `amount` | von der Sonne, 1 | Farbe und Stärke. |
| `steps`, `scale` | je nach Qualität | Samples, Größe des Bildes. |
| `length`, `density` | 40, 0.03 | Für `"shadow"`: Reichweite, Dunst pro Einheit. |
| `side`, `power`, `outside` | 0.15, 6, 0 | Für `"shadow"`: Anteil des Lichts, der im rechten Winkel zur Sonne zu sehen ist, wie eng der Schein ist, Licht neben der Shadow-Map. |
| `size`, `reach` | 0.35, 0.8 | Für `"sky"`: Schein um die Sonne in Bildhöhen, Länge der Strahlen. |

| Option von Focus | Standard | Beschreibung |
| --- | --- | --- |
| `distance`, `zone` | 10, 1 | Scharfe Tiefe, Größe des scharfen Bereichs. |
| `strength`, `size` | 1, 0.012 | Wie schnell die Unschärfe wächst, größter Radius in Bildhöhen. |
| `bright` | 2 | Gewicht heller Punkte. |
| `samples`, `scale` | je nach Qualität | Samples, Größe des Bildes. |

| Option von Air | Standard | Beschreibung |
| --- | --- | --- |
| `exposure`, `strength` | 1, 20 | Helligkeit, Licht der Sonne. |
| `blue`, `haze` | 1, 0.7 | Klare Luft, Dunst. |
| `ozone` | 1.2 | Nimmt bei tiefer Sonne Grün weg. |
| `lean` | 0.8 | Dunst zur Sonne hin, 0-0.95. |
| `disc`, `size` | 1, 1.2 | Helligkeit der Sonnenscheibe, Breite in Grad. |
| `night`, `ground` | {.004, .007, .016}, {.35, .33, .3} | Lineare Farben des Nachthimmels und unter dem Horizont. |
| `sunLight`, `skyLight` | 1, 1 | Faktoren auf die Zahlen für Sonne und Umgebungslicht. |
| `steps` | je nach Qualität | Samples. |

### Wasser

Wasser über der deckenden Szene. In einer Welt verwenden Sie `world:addWaterSurface(opts)`, das auch `update` aufruft.

```lua
local lake = OWM.Water.new(scene, {
	rect = { -20, -20, 20, 20 }, y = 0, reflection = "mirror",
	waves = { { length = 6, height = 0.1, turn = 10 } },
})
-- jeden Frame, nach der Kamera und vor Render
lake:update()
```

| Methode | Beschreibung |
| --- | --- |
| `world:addWaterSurface(opts)  -> water` | Wasser wie unten, mit der Welt gezeichnet. nil ohne Unterstützung durch die Engine. |
| `OWM.Water.new(scene, opts)  -> water` | Dasselbe für eine Szene. |
| `water:set(looks)  -> nil` | Ändert Zahlen und Farben. Wellen nur, wenn es am Anfang welche hatte. |
| `water:update([r, g, b])  -> nil` | Zeichnet das Spiegelbild, mit diesem Hintergrund (0-255). Nur für `"mirror"` nötig. |
| `water:setVisible(on)  -> nil` | Zeigt oder verbirgt es. Anstelle von ObjSetVisible verwenden. |
| `water:heightAt(x, z, time)  -> number` | Höhe der Wellen, `time` wie bei SetTime. |
| `water:dispose()  -> nil` | Entfernt es. |

| Option | Standard | Beschreibung |
| --- | --- | --- |
| `rect`, `y` | {-10, -10, 10, 10}, 0 | {x0, z0, x1, z1} und die Höhe. |
| `object` | keines | Ein eigenes flaches Objekt anstelle von `rect`. |
| `shallow`, `clear` | {.55, .85, .8}, 3 | Farbe von weißem Licht nach `clear` Einheiten Wasser. |
| `deep` | {.04, .2, .26} | Farbe von tiefem Wasser. |
| `refraction`, `distort` | 0.25, 0.35 | Verzerrung des Bodens und des Spiegelbilds. |
| `roughness`, `glint` | 0.06, 1 | Breite und Stärke der Lichtflecken. |
| `ripples`, `rippleSize`, `rippleSpeed`, `rippleFade` | 0.12, 1.2, 0.6, 0.03 | Kleine Wellen ohne Höhe. Der letzte Wert beruhigt sie mit der Entfernung. |
| `foam`, `foamAmount`, `foamScale` | {.95, .98, 1}, 1, 3 | Farbe, Deckung und Feinheit. |
| `foamWidth`, `crest` | 0.35, 0 | Schaum bis zu dieser Tiefe, Schaum pro Höheneinheit über `y`. |
| `edge` | 0.04 | Tiefe, über die die Wasserlinie einblendet. |
| `waves`, `steep` | keine, 0.6 | Bis zu 4 mal `{length, height, turn, speed}`. `turn` in Grad, 0 ist +z, 90 ist +x. `steep`: wie spitz sie sind. |
| `cells` | 1, mit `waves` je nach Qualität | Zellen des Gitters auf der längeren Seite. |
| `reflection` | `"sky"` | `"sky"` (eine Farbe), `"environment"` (SetEnvironment) oder `"mirror"` (RenderViewReflect). |
| `sky` | {.6, .75, .9} | Farbe für `"sky"` und Hintergrund des Spiegelbilds. Eine Welt übergibt für den Spiegel ihre eigene Himmelsfarbe. |
| `texture`, `mirrorScale` | freie ID, unverändert | ID und Größe des Spiegelbilds. |
| `flowMap`, `flowSpeed` | keine, 0.5 | Textur-ID, gelesen wie beim Materialschlüssel. Einheiten pro Sekunde. |
| `surface`, `material` | keine | Weiteres GLSL nach dem Code des Wassers, weitere Schlüssel für CreateMaterial. |

- Farben sind Anzeigewerte. `reflection`, `flowMap`, `cells` und der Ort stehen nach `new` fest.
- Jedes `"mirror"` zeichnet die Szene noch einmal. Verwenden Sie eines pro Ansicht und `"environment"` für den Rest.
- Das Wasser ist für den Blick von oben gemacht. Von unten gibt es kein Spiegelbild.
- Mit einem eigenen `object` bewegt `waves` dessen Ecken: Geben Sie ihm genug davon.

### Pflanzen

Pflanzen für CreateScatter.

| Methode | Beschreibung |
| --- | --- |
| `OWM.Foliage.scatter(scene, kind, values, plant)  -> scatter, parts` | `kind` ist `"grass"`, `"bush"` oder `"tree"`. `values` sind Schlüssel von CreateScatter, `plant` ändert die Form (`height`, `blades`, `leaves`, `seed` und weitere, siehe `Foliage.defaults`). |
| `OWM.Foliage.free(parts)  -> nil` | Gibt den Scatter mit seinen Meshes und seinem Material frei. |
| `OWM.Foliage.grass(scene, plant, detail)  -> mesh` | Nur ein Mesh, auch `bush` und `tree`. `detail` 0 bis 1. |
| `OWM.Foliage.material(scene, values)  -> material` | Nur das Material. |
