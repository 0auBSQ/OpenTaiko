<!-- modules/world.md -->

# World <span class="badge-exp">Expérimental</span>

## World.OWM3d

Le moteur de monde 3D derrière Ma Chambre et les scènes d'histoire du skin fourni, construit sur le [monde du rastériseur](../api/3d.md) et la [physique](../api/3d-physics.md) du moteur. Il transforme des données de carte en un lieu jouable : un terrain en grille ou en heightmap avec la collision correspondante, des modèles glTF, des personnages qui entrent en collision et glissent, une caméra qui ne traverse pas les murs, des déclencheurs, un cycle jour-nuit, la météo et l'eau.

<div class="callout">
OWM3d est expérimental, comme le moteur 3D sur lequel il repose : ses fonctions, son format de carte et ses valeurs par défaut peuvent changer d'une version à l'autre sans période de dépréciation. Testez de nouveau un skin qui l'utilise après chaque mise à jour.
</div>

`require("World.OWM3d")` renvoie une façade avec les parties qu'un stage crée lui-même :

| Champ | Ce que c'est |
| --- | --- |
| `World` | Le monde (`World.OWM3d.core`) : `World.new{ rw, rh, screenW, screenH, gridW, gridH, lit, hour, yaw, pitch, fov, dist }` crée une scène et chaque sous-système. |
| `Camera` | Les configurations de caméra (`iso`, `interior`, `orbit`, ou une table de `yaw`, `pitch`, `fov`, `dist`), le suivi, l'orbite et le zoom, et la perche anticollision (désactivée jusqu'à `world.cam.collide = true`). |
| `Json` | Le lecteur de fichiers de carte : `Json.loadMap(dir)` lit `<dir>/map.json` dans de simples tables Lua, valeurs par défaut appliquées. |
| `IsoMap` | Les cartes en grille : les sols, rampes, murs et bâtiments d'une grille de cellules, avec les mêmes triangles comme collision. |
| `Terrain` | Les cartes en heightmap : un maillage tiré d'un champ de hauteurs, du texturage par splat et de l'herbe. |
| `NPC` | Des personnages qui flânent autour d'un point d'attache ou attendent. `setTalking(true)` les arrête, `faceTowards(x, z, world)` les tourne vers le joueur. |
| `ModelIcon` | Une vignette d'un modèle 3D, rendue une fois dans une petite scène puis dessinée comme une texture (icônes de catalogue et de boutique). |
| `Light` | Convertit des nombres de lumière d'affichage en nombres linéaires pour SetLinearLight : `Light.sun`, `Light.point` et `Light.glow`. |
| `Bloom` | Lueur des parties claires, voir Courbe tonale et exposition sur [la page du rastériseur](../api/3d.md). |
| `Rays`, `Focus`, `Air` | Rayons de lumière, profondeur de champ et un ciel, voir Brouillard et ciel. |
| `Water` | De l'eau qui montre la scène en dessous, voir Eau. |
| `Foliage` | Des plantes pour CreateScatter, voir Végétation. |
| `version` | Le numéro de version de la façade (1). |

Un monde créé avec `World.new` porte le reste sous forme de champs : `world.phys` (groupes de colliders nommés, contrôleurs de personnage, raycasts), `world.models` (instances de modèles), `world.triggers` (des volumes qui basculent des groupes, changent la configuration de caméra, téléportent, changent de carte ou exécutent une fonction), `world.particles`, `world.weather` (`clear`, `rain`, `storm`, `snow`, `sakura`, `embers`), `world.water`, `world.daynight` et `world.cam`. Chaque partie est aussi un module à part entière, `World.OWM3d.<part>` ; `phys` est `World.OWM3d.physics` et `cam` est `World.OWM3d.camera`.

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
    world:update(dt, px, py, pz)   -- la position du joueur, pour les déclencheurs, les portes et la météo ; world.cam:follow(x, y, z) déplace la caméra
end

function draw()
    world:render()
    world:blit()
end
```

Les dossiers de cartes, les modèles et les textures sont des fichiers du stage : les chemins relatifs se résolvent par rapport au dossier du stage appelant. Appelez `world:dispose()` quand le stage n'a plus besoin du monde.

### Méthodes d'un monde

| Méthode | Description |
| --- | --- |
| `world:registerMap(id, def)`, `world:loadMap(id, spawn)`, `world:unloadMap()`, `world:currentMap()` | Cartes par nom. Une carte sans `sky.hour` suit l'horloge du PC, le `hour` de `World.new` vaut jusqu'au premier loadMap. |
| `world.daynight:setHour(hour)  -> nil` | Heure de la journée, 0 à 24. |
| `world:setLight(yaw, pitch)  -> nil` | Direction du soleil en degrés, pour un monde sans cycle jour-nuit. |
| `world:setLinearLight(on)  -> boolean` | SetLinearLight avec les lumières du monde converties. À appeler juste après `World.new`. |
| `world:glow(r, g, b, lit)`, `world:lampNumbers(r, g, b, k)  -> numbers` | Convertit les nombres d'affichage de vos propres lueurs et lampes en nombres pour la scène. |
| `world:setFog(on, near, far)  -> nil` | Brouillard de distance de la couleur de l'horizon. |
| `world:setSolidSky(r, g, b)  -> nil` | Une seule couleur (0-255) pour le ciel, nil rétablit le ciel de jour. |
| `world:setTransparentSky()  -> nil` | Dessine par-dessus ce que le stage a dessiné avant `blit`. |
| `world:setDiorama(tilt, sat, vig, bloom)  -> nil` | SetDiorama de la scène, nil le désactive. |
| `world:setShadowFilter(soft, fade)`, `world:setCelShade(k)  -> boolean` | Bords d'ombre doux ; lumière par paliers, force `k` de 0 à 1. |
| `world:setPostShader(src)`, `world:setPostUniform(slot, a, b, c, d)  -> nil` | Les mêmes appels que ceux de la scène. |
| `world:project(x, y, z)  -> x, y, depth` | Position d'un point à l'écran. |
| `world:screenToCell(mx, my)  -> c, r` | Cellule de grille la plus proche d'une position à l'écran, nil quand aucune n'est proche. |
| `world:cellToWorld(c, r)`, `world:worldToCell(x, z)`, `world:footprintCenter(c, r, w, h)` | Cellules de grille et positions monde. `world:setGridSize(w, h)` définit la grille. |
| `world:texIdFor(name)  -> number` | Un identifiant de texture propre à chaque nom. |
| `world:getMemoryStats()  -> table` | Mémoire Lua, textures, objets et triangles physiques. |

| Caméra et déclencheurs | Description |
| --- | --- |
| `world.cam:follow(x, y, z, k)`, `world.cam:setTarget(x, y, z)  -> nil` | Va vers un point à la vitesse `k` (8), ou d'un coup. |
| `world.cam:setRig(rig)`, `world.cam:blendRig(rig, seconds)  -> nil` | Change la configuration d'un coup ou progressivement. |
| `world.cam:orbit(yaw, pitch)`, `world.cam:zoom(d)`, `world.cam:setYaw(yaw)`, `world.cam:setPitch(pitch)  -> nil` | Rotation et zoom. |
| `world.triggers:interactHere(x, y, z)  -> trigger` | Le déclencheur `"interact"` à cet endroit ou nil. `world.triggers:fire(trigger)` l'exécute. |

### Brouillard et ciel

Ces méthodes d'un monde sont désactivées jusqu'à leur appel, et nil les désactive de nouveau. Elles ont besoin d'une prise en charge par le moteur : sans elle, les méthodes de brouillard renvoient false et les autres nil. Les parties peuvent aussi servir sur une scène sans monde.

| Méthode | Description |
| --- | --- |
| `world:setHeightFog(values)  -> boolean` | SetHeightFog de la scène, voir [la page du rastériseur](../api/3d.md). |
| `world:setVolumetricFog(values)  -> boolean` | SetVolumetricFog de la scène. |
| `world:setRays(opts)  -> rays` | Rayons de lumière. Le cycle jour-nuit déplace le soleil. |
| `world:setFocus(opts)  -> focus` | Profondeur de champ. Sans `distance`, elle suit la cible de la caméra. |
| `world:setAir(opts)  -> air` | Ciel calculé d'après la hauteur du soleil. Le cycle jour-nuit en prend la lumière. |

Une scène a un seul rays, un seul focus et un seul air : un nouveau remplace le précédent. Passez `linear = true` à `new` quand la scène est en lumière linéaire. Les méthodes du monde le font d'elles-mêmes si vous appelez `world:setLinearLight(true)` avant elles.

| Méthode | Description |
| --- | --- |
| `OWM.Rays.new(scene, opts)  -> rays` | Rayons tirés de l'ombre du soleil, ou du ciel clair à l'écran. |
| `rays:setSun(x, y, z, r, g, b)  -> nil` | Direction vers le soleil et sa lumière. |
| `rays:setAmount(amount)  -> nil` | Intensité, 0 pour aucune. |
| `OWM.Focus.new(scene, opts)  -> focus` | Profondeur de champ avec des points lumineux ronds. |
| `focus:set(distance, zone, strength, size)  -> nil` | Change des valeurs, nil laisse une valeur telle quelle. |
| `focus:lookAt(x, y, z)  -> nil` | Net sur un point. À appeler après avoir réglé la caméra. |
| `OWM.Air.new(scene, opts)  -> air` | Installe le shader de ciel. |
| `air:setSun(height, turn)  -> light` | Degrés au-dessus de l'horizon et autour (0 = +z, 90 = +x). |
| `air:apply()  -> nil` | Envoie SetSun et SetAmbient. |
| `air:update([aspect [, fov]])  -> nil` | À appeler à chaque frame, après avoir réglé la caméra. |
| `OWM.Air.colours(height, opts)  -> light` | Les nombres seuls, sans scène. |
| `rays:dispose()`, `focus:dispose()`, `air:dispose()  -> nil` | Le retire. |

`light` contient `sun` et `ambient` (nombres pour SetSun et SetAmbient) et les couleurs 0-1 `fog`, `horizon`, `zenith` et `glow` (à côté du soleil).

```lua
local air = OWM.Air.new(scene, {})
local light = air:setSun(12, 90); air:apply()
scene:SetHeightFog { color = light.fog, sunColor = light.glow }
scene:SetEnvironment { from = "sky" }
-- à chaque frame
air:update(scene.Width / scene.Height)
```

| Option de Rays | Défaut | Description |
| --- | --- | --- |
| `from` | `"shadow"` | `"shadow"` nécessite SetShadows et le soleil, `"sky"` nécessite un shader de ciel. |
| `color`, `amount` | celle du soleil, 1 | Couleur et intensité. |
| `steps`, `scale` | selon la qualité | Échantillons, taille de l'image. |
| `length`, `density` | 40, 0.03 | Pour `"shadow"` : portée, brume par unité. |
| `side`, `power`, `outside` | 0.15, 6, 0 | Pour `"shadow"` : part de la lumière vue perpendiculairement au soleil, à quel point la lueur est étroite, lumière en dehors de la carte d'ombres. |
| `size`, `reach` | 0.35, 0.8 | Pour `"sky"` : lueur autour du soleil en hauteurs d'image, longueur des rayons. |

| Option de Focus | Défaut | Description |
| --- | --- | --- |
| `distance`, `zone` | 10, 1 | Profondeur nette, taille de la zone nette. |
| `strength`, `size` | 1, 0.012 | Vitesse à laquelle le flou augmente, plus grand rayon en hauteurs d'image. |
| `bright` | 2 | Poids des points clairs. |
| `samples`, `scale` | selon la qualité | Échantillons, taille de l'image. |

| Option d'Air | Défaut | Description |
| --- | --- | --- |
| `exposure`, `strength` | 1, 20 | Luminosité, lumière du soleil. |
| `blue`, `haze` | 1, 0.7 | Air clair, brume. |
| `ozone` | 1.2 | Enlève du vert quand le soleil est bas. |
| `lean` | 0.8 | Brume vers le soleil, 0-0.95. |
| `disc`, `size` | 1, 1.2 | Luminosité du disque du soleil, largeur en degrés. |
| `night`, `ground` | {.004, .007, .016}, {.35, .33, .3} | Couleurs linéaires du ciel de nuit et sous l'horizon. |
| `sunLight`, `skyLight` | 1, 1 | Facteurs sur les nombres du soleil et de l'ambiance. |
| `steps` | selon la qualité | Échantillons. |

### Eau

De l'eau par-dessus la scène solide. Dans un monde, utilisez `world:addWaterSurface(opts)`, qui appelle aussi `update`.

```lua
local lake = OWM.Water.new(scene, {
	rect = { -20, -20, 20, 20 }, y = 0, reflection = "mirror",
	waves = { { length = 6, height = 0.1, turn = 10 } },
})
-- à chaque frame, après la caméra et avant Render
lake:update()
```

| Méthode | Description |
| --- | --- |
| `world:addWaterSurface(opts)  -> water` | De l'eau comme ci-dessous, dessinée avec le monde. nil sans prise en charge par le moteur. |
| `OWM.Water.new(scene, opts)  -> water` | Identique pour une scène. |
| `water:set(looks)  -> nil` | Change des nombres et des couleurs. Les vagues seulement si elle en avait au départ. |
| `water:update([r, g, b])  -> nil` | Dessine l'image du miroir, avec ce fond (0-255). Nécessaire pour `"mirror"` uniquement. |
| `water:setVisible(on)  -> nil` | L'affiche ou la masque. À utiliser à la place d'ObjSetVisible. |
| `water:heightAt(x, z, time)  -> number` | Hauteur des vagues, `time` comme dans SetTime. |
| `water:dispose()  -> nil` | La retire. |

| Option | Défaut | Description |
| --- | --- | --- |
| `rect`, `y` | {-10, -10, 10, 10}, 0 | {x0, z0, x1, z1} et la hauteur. |
| `object` | aucun | Un objet plat à vous à la place de `rect`. |
| `shallow`, `clear` | {.55, .85, .8}, 3 | Couleur de la lumière blanche après `clear` unités d'eau. |
| `deep` | {.04, .2, .26} | Couleur de l'eau profonde. |
| `refraction`, `distort` | 0.25, 0.35 | Déformation du fond et de l'image du miroir. |
| `roughness`, `glint` | 0.06, 1 | Largeur et intensité des taches de lumière. |
| `ripples`, `rippleSize`, `rippleSpeed`, `rippleFade` | 0.12, 1.2, 0.6, 0.03 | Petites ondulations sans hauteur. La dernière valeur les calme avec la distance. |
| `foam`, `foamAmount`, `foamScale` | {.95, .98, 1}, 1, 3 | Couleur, couverture et finesse. |
| `foamWidth`, `crest` | 0.35, 0 | Écume jusqu'à cette profondeur, écume par unité de hauteur au-dessus de `y`. |
| `edge` | 0.04 | Profondeur sur laquelle apparaît la ligne d'eau. |
| `waves`, `steep` | aucune, 0.6 | Jusqu'à 4 `{length, height, turn, speed}`. `turn` en degrés, 0 est +z, 90 est +x. `steep` : à quel point elles sont pointues. |
| `cells` | 1, avec `waves` selon la qualité | Cellules de la grille sur le grand côté. |
| `reflection` | `"sky"` | `"sky"` (une seule couleur), `"environment"` (SetEnvironment) ou `"mirror"` (RenderViewReflect). |
| `sky` | {.6, .75, .9} | Couleur pour `"sky"`, et fond du miroir. Un monde passe sa propre couleur de ciel pour le miroir. |
| `texture`, `mirrorScale` | identifiant libre, inchangée | Identifiant et taille de l'image du miroir. |
| `flowMap`, `flowSpeed` | aucune, 0.5 | Identifiant de texture, lue comme dans la clé de matériau. Unités par seconde. |
| `surface`, `material` | aucun | GLSL supplémentaire après le code de l'eau, clés supplémentaires pour CreateMaterial. |

- Les couleurs sont des valeurs d'affichage. `reflection`, `flowMap`, `cells` et l'emplacement sont fixes après `new`.
- Chaque `"mirror"` dessine la scène une fois de plus. Utilisez-en un par vue et `"environment"` pour le reste.
- L'eau est faite pour être vue d'en haut. D'en bas, il n'y a pas d'image de miroir.
- Avec votre propre `object`, `waves` déplace ses coins : donnez-lui-en assez.

### Végétation

Des plantes pour CreateScatter.

| Méthode | Description |
| --- | --- |
| `OWM.Foliage.scatter(scene, kind, values, plant)  -> scatter, parts` | `kind` est `"grass"`, `"bush"` ou `"tree"`. `values` sont des clés de CreateScatter, `plant` change la forme (`height`, `blades`, `leaves`, `seed` et d'autres, voir `Foliage.defaults`). |
| `OWM.Foliage.free(parts)  -> nil` | Libère le semis avec ses maillages et son matériau. |
| `OWM.Foliage.grass(scene, plant, detail)  -> mesh` | Un seul maillage, aussi `bush` et `tree`. `detail` de 0 à 1. |
| `OWM.Foliage.material(scene, values)  -> material` | Le matériau seul. |
