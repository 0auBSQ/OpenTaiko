<!-- api/3d-raytrace.md -->

# Moteur 3D : monde du path tracer <span class="badge-exp">Expérimental</span>

Le path tracer rend les mêmes données de scène que le rastériseur, avec ses matériaux et son environnement, et ajoute des primitives analytiques et un dégradé de ciel. Basculez une scène avec `scene:SetMode("raytrace")` ; [Moteur 3D : monde du rastériseur](3d.md) décrit les scènes, les objets, les textures et les conventions communes.

## Appels de scène utilisés par le path tracer

| Méthode | Description |
| --- | --- |
| `scene:GetRaytracerStatus()  -> string` | Relevé du back-end en mode raytrace (chronométrage du calcul GPU, repli CPU, ou path tracer CPU) ; vide en modes raster. Pendant la compilation des shaders, il commence par `"preparing ray tracing"`, suivi des programmes terminés, et la scène montre son image du rastériseur. |
| `scene:SetRaytraceSetting(name, value)  -> nil` | Change un réglage du path tracer de la table ci-dessous. Un nom ou une valeur fausse lève une erreur. |
| `scene:GetRaytraceCounters()  -> string` | Rayons d'une frame récente par type, son temps GPU et le temps par million de rayons : `"camera=129600 bounce=77810 mirror=3187 shadow=78536 ms=3.13 msPerMillion=10.82"`. Le premier appel lance le comptage, ce qui compile un autre programme et ralentit un peu le tracé ; vide jusqu'au premier résultat. |

| Réglage | Valeurs |
| --- | --- |
| `"lights"` | `"one"` (par défaut) : chaque impact envoie un seul rayon d'ombre, vers une lumière choisie selon ce qu'elle y apporte. `"all"` : un rayon par lumière, plus lent avec beaucoup de lumières. Les deux aboutissent à la même image. |
| `"bounces"` | Chemin le plus long, 1 à 8 (8 par défaut). Avec 1, les miroirs et le verre sont noirs et les surfaces ne reçoivent que la lumière directe. |
| `"budget"` | Millisecondes GPU par frame, 0.5 à 1000 (9 par défaut). |
| `"ranges"` | `true` arrête chaque lumière d'AddLightRanged et de CreateLight à sa portée ; `false` par défaut. Avec la lumière linéaire, c'est toujours activé. |
| `"view"` | `"cost"` montre les tests de boîtes et de triangles par pixel, du noir au blanc en passant par le bleu, le vert et le rouge ; `"normal"` (par défaut). |

## Matériaux et primitives du path tracer

Les objets, les parties de modèles et les primitives prennent les matériaux de CreateMaterial et de LoadMaterial (voir [Matériaux](3d.md)) ; sans matériau, un objet montre sa texture et sa couleur unie. Seul le path tracer dessine les primitives et le dégradé de ciel. Les identifiants de primitive commencent à 0.

- Les objets qui affichent le même maillage partagent ses triangles, de nombreuses copies d'un modèle coûtent donc peu de mémoire.
- L'arbre de recherche d'un maillage de 4096 triangles ou plus est construit à côté de la frame. L'image du rastériseur s'affiche jusqu'à ce que les premiers soient prêts ; les suivants apparaissent une fois terminés.
- Les formes, les boîtes et les sphères sont aussi cherchées par un arbre. Seuls les plans sont testés par chaque rayon.

Comment les matériaux sont lus :

- Clés utilisées : `color`, `opacity`, `colorMap`, `roughness`, `metalness`, `ormMap`, `normalMap`, `normalScale`, `normalGreenDown`, `emissive`, `emissiveStrength`, `emissiveMap`, `specular`, `specularColor`, `ior`, `clearcoat`, `clearcoatRoughness`, `transmission`, `alphaMode` et la valeur `"unlit"` de `model`. Parmi les autres clés, seules les clés `ray` ci-dessous comptent. Le journal nomme les maps, les couches et le code sans lesquels un matériau est dessiné.
- Les modèles ne montrent que les matériaux définis avec ObjSetMaterial. Ceux du fichier de modèle sont pour le rastériseur GPU.
- Toutes les maps partagent l'échelle, le décalage et la rotation de la première map qui en a, et le premier jeu d'uv. `cut` découpe toujours à 0.5. Les surfaces mélangées ou tramées laissent passer tout droit une partie de la lumière.
- Avec `transmission`, la lumière est déviée selon `ior` et prend la couleur du matériau en le traversant. Une `roughness` au-dessus de 0 donne du verre dépoli. Les triangles d'un maillage de verre doivent suivre l'ordre donné à MatSetType.
- Une `color` noire avec `emissive` est une lampe : elle éclaire la scène et ne bloque pas les lumières ponctuelles, une lumière peut donc se trouver dans son ampoule.
- `rayColor` et `rayEmissive` remplacent `color` et `emissive` dans le path tracer uniquement. `emissiveStrength` multiplie toujours.
- Les métaux à partir d'une `roughness` de 0.1 montrent les lumières ponctuelles et le soleil, les plus lisses seulement ce qu'un miroir montre. Le verre laisse passer les deux dans sa couleur, sans les dévier.
- Les objets, boîtes, tores et sphères émissifs éclairent la scène avec peu de bruit. L'émission d'une texture, ou sur des objets avec des trous, est plus bruitée. Il en va de même de la lumière au-delà de 4096 triangles émissifs dans la scène.
- `rayPattern` déforme la surface selon un motif sans texture : `"none"`, `"wood"`, `"perlin"` ou `"waves"`. `"wood"` assombrit aussi la couleur en anneaux.
- Un quad d'ObjAddQuadFlat multiplie le matériau par sa couleur d'ObjSetPass, noire au départ.

Réglages de lumière et de tons de la scène :

- SetEnvironment depuis `"image"` ou `"gradient"` remplace le dégradé de ciel : les rayons qui quittent la scène le voient, et ses points clairs projettent des ombres douces. Il prend aussi la place de SetAmbient, selon sa part `diffuse` (1 par défaut). `"sky"`, `"scene"`, une texture absente et une intensité de 0 gardent le dégradé de SetSky.
- SetExposure et les courbes de SetToneMap s'appliquent sur le GPU, sauf `custom`. Le path tracer CPU n'a que l'exposition.
- L'exposition automatique, `table` et `bloom` ne font rien ici.
- Sans courbe, le path tracer comprime la lumière vive. Avec SetLinearLight, ou `hdr = true` dans SetToneMap, il coupe à la place la lumière au-dessus de 1.
- SetCameraOrtho fonctionne.

Le path tracer dessine les sprites comme des quads à test alpha, laisse passer les rayons par les texels découpés des textures et des sprites, et applique ObjSetTint, ObjSetColor et ObjSetEmissive. Comme il projette de vraies ombres, il omet les sprites posés à plat au sol (billboard 3) et les sprites d'ObjAddSpriteQuad avec cutout 0, qui tiennent lieu d'ombres et de décals. En plus des lumières ponctuelles, SetSun éclaire la scène comme une lumière directionnelle avec ombres, et SetAmbient comme une lumière venant de toutes les directions sur les surfaces diffuses ; aucun des deux n'apparaît dans le ciel.

NewMaterial et les appels MatSet créent des matériaux simples pour le path tracer uniquement, avec des couleurs en lumière linéaire.

| Méthode | Description |
| --- | --- |
| `scene:SetSky(tr, tg, tb, br, bg, bb, strength)  -> nil` | Dégradé de ciel (linéaire 0-1) de la couleur du haut à la couleur du bas, multiplié par `strength` ; il éclaire la scène quand les rayons s'échappent. Une intensité de 0 donne un studio noir. |
| `scene:NewMaterial()  -> id` | Crée un matériau simple (diffus par défaut, couleur 0.8, 0.8, 0.8) et renvoie son identifiant, à partir de 0. |
| `scene:MatSetType(id, type)  -> nil` | `"diffuse"`, `"metal"`, `"glass"` ou `"emissive"`. Un maillage de verre a besoin de triangles dont les sommets a, b, c tournent dans le sens horaire à l'écran vus de l'extérieur, pour que `(b - a) × (c - a)` pointe hors du verre : le path tracer utilise cette direction pour savoir quel côté est l'intérieur. |
| `scene:MatSetAlbedo(id, r, g, b)  -> nil` | Couleur de base (linéaire 0-1) ; teinte le reflet pour le métal. |
| `scene:MatSetRoughness(id, rough)  -> nil` | 0 = miroir net ou verre clair, 1 = entièrement rugueux. |
| `scene:MatSetIOR(id, ior)  -> nil` | Indice de réfraction pour le verre (1 à 3). |
| `scene:MatSetEmission(id, r, g, b, strength)  -> nil` | Couleur d'émission multipliée par l'intensité ; les surfaces émissives éclairent la scène. Elles ne bloquent pas les lumières ponctuelles, une lumière peut donc se trouver dans son ampoule. |
| `scene:MatSetTexture(id, texId)  -> nil` | Texture d'albédo (un identifiant de texture enregistrée) échantillonnée par UV ; -1 = aucune. |
| `scene:MatSetNormalMap(id, preset)  -> nil` | Carte de normales procédurale : `"none"`, `"wood"`, `"perlin"` ou `"waves"`. |
| `scene:MatSetNormalMapTexture(id, texId)  -> nil` | Texture de carte de normales en espace tangent (normale encodée en RGB) pour la géométrie texturée ; remplace le préréglage. -1 efface. |
| `scene:AddSphere(cx, cy, cz, r, mat)  -> id` | Primitive sphère. `mat` est un matériau ou un numéro de NewMaterial ; nil ou -1 = aucun. |
| `scene:AddPlane(px, py, pz, nx, ny, nz, mat)  -> id` | Plan infini passant par un point avec la normale donnée (normalisée automatiquement). |
| `scene:AddBox(minx, miny, minz, maxx, maxy, maxz, mat)  -> id` | Primitive boîte alignée sur les axes. |
| `scene:AddTorus(cx, cy, cz, R, r, axis, mat)  -> id` | Tore de grand rayon `R`, petit rayon `r`, axe 0 = X, 1 = Y, 2 = Z. |
| `scene:AddSDF(preset, cx, cy, cz, sx, sy, sz, mat)  -> id` | Forme à distance signée par ray marching : `"sphere"`, `"roundbox"`, `"torus"`, `"capsule"`, `"gyroid"`, `"octahedron"`, `"gem"` ou `"diamond"`. `"roundbox"` prend les demi-tailles (sx, sy, sz). `"torus"` est couché autour de Y, avec un rayon d'anneau sx et un rayon de tube sy. `"capsule"` est debout le long de Y, avec une demi-longueur sx, sans les bouts ronds, et un rayon sy. Les autres n'utilisent que sx. |
| `scene:CreateShape(options)  -> shape` | Une forme écrite en code de shader, pour le path tracer GPU. Voir Formes en code. Une option inconnue est une erreur. |
| `scene:AddSDF(shape, cx, cy, cz, sx, sy, sz, mat)  -> id` | Place une forme de CreateShape avec son milieu en (cx, cy, cz), dans une boîte de demi-tailles (sx, sy, sz). La surface s'arrête à la boîte. |
| `scene:ClearPrimitives()  -> nil` | Retire toutes les primitives. |
| `scene:ClearRaytraceModel()  -> nil` | Retire tous les matériaux, lumières ponctuelles et primitives, y compris ceux de CreateMaterial et de CreateLight. |

### Formes en code

Options de CreateShape :

| Option | Défaut | Description |
| --- | --- | --- |
| `code` | obligatoire | Corps d'une fonction GLSL qui renvoie la distance de `p` à la surface, en dessous de 0 à l'intérieur. `vec3 p` part du milieu de la forme, `vec3 size` contient ses demi-tailles. |
| `globals` | `""` | Fonctions et constantes que le code utilise. |
| `step` | 1 | Facteur appliqué à la distance, de plus de 0 à 1. Réduisez-le quand la surface a des trous : les formes tordues ou ondulées renvoient des distances trop longues. |

| Méthode | Description |
| --- | --- |
| `shape:GetError()  -> string` | Ce que le compilateur de shaders a signalé ; vide quand la forme fonctionne ou n'a pas encore été dessinée. |
| `shape:Dispose()  -> nil` | Retire la forme et tous ses emplacements dans la scène. |
| `shape.Disposed  -> boolean` | Vrai une fois la forme retirée. |

```lua
local blob = scene:CreateShape{
    code = "return length(p) - size.x * 0.85 - bumps(p) * 0.06;",
    globals = "float bumps(vec3 q){ return sin(9.0 * q.x) * sin(9.0 * q.y) * sin(9.0 * q.z); }",
    step = 0.8,
}
scene:AddSDF(blob, 0, 1, 0, 0.9, 0.9, 0.9, gold)
```

- Une forme peut être placée plusieurs fois. Créez les formes au chargement du stage : une de plus recompile les programmes.
- Un nom de `globals` ne doit pas être utilisé par une autre forme avec d'autres `globals`.
- Une forme dont le code ne compile pas est laissée de côté, avec une ligne dans le journal. Le reste de la scène est dessiné.
- Le path tracer CPU laisse de côté les formes en code.
- Retirer des primitives change les identifiants de celles qui les suivent.
