<!-- modules/world.md -->

# World <span class="badge-exp">实验性</span>

## World.OWM3d

驱动我的房间和自带皮肤剧情场景的 3D 世界引擎，构建在引擎的[光栅化世界](../api/3d.md)和[物理](../api/3d-physics.md)之上。它把地图数据变成一个可游玩的地方：带有匹配碰撞的网格或高度图地形、glTF 模型、会碰撞和滑动的角色、不会穿墙的摄像机、触发区、昼夜循环、天气和水。

<div class="callout">
OWM3d 和它所依托的 3D 引擎一样处于实验阶段：它的函数、地图格式和默认值可能在版本之间变化，而不设弃用期。每次更新后，请重新测试使用它的皮肤。
</div>

`require("World.OWM3d")` 返回一个门面，其中包含舞台需要自己创建的部分：

| 字段 | 是什么 |
| --- | --- |
| `World` | 世界（`World.OWM3d.core`）：`World.new{ rw, rh, screenW, screenH, gridW, gridH, lit, hour, yaw, pitch, fov, dist }` 创建一个场景及所有子系统。 |
| `Camera` | 摄像机装置（`iso`、`interior`、`orbit`，或一张包含 `yaw`、`pitch`、`fov`、`dist` 的表），跟随、环绕和缩放，以及碰撞吊臂（默认关闭，直到设置 `world.cam.collide = true`）。 |
| `Json` | 地图文件读取器：`Json.loadMap(dir)` 把 `<dir>/map.json` 读入应用了默认值的普通 Lua 表。 |
| `IsoMap` | 网格地图：由单元格网格构成的地板、坡道、墙壁和建筑，并以相同的三角形作为碰撞。 |
| `Terrain` | 高度图地图：由高度场生成的网格、splat 纹理和草地。 |
| `NPC` | 在家位置附近漫游或待机的角色。`setTalking(true)` 让他们停下，`faceTowards(x, z, world)` 让他们转向玩家。 |
| `ModelIcon` | 3D 模型的缩略图，先渲染到一个小场景中一次，之后像纹理一样绘制（目录和商店图标）。 |
| `Light` | 把显示值的灯光数值转换为供 SetLinearLight 使用的线性数值：`Light.sun`、`Light.point` 和 `Light.glow`。 |
| `Bloom` | 明亮部分的辉光，见[光栅化页面](../api/3d.md)的“色调曲线与曝光”。 |
| `Rays`, `Focus`, `Air` | 光束、景深和天空，见“雾与天空”。 |
| `Water` | 能显示其下方场景的水，见“水”。 |
| `Foliage` | 供 CreateScatter 使用的植物，见“植物”。 |
| `version` | 门面的版本号（1）。 |

用 `World.new` 创建的世界把其余部分作为字段持有：`world.phys`（命名的碰撞体组、角色控制器、射线检测）、`world.models`（模型实例）、`world.triggers`（可切换组、更改摄像机装置、传送、切换地图或运行函数的区域）、`world.particles`、`world.weather`（`clear`、`rain`、`storm`、`snow`、`sakura`、`embers`）、`world.water`、`world.daynight` 和 `world.cam`。每个部分本身也是一个模块，即 `World.OWM3d.<part>`；`phys` 是 `World.OWM3d.physics`，`cam` 是 `World.OWM3d.camera`。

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
    world:update(dt, px, py, pz)   -- 玩家的位置，用于触发区、门和天气；world.cam:follow(x, y, z) 移动摄像机
end

function draw()
    world:render()
    world:blit()
end
```

地图文件夹、模型和纹理都是舞台的文件：相对路径相对于调用方舞台的文件夹解析。舞台用完世界后，请调用 `world:dispose()`。

### 世界的方法

| 方法 | 说明 |
| --- | --- |
| `world:registerMap(id, def)`, `world:loadMap(id, spawn)`, `world:unloadMap()`, `world:currentMap()` | 按名称管理地图。没有 `sky.hour` 的地图跟随电脑的时钟，`World.new` 的 `hour` 保持到第一次 loadMap 为止。 |
| `world.daynight:setHour(hour)  -> nil` | 一天中的时刻，0 到 24。 |
| `world:setLight(yaw, pitch)  -> nil` | 太阳的方向（度），用于没有昼夜循环的世界。 |
| `world:setLinearLight(on)  -> boolean` | SetLinearLight，并换算世界的光源。请在 `World.new` 之后立即调用。 |
| `world:glow(r, g, b, lit)`, `world:lampNumbers(r, g, b, k)  -> numbers` | 把你自己的辉光和灯光的显示值转换为供场景使用的数值。 |
| `world:setFog(on, near, far)  -> nil` | 颜色与地平线相同的距离雾。 |
| `world:setSolidSky(r, g, b)  -> nil` | 天空使用单一颜色（0-255），nil 恢复白天的天空。 |
| `world:setTransparentSky()  -> nil` | 绘制在舞台于 `blit` 之前所绘制的内容之上。 |
| `world:setDiorama(tilt, sat, vig, bloom)  -> nil` | 场景的 SetDiorama，nil 关闭它。 |
| `world:setShadowFilter(soft, fade)`, `world:setCelShade(k)  -> boolean` | 柔和的阴影边缘；分阶的光照，强度 `k` 为 0 到 1。 |
| `world:setPostShader(src)`, `world:setPostUniform(slot, a, b, c, d)  -> nil` | 与场景的同名调用相同。 |
| `world:project(x, y, z)  -> x, y, depth` | 某个点的屏幕位置。 |
| `world:screenToCell(mx, my)  -> c, r` | 离某个屏幕位置最近的网格单元，附近没有时为 nil。 |
| `world:cellToWorld(c, r)`, `world:worldToCell(x, z)`, `world:footprintCenter(c, r, w, h)` | 网格单元与世界位置。`world:setGridSize(w, h)` 设置网格。 |
| `world:texIdFor(name)  -> number` | 每个名称各有一个自己的纹理 id。 |
| `world:getMemoryStats()  -> table` | Lua 内存、纹理、对象和物理三角形。 |

| 摄像机与触发区 | 说明 |
| --- | --- |
| `world.cam:follow(x, y, z, k)`, `world.cam:setTarget(x, y, z)  -> nil` | 以速度 `k`（8）移向某个点，或立即到达。 |
| `world.cam:setRig(rig)`, `world.cam:blendRig(rig, seconds)  -> nil` | 立即或在一段时间内更改装置。 |
| `world.cam:orbit(yaw, pitch)`, `world.cam:zoom(d)`, `world.cam:setYaw(yaw)`, `world.cam:setPitch(pitch)  -> nil` | 旋转和缩放。 |
| `world.triggers:interactHere(x, y, z)  -> trigger` | 该处的 `"interact"` 触发区，或 nil。`world.triggers:fire(trigger)` 运行它。 |

### 雾与天空

世界的这些方法在调用之前处于关闭状态，nil 会再次关闭它们。它们需要引擎支持：没有支持时，雾的方法返回 false，其他方法返回 nil。这些部分也可以用在没有世界的场景上。

| 方法 | 说明 |
| --- | --- |
| `world:setHeightFog(values)  -> boolean` | 场景的 SetHeightFog，见[光栅化页面](../api/3d.md)。 |
| `world:setVolumetricFog(values)  -> boolean` | 场景的 SetVolumetricFog。 |
| `world:setRays(opts)  -> rays` | 光束。昼夜循环会移动太阳。 |
| `world:setFocus(opts)  -> focus` | 景深。没有 `distance` 时跟随摄像机目标。 |
| `world:setAir(opts)  -> air` | 由太阳高度决定的天空。昼夜循环使用它的光。 |

一个场景中 rays、focus 和 air 各有一个：新的会替换旧的。场景使用线性光时，请把 `linear = true` 传给 `new`。如果在世界的这些方法之前调用 `world:setLinearLight(true)`，它们会自动这样做。

| 方法 | 说明 |
| --- | --- |
| `OWM.Rays.new(scene, opts)  -> rays` | 来自太阳阴影或屏幕上明亮天空的光束。 |
| `rays:setSun(x, y, z, r, g, b)  -> nil` | 朝向太阳的方向及其光。 |
| `rays:setAmount(amount)  -> nil` | 强度，0 表示没有。 |
| `OWM.Focus.new(scene, opts)  -> focus` | 带圆形光斑的景深。 |
| `focus:set(distance, zone, strength, size)  -> nil` | 更改数值，nil 让该数值保持不变。 |
| `focus:lookAt(x, y, z)  -> nil` | 对焦到某个点。请在设置摄像机之后调用。 |
| `OWM.Air.new(scene, opts)  -> air` | 安装天空着色器。 |
| `air:setSun(height, turn)  -> light` | 高出地平线的度数和水平方向的度数（0 = +z，90 = +x）。 |
| `air:apply()  -> nil` | 发送 SetSun 和 SetAmbient。 |
| `air:update([aspect [, fov]])  -> nil` | 请每帧在设置摄像机之后调用。 |
| `OWM.Air.colours(height, opts)  -> light` | 只给出数值，不需要场景。 |
| `rays:dispose()`, `focus:dispose()`, `air:dispose()  -> nil` | 移除它。 |

`light` 包含 `sun` 和 `ambient`（供 SetSun 和 SetAmbient 使用的数值），以及 0-1 的颜色 `fog`、`horizon`、`zenith` 和 `glow`（太阳旁边）。

```lua
local air = OWM.Air.new(scene, {})
local light = air:setSun(12, 90); air:apply()
scene:SetHeightFog { color = light.fog, sunColor = light.glow }
scene:SetEnvironment { from = "sky" }
-- 每帧
air:update(scene.Width / scene.Height)
```

| Rays 选项 | 默认值 | 说明 |
| --- | --- | --- |
| `from` | `"shadow"` | `"shadow"` 需要 SetShadows 和太阳，`"sky"` 需要天空着色器。 |
| `color`, `amount` | 太阳的颜色, 1 | 颜色和强度。 |
| `steps`, `scale` | 按画质 | 采样数，图片的尺寸。 |
| `length`, `density` | 40, 0.03 | 用于 `"shadow"`：覆盖距离，每单位的雾霭量。 |
| `side`, `power`, `outside` | 0.15, 6, 0 | 用于 `"shadow"`：与太阳成直角观看时看到的光的比例、辉光的集中程度、阴影贴图范围之外的光。 |
| `size`, `reach` | 0.35, 0.8 | 用于 `"sky"`：太阳周围的辉光，以画面高度计；光束的长度。 |

| Focus 选项 | 默认值 | 说明 |
| --- | --- | --- |
| `distance`, `zone` | 10, 1 | 清晰处的深度，清晰区域的大小。 |
| `strength`, `size` | 1, 0.012 | 模糊增长的快慢，最大半径，以画面高度计。 |
| `bright` | 2 | 明亮的点的权重。 |
| `samples`, `scale` | 按画质 | 采样数，图片的尺寸。 |

| Air 选项 | 默认值 | 说明 |
| --- | --- | --- |
| `exposure`, `strength` | 1, 20 | 亮度，太阳的光。 |
| `blue`, `haze` | 1, 0.7 | 清澈的空气，雾霭。 |
| `ozone` | 1.2 | 太阳较低时减少绿色。 |
| `lean` | 0.8 | 朝向太阳的雾霭，0-0.95。 |
| `disc`, `size` | 1, 1.2 | 日轮的亮度，宽度（度）。 |
| `night`, `ground` | {.004, .007, .016}, {.35, .33, .3} | 夜空和地平线以下的线性颜色。 |
| `sunLight`, `skyLight` | 1, 1 | 太阳和环境光数值的系数。 |
| `steps` | 按画质 | 采样数。 |

### 水

覆盖在不透明场景上的水。在世界中请使用 `world:addWaterSurface(opts)`，它也会调用 `update`。

```lua
local lake = OWM.Water.new(scene, {
	rect = { -20, -20, 20, 20 }, y = 0, reflection = "mirror",
	waves = { { length = 6, height = 0.1, turn = 10 } },
})
-- 每帧，在设置摄像机之后、Render 之前
lake:update()
```

| 方法 | 说明 |
| --- | --- |
| `world:addWaterSurface(opts)  -> water` | 如下所述的水，随世界一起绘制。没有引擎支持时为 nil。 |
| `OWM.Water.new(scene, opts)  -> water` | 同上，用于场景。 |
| `water:set(looks)  -> nil` | 更改数值和颜色。只有一开始就有波浪时才能更改波浪。 |
| `water:update([r, g, b])  -> nil` | 以此背景（0-255）绘制镜面图片。只有 `"mirror"` 需要。 |
| `water:setVisible(on)  -> nil` | 显示或隐藏它。请用它代替 ObjSetVisible。 |
| `water:heightAt(x, z, time)  -> number` | 波浪的高度，`time` 与 SetTime 中相同。 |
| `water:dispose()  -> nil` | 移除它。 |

| 选项 | 默认值 | 说明 |
| --- | --- | --- |
| `rect`, `y` | {-10, -10, 10, 10}, 0 | {x0, z0, x1, z1} 和高度。 |
| `object` | 无 | 用你自己的平坦对象代替 `rect`。 |
| `shallow`, `clear` | {.55, .85, .8}, 3 | 白光穿过 `clear` 个单位的水之后的颜色。 |
| `deep` | {.04, .2, .26} | 深水的颜色。 |
| `refraction`, `distort` | 0.25, 0.35 | 水底和镜面图片的弯曲程度。 |
| `roughness`, `glint` | 0.06, 1 | 光斑的宽度和强度。 |
| `ripples`, `rippleSize`, `rippleSpeed`, `rippleFade` | 0.12, 1.2, 0.6, 0.03 | 没有高度的小波纹。最后一项使其随距离减弱。 |
| `foam`, `foamAmount`, `foamScale` | {.95, .98, 1}, 1, 3 | 泡沫的颜色、覆盖量和细密程度。 |
| `foamWidth`, `crest` | 0.35, 0 | 不超过此深度处有泡沫，高出 `y` 每单位高度的泡沫量。 |
| `edge` | 0.04 | 水线淡入所经过的深度。 |
| `waves`, `steep` | 无, 0.6 | 最多 4 个 `{length, height, turn, speed}`。`turn` 以度为单位，0 为 +z，90 为 +x。`steep`：波峰的尖锐程度。 |
| `cells` | 1，有 `waves` 时按画质 | 网格在较长边上的单元数。 |
| `reflection` | `"sky"` | `"sky"`（单一颜色）、`"environment"`（SetEnvironment）或 `"mirror"`（RenderViewReflect）。 |
| `sky` | {.6, .75, .9} | 用于 `"sky"` 的颜色，也是镜面的背景。世界会为镜面传入自己的天空颜色。 |
| `texture`, `mirrorScale` | 空闲 id, 不变 | 镜面图片的 id 和尺寸。 |
| `flowMap`, `flowSpeed` | 无, 0.5 | 纹理 id，读取方式与材质的同名键相同。单位每秒。 |
| `surface`, `material` | 无 | 接在水的代码之后的更多 GLSL，供 CreateMaterial 使用的更多键。 |

- 颜色为显示值。`reflection`、`flowMap`、`cells` 和位置在 `new` 之后固定。
- 每个 `"mirror"` 都会把场景再绘制一次。每个视图请只用一个，其余使用 `"environment"`。
- 这种水是为从上方观看而制作的。从下方看没有镜面图片。
- 使用你自己的 `object` 时，`waves` 会移动它的角点：请让它有足够多的角点。

### 植物

供 CreateScatter 使用的植物。

| 方法 | 说明 |
| --- | --- |
| `OWM.Foliage.scatter(scene, kind, values, plant)  -> scatter, parts` | `kind` 为 `"grass"`、`"bush"` 或 `"tree"`。`values` 是 CreateScatter 的键，`plant` 更改形状（`height`、`blades`、`leaves`、`seed` 等，见 `Foliage.defaults`）。 |
| `OWM.Foliage.free(parts)  -> nil` | 释放散布及其网格和材质。 |
| `OWM.Foliage.grass(scene, plant, detail)  -> mesh` | 单独一个网格，也有 `bush` 和 `tree`。`detail` 为 0 到 1。 |
| `OWM.Foliage.material(scene, values)  -> material` | 单独的材质。 |
