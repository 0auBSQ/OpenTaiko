<!-- modules/world.md -->

# World <span class="badge-exp">Экспериментально</span>

## World.OWM3d

Движок 3D-мира, на котором работают Моя комната и сюжетные сцены поставляемого скина; он построен на [мире растеризатора](../api/3d.md) и [физике](../api/3d-physics.md) движка. Он превращает данные карты в место, где можно играть: сеточный ландшафт или ландшафт по карте высот с соответствующей коллизией, модели glTF, персонажи, которые сталкиваются и скользят, камера, которая не проходит сквозь стены, триггеры, смена дня и ночи, погода и вода.

<div class="callout">
OWM3d экспериментален, как и 3D-движок, на котором он построен: его функции, формат карт и значения по умолчанию могут меняться между версиями без периода устаревания. Проверяйте скин, который его использует, заново после каждого обновления.
</div>

`require("World.OWM3d")` возвращает фасад с частями, которые сцена создаёт сама:

| Поле | Что это |
| --- | --- |
| `World` | Мир (`World.OWM3d.core`): `World.new{ rw, rh, screenW, screenH, gridW, gridH, lit, hour, yaw, pitch, fov, dist }` создаёт сцену и все подсистемы. |
| `Camera` | Схемы камеры (`iso`, `interior`, `orbit` или таблица из `yaw`, `pitch`, `fov`, `dist`), следование, облёт и масштаб, а также штанга с коллизией (выключена, пока не задано `world.cam.collide = true`). |
| `Json` | Чтение файлов карт: `Json.loadMap(dir)` читает `<dir>/map.json` в простые таблицы Lua с применёнными значениями по умолчанию. |
| `IsoMap` | Сеточные карты: полы, пандусы, стены и здания сетки ячеек с теми же треугольниками в качестве коллизии. |
| `Terrain` | Карты высот: сетка из поля высот, текстурирование по маске смешивания (splat) и трава. |
| `NPC` | Персонажи, которые бродят вокруг исходной точки или стоят. `setTalking(true)` останавливает их, `faceTowards(x, z, world)` поворачивает их к игроку. |
| `ModelIcon` | Миниатюра 3D-модели, один раз отрисованная в маленькой сцене и затем рисуемая как текстура (значки каталога и магазина). |
| `Light` | Переводит экранные значения света в линейные для SetLinearLight: `Light.sun`, `Light.point` и `Light.glow`. |
| `Bloom` | Свечение ярких участков, см. «Тональная кривая и экспозиция» на [странице растеризатора](../api/3d.md). |
| `Rays`, `Focus`, `Air` | Лучи света, глубина резкости и небо, см. «Туман и небо». |
| `Water` | Вода, сквозь которую видна сцена под ней, см. «Вода». |
| `Foliage` | Растения для CreateScatter, см. «Растительность». |
| `version` | Номер версии фасада (1). |

Мир, созданный через `World.new`, несёт остальное в виде полей: `world.phys` (именованные группы коллайдеров, контроллеры персонажей, лучевые проверки), `world.models` (экземпляры моделей), `world.triggers` (объёмы, которые переключают группы, меняют схему камеры, телепортируют, меняют карту или запускают функцию), `world.particles`, `world.weather` (`clear`, `rain`, `storm`, `snow`, `sakura`, `embers`), `world.water`, `world.daynight` и `world.cam`. Каждая часть также является отдельным модулем, `World.OWM3d.<part>`; `phys` соответствует `World.OWM3d.physics`, а `cam` соответствует `World.OWM3d.camera`.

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
    world:update(dt, px, py, pz)   -- позиция игрока для триггеров, дверей и погоды; камеру двигает world.cam:follow(x, y, z)
end

function draw()
    world:render()
    world:blit()
end
```

Папки карт, модели и текстуры — это файлы сцены: относительные пути разрешаются относительно папки вызывающей сцены. Вызовите `world:dispose()`, когда мир сцене больше не нужен.

### Методы мира

| Метод | Описание |
| --- | --- |
| `world:registerMap(id, def)`, `world:loadMap(id, spawn)`, `world:unloadMap()`, `world:currentMap()` | Карты по имени. Карта без `sky.hour` следует часам ПК, `hour` из `World.new` действует до первого loadMap. |
| `world.daynight:setHour(hour)  -> nil` | Время суток, от 0 до 24. |
| `world:setLight(yaw, pitch)  -> nil` | Направление солнца в градусах для мира без смены дня и ночи. |
| `world:setLinearLight(on)  -> boolean` | SetLinearLight с пересчётом источников света мира. Вызывайте сразу после `World.new`. |
| `world:glow(r, g, b, lit)`, `world:lampNumbers(r, g, b, k)  -> numbers` | Экранные значения ваших собственных свечений и ламп в виде чисел для сцены. |
| `world:setFog(on, near, far)  -> nil` | Туман по расстоянию цвета горизонта. |
| `world:setSolidSky(r, g, b)  -> nil` | Один цвет (0-255) для неба, nil возвращает дневное небо. |
| `world:setTransparentSky()  -> nil` | Рисует поверх того, что сцена нарисовала до `blit`. |
| `world:setDiorama(tilt, sat, vig, bloom)  -> nil` | SetDiorama 3D-сцены, nil отключает. |
| `world:setShadowFilter(soft, fade)`, `world:setCelShade(k)  -> boolean` | Мягкие края теней; ступенчатый свет, сила `k` от 0 до 1. |
| `world:setPostShader(src)`, `world:setPostUniform(slot, a, b, c, d)  -> nil` | Те же вызовы 3D-сцены. |
| `world:project(x, y, z)  -> x, y, depth` | Позиция точки на экране. |
| `world:screenToCell(mx, my)  -> c, r` | Ячейка сетки, ближайшая к позиции на экране, nil, если рядом нет ни одной. |
| `world:cellToWorld(c, r)`, `world:worldToCell(x, z)`, `world:footprintCenter(c, r, w, h)` | Ячейки сетки и мировые позиции. `world:setGridSize(w, h)` задаёт сетку. |
| `world:texIdFor(name)  -> number` | Отдельный идентификатор текстуры для каждого имени. |
| `world:getMemoryStats()  -> table` | Память Lua, текстуры, объекты и физические треугольники. |

| Камера и триггеры | Описание |
| --- | --- |
| `world.cam:follow(x, y, z, k)`, `world.cam:setTarget(x, y, z)  -> nil` | Двигает камеру к точке со скоростью `k` (8) или сразу. |
| `world.cam:setRig(rig)`, `world.cam:blendRig(rig, seconds)  -> nil` | Меняет схему сразу или постепенно. |
| `world.cam:orbit(yaw, pitch)`, `world.cam:zoom(d)`, `world.cam:setYaw(yaw)`, `world.cam:setPitch(pitch)  -> nil` | Поворот и масштаб. |
| `world.triggers:interactHere(x, y, z)  -> trigger` | Триггер `"interact"` в этом месте или nil. `world.triggers:fire(trigger)` запускает его. |

### Туман и небо

Эти методы мира выключены, пока их не вызовут, а nil снова их отключает. Им нужна поддержка движка: без неё методы тумана возвращают false, а остальные nil. Эти части можно использовать и в 3D-сцене без мира.

| Метод | Описание |
| --- | --- |
| `world:setHeightFog(values)  -> boolean` | SetHeightFog 3D-сцены, см. [страницу растеризатора](../api/3d.md). |
| `world:setVolumetricFog(values)  -> boolean` | SetVolumetricFog 3D-сцены. |
| `world:setRays(opts)  -> rays` | Лучи света. Солнце движет смена дня и ночи. |
| `world:setFocus(opts)  -> focus` | Глубина резкости. Без `distance` следует за целью камеры. |
| `world:setAir(opts)  -> air` | Небо по высоте солнца. Смена дня и ночи берёт его свет. |

У 3D-сцены может быть только по одному объекту rays, focus и air: новый заменяет прежний. Передайте `linear = true` в `new`, если в сцене включён линейный свет. Методы мира делают это сами, если до них вызвать `world:setLinearLight(true)`.

| Метод | Описание |
| --- | --- |
| `OWM.Rays.new(scene, opts)  -> rays` | Лучи из солнечной тени или от яркого неба на экране. |
| `rays:setSun(x, y, z, r, g, b)  -> nil` | Направление на солнце и его свет. |
| `rays:setAmount(amount)  -> nil` | Сила, 0 = нет. |
| `OWM.Focus.new(scene, opts)  -> focus` | Глубина резкости с круглыми бликами. |
| `focus:set(distance, zone, strength, size)  -> nil` | Меняет значения, nil оставляет значение прежним. |
| `focus:lookAt(x, y, z)  -> nil` | Резкость в указанной точке. Вызывайте после настройки камеры. |
| `OWM.Air.new(scene, opts)  -> air` | Подключает шейдер неба. |
| `air:setSun(height, turn)  -> light` | Высота над горизонтом и поворот по кругу в градусах (0 = +z, 90 = +x). |
| `air:apply()  -> nil` | Передаёт SetSun и SetAmbient. |
| `air:update([aspect [, fov]])  -> nil` | Вызывайте каждый кадр после настройки камеры. |
| `OWM.Air.colours(height, opts)  -> light` | Только числа, без сцены. |
| `rays:dispose()`, `focus:dispose()`, `air:dispose()  -> nil` | Удаляет объект. |

`light` содержит `sun` и `ambient` (числа для SetSun и SetAmbient) и цвета 0-1 `fog`, `horizon`, `zenith` и `glow` (рядом с солнцем).

```lua
local air = OWM.Air.new(scene, {})
local light = air:setSun(12, 90); air:apply()
scene:SetHeightFog { color = light.fog, sunColor = light.glow }
scene:SetEnvironment { from = "sky" }
-- каждый кадр
air:update(scene.Width / scene.Height)
```

| Опция Rays | По умолчанию | Описание |
| --- | --- | --- |
| `from` | `"shadow"` | `"shadow"` требует SetShadows и солнца, `"sky"` требует шейдера неба. |
| `color`, `amount` | от солнца, 1 | Цвет и сила. |
| `steps`, `scale` | по качеству | Число выборок, размер изображения. |
| `length`, `density` | 40, 0.03 | Для `"shadow"`: дальность, дымка на единицу. |
| `side`, `power`, `outside` | 0.15, 6, 0 | Для `"shadow"`: доля света, видимая под прямым углом к солнцу, узость свечения, свет за пределами карты теней. |
| `size`, `reach` | 0.35, 0.8 | Для `"sky"`: свечение вокруг солнца в высотах изображения, длина лучей. |

| Опция Focus | По умолчанию | Описание |
| --- | --- | --- |
| `distance`, `zone` | 10, 1 | Глубина, на которой резко, размер резкой зоны. |
| `strength`, `size` | 1, 0.012 | Как быстро растёт размытие, наибольший радиус в высотах изображения. |
| `bright` | 2 | Вес ярких точек. |
| `samples`, `scale` | по качеству | Число выборок, размер изображения. |

| Опция Air | По умолчанию | Описание |
| --- | --- | --- |
| `exposure`, `strength` | 1, 20 | Яркость, свет солнца. |
| `blue`, `haze` | 1, 0.7 | Чистый воздух, дымка. |
| `ozone` | 1.2 | Убирает зелёный при низком солнце. |
| `lean` | 0.8 | Дымка в сторону солнца, 0-0.95. |
| `disc`, `size` | 1, 1.2 | Яркость солнечного диска, ширина в градусах. |
| `night`, `ground` | {.004, .007, .016}, {.35, .33, .3} | Линейные цвета ночного неба и области под горизонтом. |
| `sunLight`, `skyLight` | 1, 1 | Множители для чисел солнца и окружающего света. |
| `steps` | по качеству | Число выборок. |

### Вода

Вода поверх непрозрачной сцены. В мире используйте `world:addWaterSurface(opts)`, который также вызывает `update`.

```lua
local lake = OWM.Water.new(scene, {
	rect = { -20, -20, 20, 20 }, y = 0, reflection = "mirror",
	waves = { { length = 6, height = 0.1, turn = 10 } },
})
-- каждый кадр, после камеры и до Render
lake:update()
```

| Метод | Описание |
| --- | --- |
| `world:addWaterSurface(opts)  -> water` | Вода, как описано ниже, рисуется вместе с миром. nil без поддержки движка. |
| `OWM.Water.new(scene, opts)  -> water` | То же для 3D-сцены. |
| `water:set(looks)  -> nil` | Меняет числа и цвета. Волны можно менять, только если они были с самого начала. |
| `water:update([r, g, b])  -> nil` | Рисует зеркальное изображение с этим фоном (0-255). Нужно только для `"mirror"`. |
| `water:setVisible(on)  -> nil` | Показывает или скрывает воду. Используйте вместо ObjSetVisible. |
| `water:heightAt(x, z, time)  -> number` | Высота волн, `time` как в SetTime. |
| `water:dispose()  -> nil` | Удаляет воду. |

| Опция | По умолчанию | Описание |
| --- | --- | --- |
| `rect`, `y` | {-10, -10, 10, 10}, 0 | {x0, z0, x1, z1} и высота. |
| `object` | нет | Ваш собственный плоский объект вместо `rect`. |
| `shallow`, `clear` | {.55, .85, .8}, 3 | Цвет белого света после `clear` единиц воды. |
| `deep` | {.04, .2, .26} | Цвет глубокой воды. |
| `refraction`, `distort` | 0.25, 0.35 | Преломление дна и искажение зеркального изображения. |
| `roughness`, `glint` | 0.06, 1 | Ширина и сила световых бликов. |
| `ripples`, `rippleSize`, `rippleSpeed`, `rippleFade` | 0.12, 1.2, 0.6, 0.03 | Мелкие волны без высоты. Последнее значение успокаивает их с расстоянием. |
| `foam`, `foamAmount`, `foamScale` | {.95, .98, 1}, 1, 3 | Цвет, покрытие и мелкость узора. |
| `foamWidth`, `crest` | 0.35, 0 | Пена до этой глубины, пена на единицу высоты над `y`. |
| `edge` | 0.04 | Глубина, на которой плавно проявляется кромка воды. |
| `waves`, `steep` | нет, 0.6 | До 4 волн `{length, height, turn, speed}`. `turn` в градусах, 0 = +z, 90 = +x. `steep`: насколько они заострены. |
| `cells` | 1, с `waves` по качеству | Число ячеек сетки по длинной стороне. |
| `reflection` | `"sky"` | `"sky"` (один цвет), `"environment"` (SetEnvironment) или `"mirror"` (RenderViewReflect). |
| `sky` | {.6, .75, .9} | Цвет для `"sky"` и фон зеркала. Мир передаёт для зеркала собственный цвет неба. |
| `texture`, `mirrorScale` | свободный идентификатор, без изменений | Идентификатор и размер зеркального изображения. |
| `flowMap`, `flowSpeed` | нет, 0.5 | Идентификатор текстуры, читается как в ключе материала. Единицы в секунду. |
| `surface`, `material` | нет | Дополнительный GLSL после кода воды, дополнительные ключи для CreateMaterial. |

- Цвета заданы экранными значениями. `reflection`, `flowMap`, `cells` и место после `new` не меняются.
- Каждая вода с `"mirror"` рисует сцену ещё раз. Используйте одну на вид, а для остальных `"environment"`.
- Вода рассчитана на вид сверху. Снизу зеркального изображения нет.
- С вашим собственным `object` параметр `waves` двигает его углы: дайте ему достаточно углов.

### Растительность

Растения для CreateScatter.

| Метод | Описание |
| --- | --- |
| `OWM.Foliage.scatter(scene, kind, values, plant)  -> scatter, parts` | `kind`: `"grass"`, `"bush"` или `"tree"`. `values` содержит ключи CreateScatter, `plant` меняет форму (`height`, `blades`, `leaves`, `seed` и другие, см. `Foliage.defaults`). |
| `OWM.Foliage.free(parts)  -> nil` | Освобождает россыпь вместе с её мешами и материалом. |
| `OWM.Foliage.grass(scene, plant, detail)  -> mesh` | Один отдельный меш, также `bush` и `tree`. `detail` от 0 до 1. |
| `OWM.Foliage.material(scene, values)  -> material` | Только материал. |
