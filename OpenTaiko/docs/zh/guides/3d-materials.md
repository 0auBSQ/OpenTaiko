<!-- guides/3d-materials.md -->

# 3D 材质与线性光

材质说明 3D 场景的表面如何受光：有多粗糙、是否为金属、读取哪些贴图。线性光和色调曲线让这样的场景中的亮部和暗部看起来自然。本指南说明如何在舞台中设置它们。所有的键、默认值和限制见 [3D 引擎：光栅化世界](../api/3d.md)。

## 开始之前

- 一个绘制 3D 场景的舞台。[3D 引擎：光栅化世界](../api/3d.md)的第一个示例就是这样的舞台，[模块的工作原理](../getting-started.md)讲解了舞台。
- 由网格、模型、四边形或三角形构成的对象。精灵、粒子和 ObjSetTerrainSplat 的地面不使用材质。
- 这里的一切都是实验性的，与 3D 引擎的其余部分一样。游戏更新后请重新测试你的舞台。

## 第 1 步：开启光照

在加载时做一次：

```lua
scene:SetLighting(true)          -- 材质需要它
scene:SetLinearLight(true)
scene:SetToneMap("neutral")      -- 或 "aces"、"agx"
scene:SetAmbient(0.25, 0.28, 0.35)
scene:SetSun(0.4, 0.8, -0.4, 2.2, 2.0, 1.7)
```

- `SetLinearLight(true)` 像真实的光那样把太阳、环境光和点光源相加。同样的数值会得到比之前更淡的画面，因此请重新选择数值，例如减少环境光。
- `SetToneMap` 保留大于 1 的光，并用曲线把它呈现到屏幕上，而不是截断它。
- `SetExposure(k)` 使整个画面变亮或变暗。
- 没有天空着色器时，请在每次 Render 之前填充画布。

这些调用各自独立生效。你可以只用材质而不用线性光，也可以只用曲线而不用材质。

## 第 2 步：创建第一个材质

```lua
local red = scene:CreateMaterial{ color = {0.8, 0.1, 0.1}, roughness = 0.4 }
scene:ObjSetMaterial(id, red)
red:Set("roughness", 0.2)        -- 使用它的所有对象都会改变
```

`roughness` 从 0（清晰的高光）到 1（哑光）。金属请把 `metalness` 设为 1；此时其 `color` 会为反射着色。一个材质可以供任意数量的对象使用。

对于模型，`ObjSetMaterial(id, material, part)` 更改一个部件，需在第一次 Pose 之后调用。带有贴图的 glTF 文件自带材质：加载它，调用 `model:Register(scene)`，然后摆出姿势。

## 第 3 步：添加贴图

加载每张图片时指明其种类。默认为颜色，其余的都是 `"data"`：

```lua
scene:LoadTexture(1, "wood.png")
scene:LoadTexture(2, "wood_normal.png", { kind = "data" })
scene:LoadTexture(3, "wood_orm.png", { kind = "data" })
local wood = scene:CreateMaterial{ colorMap = 1, normalMap = 2, ormMap = 3, metalness = 1 }
```

| 贴图 | 通道 | 种类 |
| --- | --- | --- |
| `colorMap` | 颜色，alpha 表示孔洞 | color |
| `normalMap` | 方向，绿色朝上（绿色朝下的贴图用 `normalGreenDown = true`） | data |
| `ormMap` | 红色为遮蔽，绿色为粗糙度，蓝色为金属度 | data |
| `emissiveMap` | 自身的光，需要 `emissive` 颜色 | color |

数值会与贴图相乘，所以这里的 `metalness` 为 1：使用默认值 0 时蓝色通道不起作用。[材质](../api/3d.md)一节介绍了其他贴图，以及把材质和它的图片保存在文件中的 JSON 形式。

## 第 4 步：添加周围环境

金属和有光泽的表面需要有东西可以反射。SetEnvironment 为它们提供一张图片：

```lua
scene:SetEnvironment{ from = "gradient", top = {0.3, 0.5, 0.9}, horizon = {0.9, 0.85, 0.75}, bottom = {0.25, 0.22, 0.2} }
```

`from` 还可以是 `"image"`（来自 LoadTexture 的全景图，最好是 `.hdr`）、`"sky"`（你的天空着色器）或 `"scene"`（某个点周围的内容）。在材质上，这张图片还会取代环境光；`diffuse = 0` 保留 SetAmbient。没有材质的对象不变。

## 第 5 步：添加代码

材质可以包含 GLSL。`surface` 插槽在光照之前对每个像素运行，`params` 是可以从 Lua 更改的数值：

```lua
local striped = scene:CreateMaterial{
    color = {0.2, 0.5, 0.9},
    params = { uBands = 6 },
    code = { surface = "s.color *= 0.25 + 0.75 * step(0.5, fract(s.uv.y * uBands));" },
}
striped:Set("uBands", 10)              -- 使用此材质的所有对象
scene:ObjSetParam(id, "uBands", 3)     -- 一个对象
```

如果代码有错误，绘制材质时会不带代码，`scene:GetShaderError()` 会指出插槽和行号。代码中的颜色是线性光：在屏幕上选取的颜色请用 `toLinear(vec3)` 转换。

## 第 6 步：在加载画面后面做好准备

显卡会为每种新的功能组合构建一个着色器。请在玩家看到场景之前完成：一切设置好之后调用 `scene:Warm()`，然后每帧调用一次 `scene:WarmProgress()`，直到它返回 1。这期间也要调用 Render，因为环境图片是在第一次 Render 时生成的。`scene:Warm(list)` 还会提前加载模型文件并发送纹理。

## 完整的舞台部分

地板上的三个球：金球、带清漆层的红漆球，以及用代码生成条纹的球。它不需要任何文件。

```lua
-- Modules/Stages/materials_demo/Script.lua
local scene
local ready = false

-- 半径 1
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
    if ready then scene:Draw(0, 0) end   -- 否则绘制你的加载图片
end

function onDestroy()
    if scene ~= nil then scene:Dispose() end
end
```

使用 `uTime` 的着色器还需要每帧调用一次 `scene:SetTime(seconds)`。

## 旧场景保持不变的部分

在你主动要求之前，一切都不会改变。没有 `SetLinearLight`、色调曲线或曝光的场景会像以前一样绘制，没有材质的对象也是如此。在这样的场景中，你仍然可以给单个对象指定材质：场景的光源会为它们换算，使它们与其余部分协调。

有一个例外：带有法线、金属或其他贴图的 glTF 文件现在会显示这些贴图。用 `MODEL:Load(path, { maps = false })` 加载它，就只得到基色。

## 性能弱的设备和旧设备

OpenGL ES 3.0 足以支持材质、线性光和环境。你的脚本在任何设备上都不用改，但画面可能更简单：

- `SCENE3D:GetCaps().hdr` 为 false：曲线和固定曝光仍然有效。颜色表、泛光、自动曝光和线性后处理通道会被略过。
- 低于 OpenGL ES 3.0 或驱动故障之后，由 CPU 光栅化渲染器绘制场景。它显示材质的 `color`、`colorMap`、自身的光和不透明度，没有线性光、曲线和环境。
- 3D 画质为低时，图片文件的宽和高最多为 512 像素，环境的宽度为 256 像素。

`SCENE3D:GetQuality()` 返回玩家的设置。为 `"low"` 时，请自行省去阴影或 `clearcoat` 之类的附加层。

## 故障排除与注意事项

- 材质看起来平淡，没有光照和高光：缺少 `SetLighting(true)`，或对象设置了 `ObjSetLit(id, false)`。
- 金属几乎是黑色：没有环境，因此它只反射环境光颜色和光源。
- 凹凸看起来是凹陷而不是凸起：法线贴图的绿色朝下。请设置 `normalGreenDown = true`。
- 表面的粗糙度或明暗不对，并且日志提示某张贴图需要 `kind = "data"`：请把该图片作为数据加载。
- 背景逐帧变化：Render 之前没有填充画布。
- 路径追踪器读取材质的大部分值，但不读取代码。见 [3D 引擎：光线追踪世界](../api/3d-raytrace.md)。
