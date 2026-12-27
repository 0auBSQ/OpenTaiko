<!-- modules/world.md -->

# World <span class="badge-exp">실험적</span>

## World.OWM3d

마이 룸과 기본 제공 스킨의 스토리 장면을 움직이는 3D 월드 엔진으로, 엔진의 [래스터라이저 월드](../api/3d.md)와 [물리](../api/3d-physics.md) 위에 만들어졌습니다. 맵 데이터를 플레이할 수 있는 장소로 바꿉니다. 충돌이 일치하는 격자 또는 하이트맵 지형, glTF 모델, 충돌하며 미끄러지는 캐릭터, 벽을 뚫지 않는 카메라, 트리거, 낮과 밤의 순환, 날씨, 물.

<div class="callout">
OWM3d는 그 바탕인 3D 엔진과 마찬가지로 실험적입니다. 함수, 맵 형식, 기본값이 사용 중단 기간 없이 릴리스 사이에 바뀔 수 있습니다. 이를 쓰는 스킨은 업데이트마다 다시 테스트하십시오.
</div>

`require("World.OWM3d")`는 스테이지가 직접 만드는 부품을 담은 파사드를 반환합니다.

| 필드 | 내용 |
| --- | --- |
| `World` | 월드(`World.OWM3d.core`): `World.new{ rw, rh, screenW, screenH, gridW, gridH, lit, hour, yaw, pitch, fov, dist }`가 장면과 모든 하위 시스템을 만듭니다. |
| `Camera` | 카메라 리그(`iso`, `interior`, `orbit`, 또는 `yaw`, `pitch`, `fov`, `dist`의 테이블), 따라가기, 궤도 회전, 줌, 그리고 충돌 붐(`world.cam.collide = true`로 켜기 전까지 꺼짐). |
| `Json` | 맵 파일 리더: `Json.loadMap(dir)`은 `<dir>/map.json`을 기본값을 적용한 일반 Lua 테이블로 읽습니다. |
| `IsoMap` | 격자 맵: 셀 격자의 바닥, 경사로, 벽, 건물을 같은 삼각형의 충돌과 함께 만듭니다. |
| `Terrain` | 하이트맵 맵: 높이 필드로 만든 메시, 스플랫 텍스처링, 풀. |
| `NPC` | 집 지점 주위를 돌아다니거나 대기하는 캐릭터. `setTalking(true)`는 멈추게 하고, `faceTowards(x, z, world)`는 플레이어 쪽으로 돌립니다. |
| `ModelIcon` | 3D 모델의 썸네일. 작은 장면에 한 번 렌더링한 뒤 텍스처처럼 그립니다(카탈로그와 숍의 아이콘). |
| `Light` | 표시용 조명 숫자를 SetLinearLight용 선형 숫자로 바꿉니다: `Light.sun`, `Light.point`, `Light.glow`. |
| `Bloom` | 밝은 부분의 빛 번짐. [래스터라이저 페이지](../api/3d.md)의 톤 커브와 노출을 참고하십시오. |
| `Rays`, `Focus`, `Air` | 빛줄기, 피사계 심도, 하늘. 안개와 하늘을 참고하십시오. |
| `Water` | 아래의 씬이 비쳐 보이는 물. 물을 참고하십시오. |
| `Foliage` | CreateScatter용 식물. 식물을 참고하십시오. |
| `version` | 파사드의 버전 번호(1). |

`World.new`로 만든 월드는 나머지를 필드로 가집니다: `world.phys`(이름 붙은 콜라이더 그룹, 캐릭터 컨트롤러, 레이캐스트), `world.models`(모델 인스턴스), `world.triggers`(그룹 전환, 카메라 리그 변경, 순간 이동, 맵 변경, 함수 실행을 하는 볼륨), `world.particles`, `world.weather`(`clear`, `rain`, `storm`, `snow`, `sakura`, `embers`), `world.water`, `world.daynight`, `world.cam`. 각 부품은 그 자체로도 `World.OWM3d.<part>`라는 모듈입니다. `phys`는 `World.OWM3d.physics`이고 `cam`은 `World.OWM3d.camera`입니다.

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
    world:update(dt, px, py, pz)   -- 트리거, 문, 날씨에 쓰는 플레이어 위치. 카메라는 world.cam:follow(x, y, z)로 이동
end

function draw()
    world:render()
    world:blit()
end
```

맵 폴더, 모델, 텍스처는 스테이지의 파일이므로, 상대 경로는 호출한 스테이지의 폴더를 기준으로 해석됩니다. 스테이지가 월드를 다 쓰면 `world:dispose()`를 호출하십시오.

### 월드의 메서드

| 메서드 | 설명 |
| --- | --- |
| `world:registerMap(id, def)`, `world:loadMap(id, spawn)`, `world:unloadMap()`, `world:currentMap()` | 이름으로 다루는 맵. `sky.hour`가 없는 맵은 PC의 시계를 따르며, `World.new`의 `hour`는 첫 loadMap까지만 유지됩니다. |
| `world.daynight:setHour(hour)  -> nil` | 하루 중 시각, 0에서 24. |
| `world:setLight(yaw, pitch)  -> nil` | 낮과 밤의 순환이 없는 월드에서 태양의 방향(도). |
| `world:setLinearLight(on)  -> boolean` | 월드의 조명을 변환해 SetLinearLight를 켭니다. `World.new` 바로 뒤에 호출하십시오. |
| `world:glow(r, g, b, lit)`, `world:lampNumbers(r, g, b, k)  -> numbers` | 직접 만든 발광과 램프의 표시용 숫자를 씬용 숫자로 바꿉니다. |
| `world:setFog(on, near, far)  -> nil` | 지평선 색의 거리 안개. |
| `world:setSolidSky(r, g, b)  -> nil` | 하늘을 한 가지 색(0-255)으로 칠합니다. nil은 낮 하늘을 되돌립니다. |
| `world:setTransparentSky()  -> nil` | 스테이지가 `blit` 전에 그린 것 위에 그립니다. |
| `world:setDiorama(tilt, sat, vig, bloom)  -> nil` | 씬의 SetDiorama. nil은 끕니다. |
| `world:setShadowFilter(soft, fade)`, `world:setCelShade(k)  -> boolean` | 부드러운 그림자 가장자리. 단계별 음영, 세기 `k`는 0에서 1. |
| `world:setPostShader(src)`, `world:setPostUniform(slot, a, b, c, d)  -> nil` | 씬의 같은 이름의 호출과 같습니다. |
| `world:project(x, y, z)  -> x, y, depth` | 점의 화면 위치. |
| `world:screenToCell(mx, my)  -> c, r` | 화면 위치에서 가장 가까운 격자 셀. 가까운 셀이 없으면 nil. |
| `world:cellToWorld(c, r)`, `world:worldToCell(x, z)`, `world:footprintCenter(c, r, w, h)` | 격자 셀과 월드 위치. `world:setGridSize(w, h)`가 격자를 설정합니다. |
| `world:texIdFor(name)  -> number` | 이름마다 고유한 텍스처 id. |
| `world:getMemoryStats()  -> table` | Lua 메모리, 텍스처, 객체, 물리 삼각형. |

| 카메라와 트리거 | 설명 |
| --- | --- |
| `world.cam:follow(x, y, z, k)`, `world.cam:setTarget(x, y, z)  -> nil` | 속도 `k`(8)로 한 점을 향해 이동하거나, 즉시 이동합니다. |
| `world.cam:setRig(rig)`, `world.cam:blendRig(rig, seconds)  -> nil` | 리그를 즉시 또는 시간을 두고 바꿉니다. |
| `world.cam:orbit(yaw, pitch)`, `world.cam:zoom(d)`, `world.cam:setYaw(yaw)`, `world.cam:setPitch(pitch)  -> nil` | 회전과 줌. |
| `world.triggers:interactHere(x, y, z)  -> trigger` | 그 위치의 `"interact"` 트리거 또는 nil. `world.triggers:fire(trigger)`가 그것을 실행합니다. |

### 안개와 하늘

월드의 이 메서드들은 호출하기 전까지 꺼져 있으며, nil을 넘기면 다시 꺼집니다. 엔진 지원이 필요하며, 지원이 없으면 안개 메서드는 false를, 나머지는 nil을 반환합니다. 이 부품들은 월드 없이 씬에서도 쓸 수 있습니다.

| 메서드 | 설명 |
| --- | --- |
| `world:setHeightFog(values)  -> boolean` | 씬의 SetHeightFog. [래스터라이저 페이지](../api/3d.md)를 참고하십시오. |
| `world:setVolumetricFog(values)  -> boolean` | 씬의 SetVolumetricFog. |
| `world:setRays(opts)  -> rays` | 빛줄기. 낮과 밤의 순환이 태양을 움직입니다. |
| `world:setFocus(opts)  -> focus` | 피사계 심도. `distance`가 없으면 카메라 타깃을 따릅니다. |
| `world:setAir(opts)  -> air` | 태양의 높이에 따른 하늘. 낮과 밤의 순환이 그 빛을 사용합니다. |

씬은 rays, focus, air를 하나씩만 가지며, 새로 만들면 이전 것을 대신합니다. 씬이 선형 광을 쓰면 `new`에 `linear = true`를 넘기십시오. 월드의 메서드는 먼저 `world:setLinearLight(true)`를 호출해 두면 이를 스스로 처리합니다.

| 메서드 | 설명 |
| --- | --- |
| `OWM.Rays.new(scene, opts)  -> rays` | 태양 그림자에서, 또는 화면의 밝은 하늘에서 나오는 빛줄기. |
| `rays:setSun(x, y, z, r, g, b)  -> nil` | 태양을 향하는 방향과 그 빛. |
| `rays:setAmount(amount)  -> nil` | 강도. 0은 없음. |
| `OWM.Focus.new(scene, opts)  -> focus` | 둥근 하이라이트가 있는 피사계 심도. |
| `focus:set(distance, zone, strength, size)  -> nil` | 값을 바꿉니다. nil이면 그 값은 그대로 둡니다. |
| `focus:lookAt(x, y, z)  -> nil` | 한 점에 초점을 맞춥니다. 카메라를 설정한 뒤에 호출하십시오. |
| `OWM.Air.new(scene, opts)  -> air` | 하늘 셰이더를 설치합니다. |
| `air:setSun(height, turn)  -> light` | 지평선 위 각도와 둘레 각도(도. 0 = +z, 90 = +x). |
| `air:apply()  -> nil` | SetSun과 SetAmbient를 보냅니다. |
| `air:update([aspect [, fov]])  -> nil` | 카메라를 설정한 뒤 매 프레임 호출하십시오. |
| `OWM.Air.colours(height, opts)  -> light` | 씬 없이 숫자만 구합니다. |
| `rays:dispose()`, `focus:dispose()`, `air:dispose()  -> nil` | 제거합니다. |

`light`에는 `sun`과 `ambient`(SetSun과 SetAmbient용 숫자), 그리고 0-1 색인 `fog`, `horizon`, `zenith`, `glow`(태양 옆)가 있습니다.

```lua
local air = OWM.Air.new(scene, {})
local light = air:setSun(12, 90); air:apply()
scene:SetHeightFog { color = light.fog, sunColor = light.glow }
scene:SetEnvironment { from = "sky" }
-- 매 프레임
air:update(scene.Width / scene.Height)
```

| Rays 옵션 | 기본값 | 설명 |
| --- | --- | --- |
| `from` | `"shadow"` | `"shadow"`에는 SetShadows와 태양이, `"sky"`에는 하늘 셰이더가 필요합니다. |
| `color`, `amount` | 태양의 값, 1 | 색과 강도. |
| `steps`, `scale` | 품질에 따라 | 샘플 수, 이미지 크기. |
| `length`, `density` | 40, 0.03 | `"shadow"`용: 도달 거리, 단위당 연무. |
| `side`, `power`, `outside` | 0.15, 6, 0 | `"shadow"`용: 태양과 직각인 방향을 볼 때 보이는 빛의 비율, 빛 번짐이 좁은 정도, 섀도 맵 바깥의 빛. |
| `size`, `reach` | 0.35, 0.8 | `"sky"`용: 화면 높이 단위의 태양 둘레 빛 번짐, 빛줄기의 길이. |

| Focus 옵션 | 기본값 | 설명 |
| --- | --- | --- |
| `distance`, `zone` | 10, 1 | 초점이 맞는 깊이, 초점이 맞는 구역의 크기. |
| `strength`, `size` | 1, 0.012 | 흐림이 커지는 빠르기, 화면 높이 단위의 최대 반지름. |
| `bright` | 2 | 밝은 점의 가중치. |
| `samples`, `scale` | 품질에 따라 | 샘플 수, 이미지 크기. |

| Air 옵션 | 기본값 | 설명 |
| --- | --- | --- |
| `exposure`, `strength` | 1, 20 | 밝기, 태양의 빛. |
| `blue`, `haze` | 1, 0.7 | 맑은 공기, 연무. |
| `ozone` | 1.2 | 태양이 낮을 때 초록을 덜어 냅니다. |
| `lean` | 0.8 | 태양 쪽의 연무, 0-0.95. |
| `disc`, `size` | 1, 1.2 | 태양 원반의 밝기, 도 단위 너비. |
| `night`, `ground` | {.004, .007, .016}, {.35, .33, .3} | 밤하늘과 지평선 아래의 선형 색. |
| `sunLight`, `skyLight` | 1, 1 | 태양과 앰비언트 숫자에 곱하는 계수. |
| `steps` | 품질에 따라 | 샘플 수. |

### 물

불투명한 씬 위의 물입니다. 월드에서는 `world:addWaterSurface(opts)`를 사용하십시오. `update`도 대신 호출합니다.

```lua
local lake = OWM.Water.new(scene, {
	rect = { -20, -20, 20, 20 }, y = 0, reflection = "mirror",
	waves = { { length = 6, height = 0.1, turn = 10 } },
})
-- 매 프레임, 카메라 설정 뒤 Render 전
lake:update()
```

| 메서드 | 설명 |
| --- | --- |
| `world:addWaterSurface(opts)  -> water` | 아래와 같은 물이며 월드와 함께 그려집니다. 엔진 지원이 없으면 nil. |
| `OWM.Water.new(scene, opts)  -> water` | 씬용으로 같은 것. |
| `water:set(looks)  -> nil` | 숫자와 색을 바꿉니다. 파도는 처음부터 있었을 때만 바꿀 수 있습니다. |
| `water:update([r, g, b])  -> nil` | 이 배경(0-255)으로 거울 이미지를 그립니다. `"mirror"`에만 필요합니다. |
| `water:setVisible(on)  -> nil` | 보이거나 숨깁니다. ObjSetVisible 대신 사용하십시오. |
| `water:heightAt(x, z, time)  -> number` | 파도의 높이. `time`은 SetTime과 같습니다. |
| `water:dispose()  -> nil` | 제거합니다. |

| 옵션 | 기본값 | 설명 |
| --- | --- | --- |
| `rect`, `y` | {-10, -10, 10, 10}, 0 | {x0, z0, x1, z1}과 높이. |
| `object` | 없음 | `rect` 대신 쓰는 직접 만든 평평한 객체. |
| `shallow`, `clear` | {.55, .85, .8}, 3 | 흰 빛이 물 `clear` 단위를 지난 뒤의 색. |
| `deep` | {.04, .2, .26} | 깊은 물의 색. |
| `refraction`, `distort` | 0.25, 0.35 | 지면과 거울 이미지가 휘는 정도. |
| `roughness`, `glint` | 0.06, 1 | 빛 반점의 너비와 강도. |
| `ripples`, `rippleSize`, `rippleSpeed`, `rippleFade` | 0.12, 1.2, 0.6, 0.03 | 높이가 없는 잔물결. 마지막 값은 거리에 따라 잔물결을 가라앉힙니다. |
| `foam`, `foamAmount`, `foamScale` | {.95, .98, 1}, 1, 3 | 색, 덮는 정도, 고운 정도. |
| `foamWidth`, `crest` | 0.35, 0 | 이 깊이까지의 거품, `y` 위 높이 단위당 거품. |
| `edge` | 0.04 | 물가가 서서히 나타나는 깊이 범위. |
| `waves`, `steep` | 없음, 0.6 | `{length, height, turn, speed}`를 최대 4개. `turn`은 도 단위이며 0은 +z, 90은 +x입니다. `steep`: 파도가 뾰족한 정도. |
| `cells` | 1, `waves`가 있으면 품질에 따라 | 긴 변의 격자 셀 수. |
| `reflection` | `"sky"` | `"sky"`(한 가지 색), `"environment"`(SetEnvironment), `"mirror"`(RenderViewReflect). |
| `sky` | {.6, .75, .9} | `"sky"`의 색이자 거울의 배경. 월드는 거울에 자신의 하늘 색을 넘깁니다. |
| `texture`, `mirrorScale` | 비어 있는 id, 변경 없음 | 거울 이미지의 id와 크기. |
| `flowMap`, `flowSpeed` | 없음, 0.5 | 텍스처 id. 재질 키와 같은 방식으로 읽습니다. 초당 단위. |
| `surface`, `material` | 없음 | 물의 코드 뒤에 붙는 추가 GLSL, CreateMaterial용 추가 키. |

- 색은 표시 값입니다. `reflection`, `flowMap`, `cells`, 위치는 `new` 이후 고정됩니다.
- `"mirror"`마다 씬을 한 번 더 그립니다. 화면당 하나만 쓰고 나머지는 `"environment"`를 쓰십시오.
- 이 물은 위에서 보도록 만들어졌습니다. 아래에서는 거울 이미지가 없습니다.
- 직접 만든 `object`에서는 `waves`가 그 모서리 점을 움직이므로 점을 충분히 두십시오.

### 식물

CreateScatter용 식물입니다.

| 메서드 | 설명 |
| --- | --- |
| `OWM.Foliage.scatter(scene, kind, values, plant)  -> scatter, parts` | `kind`는 `"grass"`, `"bush"`, `"tree"`입니다. `values`는 CreateScatter의 키이고, `plant`는 형태를 바꿉니다(`height`, `blades`, `leaves`, `seed` 등. `Foliage.defaults` 참고). |
| `OWM.Foliage.free(parts)  -> nil` | 스캐터를 메시, 재질과 함께 해제합니다. |
| `OWM.Foliage.grass(scene, plant, detail)  -> mesh` | 메시 하나만 만듭니다. `bush`와 `tree`도 있습니다. `detail`은 0에서 1. |
| `OWM.Foliage.material(scene, values)  -> material` | 재질만 만듭니다. |
