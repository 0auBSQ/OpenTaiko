<!-- guides/3d-materials.md -->

# 3D-материалы и линейный свет

Материал определяет, как поверхность 3D-сцены принимает свет: насколько она шероховата, металл ли это, какие карты она читает. С линейным светом и тональной кривой яркие и тёмные части такой сцены выглядят естественно. Это руководство показывает, как настроить их в сцене Stage. Все ключи, значения по умолчанию и пределы описаны в разделе [3D-движок: мир растеризатора](../api/3d.md).

## Прежде чем начать

- Сцена Stage, которая рисует 3D-сцену. Подойдёт первый пример из раздела [3D-движок: мир растеризатора](../api/3d.md), а сцены Stage объясняет страница [Как работают модули](../getting-started.md).
- Объекты из меша, модели, квадов или треугольников. Спрайты, частицы и земля ObjSetTerrainSplat материалов не принимают.
- Всё описанное здесь экспериментально, как и остальной 3D-движок. Проверяйте свою сцену Stage заново после обновления игры.

## Шаг 1: включите свет

Сделайте это один раз, при загрузке:

```lua
scene:SetLighting(true)          -- нужно материалам
scene:SetLinearLight(true)
scene:SetToneMap("neutral")      -- или "aces", "agx"
scene:SetAmbient(0.25, 0.28, 0.35)
scene:SetSun(0.4, 0.8, -0.4, 2.2, 2.0, 1.7)
```

- `SetLinearLight(true)` складывает солнце, окружающий свет и точечные источники так, как это делает настоящий свет. С теми же числами изображение бледнее, чем раньше, поэтому подберите их заново, например уменьшите окружающий свет.
- `SetToneMap` сохраняет свет выше 1 и выводит его на экран по кривой, а не обрезает.
- `SetExposure(k)` делает всё изображение ярче или темнее.
- Без шейдера неба заливайте холст перед каждым Render.

Каждый из вызовов работает отдельно. Можно использовать материалы без линейного света или кривую без материалов.

## Шаг 2: создайте первый материал

```lua
local red = scene:CreateMaterial{ color = {0.8, 0.1, 0.1}, roughness = 0.4 }
scene:ObjSetMaterial(id, red)
red:Set("roughness", 0.2)        -- меняется каждый объект с ним
```

`roughness` идёт от 0 (резкий блик) до 1 (матовая поверхность). Для металла задайте `metalness` равным 1; тогда его `color` окрашивает отражения. Один материал можно назначить любому числу объектов.

У модели `ObjSetMaterial(id, material, part)` меняет одну часть, после первого Pose. Файл glTF с картами приносит собственные материалы: загрузите его, вызовите `model:Register(scene)` и поставьте модель в позу.

## Шаг 3: добавьте карты

Загружайте каждое изображение с его видом. По умолчанию это цвета, всё остальное `"data"`:

```lua
scene:LoadTexture(1, "wood.png")
scene:LoadTexture(2, "wood_normal.png", { kind = "data" })
scene:LoadTexture(3, "wood_orm.png", { kind = "data" })
local wood = scene:CreateMaterial{ colorMap = 1, normalMap = 2, ormMap = 3, metalness = 1 }
```

| Карта | Каналы | Вид |
| --- | --- | --- |
| `colorMap` | цвет, альфа для отверстий | color |
| `normalMap` | направление, зелёный вверх (`normalGreenDown = true` для карт, где зелёный направлен вниз) | data |
| `ormMap` | красный: затенение, зелёный: шероховатость, синий: металл | data |
| `emissiveMap` | собственное свечение, требует цвета `emissive` | color |

Числа умножают карту, поэтому `metalness` здесь равен 1: при значении по умолчанию 0 синий канал ничего не делает. В разделе [Материалы](../api/3d.md) описаны остальные карты и форма JSON, которая хранит материал и его изображения в файлах.

## Шаг 4: добавьте окружение

Металлу и глянцевым поверхностям нужно что-то отражать. SetEnvironment даёт им изображение:

```lua
scene:SetEnvironment{ from = "gradient", top = {0.3, 0.5, 0.9}, horizon = {0.9, 0.85, 0.75}, bottom = {0.25, 0.22, 0.2} }
```

`from` может быть и `"image"` (панорама из LoadTexture, лучше всего `.hdr`), `"sky"` (ваш шейдер неба) или `"scene"` (то, что стоит вокруг точки). На материалах изображение также заменяет окружающий свет; `diffuse = 0` сохраняет SetAmbient. Объекты без материала не меняются.

## Шаг 5: добавьте код

Материал может содержать GLSL. Слот `surface` выполняется для каждого пикселя до расчёта света, а `params` содержит числа, которые можно менять из Lua:

```lua
local striped = scene:CreateMaterial{
    color = {0.2, 0.5, 0.9},
    params = { uBands = 6 },
    code = { surface = "s.color *= 0.25 + 0.75 * step(0.5, fract(s.uv.y * uBands));" },
}
striped:Set("uBands", 10)              -- все объекты с этим материалом
scene:ObjSetParam(id, "uBands", 3)     -- один объект
```

Если в коде ошибка, материал рисуется без него, а `scene:GetShaderError()` называет слот и строку. Цвета в коде заданы в линейном свете: цвет, подобранный на экране, преобразуйте через `toLinear(vec3)`.

## Шаг 6: подготовьте всё за экраном загрузки

Видеокарта собирает шейдер для каждого нового сочетания возможностей. Сделайте это до того, как игрок увидит сцену: вызовите `scene:Warm()`, когда всё настроено, затем `scene:WarmProgress()` раз в кадр, пока он не вернёт 1. Тем временем вызывайте и Render, потому что первый Render создаёт изображение окружения. `scene:Warm(list)` также заранее загружает файлы моделей и отправляет текстуры.

## Весь код для сцены Stage

Три шара на полу: золото, красная краска под лаком и полосы из кода. Файлы не нужны.

```lua
-- Modules/Stages/materials_demo/Script.lua
local scene
local ready = false

-- радиус 1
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
    if ready then scene:Draw(0, 0) end   -- иначе нарисуйте своё изображение загрузки
end

function onDestroy()
    if scene ~= nil then scene:Dispose() end
end
```

Шейдерам, использующим `uTime`, также нужен `scene:SetTime(seconds)` раз в кадр.

## Что сохраняется в старых сценах

Ничего не меняется, пока вы об этом не попросите. Сцена без `SetLinearLight`, тональной кривой и экспозиции рисуется как раньше, как и объект без материала. В такой сцене всё равно можно дать материал отдельным объектам: источники света сцены для них пересчитываются, чтобы они сочетались с остальным.

Одно исключение: файл glTF с картами нормалей, металла или другими теперь показывает их. Загрузите его через `MODEL:Load(path, { maps = false })`, чтобы получить только базовый цвет.

## Слабые и старые устройства

Для материалов, линейного света и окружения достаточно OpenGL ES 3.0. Ваш скрипт везде остаётся одинаковым, но изображение может быть проще:

- `SCENE3D:GetCaps().hdr` равен false: кривая и фиксированная экспозиция всё равно работают. Цветовые таблицы, блум, автоматическая экспозиция и линейные проходы постобработки пропускаются.
- Ниже OpenGL ES 3.0 или после сбоя драйвера сцену рисует CPU-растеризатор. Он показывает `color`, `colorMap`, собственное свечение и непрозрачность материала, без линейного света, кривой и окружения.
- При низком «Качестве 3D» файлы изображений имеют не более 512 пикселей в ширину или высоту, а ширина окружения равна 256 пикселям.

`SCENE3D:GetQuality()` сообщает настройку игрока. При `"low"` сами отключайте тени или дополнительные слои, такие как `clearcoat`.

## Устранение неполадок и примечания

- Материал выглядит плоским, без света и блика: не вызван `SetLighting(true)` или для объекта задан `ObjSetLit(id, false)`.
- Металл почти чёрный: нет окружения, поэтому он отражает только окружающий свет и источники.
- Рельеф выглядит вдавленным, а не выпуклым: в карте нормалей зелёный направлен вниз. Задайте `normalGreenDown = true`.
- Поверхность выглядит неправильно шероховатой или тёмной, а журнал сообщает, что карте нужно `kind = "data"`: загрузите это изображение как данные.
- Фон меняется от кадра к кадру: холст не заливается перед Render.
- Трассировщик путей читает большинство значений материала, но не код. См. [3D-движок: мир трассировщика лучей](../api/3d-raytrace.md).
