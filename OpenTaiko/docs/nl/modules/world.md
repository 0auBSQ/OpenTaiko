<!-- modules/world.md -->

# World <span class="badge-exp">Experimenteel</span>

## World.OWM3d

De 3D-wereldengine achter Mijn kamer en de verhaalscènes van de meegeleverde skin, gebouwd op de [rasterizerwereld](../api/3d.md) en de [fysica](../api/3d-physics.md) van de engine. Hij maakt van kaartdata een speelbare plek: terrein uit een raster of een heightmap met bijpassende collision, glTF-modellen, personages die botsen en glijden, een camera die niet door muren gaat, triggers, een dag-en-nachtcyclus, weer en water.

<div class="callout">
OWM3d is experimenteel, net als de 3D-engine waarop het rust: zijn functies, zijn kaartformaat en zijn standaardwaarden kunnen tussen releases veranderen zonder overgangsperiode. Test een skin die het gebruikt na elke update opnieuw.
</div>

`require("World.OWM3d")` geeft een façade terug met de onderdelen die een stage zelf aanmaakt:

| Veld | Wat het is |
| --- | --- |
| `World` | De wereld (`World.OWM3d.core`): `World.new{ rw, rh, screenW, screenH, gridW, gridH, lit, hour, yaw, pitch, fov, dist }` maakt een scène en elk subsysteem aan. |
| `Camera` | De camera-opstellingen (`iso`, `interior`, `orbit`, of een tabel met `yaw`, `pitch`, `fov`, `dist`), volgen, cirkelen en zoomen, en de botsingsarm (uit tot `world.cam.collide = true`). |
| `Json` | De lezer van kaartbestanden: `Json.loadMap(dir)` leest `<dir>/map.json` in gewone Lua-tabellen, met de standaardwaarden toegepast. |
| `IsoMap` | Rasterkaarten: de vloeren, hellingen, muren en gebouwen van een raster van cellen, met dezelfde driehoeken als collision. |
| `Terrain` | Heightmapkaarten: een mesh uit een hoogteveld, splat-texturering en gras. |
| `NPC` | Personages die rond een thuispunt rondzwerven of stilstaan. `setTalking(true)` laat ze stoppen, `faceTowards(x, z, world)` draait ze naar de speler. |
| `ModelIcon` | Een miniatuur van een 3D-model, één keer in een kleine scène gerenderd en daarna als een textuur getekend (catalogus- en winkelpictogrammen). |
| `Light` | Zet weergavegetallen van licht om in lineaire voor SetLinearLight: `Light.sun`, `Light.point` en `Light.glow`. |
| `Bloom` | Gloed van felle delen, zie Tooncurve en exposure op [de rasterizerpagina](../api/3d.md). |
| `Rays`, `Focus`, `Air` | Lichtbundels, scherptediepte en een lucht, zie Mist en lucht. |
| `Water` | Water dat de scène eronder toont, zie Water. |
| `Foliage` | Planten voor CreateScatter, zie Begroeiing. |
| `version` | Het versienummer van de façade (1). |

Een wereld die met `World.new` is gemaakt, draagt de rest als velden: `world.phys` (benoemde collidergroepen, character controllers, raycasts), `world.models` (modelinstanties), `world.triggers` (volumes die groepen schakelen, de camera-opstelling wisselen, teleporteren, van kaart wisselen of een functie uitvoeren), `world.particles`, `world.weather` (`clear`, `rain`, `storm`, `snow`, `sakura`, `embers`), `world.water`, `world.daynight` en `world.cam`. Elk onderdeel is ook een eigen module, `World.OWM3d.<part>`; `phys` is `World.OWM3d.physics` en `cam` is `World.OWM3d.camera`.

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
    world:update(dt, px, py, pz)   -- de positie van de speler, voor triggers, deuren en weer; world.cam:follow(x, y, z) beweegt de camera
end

function draw()
    world:render()
    world:blit()
end
```

Kaartmappen, modellen en texturen zijn bestanden van de stage: relatieve paden worden opgelost ten opzichte van de map van de aanroepende stage. Roep `world:dispose()` aan wanneer de stage klaar is met de wereld.

### Methoden van een wereld

| Methode | Beschrijving |
| --- | --- |
| `world:registerMap(id, def)`, `world:loadMap(id, spawn)`, `world:unloadMap()`, `world:currentMap()` | Kaarten op naam. Een kaart zonder `sky.hour` volgt de klok van de pc; `hour` van `World.new` geldt tot de eerste loadMap. |
| `world.daynight:setHour(hour)  -> nil` | Tijd van de dag, 0 tot 24. |
| `world:setLight(yaw, pitch)  -> nil` | Richting van de zon in graden, voor een wereld zonder de dagcyclus. |
| `world:setLinearLight(on)  -> boolean` | SetLinearLight waarbij de lichten van de wereld worden omgezet. Roep het direct na `World.new` aan. |
| `world:glow(r, g, b, lit)`, `world:lampNumbers(r, g, b, k)  -> numbers` | Weergavegetallen van je eigen gloed en lampen als getallen voor de scène. |
| `world:setFog(on, near, far)  -> nil` | Afstandsmist in de kleur van de horizon. |
| `world:setSolidSky(r, g, b)  -> nil` | Eén kleur (0-255) voor de lucht, nil brengt de daglucht terug. |
| `world:setTransparentSky()  -> nil` | Tekent over wat de stage vóór `blit` heeft getekend. |
| `world:setDiorama(tilt, sat, vig, bloom)  -> nil` | SetDiorama van de scène, nil schakelt het uit. |
| `world:setShadowFilter(soft, fade)`, `world:setCelShade(k)  -> boolean` | Zachte schaduwranden; licht in stappen, sterkte `k` 0 tot 1. |
| `world:setPostShader(src)`, `world:setPostUniform(slot, a, b, c, d)  -> nil` | Dezelfde aanroepen van de scène. |
| `world:project(x, y, z)  -> x, y, depth` | Schermpositie van een punt. |
| `world:screenToCell(mx, my)  -> c, r` | Rastercel die het dichtst bij een schermpositie ligt, nil als er geen in de buurt is. |
| `world:cellToWorld(c, r)`, `world:worldToCell(x, z)`, `world:footprintCenter(c, r, w, h)` | Rastercellen en wereldposities. `world:setGridSize(w, h)` stelt het raster in. |
| `world:texIdFor(name)  -> number` | Een eigen textuur-id voor elke naam. |
| `world:getMemoryStats()  -> table` | Lua-geheugen, texturen, objecten en fysicadriehoeken. |

| Camera en triggers | Beschrijving |
| --- | --- |
| `world.cam:follow(x, y, z, k)`, `world.cam:setTarget(x, y, z)  -> nil` | Beweegt naar een punt met snelheid `k` (8), of in één keer. |
| `world.cam:setRig(rig)`, `world.cam:blendRig(rig, seconds)  -> nil` | Wisselt de camera-opstelling in één keer of geleidelijk. |
| `world.cam:orbit(yaw, pitch)`, `world.cam:zoom(d)`, `world.cam:setYaw(yaw)`, `world.cam:setPitch(pitch)  -> nil` | Draaien en zoomen. |
| `world.triggers:interactHere(x, y, z)  -> trigger` | De `"interact"`-trigger op die plek of nil. `world.triggers:fire(trigger)` voert hem uit. |

### Mist en lucht

Deze methoden van een wereld staan uit tot ze worden aangeroepen, en nil schakelt ze weer uit. Ze hebben ondersteuning van de engine nodig: zonder die geven de mistmethoden false terug en de andere nil. De onderdelen kunnen ook zonder wereld op een scène worden gebruikt.

| Methode | Beschrijving |
| --- | --- |
| `world:setHeightFog(values)  -> boolean` | SetHeightFog van de scène, zie [de rasterizerpagina](../api/3d.md). |
| `world:setVolumetricFog(values)  -> boolean` | SetVolumetricFog van de scène. |
| `world:setRays(opts)  -> rays` | Lichtbundels. De dagcyclus beweegt de zon. |
| `world:setFocus(opts)  -> focus` | Scherptediepte. Zonder `distance` volgt die het cameradoel. |
| `world:setAir(opts)  -> air` | Lucht volgens de hoogte van de zon. De dagcyclus neemt het licht ervan over. |

Een scène heeft van rays, focus en air elk één: een nieuwe vervangt de vorige. Geef `linear = true` mee aan `new` als de scène lineair licht heeft. De methoden van de wereld doen dat vanzelf als je er `world:setLinearLight(true)` vóór aanroept.

| Methode | Beschrijving |
| --- | --- |
| `OWM.Rays.new(scene, opts)  -> rays` | Bundels uit de zonschaduw, of uit de heldere lucht op het scherm. |
| `rays:setSun(x, y, z, r, g, b)  -> nil` | Richting naar de zon en haar licht. |
| `rays:setAmount(amount)  -> nil` | Sterkte, 0 voor geen. |
| `OWM.Focus.new(scene, opts)  -> focus` | Scherptediepte met ronde lichtvlekken. |
| `focus:set(distance, zone, strength, size)  -> nil` | Wijzigt waarden, nil laat een waarde zoals ze is. |
| `focus:lookAt(x, y, z)  -> nil` | Scherp op een punt. Roep het aan nadat de camera is ingesteld. |
| `OWM.Air.new(scene, opts)  -> air` | Installeert de luchtshader. |
| `air:setSun(height, turn)  -> light` | Graden boven de horizon en rondom (0 = +z, 90 = +x). |
| `air:apply()  -> nil` | Stuurt SetSun en SetAmbient. |
| `air:update([aspect [, fov]])  -> nil` | Roep het elk frame aan, nadat de camera is ingesteld. |
| `OWM.Air.colours(height, opts)  -> light` | Alleen de getallen, zonder scène. |
| `rays:dispose()`, `focus:dispose()`, `air:dispose()  -> nil` | Verwijdert het. |

`light` heeft `sun` en `ambient` (getallen voor SetSun en SetAmbient) en de kleuren 0-1 `fog`, `horizon`, `zenith` en `glow` (naast de zon).

```lua
local air = OWM.Air.new(scene, {})
local light = air:setSun(12, 90); air:apply()
scene:SetHeightFog { color = light.fog, sunColor = light.glow }
scene:SetEnvironment { from = "sky" }
-- elk frame
air:update(scene.Width / scene.Height)
```

| Optie van Rays | Standaard | Beschrijving |
| --- | --- | --- |
| `from` | `"shadow"` | `"shadow"` heeft SetShadows en de zon nodig, `"sky"` heeft een luchtshader nodig. |
| `color`, `amount` | van de zon, 1 | Kleur en sterkte. |
| `steps`, `scale` | volgens kwaliteit | Samples, grootte van het beeld. |
| `length`, `density` | 40, 0.03 | Voor `"shadow"`: reikwijdte, nevel per eenheid. |
| `side`, `power`, `outside` | 0.15, 6, 0 | Voor `"shadow"`: deel van het licht dat haaks op de zon te zien is, hoe smal de gloed is, licht naast de schaduwmap. |
| `size`, `reach` | 0.35, 0.8 | Voor `"sky"`: gloed rond de zon in beeldhoogtes, lengte van de bundels. |

| Optie van Focus | Standaard | Beschrijving |
| --- | --- | --- |
| `distance`, `zone` | 10, 1 | Diepte die scherp is, grootte van de scherpe zone. |
| `strength`, `size` | 1, 0.012 | Hoe snel de onscherpte toeneemt, grootste straal in beeldhoogtes. |
| `bright` | 2 | Gewicht van heldere punten. |
| `samples`, `scale` | volgens kwaliteit | Samples, grootte van het beeld. |

| Optie van Air | Standaard | Beschrijving |
| --- | --- | --- |
| `exposure`, `strength` | 1, 20 | Helderheid, licht van de zon. |
| `blue`, `haze` | 1, 0.7 | Heldere lucht, nevel. |
| `ozone` | 1.2 | Neemt groen weg bij een lage zon. |
| `lean` | 0.8 | Nevel naar de zon toe, 0-0.95. |
| `disc`, `size` | 1, 1.2 | Helderheid van de zonneschijf, breedte in graden. |
| `night`, `ground` | {.004, .007, .016}, {.35, .33, .3} | Lineaire kleuren van de nachtlucht en onder de horizon. |
| `sunLight`, `skyLight` | 1, 1 | Factoren op de getallen van zon en omgevingslicht. |
| `steps` | volgens kwaliteit | Samples. |

### Water

Water over de ondoorzichtige scène. Gebruik in een wereld `world:addWaterSurface(opts)`, dat ook `update` aanroept.

```lua
local lake = OWM.Water.new(scene, {
	rect = { -20, -20, 20, 20 }, y = 0, reflection = "mirror",
	waves = { { length = 6, height = 0.1, turn = 10 } },
})
-- elk frame, na de camera en vóór Render
lake:update()
```

| Methode | Beschrijving |
| --- | --- |
| `world:addWaterSurface(opts)  -> water` | Water zoals hieronder, getekend met de wereld. nil zonder ondersteuning van de engine. |
| `OWM.Water.new(scene, opts)  -> water` | Hetzelfde voor een scène. |
| `water:set(looks)  -> nil` | Wijzigt getallen en kleuren. Golven alleen als het water er bij het begin had. |
| `water:update([r, g, b])  -> nil` | Tekent het spiegelbeeld, met deze achtergrond (0-255). Alleen nodig voor `"mirror"`. |
| `water:setVisible(on)  -> nil` | Toont of verbergt het. Gebruik dit in plaats van ObjSetVisible. |
| `water:heightAt(x, z, time)  -> number` | Hoogte van de golven, `time` zoals in SetTime. |
| `water:dispose()  -> nil` | Verwijdert het. |

| Optie | Standaard | Beschrijving |
| --- | --- | --- |
| `rect`, `y` | {-10, -10, 10, 10}, 0 | {x0, z0, x1, z1} en de hoogte. |
| `object` | geen | Een eigen vlak object in plaats van `rect`. |
| `shallow`, `clear` | {.55, .85, .8}, 3 | Kleur van wit licht na `clear` eenheden water. |
| `deep` | {.04, .2, .26} | Kleur van diep water. |
| `refraction`, `distort` | 0.25, 0.35 | Vervorming van de grond en van het spiegelbeeld. |
| `roughness`, `glint` | 0.06, 1 | Breedte en sterkte van de lichtvlekken. |
| `ripples`, `rippleSize`, `rippleSpeed`, `rippleFade` | 0.12, 1.2, 0.6, 0.03 | Kleine golven zonder hoogte. De laatste dempt ze met de afstand. |
| `foam`, `foamAmount`, `foamScale` | {.95, .98, 1}, 1, 3 | Kleur, bedekking en fijnheid. |
| `foamWidth`, `crest` | 0.35, 0 | Schuim tot deze diepte, schuim per eenheid hoogte boven `y`. |
| `edge` | 0.04 | Diepte waarover de waterlijn opkomt. |
| `waves`, `steep` | geen, 0.6 | Tot 4 keer `{length, height, turn, speed}`. `turn` in graden, 0 is +z, 90 is +x. `steep`: hoe puntig ze zijn. |
| `cells` | 1, met `waves` volgens kwaliteit | Cellen van het raster aan de langste zijde. |
| `reflection` | `"sky"` | `"sky"` (één kleur), `"environment"` (SetEnvironment) of `"mirror"` (RenderViewReflect). |
| `sky` | {.6, .75, .9} | Kleur voor `"sky"`, en de achtergrond van de spiegel. Een wereld geeft voor de spiegel haar eigen luchtkleur door. |
| `texture`, `mirrorScale` | vrij id, ongewijzigd | Id en grootte van het spiegelbeeld. |
| `flowMap`, `flowSpeed` | geen, 0.5 | Textuur-id, gelezen zoals bij de materiaalsleutel. Eenheden per seconde. |
| `surface`, `material` | geen | Meer GLSL na de code van het water, meer sleutels voor CreateMaterial. |

- Kleuren zijn weergavewaarden. `reflection`, `flowMap`, `cells` en de plaats liggen na `new` vast.
- Elke `"mirror"` tekent de scène nog een keer. Gebruik er één per weergave en `"environment"` voor de rest.
- Het water is gemaakt om van boven te worden gezien. Van onderen is er geen spiegelbeeld.
- Bij een eigen `object` verplaatsen `waves` de hoeken ervan: geef het er genoeg.

### Begroeiing

Planten voor CreateScatter.

| Methode | Beschrijving |
| --- | --- |
| `OWM.Foliage.scatter(scene, kind, values, plant)  -> scatter, parts` | `kind` is `"grass"`, `"bush"` of `"tree"`. `values` zijn sleutels van CreateScatter, `plant` wijzigt de vorm (`height`, `blades`, `leaves`, `seed` en andere, zie `Foliage.defaults`). |
| `OWM.Foliage.free(parts)  -> nil` | Geeft de scatter met zijn meshes en materiaal vrij. |
| `OWM.Foliage.grass(scene, plant, detail)  -> mesh` | Eén losse mesh, ook `bush` en `tree`. `detail` 0 tot 1. |
| `OWM.Foliage.material(scene, values)  -> material` | Alleen het materiaal. |
