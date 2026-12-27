<!-- guides/3d-materials.md -->

# Materiales 3D y luz lineal

Un material dice cómo recibe la luz una superficie de una escena 3D: lo rugosa que es, si es metal, qué mapas lee. La luz lineal y una curva de tono hacen que las partes claras y oscuras de esa escena se vean naturales. Esta guía los configura en un stage. Todas las claves, valores por defecto y límites están en [Motor 3D: mundo del rasterizador](../api/3d.md).

## Antes de empezar

- Un stage que dibuja una escena 3D. El primer ejemplo de [Motor 3D: mundo del rasterizador](../api/3d.md) es uno, y [Cómo funcionan los módulos](../getting-started.md) explica los stages.
- Objetos hechos con una malla, un modelo, quads o triángulos. Los sprites, las partículas y el suelo de ObjSetTerrainSplat no aceptan materiales.
- Todo lo de esta página es experimental, como el resto del motor 3D. Vuelve a probar tu stage después de cada actualización del juego.

## Paso 1: Activar la luz

Hazlo una vez, durante la carga:

```lua
scene:SetLighting(true)          -- los materiales la necesitan
scene:SetLinearLight(true)
scene:SetToneMap("neutral")      -- o "aces", "agx"
scene:SetAmbient(0.25, 0.28, 0.35)
scene:SetSun(0.4, 0.8, -0.4, 2.2, 2.0, 1.7)
```

- `SetLinearLight(true)` suma el sol, la luz ambiental y las luces puntuales como lo hace la luz real. Los mismos números dan una imagen más pálida que antes, así que vuelve a elegirlos, por ejemplo con menos luz ambiental.
- `SetToneMap` conserva la luz por encima de 1 y la lleva a la pantalla con una curva en lugar de recortarla.
- `SetExposure(k)` aclara u oscurece toda la imagen.
- Sin un shader de cielo, rellena el lienzo antes de cada Render.

Cada una de las llamadas funciona por sí sola. Puedes usar materiales sin luz lineal, o una curva sin materiales.

## Paso 2: Crear un primer material

```lua
local red = scene:CreateMaterial{ color = {0.8, 0.1, 0.1}, roughness = 0.4 }
scene:ObjSetMaterial(id, red)
red:Set("roughness", 0.2)        -- cambian todos los objetos que lo usan
```

`roughness` va de 0 (brillo nítido) a 1 (mate). Pon `metalness` a 1 para el metal; su `color` tiñe entonces los reflejos. Un material puede servir para cualquier número de objetos.

En un modelo, `ObjSetMaterial(id, material, part)` cambia una parte, después del primer Pose. Un archivo glTF con mapas trae sus propios materiales: cárgalo, llama a `model:Register(scene)` y pósalo.

## Paso 3: Añadir mapas

Carga cada imagen con su tipo. Los colores son el valor por defecto, todo lo demás es `"data"`:

```lua
scene:LoadTexture(1, "wood.png")
scene:LoadTexture(2, "wood_normal.png", { kind = "data" })
scene:LoadTexture(3, "wood_orm.png", { kind = "data" })
local wood = scene:CreateMaterial{ colorMap = 1, normalMap = 2, ormMap = 3, metalness = 1 }
```

| Mapa | Canales | Tipo |
| --- | --- | --- |
| `colorMap` | color, alfa para los agujeros | color |
| `normalMap` | dirección, verde hacia arriba (`normalGreenDown = true` para mapas con el verde hacia abajo) | data |
| `ormMap` | rojo oclusión, verde rugosidad, azul metal | data |
| `emissiveMap` | luz propia, necesita un color `emissive` | color |

Los números multiplican el mapa, y por eso `metalness` es 1 aquí: con el valor por defecto 0 el canal azul no hace nada. La sección [Materiales](../api/3d.md) contiene los demás mapas y una forma JSON que guarda un material y sus imágenes en archivos.

## Paso 4: Añadir el entorno

El metal y las superficies brillantes necesitan algo que reflejar. SetEnvironment les da una imagen:

```lua
scene:SetEnvironment{ from = "gradient", top = {0.3, 0.5, 0.9}, horizon = {0.9, 0.85, 0.75}, bottom = {0.25, 0.22, 0.2} }
```

`from` también puede ser `"image"` (un panorama de LoadTexture, mejor en `.hdr`), `"sky"` (tu shader de cielo) o `"scene"` (lo que hay alrededor de un punto). En los materiales la imagen también sustituye a la luz ambiental; `diffuse = 0` conserva SetAmbient. Los objetos sin material no cambian.

## Paso 5: Añadir código

Un material puede contener GLSL. El slot `surface` se ejecuta para cada píxel antes de la luz, y `params` son números que puedes cambiar desde Lua:

```lua
local striped = scene:CreateMaterial{
    color = {0.2, 0.5, 0.9},
    params = { uBands = 6 },
    code = { surface = "s.color *= 0.25 + 0.75 * step(0.5, fract(s.uv.y * uBands));" },
}
striped:Set("uBands", 10)              -- todos los objetos con este material
scene:ObjSetParam(id, "uBands", 3)     -- un objeto
```

Si el código tiene un error, el material se dibuja sin él y `scene:GetShaderError()` indica el slot y la línea. Los colores del código son luz lineal: convierte con `toLinear(vec3)` un color elegido en pantalla.

## Paso 6: Prepararlo tras la pantalla de carga

La tarjeta gráfica compila un shader para cada combinación nueva de funciones. Hazlo antes de que el jugador vea la escena: llama a `scene:Warm()` cuando todo esté configurado, y luego a `scene:WarmProgress()` una vez por fotograma hasta que devuelva 1. Llama también a Render mientras tanto, porque el primer Render crea la imagen del entorno. `scene:Warm(list)` además carga archivos de modelo y envía texturas por adelantado.

## La parte completa del stage

Tres bolas sobre un suelo: oro, pintura roja bajo una capa de barniz y rayas hechas con código. No necesita archivos.

```lua
-- Modules/Stages/materials_demo/Script.lua
local scene
local ready = false

-- radio 1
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
    if ready then scene:Draw(0, 0) end   -- si no, dibuja tu imagen de carga
end

function onDestroy()
    if scene ~= nil then scene:Dispose() end
end
```

Los shaders que usan `uTime` también necesitan `scene:SetTime(seconds)` una vez por fotograma.

## Lo que conservan las escenas antiguas

Nada cambia hasta que lo pides. Una escena sin `SetLinearLight`, sin curva de tono y sin exposición se dibuja como antes, igual que un objeto sin material. En esa escena también puedes dar un material a objetos sueltos: las luces de la escena se convierten para ellos, así que encajan con el resto.

Una excepción: un archivo glTF con mapas de normales, de metal o de otro tipo ahora los muestra. Cárgalo con `MODEL:Load(path, { maps = false })` para obtener solo el color base.

## Dispositivos antiguos o poco potentes

OpenGL ES 3.0 basta para los materiales, la luz lineal y el entorno. Tu script es el mismo en todas partes, pero la imagen puede ser más sencilla:

- `SCENE3D:GetCaps().hdr` false: la curva y una exposición fija siguen funcionando. Las tablas de color, el bloom, la exposición automática y las pasadas de posprocesado lineales se omiten.
- Por debajo de OpenGL ES 3.0, o tras un fallo del controlador, el rasterizador CPU dibuja la escena. Muestra `color`, `colorMap`, la luz propia y la opacidad de un material, sin luz lineal, curva ni entorno.
- Con la Calidad 3D baja, los archivos de imagen tienen como máximo 512 píxeles de ancho o de alto y el entorno tiene 256 píxeles de ancho.

`SCENE3D:GetQuality()` indica el ajuste del jugador. Con `"low"`, omite tú mismo las sombras o capas adicionales como `clearcoat`.

## Resolución de problemas y notas

- Un material se ve plano, sin luz ni brillo: falta `SetLighting(true)`, o el objeto tiene `ObjSetLit(id, false)`.
- El metal es casi negro: no hay entorno, así que solo refleja el color ambiental y las luces.
- Los relieves parecen hundidos en lugar de elevados: el mapa de normales tiene el verde hacia abajo. Pon `normalGreenDown = true`.
- Una superficie se ve demasiado rugosa u oscura y el registro dice que un mapa necesita `kind = "data"`: carga esa imagen como datos.
- El fondo cambia de un fotograma a otro: el lienzo no se rellena antes de Render.
- El trazador de rutas lee la mayoría de los valores de los materiales, pero no su código. Consulta [Motor 3D: mundo del trazador de rutas](../api/3d-raytrace.md).
