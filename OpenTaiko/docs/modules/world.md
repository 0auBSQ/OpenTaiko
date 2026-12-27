<!-- modules/world.md -->

# World <span class="badge-exp">Experimental</span>

## World.OWM3d

The 3D world engine behind My Room and the shipped skin's story scenes, built on the engine's [rasterizer world](../api/3d.md) and [physics](../api/3d-physics.md). It turns map data into a playable place: grid or heightmap terrain with matching collision, glTF models, characters that collide and slide, a camera that does not clip through walls, triggers, a day and night cycle, weather and water.

<div class="callout">
OWM3d is experimental, like the 3D engine it sits on: its functions, its map format and its defaults can change between releases without a deprecation period. Test a skin that uses it again after each update.
</div>

`require("World.OWM3d")` returns a facade with the parts a stage creates itself:

| Field | What it is |
| --- | --- |
| `World` | The world (`World.OWM3d.core`): `World.new{ rw, rh, screenW, screenH, gridW, gridH, lit, hour, yaw, pitch, fov, dist }` makes a scene and every subsystem. |
| `Camera` | The camera rigs (`iso`, `interior`, `orbit`, or a table of `yaw`, `pitch`, `fov`, `dist`), follow, orbit and zoom, and the collision boom (off until `world.cam.collide = true`). |
| `Json` | The map file reader: `Json.loadMap(dir)` reads `<dir>/map.json` into plain Lua tables with the defaults applied. |
| `IsoMap` | Grid maps: the floors, ramps, walls and buildings of a cell grid, with the same triangles as collision. |
| `Terrain` | Heightmap maps: a mesh from a height field, splat texturing, and grass. |
| `NPC` | Characters that wander around a home point or idle. `setTalking(true)` stops them, `faceTowards(x, z, world)` turns them to the player. |
| `ModelIcon` | A thumbnail of a 3D model, rendered once into a small scene and then drawn like a texture (catalogue and shop icons). |
| `Light` | Turns display light numbers into linear ones for SetLinearLight: `Light.sun`, `Light.point` and `Light.glow`. |
| `Bloom` | Glow of bright parts, see Tone curve and exposure on [the rasterizer page](../api/3d.md). |
| `Rays`, `Focus`, `Air` | Light shafts, depth of field and a sky, see Fog and sky. |
| `Water` | Water that shows the scene below it, see Water. |
| `Foliage` | Plants for CreateScatter, see Foliage. |
| `version` | The facade's version number (1). |

A world made with `World.new` carries the rest as fields: `world.phys` (named collider groups, character controllers, raycasts), `world.models` (model instances), `world.triggers` (volumes that toggle groups, change the camera rig, teleport, change map or run a function), `world.particles`, `world.weather` (`clear`, `rain`, `storm`, `snow`, `sakura`, `embers`), `world.water`, `world.daynight` and `world.cam`. Each part is also a module of its own, `World.OWM3d.<part>`; `phys` is `World.OWM3d.physics` and `cam` is `World.OWM3d.camera`.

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
    world:update(dt, px, py, pz)   -- the player's position, for triggers, doors and weather; world.cam:follow(x, y, z) moves the camera
end

function draw()
    world:render()
    world:blit()
end
```

Map folders, models and textures are the stage's files: relative paths resolve against the calling stage's folder. Call `world:dispose()` when the stage is done with the world.

### Methods of a world

| Method | Description |
| --- | --- |
| `world:registerMap(id, def)`, `world:loadMap(id, spawn)`, `world:unloadMap()`, `world:currentMap()` | Maps by name. A map without `sky.hour` follows the clock of the PC, `hour` of `World.new` lasts until the first loadMap. |
| `world.daynight:setHour(hour)  -> nil` | Time of day, 0 to 24. |
| `world:setLight(yaw, pitch)  -> nil` | Direction of the sun in degrees, for a world without the day cycle. |
| `world:setLinearLight(on)  -> boolean` | SetLinearLight with the lights of the world converted. Call it right after `World.new`. |
| `world:glow(r, g, b, lit)`, `world:lampNumbers(r, g, b, k)  -> numbers` | Display numbers of your own glows and lamps as numbers for the scene. |
| `world:setFog(on, near, far)  -> nil` | Distance fog in the colour of the horizon. |
| `world:setSolidSky(r, g, b)  -> nil` | One colour (0-255) for the sky, nil brings back the day sky. |
| `world:setTransparentSky()  -> nil` | Draws over what the stage drew before `blit`. |
| `world:setDiorama(tilt, sat, vig, bloom)  -> nil` | SetDiorama of the scene, nil turns it off. |
| `world:setShadowFilter(soft, fade)`, `world:setCelShade(k)  -> boolean` | Soft shadow edges; light in steps, strength `k` 0 to 1. |
| `world:setPostShader(src)`, `world:setPostUniform(slot, a, b, c, d)  -> nil` | The same calls of the scene. |
| `world:project(x, y, z)  -> x, y, depth` | Screen position of a point. |
| `world:screenToCell(mx, my)  -> c, r` | Grid cell nearest to a screen position, nil when none is close. |
| `world:cellToWorld(c, r)`, `world:worldToCell(x, z)`, `world:footprintCenter(c, r, w, h)` | Grid cells and world positions. `world:setGridSize(w, h)` sets the grid. |
| `world:texIdFor(name)  -> number` | A texture id of its own for each name. |
| `world:getMemoryStats()  -> table` | Lua memory, textures, objects and physics triangles. |

| Camera and triggers | Description |
| --- | --- |
| `world.cam:follow(x, y, z, k)`, `world.cam:setTarget(x, y, z)  -> nil` | Move toward a point at speed `k` (8), or at once. |
| `world.cam:setRig(rig)`, `world.cam:blendRig(rig, seconds)  -> nil` | Change the rig at once or over time. |
| `world.cam:orbit(yaw, pitch)`, `world.cam:zoom(d)`, `world.cam:setYaw(yaw)`, `world.cam:setPitch(pitch)  -> nil` | Turn and zoom. |
| `world.triggers:interactHere(x, y, z)  -> trigger` | The `"interact"` trigger at that place or nil. `world.triggers:fire(trigger)` runs it. |

### Fog and sky

These methods of a world are off until called, and nil turns them off again. They need engine support: without it the fog methods return false and the others nil. The parts can also be used on a scene without a world.

| Method | Description |
| --- | --- |
| `world:setHeightFog(values)  -> boolean` | SetHeightFog of the scene, see [the rasterizer page](../api/3d.md). |
| `world:setVolumetricFog(values)  -> boolean` | SetVolumetricFog of the scene. |
| `world:setRays(opts)  -> rays` | Light shafts. The day cycle moves the sun. |
| `world:setFocus(opts)  -> focus` | Depth of field. Without `distance` it follows the camera target. |
| `world:setAir(opts)  -> air` | Sky from the height of the sun. The day cycle takes its light. |

A scene has one each of rays, focus and air: another one replaces it. Pass `linear = true` to `new` when the scene has linear light. The methods of the world do it on their own when you call `world:setLinearLight(true)` before them.

| Method | Description |
| --- | --- |
| `OWM.Rays.new(scene, opts)  -> rays` | Shafts from the sun shadow, or from the bright sky on the screen. |
| `rays:setSun(x, y, z, r, g, b)  -> nil` | Direction to the sun and its light. |
| `rays:setAmount(amount)  -> nil` | Strength, 0 for none. |
| `OWM.Focus.new(scene, opts)  -> focus` | Depth of field with round highlights. |
| `focus:set(distance, zone, strength, size)  -> nil` | Change values, nil leaves a value as it is. |
| `focus:lookAt(x, y, z)  -> nil` | Sharp at a point. Call it after the camera is set. |
| `OWM.Air.new(scene, opts)  -> air` | Install the sky shader. |
| `air:setSun(height, turn)  -> light` | Degrees over the horizon and around (0 = +z, 90 = +x). |
| `air:apply()  -> nil` | Send SetSun and SetAmbient. |
| `air:update([aspect [, fov]])  -> nil` | Call it each frame, after the camera is set. |
| `OWM.Air.colours(height, opts)  -> light` | The numbers alone, without a scene. |
| `rays:dispose()`, `focus:dispose()`, `air:dispose()  -> nil` | Remove it. |

`light` has `sun` and `ambient` (numbers for SetSun and SetAmbient) and the colours 0-1 `fog`, `horizon`, `zenith` and `glow` (beside the sun).

```lua
local air = OWM.Air.new(scene, {})
local light = air:setSun(12, 90); air:apply()
scene:SetHeightFog { color = light.fog, sunColor = light.glow }
scene:SetEnvironment { from = "sky" }
-- each frame
air:update(scene.Width / scene.Height)
```

| Rays option | Default | Description |
| --- | --- | --- |
| `from` | `"shadow"` | `"shadow"` needs SetShadows and the sun, `"sky"` needs a sky shader. |
| `color`, `amount` | of the sun, 1 | Colour and strength. |
| `steps`, `scale` | by quality | Samples, size of the picture. |
| `length`, `density` | 40, 0.03 | For `"shadow"`: reach, haze per unit. |
| `side`, `power`, `outside` | 0.15, 6, 0 | For `"shadow"`: share of the light seen at a right angle to the sun, how narrow the glow is, light beside the shadow map. |
| `size`, `reach` | 0.35, 0.8 | For `"sky"`: glow around the sun in picture heights, length of the shafts. |

| Focus option | Default | Description |
| --- | --- | --- |
| `distance`, `zone` | 10, 1 | Depth that is sharp, size of the sharp zone. |
| `strength`, `size` | 1, 0.012 | How fast the blur grows, largest radius in picture heights. |
| `bright` | 2 | Weight of bright points. |
| `samples`, `scale` | by quality | Samples, size of the picture. |

| Air option | Default | Description |
| --- | --- | --- |
| `exposure`, `strength` | 1, 20 | Brightness, light of the sun. |
| `blue`, `haze` | 1, 0.7 | Clear air, haze. |
| `ozone` | 1.2 | Takes green away at a low sun. |
| `lean` | 0.8 | Haze toward the sun, 0-0.95. |
| `disc`, `size` | 1, 1.2 | Brightness of the sun's disc, width in degrees. |
| `night`, `ground` | {.004, .007, .016}, {.35, .33, .3} | Linear colours of the night sky and below the horizon. |
| `sunLight`, `skyLight` | 1, 1 | Factors on the numbers of sun and ambient. |
| `steps` | by quality | Samples. |

### Water

Water over the solid scene. In a world use `world:addWaterSurface(opts)`, which also calls `update`.

```lua
local lake = OWM.Water.new(scene, {
	rect = { -20, -20, 20, 20 }, y = 0, reflection = "mirror",
	waves = { { length = 6, height = 0.1, turn = 10 } },
})
-- each frame, after the camera and before Render
lake:update()
```

| Method | Description |
| --- | --- |
| `world:addWaterSurface(opts)  -> water` | Water as below, drawn with the world. nil without engine support. |
| `OWM.Water.new(scene, opts)  -> water` | The same for a scene. |
| `water:set(looks)  -> nil` | Change numbers and colours. Waves only when it had some at the start. |
| `water:update([r, g, b])  -> nil` | Draw the mirror picture, with this background (0-255). Needed for `"mirror"` only. |
| `water:setVisible(on)  -> nil` | Show or hide it. Use it instead of ObjSetVisible. |
| `water:heightAt(x, z, time)  -> number` | Height of the waves, `time` as in SetTime. |
| `water:dispose()  -> nil` | Remove it. |

| Option | Default | Description |
| --- | --- | --- |
| `rect`, `y` | {-10, -10, 10, 10}, 0 | {x0, z0, x1, z1} and the height. |
| `object` | none | A flat object of yours instead of `rect`. |
| `shallow`, `clear` | {.55, .85, .8}, 3 | Colour of white light after `clear` units of water. |
| `deep` | {.04, .2, .26} | Colour of deep water. |
| `refraction`, `distort` | 0.25, 0.35 | Bend of the ground and of the mirror picture. |
| `roughness`, `glint` | 0.06, 1 | Width and strength of the light spots. |
| `ripples`, `rippleSize`, `rippleSpeed`, `rippleFade` | 0.12, 1.2, 0.6, 0.03 | Small waves without height. The last one calms them with distance. |
| `foam`, `foamAmount`, `foamScale` | {.95, .98, 1}, 1, 3 | Colour, cover and fineness. |
| `foamWidth`, `crest` | 0.35, 0 | Foam up to this depth, foam per unit of height above `y`. |
| `edge` | 0.04 | Depth over which the waterline fades in. |
| `waves`, `steep` | none, 0.6 | Up to 4 of `{length, height, turn, speed}`. `turn` in degrees, 0 is +z, 90 is +x. `steep`: how pointed they are. |
| `cells` | 1, with `waves` by quality | Cells of the grid on the longer side. |
| `reflection` | `"sky"` | `"sky"` (one colour), `"environment"` (SetEnvironment) or `"mirror"` (RenderViewReflect). |
| `sky` | {.6, .75, .9} | Colour for `"sky"`, and the mirror background. A world passes its own sky colour for the mirror. |
| `texture`, `mirrorScale` | free id, unchanged | Id and size of the mirror picture. |
| `flowMap`, `flowSpeed` | none, 0.5 | Texture id, read as in the material key. Units per second. |
| `surface`, `material` | none | More GLSL after the code of the water, more keys for CreateMaterial. |

- Colours are display values. `reflection`, `flowMap`, `cells` and the place are fixed after `new`.
- Every `"mirror"` draws the scene once more. Use one per view and `"environment"` for the rest.
- The water is made to be seen from above. From below there is no mirror picture.
- With your own `object`, `waves` move its corners: give it enough of them.

### Foliage

Plants for CreateScatter.

| Method | Description |
| --- | --- |
| `OWM.Foliage.scatter(scene, kind, values, plant)  -> scatter, parts` | `kind` is `"grass"`, `"bush"` or `"tree"`. `values` are keys of CreateScatter, `plant` changes the shape (`height`, `blades`, `leaves`, `seed` and others, see `Foliage.defaults`). |
| `OWM.Foliage.free(parts)  -> nil` | Free the scatter with its meshes and material. |
| `OWM.Foliage.grass(scene, plant, detail)  -> mesh` | One mesh alone, also `bush` and `tree`. `detail` 0 to 1. |
| `OWM.Foliage.material(scene, values)  -> material` | The material alone. |
