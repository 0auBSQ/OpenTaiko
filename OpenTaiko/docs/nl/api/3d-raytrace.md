<!-- api/3d-raytrace.md -->

# 3D-engine: raytracerwereld <span class="badge-exp">Experimenteel</span>

De path tracer rendert dezelfde scènedata als de rasterizer, met haar materialen en omgeving, en voegt analytische primitieven en een luchtverloop toe. Schakel een scène ernaar over met `scene:SetMode("raytrace")`; [3D-engine: rasterizerwereld](3d.md) beschrijft scènes, objecten, texturen en de gedeelde conventies.

## Scène-aanroepen die de path tracer gebruikt

| Methode | Beschrijving |
| --- | --- |
| `scene:GetRaytracerStatus()  -> string` | Backend-uitlezing voor de raytrace-modus (GPU-compute-timing, CPU-terugval, of CPU-path-tracer); leeg in rastermodi. Zolang de shaders worden gebouwd, begint de tekst met `"preparing ray tracing"`, gevolgd door het aantal programma's dat klaar is, en toont de scène haar rasterbeeld. |
| `scene:SetRaytraceSetting(name, value)  -> nil` | Wijzigt een instelling van de path tracer uit de tabel hieronder. Een verkeerde naam of waarde geeft een fout. |
| `scene:GetRaytraceCounters()  -> string` | Stralen van een recent frame per soort, de GPU-tijd ervan en de tijd per miljoen stralen: `"camera=129600 bounce=77810 mirror=3187 shadow=78536 ms=3.13 msPerMillion=10.82"`. De eerste aanroep start het tellen; dat bouwt een extra programma en maakt het tracen iets trager. Leeg tot het eerste resultaat. |

| Instelling | Waarden |
| --- | --- |
| `"lights"` | `"one"` (standaard): elke treffer zendt één schaduwstraal uit, naar een licht dat wordt gekozen op basis van hoeveel het daar toevoegt. `"all"`: één straal per licht, trager bij veel lichten. Beide komen op hetzelfde beeld uit. |
| `"bounces"` | Langste pad, 1 tot 8 (standaard 8). Met 1 zijn spiegels en glas zwart en krijgen oppervlakken alleen direct licht. |
| `"budget"` | GPU-milliseconden per frame, 0.5 tot 1000 (standaard 9). |
| `"ranges"` | `true` laat elk licht van AddLightRanged en CreateLight eindigen bij zijn bereik; standaard `false`. Met lineair licht staat het altijd aan. |
| `"view"` | `"cost"` toont het aantal doos- en driehoektests per pixel, van zwart via blauw, groen en rood naar wit; `"normal"` (standaard). |

## Path-tracer-materialen en -primitieven

Objecten, onderdelen van modellen en primitieven krijgen de materialen van CreateMaterial en LoadMaterial (zie [Materialen](3d.md)); zonder materiaal toont een object zijn textuur en vlakke kleur. Alleen de path tracer tekent primitieven en het luchtverloop. Primitief-id's beginnen bij 0.

- Objecten die dezelfde mesh tonen, delen de driehoeken ervan. Veel kopieën van één model kosten dus weinig geheugen.
- De zoekboom van een mesh met 4096 driehoeken of meer wordt naast het frame gebouwd. Het rasterbeeld blijft staan tot de eerste klaar zijn; latere verschijnen zodra ze af zijn.
- Ook vormen, dozen en bollen worden via een boom doorzocht. Alleen vlakken worden door elke straal getest.

Hoe materialen worden gelezen:

- Gebruikte sleutels: `color`, `opacity`, `colorMap`, `roughness`, `metalness`, `ormMap`, `normalMap`, `normalScale`, `normalGreenDown`, `emissive`, `emissiveStrength`, `emissiveMap`, `specular`, `specularColor`, `ior`, `clearcoat`, `clearcoatRoughness`, `transmission`, `alphaMode` en de waarde `"unlit"` van `model`. Van de andere sleutels tellen alleen de `ray`-sleutels hieronder. Het log noemt de maps, lagen en code waar een materiaal zonder wordt getekend.
- Modellen tonen alleen materialen die met ObjSetMaterial zijn ingesteld. Die uit het modelbestand zijn voor de GPU-rasterizer.
- Alle maps delen de schaal, verschuiving en draaiing van de eerste map die ze heeft, en de eerste uv-set. `cut` snijdt altijd bij 0.5. Oppervlakken met blend of dither laten een deel van het licht recht door.
- Met `transmission` buigt licht volgens `ior` en neemt het onderweg de kleur van het materiaal aan. Een `roughness` boven 0 geeft matglas. De driehoeken van een glazen mesh hebben de volgorde nodig die bij MatSetType staat.
- Een zwarte `color` met `emissive` is een lamp: die belicht de scène en blokkeert geen puntlichten, dus een puntlicht kan in zijn lamp zitten.
- `rayColor` en `rayEmissive` vervangen `color` en `emissive` alleen in de path tracer. `emissiveStrength` vermenigvuldigt nog steeds.
- Metalen vanaf `roughness` 0.1 tonen puntlichten en de zon, gladdere alleen wat een spiegel toont. Glas laat beide door in zijn kleur, zonder ze te buigen.
- Emissieve objecten, dozen, torussen en bollen belichten de scène met weinig ruis. Emissie uit een textuur, of op objecten met gaten, geeft meer ruis. Dat geldt ook voor licht boven 4096 emissieve driehoeken in de scène.
- `rayPattern` buigt het oppervlak in een patroon zonder textuur: `"none"`, `"wood"`, `"perlin"` of `"waves"`. `"wood"` maakt de kleur ook donkerder in ringen.
- Een quad van ObjAddQuadFlat vermenigvuldigt het materiaal met zijn kleur uit ObjSetPass, die zwart begint.

Licht- en tooninstellingen van de scène:

- SetEnvironment met `"image"` of `"gradient"` vervangt het luchtverloop: stralen die de scène verlaten zien het, en heldere plekken erin werpen zachte schaduwen. Het vervangt ook SetAmbient, voor het deel dat `diffuse` aangeeft (standaard 1). `"sky"`, `"scene"`, een ontbrekende textuur en sterkte 0 behouden het verloop van SetSky.
- SetExposure en de curves van SetToneMap werken op de GPU, behalve `custom`. De CPU-path-tracer heeft alleen de exposure.
- Automatische exposure, `table` en `bloom` doen hier niets.
- Zonder curve drukt de path tracer fel licht samen. Met SetLinearLight, of `hdr = true` in SetToneMap, kapt hij licht boven 1 af.
- SetCameraOrtho werkt.

De path tracer tekent sprites als alfa-geteste quads, laat stralen door de uitgesneden texels van texturen en sprites en past ObjSetTint, ObjSetColor en ObjSetEmissive toe. Hij werpt echte schaduwen en laat daarom sprites die plat op de grond liggen (billboard 3) en ObjAddSpriteQuad-sprites met cutout 0 weg, die schaduwen en decals vervangen. Naast de puntlichten belicht SetSun de scène als gericht licht met schaduwen en SetAmbient als licht uit alle richtingen op diffuse oppervlakken; geen van beide is in de lucht te zien.

NewMaterial en de MatSet-aanroepen maken eenvoudige materialen voor alleen de path tracer, met kleuren in lineair licht.

| Methode | Beschrijving |
| --- | --- |
| `scene:SetSky(tr, tg, tb, br, bg, bb, strength)  -> nil` | Luchtverloop (lineair 0-1) van de bovenkleur naar de onderkleur, geschaald met `strength`; het belicht de scène wanneer stralen ontsnappen. Sterkte 0 geeft een zwarte studio. |
| `scene:NewMaterial()  -> id` | Maakt een eenvoudig materiaal (standaard diffuus, kleur 0.8, 0.8, 0.8) en geeft zijn id terug, vanaf 0. |
| `scene:MatSetType(id, type)  -> nil` | `"diffuse"`, `"metal"`, `"glass"` of `"emissive"`. Een glazen mesh heeft driehoeken nodig waarvan de hoeken a, b, c van buitenaf gezien op het scherm met de klok mee lopen, zodat `(b - a) × (c - a)` uit het glas wijst: aan die richting ziet de path tracer welke kant binnen is. |
| `scene:MatSetAlbedo(id, r, g, b)  -> nil` | Basiskleur (lineair 0-1); tint de reflectie bij metaal. |
| `scene:MatSetRoughness(id, rough)  -> nil` | 0 = scherpe spiegel of helder glas, 1 = volledig ruw. |
| `scene:MatSetIOR(id, ior)  -> nil` | Brekingsindex voor glas (1 tot 3). |
| `scene:MatSetEmission(id, r, g, b, strength)  -> nil` | Emissiekleur maal sterkte; emissieve oppervlakken belichten de scène. Ze blokkeren geen puntlichten, dus een licht kan in zijn lamp zitten. |
| `scene:MatSetTexture(id, texId)  -> nil` | Albedotextuur (een geregistreerd textuur-id), gesampled via UV; -1 = geen. |
| `scene:MatSetNormalMap(id, preset)  -> nil` | Procedurele normalmap: `"none"`, `"wood"`, `"perlin"` of `"waves"`. |
| `scene:MatSetNormalMapTexture(id, texId)  -> nil` | Normalmaptextuur in tangentruimte (RGB-gecodeerde normaal) voor getextureerde geometrie; overschrijft de preset. -1 wist. |
| `scene:AddSphere(cx, cy, cz, r, mat)  -> id` | Bolprimitief. `mat` is een materiaal of een nummer van NewMaterial; nil of -1 = geen. |
| `scene:AddPlane(px, py, pz, nx, ny, nz, mat)  -> id` | Oneindig vlak door een punt met de gegeven normaal (automatisch genormaliseerd). |
| `scene:AddBox(minx, miny, minz, maxx, maxy, maxz, mat)  -> id` | As-uitgelijnde doosprimitief. |
| `scene:AddTorus(cx, cy, cz, R, r, axis, mat)  -> id` | Torus met grote straal `R`, kleine straal `r`, as 0 = X, 1 = Y, 2 = Z. |
| `scene:AddSDF(preset, cx, cy, cz, sx, sy, sz, mat)  -> id` | Ray-marched signed-distance-vorm: `"sphere"`, `"roundbox"`, `"torus"`, `"capsule"`, `"gyroid"`, `"octahedron"`, `"gem"` of `"diamond"`. `"roundbox"` neemt de halve afmetingen (sx, sy, sz). `"torus"` ligt rond Y met ringstraal sx en buisstraal sy. `"capsule"` staat langs Y met halve lengte sx, zonder de ronde uiteinden, en straal sy. De andere gebruiken alleen sx. |
| `scene:CreateShape(options)  -> shape` | Een vorm geschreven in shadercode, voor de GPU-path-tracer. Zie Vormen uit code. Een onbekende optie geeft een fout. |
| `scene:AddSDF(shape, cx, cy, cz, sx, sy, sz, mat)  -> id` | Plaatst een vorm van CreateShape met zijn midden op (cx, cy, cz), in een doos met de halve afmetingen (sx, sy, sz). Het oppervlak eindigt bij de doos. |
| `scene:ClearPrimitives()  -> nil` | Verwijdert alle primitieven. |
| `scene:ClearRaytraceModel()  -> nil` | Verwijdert alle materialen, puntlichten en primitieven, ook die van CreateMaterial en CreateLight. |

### Vormen uit code

Opties van CreateShape:

| Optie | Standaard | Beschrijving |
| --- | --- | --- |
| `code` | verplicht | Inhoud van een GLSL-functie die de afstand van `p` tot het oppervlak teruggeeft, binnenin onder 0. `vec3 p` begint in het midden van de vorm, `vec3 size` bevat zijn halve afmetingen. |
| `globals` | `""` | Functies en constanten die de code gebruikt. |
| `step` | 1 | Factor voor de afstand, boven 0 tot en met 1. Verlaag hem als het oppervlak gaten heeft: gedraaide of golvende vormen geven te lange afstanden terug. |

| Methode | Beschrijving |
| --- | --- |
| `shape:GetError()  -> string` | Wat de shadercompiler meldde; leeg als de vorm werkt of nog niet is getekend. |
| `shape:Dispose()  -> nil` | Verwijdert de vorm en elke plek waar hij in de scène staat. |
| `shape.Disposed  -> boolean` | True zodra de vorm is verwijderd. |

```lua
local blob = scene:CreateShape{
    code = "return length(p) - size.x * 0.85 - bumps(p) * 0.06;",
    globals = "float bumps(vec3 q){ return sin(9.0 * q.x) * sin(9.0 * q.y) * sin(9.0 * q.z); }",
    step = 0.8,
}
scene:AddSDF(blob, 0, 1, 0, 0.9, 0.9, 0.9, gold)
```

- Een vorm kan vaak worden geplaatst. Maak vormen tijdens het laden van de stage: elke nieuwe vorm bouwt de programma's opnieuw.
- Een naam in `globals` mag niet worden gebruikt door een andere vorm met andere `globals`.
- Een vorm waarvan de code niet compileert, wordt weggelaten, met een regel in het log. De rest van de scène wordt getekend.
- De CPU-path-tracer laat vormen uit code weg.
- Primitieven verwijderen verandert de id's van de primitieven erna.
