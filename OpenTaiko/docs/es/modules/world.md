<!-- modules/world.md -->

# World <span class="badge-exp">Experimental</span>

## World.OWM3d

El motor de mundos 3D que hay detrás de Mi Habitación y de las escenas de historia del skin incluido, construido sobre el [mundo del rasterizador](../api/3d.md) y las [físicas](../api/3d-physics.md) del motor. Convierte datos de mapa en un lugar jugable: terreno en cuadrícula o con mapa de alturas con su colisión correspondiente, modelos glTF, personajes que colisionan y se deslizan, una cámara que no atraviesa paredes, triggers, un ciclo de día y noche, clima y agua.

<div class="callout">
OWM3d es experimental, como el motor 3D sobre el que se apoya: sus funciones, su formato de mapa y sus valores por defecto pueden cambiar entre versiones sin periodo de obsolescencia. Vuelve a probar un skin que lo use después de cada actualización.
</div>

`require("World.OWM3d")` devuelve una fachada con las partes que un stage crea por sí mismo:

| Campo | Qué es |
| --- | --- |
| `World` | El mundo (`World.OWM3d.core`): `World.new{ rw, rh, screenW, screenH, gridW, gridH, lit, hour, yaw, pitch, fov, dist }` crea una escena y todos los subsistemas. |
| `Camera` | Los rigs de cámara (`iso`, `interior`, `orbit`, o una tabla de `yaw`, `pitch`, `fov`, `dist`), el seguimiento, la órbita y el zoom, y el brazo con colisión (desactivado hasta `world.cam.collide = true`). |
| `Json` | El lector de archivos de mapa: `Json.loadMap(dir)` lee `<dir>/map.json` en tablas Lua simples con los valores por defecto aplicados. |
| `IsoMap` | Mapas en cuadrícula: los suelos, rampas, paredes y edificios de una cuadrícula de celdas, con los mismos triángulos como colisión. |
| `Terrain` | Mapas de alturas: una malla a partir de un campo de alturas, texturizado splat y hierba. |
| `NPC` | Personajes que deambulan alrededor de un punto de origen o esperan quietos. `setTalking(true)` los detiene, `faceTowards(x, z, world)` los gira hacia el jugador. |
| `ModelIcon` | Una miniatura de un modelo 3D, renderizada una vez en una escena pequeña y dibujada después como una textura (iconos de catálogo y de tienda). |
| `Light` | Convierte números de luz de pantalla en lineales para SetLinearLight: `Light.sun`, `Light.point` y `Light.glow`. |
| `Bloom` | Resplandor de las partes brillantes, consulta Curva de tono y exposición en [la página del rasterizador](../api/3d.md). |
| `Rays`, `Focus`, `Air` | Haces de luz, profundidad de campo y un cielo, consulta Niebla y cielo. |
| `Water` | Agua que muestra la escena que hay debajo, consulta Agua. |
| `Foliage` | Plantas para CreateScatter, consulta Follaje. |
| `version` | El número de versión de la fachada (1). |

Un mundo creado con `World.new` lleva el resto como campos: `world.phys` (grupos de colisionadores con nombre, controladores de personaje, raycasts), `world.models` (instancias de modelos), `world.triggers` (volúmenes que activan o desactivan grupos, cambian el rig de cámara, teletransportan, cambian de mapa o ejecutan una función), `world.particles`, `world.weather` (`clear`, `rain`, `storm`, `snow`, `sakura`, `embers`), `world.water`, `world.daynight` y `world.cam`. Cada parte es también un módulo propio, `World.OWM3d.<part>`; `phys` es `World.OWM3d.physics` y `cam` es `World.OWM3d.camera`.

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
    world:update(dt, px, py, pz)   -- posición del jugador, para triggers, puertas y clima; world.cam:follow(x, y, z) mueve la cámara
end

function draw()
    world:render()
    world:blit()
end
```

Las carpetas de mapas, los modelos y las texturas son archivos del stage: las rutas relativas se resuelven respecto a la carpeta del stage que llama. Llama a `world:dispose()` cuando el stage termine con el mundo.

### Métodos de un mundo

| Método | Descripción |
| --- | --- |
| `world:registerMap(id, def)`, `world:loadMap(id, spawn)`, `world:unloadMap()`, `world:currentMap()` | Mapas por nombre. Un mapa sin `sky.hour` sigue el reloj del PC, `hour` de `World.new` dura hasta el primer loadMap. |
| `world.daynight:setHour(hour)  -> nil` | Hora del día, de 0 a 24. |
| `world:setLight(yaw, pitch)  -> nil` | Dirección del sol en grados, para un mundo sin el ciclo de día. |
| `world:setLinearLight(on)  -> boolean` | SetLinearLight con las luces del mundo convertidas. Llámalo justo después de `World.new`. |
| `world:glow(r, g, b, lit)`, `world:lampNumbers(r, g, b, k)  -> numbers` | Los números de pantalla de tus propios resplandores y lámparas como números para la escena. |
| `world:setFog(on, near, far)  -> nil` | Niebla por distancia con el color del horizonte. |
| `world:setSolidSky(r, g, b)  -> nil` | Un solo color (0-255) para el cielo, nil recupera el cielo del día. |
| `world:setTransparentSky()  -> nil` | Dibuja sobre lo que el stage dibujó antes de `blit`. |
| `world:setDiorama(tilt, sat, vig, bloom)  -> nil` | SetDiorama de la escena, nil lo desactiva. |
| `world:setShadowFilter(soft, fade)`, `world:setCelShade(k)  -> boolean` | Bordes de sombra suaves; luz escalonada, con intensidad `k` de 0 a 1. |
| `world:setPostShader(src)`, `world:setPostUniform(slot, a, b, c, d)  -> nil` | Las mismas llamadas de la escena. |
| `world:project(x, y, z)  -> x, y, depth` | Posición en pantalla de un punto. |
| `world:screenToCell(mx, my)  -> c, r` | Celda de la cuadrícula más cercana a una posición de pantalla, nil cuando no hay ninguna cerca. |
| `world:cellToWorld(c, r)`, `world:worldToCell(x, z)`, `world:footprintCenter(c, r, w, h)` | Celdas de la cuadrícula y posiciones en el mundo. `world:setGridSize(w, h)` establece la cuadrícula. |
| `world:texIdFor(name)  -> number` | Un id de textura propio para cada nombre. |
| `world:getMemoryStats()  -> table` | Memoria de Lua, texturas, objetos y triángulos de físicas. |

| Cámara y triggers | Descripción |
| --- | --- |
| `world.cam:follow(x, y, z, k)`, `world.cam:setTarget(x, y, z)  -> nil` | Se mueve hacia un punto a velocidad `k` (8), o de inmediato. |
| `world.cam:setRig(rig)`, `world.cam:blendRig(rig, seconds)  -> nil` | Cambia el rig de inmediato o a lo largo de un tiempo. |
| `world.cam:orbit(yaw, pitch)`, `world.cam:zoom(d)`, `world.cam:setYaw(yaw)`, `world.cam:setPitch(pitch)  -> nil` | Giro y zoom. |
| `world.triggers:interactHere(x, y, z)  -> trigger` | El trigger `"interact"` de ese lugar o nil. `world.triggers:fire(trigger)` lo ejecuta. |

### Niebla y cielo

Estos métodos de un mundo están desactivados hasta que los llamas, y nil los vuelve a desactivar. Necesitan compatibilidad del motor: sin ella, los métodos de niebla devuelven false y los demás nil. Las partes también se pueden usar en una escena sin mundo.

| Método | Descripción |
| --- | --- |
| `world:setHeightFog(values)  -> boolean` | SetHeightFog de la escena, consulta [la página del rasterizador](../api/3d.md). |
| `world:setVolumetricFog(values)  -> boolean` | SetVolumetricFog de la escena. |
| `world:setRays(opts)  -> rays` | Haces de luz. El ciclo de día mueve el sol. |
| `world:setFocus(opts)  -> focus` | Profundidad de campo. Sin `distance` sigue el objetivo de la cámara. |
| `world:setAir(opts)  -> air` | Cielo según la altura del sol. El ciclo de día usa su luz. |

Una escena tiene un solo rays, un solo focus y un solo air: uno nuevo sustituye al anterior. Pasa `linear = true` a `new` cuando la escena tenga luz lineal. Los métodos del mundo lo hacen solos si llamas a `world:setLinearLight(true)` antes que a ellos.

| Método | Descripción |
| --- | --- |
| `OWM.Rays.new(scene, opts)  -> rays` | Haces a partir de la sombra del sol, o del cielo brillante de la pantalla. |
| `rays:setSun(x, y, z, r, g, b)  -> nil` | Dirección hacia el sol y su luz. |
| `rays:setAmount(amount)  -> nil` | Intensidad, 0 para ninguna. |
| `OWM.Focus.new(scene, opts)  -> focus` | Profundidad de campo con brillos redondos. |
| `focus:set(distance, zone, strength, size)  -> nil` | Cambia valores, nil deja un valor como está. |
| `focus:lookAt(x, y, z)  -> nil` | Nítido en un punto. Llámalo después de establecer la cámara. |
| `OWM.Air.new(scene, opts)  -> air` | Instala el shader de cielo. |
| `air:setSun(height, turn)  -> light` | Grados sobre el horizonte y alrededor (0 = +z, 90 = +x). |
| `air:apply()  -> nil` | Envía SetSun y SetAmbient. |
| `air:update([aspect [, fov]])  -> nil` | Llámalo cada fotograma, después de establecer la cámara. |
| `OWM.Air.colours(height, opts)  -> light` | Solo los números, sin una escena. |
| `rays:dispose()`, `focus:dispose()`, `air:dispose()  -> nil` | Lo elimina. |

`light` tiene `sun` y `ambient` (números para SetSun y SetAmbient) y los colores 0-1 `fog`, `horizon`, `zenith` y `glow` (junto al sol).

```lua
local air = OWM.Air.new(scene, {})
local light = air:setSun(12, 90); air:apply()
scene:SetHeightFog { color = light.fog, sunColor = light.glow }
scene:SetEnvironment { from = "sky" }
-- cada fotograma
air:update(scene.Width / scene.Height)
```

| Opción de Rays | Por defecto | Descripción |
| --- | --- | --- |
| `from` | `"shadow"` | `"shadow"` necesita SetShadows y el sol, `"sky"` necesita un shader de cielo. |
| `color`, `amount` | del sol, 1 | Color e intensidad. |
| `steps`, `scale` | según la calidad | Muestras, tamaño de la imagen. |
| `length`, `density` | 40, 0.03 | Para `"shadow"`: alcance, bruma por unidad. |
| `side`, `power`, `outside` | 0.15, 6, 0 | Para `"shadow"`: parte de la luz que se ve en ángulo recto respecto al sol, lo estrecho que es el resplandor, luz fuera del mapa de sombras. |
| `size`, `reach` | 0.35, 0.8 | Para `"sky"`: resplandor alrededor del sol en alturas de imagen, longitud de los haces. |

| Opción de Focus | Por defecto | Descripción |
| --- | --- | --- |
| `distance`, `zone` | 10, 1 | Profundidad nítida, tamaño de la zona nítida. |
| `strength`, `size` | 1, 0.012 | Lo rápido que crece el desenfoque, radio máximo en alturas de imagen. |
| `bright` | 2 | Peso de los puntos brillantes. |
| `samples`, `scale` | según la calidad | Muestras, tamaño de la imagen. |

| Opción de Air | Por defecto | Descripción |
| --- | --- | --- |
| `exposure`, `strength` | 1, 20 | Brillo, luz del sol. |
| `blue`, `haze` | 1, 0.7 | Aire limpio, bruma. |
| `ozone` | 1.2 | Quita verde con el sol bajo. |
| `lean` | 0.8 | Bruma hacia el sol, 0-0.95. |
| `disc`, `size` | 1, 1.2 | Brillo del disco del sol, anchura en grados. |
| `night`, `ground` | {.004, .007, .016}, {.35, .33, .3} | Colores lineales del cielo nocturno y de debajo del horizonte. |
| `sunLight`, `skyLight` | 1, 1 | Factores de los números del sol y del ambiental. |
| `steps` | según la calidad | Muestras. |

### Agua

Agua sobre la escena sólida. En un mundo usa `world:addWaterSurface(opts)`, que además llama a `update`.

```lua
local lake = OWM.Water.new(scene, {
	rect = { -20, -20, 20, 20 }, y = 0, reflection = "mirror",
	waves = { { length = 6, height = 0.1, turn = 10 } },
})
-- cada fotograma, después de la cámara y antes de Render
lake:update()
```

| Método | Descripción |
| --- | --- |
| `world:addWaterSurface(opts)  -> water` | Agua como la de abajo, dibujada con el mundo. nil sin compatibilidad del motor. |
| `OWM.Water.new(scene, opts)  -> water` | Lo mismo para una escena. |
| `water:set(looks)  -> nil` | Cambia números y colores. Las olas solo si las tenía al principio. |
| `water:update([r, g, b])  -> nil` | Dibuja la imagen del espejo, con este fondo (0-255). Solo hace falta con `"mirror"`. |
| `water:setVisible(on)  -> nil` | La muestra u oculta. Úsalo en lugar de ObjSetVisible. |
| `water:heightAt(x, z, time)  -> number` | Altura de las olas, `time` como en SetTime. |
| `water:dispose()  -> nil` | La elimina. |

| Opción | Por defecto | Descripción |
| --- | --- | --- |
| `rect`, `y` | {-10, -10, 10, 10}, 0 | {x0, z0, x1, z1} y la altura. |
| `object` | ninguno | Un objeto plano tuyo en lugar de `rect`. |
| `shallow`, `clear` | {.55, .85, .8}, 3 | Color de la luz blanca tras `clear` unidades de agua. |
| `deep` | {.04, .2, .26} | Color del agua profunda. |
| `refraction`, `distort` | 0.25, 0.35 | Deformación del fondo y de la imagen del espejo. |
| `roughness`, `glint` | 0.06, 1 | Anchura e intensidad de los puntos de luz. |
| `ripples`, `rippleSize`, `rippleSpeed`, `rippleFade` | 0.12, 1.2, 0.6, 0.03 | Olas pequeñas sin altura. El último las calma con la distancia. |
| `foam`, `foamAmount`, `foamScale` | {.95, .98, 1}, 1, 3 | Color, cobertura y finura. |
| `foamWidth`, `crest` | 0.35, 0 | Espuma hasta esta profundidad, espuma por unidad de altura sobre `y`. |
| `edge` | 0.04 | Profundidad en la que aparece gradualmente la línea de agua. |
| `waves`, `steep` | ninguno, 0.6 | Hasta 4 de `{length, height, turn, speed}`. `turn` en grados, 0 es +z, 90 es +x. `steep`: lo puntiagudas que son. |
| `cells` | 1, con `waves` según la calidad | Celdas de la cuadrícula en el lado más largo. |
| `reflection` | `"sky"` | `"sky"` (un color), `"environment"` (SetEnvironment) o `"mirror"` (RenderViewReflect). |
| `sky` | {.6, .75, .9} | Color para `"sky"`, y el fondo del espejo. Un mundo pasa su propio color de cielo para el espejo. |
| `texture`, `mirrorScale` | id libre, sin cambios | Id y tamaño de la imagen del espejo. |
| `flowMap`, `flowSpeed` | ninguno, 0.5 | Id de textura, leída como en la clave del material. Unidades por segundo. |
| `surface`, `material` | ninguno | Más GLSL después del código del agua, más claves para CreateMaterial. |

- Los colores son valores de pantalla. `reflection`, `flowMap`, `cells` y el lugar quedan fijos después de `new`.
- Cada `"mirror"` dibuja la escena una vez más. Usa uno por vista y `"environment"` para el resto.
- El agua está hecha para verse desde arriba. Desde abajo no hay imagen de espejo.
- Con tu propio `object`, `waves` mueve sus esquinas: dale suficientes.

### Follaje

Plantas para CreateScatter.

| Método | Descripción |
| --- | --- |
| `OWM.Foliage.scatter(scene, kind, values, plant)  -> scatter, parts` | `kind` es `"grass"`, `"bush"` o `"tree"`. `values` son claves de CreateScatter, `plant` cambia la forma (`height`, `blades`, `leaves`, `seed` y otras, consulta `Foliage.defaults`). |
| `OWM.Foliage.free(parts)  -> nil` | Libera la dispersión con sus mallas y su material. |
| `OWM.Foliage.grass(scene, plant, detail)  -> mesh` | Solo una malla, también `bush` y `tree`. `detail` de 0 a 1. |
| `OWM.Foliage.material(scene, values)  -> material` | Solo el material. |
