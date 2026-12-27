<!-- guides/3d-materials.md -->

# Matériaux 3D et lumière linéaire

Un matériau dit comment une surface d'une scène 3D prend la lumière : à quel point elle est rugueuse, si elle est en métal, quelles maps elle lit. La lumière linéaire et une courbe tonale donnent un aspect naturel aux parties claires et sombres d'une telle scène. Ce guide les met en place dans un stage. Toutes les clés, valeurs par défaut et limites sont dans [Moteur 3D : monde du rastériseur](../api/3d.md).

## Avant de commencer

- Un stage qui dessine une scène 3D. Le premier exemple de [Moteur 3D : monde du rastériseur](../api/3d.md) en est un, et [Fonctionnement des modules](../getting-started.md) explique les stages.
- Des objets faits d'un maillage, d'un modèle, de quads ou de triangles. Les sprites, les particules et le sol d'ObjSetTerrainSplat ne prennent pas de matériau.
- Tout ce qui est ici est expérimental, comme le reste du moteur 3D. Testez de nouveau votre stage après une mise à jour du jeu.

## Étape 1 : Activer la lumière

Faites ceci une seule fois, pendant le chargement :

```lua
scene:SetLighting(true)          -- nécessaire aux matériaux
scene:SetLinearLight(true)
scene:SetToneMap("neutral")      -- ou "aces", "agx"
scene:SetAmbient(0.25, 0.28, 0.35)
scene:SetSun(0.4, 0.8, -0.4, 2.2, 2.0, 1.7)
```

- `SetLinearLight(true)` additionne le soleil, la lumière ambiante et les lumières ponctuelles comme le fait la vraie lumière. Les mêmes nombres donnent une image plus pâle qu'avant, choisissez-les donc de nouveau, par exemple avec moins de lumière ambiante.
- `SetToneMap` garde la lumière au-dessus de 1 et l'amène à l'écran avec une courbe au lieu de la couper.
- `SetExposure(k)` rend toute l'image plus claire ou plus sombre.
- Sans shader de ciel, remplissez le canevas avant chaque Render.

Chacun de ces appels fonctionne seul. Vous pouvez utiliser des matériaux sans lumière linéaire, ou une courbe sans matériaux.

## Étape 2 : Créer un premier matériau

```lua
local red = scene:CreateMaterial{ color = {0.8, 0.1, 0.1}, roughness = 0.4 }
scene:ObjSetMaterial(id, red)
red:Set("roughness", 0.2)        -- change tous les objets qui l'utilisent
```

`roughness` va de 0 (reflet spéculaire net) à 1 (mat). Mettez `metalness` à 1 pour du métal ; sa `color` teinte alors les reflets. Un matériau peut servir à un nombre quelconque d'objets.

Pour un modèle, `ObjSetMaterial(id, material, part)` change une partie, après le premier Pose. Un fichier glTF avec des maps apporte ses propres matériaux : chargez-le, appelez `model:Register(scene)` et posez-le.

## Étape 3 : Ajouter des maps

Chargez chaque image avec son type. Les couleurs sont le type par défaut, tout le reste est `"data"` :

```lua
scene:LoadTexture(1, "wood.png")
scene:LoadTexture(2, "wood_normal.png", { kind = "data" })
scene:LoadTexture(3, "wood_orm.png", { kind = "data" })
local wood = scene:CreateMaterial{ colorMap = 1, normalMap = 2, ormMap = 3, metalness = 1 }
```

| Map | Canaux | Type |
| --- | --- | --- |
| `colorMap` | couleur, alpha pour les trous | color |
| `normalMap` | direction, vert vers le haut (`normalGreenDown = true` pour les maps au vert vers le bas) | data |
| `ormMap` | rouge occlusion, vert rugosité, bleu métal | data |
| `emissiveMap` | lumière propre, nécessite une couleur `emissive` | color |

Les nombres multiplient la map, c'est pourquoi `metalness` vaut 1 ici : avec la valeur par défaut 0, le canal bleu ne fait rien. La section [Matériaux](../api/3d.md) contient les autres maps, et une forme JSON qui garde un matériau et ses images dans des fichiers.

## Étape 4 : Ajouter les alentours

Le métal et les surfaces brillantes ont besoin de quelque chose à refléter. SetEnvironment leur donne une image :

```lua
scene:SetEnvironment{ from = "gradient", top = {0.3, 0.5, 0.9}, horizon = {0.9, 0.85, 0.75}, bottom = {0.25, 0.22, 0.2} }
```

`from` peut aussi être `"image"` (un panorama de LoadTexture, de préférence en `.hdr`), `"sky"` (votre shader de ciel) ou `"scene"` (ce qui entoure un point). Sur les matériaux, l'image remplace aussi la lumière ambiante ; `diffuse = 0` garde SetAmbient. Les objets sans matériau ne changent pas.

## Étape 5 : Ajouter du code

Un matériau peut contenir du GLSL. Le slot `surface` s'exécute pour chaque pixel avant la lumière, et les `params` sont des nombres que vous pouvez changer depuis Lua :

```lua
local striped = scene:CreateMaterial{
    color = {0.2, 0.5, 0.9},
    params = { uBands = 6 },
    code = { surface = "s.color *= 0.25 + 0.75 * step(0.5, fract(s.uv.y * uBands));" },
}
striped:Set("uBands", 10)              -- tous les objets avec ce matériau
scene:ObjSetParam(id, "uBands", 3)     -- un seul objet
```

Si le code contient une faute, le matériau est dessiné sans lui et `scene:GetShaderError()` indique le slot et la ligne. Les couleurs dans le code sont en lumière linéaire : convertissez une couleur choisie à l'écran avec `toLinear(vec3)`.

## Étape 6 : Tout préparer derrière l'écran de chargement

La carte graphique compile un shader pour chaque nouvelle combinaison de fonctions. Faites-le avant que le joueur voie la scène : appelez `scene:Warm()` quand tout est en place, puis `scene:WarmProgress()` une fois par frame jusqu'à ce qu'elle renvoie 1. Faites aussi des rendus pendant ce temps, car le premier Render crée l'image d'environnement. `scene:Warm(list)` charge aussi des fichiers de modèle et envoie des textures à l'avance.

## Toute la partie du stage

Trois boules sur un sol : de l'or, de la peinture rouge sous un vernis, et des rayures faites en code. Aucun fichier n'est nécessaire.

```lua
-- Modules/Stages/materials_demo/Script.lua
local scene
local ready = false

-- rayon 1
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
    if ready then scene:Draw(0, 0) end   -- sinon, dessinez votre image de chargement
end

function onDestroy()
    if scene ~= nil then scene:Dispose() end
end
```

Les shaders qui utilisent `uTime` ont aussi besoin de `scene:SetTime(seconds)` une fois par frame.

## Ce que gardent les anciennes scènes

Rien ne change tant que vous ne le demandez pas. Une scène sans `SetLinearLight`, courbe tonale ni exposition est dessinée comme avant, tout comme un objet sans matériau. Dans une telle scène, vous pouvez quand même donner un matériau à certains objets : les lumières de la scène sont converties pour eux, ils s'accordent donc avec le reste.

Une exception : un fichier glTF avec des normal maps, des maps de métal ou d'autres maps les montre désormais. Chargez-le avec `MODEL:Load(path, { maps = false })` pour n'avoir que la couleur de base.

## Appareils faibles et anciens

OpenGL ES 3.0 suffit pour les matériaux, la lumière linéaire et l'environnement. Votre script reste le même partout, mais l'image peut être plus simple :

- `SCENE3D:GetCaps().hdr` à false : la courbe et une exposition fixe fonctionnent toujours. Les tables de couleurs, le bloom, l'exposition automatique et les passes de post-traitement linéaires sont laissés de côté.
- En dessous d'OpenGL ES 3.0, ou après une défaillance du pilote, le rastériseur CPU dessine la scène. Il montre `color`, `colorMap`, la lumière propre et l'opacité d'un matériau, sans lumière linéaire, courbe ni environnement.
- En Qualité 3D basse, les fichiers image font au plus 512 pixels de large ou de haut et l'environnement fait 256 pixels de large.

`SCENE3D:GetQuality()` donne le réglage du joueur. En `"low"`, retirez vous-même les ombres ou les couches supplémentaires comme `clearcoat`.

## Dépannage et remarques

- Un matériau paraît plat, sans lumière ni reflet : `SetLighting(true)` manque, ou l'objet a `ObjSetLit(id, false)`.
- Le métal est presque noir : il n'y a pas d'environnement, il ne reflète donc que la couleur ambiante et les lumières.
- Les bosses paraissent en creux au lieu d'être en relief : le vert de la normal map pointe vers le bas. Réglez `normalGreenDown = true`.
- Une surface paraît trop rugueuse ou trop sombre et le journal dit qu'une map a besoin de `kind = "data"` : chargez cette image comme données.
- L'arrière-plan change d'une frame à l'autre : le canevas n'est pas rempli avant Render.
- Le path tracer lit la plupart des valeurs de matériau mais aucun code. Voir [Moteur 3D : monde du path tracer](../api/3d-raytrace.md).
