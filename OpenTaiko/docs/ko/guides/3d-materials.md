<!-- guides/3d-materials.md -->

# 3D 재질과 선형 광

재질은 3D 씬의 면이 빛을 어떻게 받는지 정합니다. 얼마나 거친지, 금속인지, 어떤 맵을 읽는지입니다. 선형 광과 톤 커브는 그런 씬의 밝은 부분과 어두운 부분을 자연스럽게 보이게 합니다. 이 가이드는 이들을 스테이지에 설정합니다. 모든 키, 기본값, 한계는 [3D 엔진: 래스터라이저 월드](../api/3d.md)에 있습니다.

## 시작하기 전에

- 3D 씬을 그리는 스테이지. [3D 엔진: 래스터라이저 월드](../api/3d.md)의 첫 예제가 그런 스테이지이며, 스테이지는 [모듈의 동작 방식](../getting-started.md)에서 설명합니다.
- 메시, 모델, 쿼드, 삼각형으로 된 객체. 스프라이트, 파티클, ObjSetTerrainSplat의 지면은 재질을 받지 않습니다.
- 여기 있는 것은 모두 3D 엔진의 나머지와 마찬가지로 실험적입니다. 게임 업데이트 후에는 스테이지를 다시 테스트하십시오.

## 1단계: 조명 켜기

로드하는 동안 한 번 실행하십시오.

```lua
scene:SetLighting(true)          -- 재질에 필요
scene:SetLinearLight(true)
scene:SetToneMap("neutral")      -- 또는 "aces", "agx"
scene:SetAmbient(0.25, 0.28, 0.35)
scene:SetSun(0.4, 0.8, -0.4, 2.2, 2.0, 1.7)
```

- `SetLinearLight(true)`는 태양, 앰비언트 광, 점광원을 실제 빛처럼 더합니다. 같은 숫자라도 전보다 옅은 화면이 되므로, 예를 들어 앰비언트 광을 줄이는 식으로 숫자를 다시 고르십시오.
- `SetToneMap`은 1을 넘는 빛을 유지하고, 잘라내는 대신 커브로 화면에 옮깁니다.
- `SetExposure(k)`는 화면 전체를 밝게 또는 어둡게 합니다.
- 하늘 셰이더가 없으면 Render를 호출할 때마다 먼저 캔버스를 채우십시오.

각 호출은 단독으로도 동작합니다. 선형 광 없이 재질을 쓰거나, 재질 없이 커브를 쓸 수 있습니다.

## 2단계: 첫 재질 만들기

```lua
local red = scene:CreateMaterial{ color = {0.8, 0.1, 0.1}, roughness = 0.4 }
scene:ObjSetMaterial(id, red)
red:Set("roughness", 0.2)        -- 이 재질을 쓰는 모든 객체가 바뀜
```

`roughness`는 0(선명한 하이라이트)에서 1(무광)까지입니다. 금속은 `metalness`를 1로 설정하십시오. 그러면 `color`가 반사에 색을 입힙니다. 재질 하나를 객체 몇 개에든 쓸 수 있습니다.

모델에서는 첫 Pose 이후에 `ObjSetMaterial(id, material, part)`로 파트 하나를 바꿉니다. 맵이 있는 glTF 파일은 자체 재질을 가지고 있습니다. 로드하고 `model:Register(scene)`를 호출한 뒤 포즈를 잡으십시오.

## 3단계: 맵 추가하기

이미지마다 종류를 지정해 로드하십시오. 색이 기본값이고, 나머지는 모두 `"data"`입니다.

```lua
scene:LoadTexture(1, "wood.png")
scene:LoadTexture(2, "wood_normal.png", { kind = "data" })
scene:LoadTexture(3, "wood_orm.png", { kind = "data" })
local wood = scene:CreateMaterial{ colorMap = 1, normalMap = 2, ormMap = 3, metalness = 1 }
```

| 맵 | 채널 | 종류 |
| --- | --- | --- |
| `colorMap` | 색, 알파는 구멍 | color |
| `normalMap` | 방향, 초록이 위(초록이 아래인 맵은 `normalGreenDown = true`) | data |
| `ormMap` | 빨강 오클루전, 초록 거칠기, 파랑 금속 | data |
| `emissiveMap` | 자체 발광, `emissive` 색이 필요 | color |

숫자는 맵에 곱해집니다. 그래서 여기서 `metalness`가 1입니다. 기본값 0이면 파랑 채널은 아무 효과가 없습니다. [재질](../api/3d.md) 절에는 다른 맵과, 재질과 이미지를 파일로 보관하는 JSON 형식이 있습니다.

## 4단계: 주변 환경 추가하기

금속과 광택 있는 면에는 비칠 것이 필요합니다. SetEnvironment가 그 이미지를 제공합니다.

```lua
scene:SetEnvironment{ from = "gradient", top = {0.3, 0.5, 0.9}, horizon = {0.9, 0.85, 0.75}, bottom = {0.25, 0.22, 0.2} }
```

`from`은 `"image"`(LoadTexture로 읽은 파노라마, `.hdr`이 가장 좋음), `"sky"`(직접 만든 하늘 셰이더), `"scene"`(한 지점 주위에 있는 것)도 될 수 있습니다. 재질에서는 이 이미지가 앰비언트 광도 대신하며, `diffuse = 0`이면 SetAmbient가 유지됩니다. 재질이 없는 객체는 바뀌지 않습니다.

## 5단계: 코드 추가하기

재질은 GLSL을 담을 수 있습니다. `surface` 슬롯은 조명 전에 픽셀마다 실행되며, `params`는 Lua에서 바꿀 수 있는 숫자입니다.

```lua
local striped = scene:CreateMaterial{
    color = {0.2, 0.5, 0.9},
    params = { uBands = 6 },
    code = { surface = "s.color *= 0.25 + 0.75 * step(0.5, fract(s.uv.y * uBands));" },
}
striped:Set("uBands", 10)              -- 이 재질을 쓰는 모든 객체
scene:ObjSetParam(id, "uBands", 3)     -- 객체 하나
```

코드에 오류가 있으면 재질은 코드 없이 그려지고 `scene:GetShaderError()`가 슬롯과 줄을 알려 줍니다. 코드 안의 색은 선형 광입니다. 화면에서 고른 색은 `toLinear(vec3)`로 변환하십시오.

## 6단계: 로딩 화면 뒤에서 준비하기

그래픽 카드는 새로운 기능 조합마다 셰이더를 빌드합니다. 플레이어가 씬을 보기 전에 끝내십시오. 모든 설정이 끝나면 `scene:Warm()`을 호출하고, 1을 반환할 때까지 프레임마다 한 번 `scene:WarmProgress()`를 호출합니다. 첫 Render가 환경 이미지를 만들므로 그동안 Render도 호출하십시오. `scene:Warm(list)`는 모델 파일도 로드하고 텍스처도 미리 보냅니다.

## 스테이지 전체 코드

바닥 위의 공 세 개입니다. 금, 클리어코트를 입힌 빨간 페인트, 코드로 만든 줄무늬. 파일은 필요 없습니다.

```lua
-- Modules/Stages/materials_demo/Script.lua
local scene
local ready = false

-- 반지름 1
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
    if ready then scene:Draw(0, 0) end   -- 아니면 로딩 이미지를 그리기
end

function onDestroy()
    if scene ~= nil then scene:Dispose() end
end
```

`uTime`을 쓰는 셰이더에는 프레임마다 한 번 `scene:SetTime(seconds)`도 필요합니다.

## 이전 씬에서 유지되는 것

요청하기 전에는 아무것도 바뀌지 않습니다. `SetLinearLight`, 톤 커브, 노출이 없는 씬은 전과 같이 그려지며, 재질이 없는 객체도 마찬가지입니다. 그런 씬에서도 개별 객체에 재질을 줄 수 있습니다. 씬의 조명이 그 객체에 맞게 변환되므로 나머지와 어울립니다.

예외가 하나 있습니다. 노멀, 금속 등의 맵이 있는 glTF 파일은 이제 그 맵을 보여 줍니다. 기본 색만 쓰려면 `MODEL:Load(path, { maps = false })`로 로드하십시오.

## 성능이 낮거나 오래된 기기

재질, 선형 광, 환경에는 OpenGL ES 3.0이면 충분합니다. 스크립트는 어디서나 같지만 화면은 더 단순해질 수 있습니다.

- `SCENE3D:GetCaps().hdr`이 false: 커브와 고정 노출은 그대로 동작합니다. 색 테이블, 블룸, 자동 노출, 선형 후처리 패스는 빠집니다.
- OpenGL ES 3.0 미만이거나 드라이버가 실패한 뒤에는 CPU 래스터라이저가 씬을 그립니다. 재질의 `color`, `colorMap`, 자체 발광, 불투명도를 보여 주며 선형 광, 커브, 환경은 없습니다.
- 3D 품질이 낮음이면 이미지 파일의 너비와 높이는 최대 512픽셀, 환경의 너비는 256픽셀입니다.

`SCENE3D:GetQuality()`는 플레이어의 설정을 알려 줍니다. `"low"`에서는 그림자나 `clearcoat` 같은 추가 레이어를 직접 빼십시오.

## 문제 해결과 참고

- 재질이 빛이나 하이라이트 없이 평평해 보임: `SetLighting(true)`가 없거나 객체에 `ObjSetLit(id, false)`가 설정되어 있습니다.
- 금속이 거의 검게 보임: 환경이 없어서 앰비언트 색과 조명만 반사합니다.
- 요철이 튀어나오지 않고 눌린 것처럼 보임: 노멀 맵의 초록이 아래를 향합니다. `normalGreenDown = true`를 설정하십시오.
- 면의 거칠기나 어둡기가 이상하고 로그에 맵에 `kind = "data"`가 필요하다고 나옴: 그 이미지를 data로 로드하십시오.
- 배경이 프레임마다 바뀜: Render 전에 캔버스를 채우지 않았습니다.
- 패스 트레이서는 재질 값 대부분을 읽지만 코드는 읽지 않습니다. [3D 엔진: 레이트레이서 월드](../api/3d-raytrace.md)를 참고하십시오.
