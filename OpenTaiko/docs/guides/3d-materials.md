<!-- guides/3d-materials.md -->

# 3D materials and linear light

A material says how a surface of a 3D scene takes light: how rough it is, whether it is metal, which maps it reads. Linear light and a tone curve make bright and dark parts of such a scene look natural. This guide sets them up in a stage. Every key, default and limit is in [3D engine: rasterizer world](../api/3d.md).

## Before you start

- A stage that draws a 3D scene. The first sample of [3D engine: rasterizer world](../api/3d.md) is one, and [How modules work](../getting-started.md) explains stages.
- Objects made of a mesh, a model, quads or triangles. Sprites, particles and the ground of ObjSetTerrainSplat take no material.
- Everything here is experimental, like the rest of the 3D engine. Test your stage again after a game update.

## Step 1: Turn on light

Do this once, while loading:

```lua
scene:SetLighting(true)          -- materials need it
scene:SetLinearLight(true)
scene:SetToneMap("neutral")      -- or "aces", "agx"
scene:SetAmbient(0.25, 0.28, 0.35)
scene:SetSun(0.4, 0.8, -0.4, 2.2, 2.0, 1.7)
```

- `SetLinearLight(true)` adds up the sun, the ambient light and the point lights as real light does. The same numbers give a paler picture than before, so choose them again, for example with less ambient light.
- `SetToneMap` keeps light above 1 and brings it to the screen with a curve instead of cutting it.
- `SetExposure(k)` makes the whole picture brighter or darker.
- Without a sky shader, fill the canvas before every Render.

Each of the calls works alone. You can use materials without linear light, or a curve without materials.

## Step 2: Make a first material

```lua
local red = scene:CreateMaterial{ color = {0.8, 0.1, 0.1}, roughness = 0.4 }
scene:ObjSetMaterial(id, red)
red:Set("roughness", 0.2)        -- every object with it changes
```

`roughness` goes from 0 (sharp highlight) to 1 (matte). Set `metalness` to 1 for metal; its `color` then tints the reflections. One material can serve any number of objects.

For a model, `ObjSetMaterial(id, material, part)` changes one part, after the first Pose. A glTF file with maps brings its own materials: load it, call `model:Register(scene)` and pose it.

## Step 3: Add maps

Load each picture with its kind. Colours are the default, everything else is `"data"`:

```lua
scene:LoadTexture(1, "wood.png")
scene:LoadTexture(2, "wood_normal.png", { kind = "data" })
scene:LoadTexture(3, "wood_orm.png", { kind = "data" })
local wood = scene:CreateMaterial{ colorMap = 1, normalMap = 2, ormMap = 3, metalness = 1 }
```

| Map | Channels | Kind |
| --- | --- | --- |
| `colorMap` | colour, alpha for holes | color |
| `normalMap` | direction, green up (`normalGreenDown = true` for maps with green down) | data |
| `ormMap` | red occlusion, green roughness, blue metal | data |
| `emissiveMap` | own light, needs an `emissive` colour | color |

The numbers multiply the map, which is why `metalness` is 1 here: with the default 0 the blue channel does nothing. The [Materials](../api/3d.md) section has the other maps, and a JSON form that keeps a material and its pictures in files.

## Step 4: Add the surroundings

Metal and glossy surfaces need something to reflect. SetEnvironment gives them a picture:

```lua
scene:SetEnvironment{ from = "gradient", top = {0.3, 0.5, 0.9}, horizon = {0.9, 0.85, 0.75}, bottom = {0.25, 0.22, 0.2} }
```

`from` can also be `"image"` (a panorama from LoadTexture, best as `.hdr`), `"sky"` (your sky shader) or `"scene"` (what stands around a point). On materials the picture also replaces the ambient light; `diffuse = 0` keeps SetAmbient. Objects without a material do not change.

## Step 5: Add code

A material can hold GLSL. The `surface` slot runs for each pixel before the light, and `params` are numbers you can change from Lua:

```lua
local striped = scene:CreateMaterial{
    color = {0.2, 0.5, 0.9},
    params = { uBands = 6 },
    code = { surface = "s.color *= 0.25 + 0.75 * step(0.5, fract(s.uv.y * uBands));" },
}
striped:Set("uBands", 10)              -- all objects with this material
scene:ObjSetParam(id, "uBands", 3)     -- one object
```

If the code has a mistake, the material is drawn without it and `scene:GetShaderError()` tells the slot and the line. Colours in the code are linear light: convert a colour you picked on screen with `toLinear(vec3)`.

## Step 6: Prepare it behind the loading screen

The graphics card builds a shader for each new mix of features. Do that before the player sees the scene: call `scene:Warm()` when everything is set up, then `scene:WarmProgress()` once per frame until it returns 1. Render in the meantime too, because the first Render makes the environment picture. `scene:Warm(list)` also loads model files and sends textures ahead.

## The whole stage part

Three balls on a floor: gold, red paint under a clear coat, and stripes from code. It needs no files.

```lua
-- Modules/Stages/materials_demo/Script.lua
local scene
local ready = false

-- radius 1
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
    if ready then scene:Draw(0, 0) end   -- else draw your loading picture
end

function onDestroy()
    if scene ~= nil then scene:Dispose() end
end
```

Shaders that use `uTime` also need `scene:SetTime(seconds)` once per frame.

## What older scenes keep

Nothing changes until you ask for it. A scene without `SetLinearLight`, a tone curve or an exposure is drawn as before, and so is an object without a material. In such a scene you can still give single objects a material: the scene's lights are converted for them, so they fit the rest.

One exception: a glTF file with normal, metal or other maps now shows them. Load it with `MODEL:Load(path, { maps = false })` to get the base colour only.

## Weak and older devices

OpenGL ES 3.0 is enough for materials, linear light and the environment. Your script stays the same everywhere, but the picture can be simpler:

- `SCENE3D:GetCaps().hdr` false: the curve and a fixed exposure still work. Colour tables, bloom, automatic exposure and linear post passes are left out.
- Below OpenGL ES 3.0, or after a driver failure, the CPU rasterizer draws the scene. It shows `color`, `colorMap`, own light and opacity of a material, without linear light, curve or environment.
- On low 3D Quality, picture files are at most 512 pixels wide or high and the environment is 256 pixels wide.

`SCENE3D:GetQuality()` tells the player's setting. On `"low"`, leave out shadows or extra layers such as `clearcoat` yourself.

## Troubleshooting and notes

- A material looks flat, without light or highlight: `SetLighting(true)` is missing, or the object has `ObjSetLit(id, false)`.
- Metal is nearly black: there is no environment, so it reflects only the ambient colour and the lights.
- Bumps look pressed in instead of raised: the normal map has green pointing down. Set `normalGreenDown = true`.
- A surface looks wrongly rough or dark and the log says that a map needs `kind = "data"`: load that picture as data.
- The background changes from frame to frame: the canvas is not filled before Render.
- The path tracer reads most material values but no code. See [3D engine: raytracer world](../api/3d-raytrace.md).
