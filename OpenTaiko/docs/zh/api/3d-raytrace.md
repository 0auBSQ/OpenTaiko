<!-- api/3d-raytrace.md -->

# 3D 引擎：光线追踪世界 <span class="badge-exp">实验性</span>

路径追踪器渲染与光栅化渲染器相同的场景数据，使用其中的材质和环境，并增加了解析图元和天空渐变。用 `scene:SetMode("raytrace")` 把场景切换到它；[3D 引擎：光栅化世界](3d.md)描述了场景、对象、纹理和共用约定。

## 路径追踪器使用的场景调用

| 方法 | 说明 |
| --- | --- |
| `scene:GetRaytracerStatus()  -> string` | 光线追踪模式的后端读数（GPU 计算耗时、CPU 回退，或 CPU 路径追踪器）；光栅模式下为空。着色器构建期间，它以 `"preparing ray tracing"` 开头，后面是已完成的程序数，此时场景显示其光栅画面。 |
| `scene:SetRaytraceSetting(name, value)  -> nil` | 更改下表中的一项路径追踪器设置。名称或值错误时会报错。 |
| `scene:GetRaytraceCounters()  -> string` | 最近某一帧按类型统计的光线数、该帧的 GPU 时间和每百万条光线的时间：`"camera=129600 bounce=77810 mirror=3187 shadow=78536 ms=3.13 msPerMillion=10.82"`。第一次调用时开始计数，这会另外构建一个程序，并让追踪稍微变慢；得到第一个结果之前为空。 |

| 设置 | 值 |
| --- | --- |
| `"lights"` | `"one"`（默认）：每个命中点发出一条阴影光线，射向按其在该处的贡献选出的一个光源。`"all"`：每个光源一条光线，光源多时较慢。两者最终得到相同的画面。 |
| `"bounces"` | 最长路径，1 到 8（默认 8）。为 1 时，镜子和玻璃是黑色的，表面只得到直接光。 |
| `"budget"` | 每帧的 GPU 毫秒数，0.5 到 1000（默认 9）。 |
| `"ranges"` | `true` 让 AddLightRanged 和 CreateLight 的每个光源在其范围处结束；默认 `false`。使用线性光时始终开启。 |
| `"view"` | `"cost"` 显示每个像素的包围盒和三角形测试次数，从黑色经蓝、绿、红到白色；`"normal"`（默认）。 |

## 路径追踪器材质与图元

对象、模型的部件和图元使用 CreateMaterial 和 LoadMaterial 的材质（见[材质](3d.md)）；没有材质时，对象显示其纹理和纯色。图元和天空渐变只由路径追踪器绘制。图元 id 从 0 起。

- 显示同一网格的对象共享其三角形，因此同一模型的大量副本只占用很少内存。
- 含 4096 个或更多三角形的网格，其搜索树与帧并行构建。第一批构建完成之前显示光栅画面；之后的网格在完成时出现。
- 形状、盒子和球体同样通过树来搜索。只有平面会被每条光线测试。

材质的读取方式：

- 使用的键：`color`、`opacity`、`colorMap`、`roughness`、`metalness`、`ormMap`、`normalMap`、`normalScale`、`normalGreenDown`、`emissive`、`emissiveStrength`、`emissiveMap`、`specular`、`specularColor`、`ior`、`clearcoat`、`clearcoatRoughness`、`transmission`、`alphaMode` 以及 `model` 的值 `"unlit"`。其他键中只有下面的 `ray` 键有效。日志会写出绘制某个材质时缺少的贴图、层和代码。
- 模型只显示用 ObjSetMaterial 设置的材质。模型文件自带的材质供 GPU 光栅化渲染器使用。
- 所有贴图共用第一张设有缩放、偏移和旋转的贴图的这些值，并使用第一组 uv。`cut` 始终以 0.5 为界镂空。混合或抖动的表面会让一部分光直接穿过。
- 使用 `transmission` 时，光按 `ior` 弯折，并在穿过时染上材质的颜色。`roughness` 大于 0 时得到磨砂玻璃。玻璃网格的三角形需要采用 MatSetType 处给出的顺序。
- 黑色的 `color` 加上 `emissive` 就是一盏灯：它照亮场景且不遮挡点光源，因此点光源可以放在它的灯泡内部。
- `rayColor` 和 `rayEmissive` 只在路径追踪器中替换 `color` 和 `emissive`。`emissiveStrength` 仍会相乘。
- `roughness` 从 0.1 起的金属会显示点光源和太阳，更光滑的金属只显示镜面中看到的内容。玻璃让两者以其颜色透过，但不使其弯折。
- 自发光的对象、盒子、圆环和球体照亮场景时噪点很少。来自纹理的发光，或带孔洞的对象上的发光，噪点较多。场景中超出 4096 个自发光三角形的部分发出的光也是如此。
- `rayPattern` 不用纹理就能让表面按图案起伏：`"none"`、`"wood"`、`"perlin"` 或 `"waves"`。`"wood"` 还会以环状压暗颜色。
- ObjAddQuadFlat 的四边形会把材质乘以其 ObjSetPass 颜色，该颜色初始为黑色。

场景的光照与色调设置：

- 来自 `"image"` 或 `"gradient"` 的 SetEnvironment 会替换天空渐变：离开场景的光线看到的是它，其中的亮点会投射柔和阴影。它还按其 `diffuse` 比例（默认 1）取代 SetAmbient。使用 `"sky"`、`"scene"`、缺失的纹理或强度 0 时，保留 SetSky 的渐变。
- SetExposure 和 SetToneMap 的曲线在 GPU 上生效，`custom` 除外。CPU 路径追踪器只支持曝光。
- 自动曝光、`table` 和 `bloom` 在这里不起作用。
- 没有曲线时，路径追踪器会压缩明亮的光。使用 SetLinearLight 或 SetToneMap 的 `hdr = true` 时，它改为截断大于 1 的光。
- SetCameraOrtho 有效。

路径追踪器把精灵绘制为经过 alpha 测试的四边形，让光线穿过纹理和精灵中被镂空的纹素，并应用 ObjSetTint、ObjSetColor 和 ObjSetEmissive。它投射真实的阴影，因此略过充当阴影和贴花的精灵：平铺在地面上的精灵（billboard 3）和 cutout 为 0 的 ObjAddSpriteQuad 精灵。除点光源外，SetSun 以带阴影的方向光照亮场景，SetAmbient 则作为从各个方向照到漫反射表面上的光；两者都不会显示在天空中。

NewMaterial 和各个 MatSet 调用创建仅供路径追踪器使用的简单材质，颜色为线性光。

| 方法 | 说明 |
| --- | --- |
| `scene:SetSky(tr, tg, tb, br, bg, bb, strength)  -> nil` | 从顶部颜色到底部颜色的天空渐变（线性 0-1），乘以 `strength`；光线逃逸时它照亮场景。强度 0 得到黑色摄影棚。 |
| `scene:NewMaterial()  -> id` | 创建一个简单材质（默认为漫反射，颜色 0.8, 0.8, 0.8）并返回其 id，从 0 起。 |
| `scene:MatSetType(id, type)  -> nil` | `"diffuse"`、`"metal"`、`"glass"` 或 `"emissive"`。玻璃网格的三角形顶点 a、b、c 从外部看在屏幕上需按顺时针方向排列，使 `(b - a) × (c - a)` 指向玻璃外侧：路径追踪器据此方向判断哪一侧是内部。 |
| `scene:MatSetAlbedo(id, r, g, b)  -> nil` | 基色（线性 0-1）；对金属会为反射着色。 |
| `scene:MatSetRoughness(id, rough)  -> nil` | 0 = 清晰的镜面或透明玻璃，1 = 完全粗糙。 |
| `scene:MatSetIOR(id, ior)  -> nil` | 玻璃的折射率（1 到 3）。 |
| `scene:MatSetEmission(id, r, g, b, strength)  -> nil` | 发光颜色乘以强度；自发光表面会照亮场景。它们不会遮挡点光源，因此光源可以放在灯泡内部。 |
| `scene:MatSetTexture(id, texId)  -> nil` | 按 UV 采样的反照率纹理（已注册的纹理 id）；-1 = 无。 |
| `scene:MatSetNormalMap(id, preset)  -> nil` | 程序化法线贴图：`"none"`、`"wood"`、`"perlin"` 或 `"waves"`。 |
| `scene:MatSetNormalMapTexture(id, texId)  -> nil` | 用于带纹理几何体的切线空间法线贴图纹理（RGB 编码的法线）；覆盖预设。-1 清除。 |
| `scene:AddSphere(cx, cy, cz, r, mat)  -> id` | 球体图元。`mat` 是一个材质或 NewMaterial 的编号；nil 或 -1 = 无。 |
| `scene:AddPlane(px, py, pz, nx, ny, nz, mat)  -> id` | 经过一点、具有给定法线（自动归一化）的无限平面。 |
| `scene:AddBox(minx, miny, minz, maxx, maxy, maxz, mat)  -> id` | 轴对齐盒子图元。 |
| `scene:AddTorus(cx, cy, cz, R, r, axis, mat)  -> id` | 主半径 `R`、次半径 `r` 的圆环，axis 0 = X，1 = Y，2 = Z。 |
| `scene:AddSDF(preset, cx, cy, cz, sx, sy, sz, mat)  -> id` | 光线步进的有符号距离场形状：`"sphere"`、`"roundbox"`、`"torus"`、`"capsule"`、`"gyroid"`、`"octahedron"`、`"gem"` 或 `"diamond"`。`"roundbox"` 使用半边长 (sx, sy, sz)。`"torus"` 环绕 Y 轴平放，环半径为 sx，管半径为 sy。`"capsule"` 沿 Y 轴竖立，半长为 sx（不含圆头），半径为 sy。其他形状只使用 sx。 |
| `scene:CreateShape(options)  -> shape` | 用着色器代码编写的形状，供 GPU 路径追踪器使用。见“用代码编写形状”。未知选项会报错。 |
| `scene:AddSDF(shape, cx, cy, cz, sx, sy, sz, mat)  -> id` | 放置一个 CreateShape 的形状，其中心位于 (cx, cy, cz)，处在半边长为 (sx, sy, sz) 的盒子中。表面在盒子边界处结束。 |
| `scene:ClearPrimitives()  -> nil` | 移除所有图元。 |
| `scene:ClearRaytraceModel()  -> nil` | 移除所有材质、点光源和图元，包括 CreateMaterial 和 CreateLight 创建的。 |

### 用代码编写形状

CreateShape 的选项：

| 选项 | 默认值 | 说明 |
| --- | --- | --- |
| `code` | 必需 | 一个 GLSL 函数的主体，返回从 `p` 到表面的距离，内部为负值。`vec3 p` 以形状的中心为原点，`vec3 size` 为其半边长。 |
| `globals` | `""` | 代码使用的函数和常量。 |
| `step` | 1 | 距离的系数，大于 0，最大为 1。表面出现孔洞时请调低它：扭曲或波浪状的形状返回的距离过长。 |

| 方法 | 说明 |
| --- | --- |
| `shape:GetError()  -> string` | 着色器编译器报告的内容；形状正常或尚未绘制时为空。 |
| `shape:Dispose()  -> nil` | 移除该形状以及它在场景中的所有放置。 |
| `shape.Disposed  -> boolean` | 移除之后为 true。 |

```lua
local blob = scene:CreateShape{
    code = "return length(p) - size.x * 0.85 - bumps(p) * 0.06;",
    globals = "float bumps(vec3 q){ return sin(9.0 * q.x) * sin(9.0 * q.y) * sin(9.0 * q.z); }",
    step = 0.8,
}
scene:AddSDF(blob, 0, 1, 0, 0.9, 0.9, 0.9, gold)
```

- 一个形状可以放置多次。请在舞台加载时创建形状：每增加一个形状都会重新构建程序。
- `globals` 中的名称不得被另一个 `globals` 不同的形状使用。
- 代码无法编译的形状会被略过，并在日志中写一行。场景的其余部分照常绘制。
- CPU 路径追踪器会略过用代码编写的形状。
- 移除图元会改变排在其后的图元的 id。
