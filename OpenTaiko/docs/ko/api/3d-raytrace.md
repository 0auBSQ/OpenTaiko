<!-- api/3d-raytrace.md -->

# 3D 엔진: 레이트레이서 월드 <span class="badge-exp">실험적</span>

패스 트레이서는 래스터라이저와 같은 씬 데이터를 그 재질과 환경까지 함께 렌더링하고, 해석적 프리미티브와 하늘 그라디언트를 더합니다. 씬은 `scene:SetMode("raytrace")`로 전환합니다. 씬, 객체, 텍스처와 공통 규약은 [3D 엔진: 래스터라이저 월드](3d.md)에서 설명합니다.

## 패스 트레이서가 사용하는 씬 호출

| 메서드 | 설명 |
| --- | --- |
| `scene:GetRaytracerStatus()  -> string` | raytrace 모드의 백엔드 상태(GPU 컴퓨트 타이밍, CPU 대체, 또는 CPU 패스 트레이서). 래스터 모드에서는 빈 문자열. 셰이더를 빌드하는 동안에는 `"preparing ray tracing"`으로 시작하고 완료된 프로그램 수가 이어지며, 씬은 래스터 화면을 보여 줍니다. |
| `scene:SetRaytraceSetting(name, value)  -> nil` | 아래 표에 있는 패스 트레이서 설정을 바꿉니다. 이름이나 값이 잘못되면 오류가 발생합니다. |
| `scene:GetRaytraceCounters()  -> string` | 최근 한 프레임의 종류별 광선 수, GPU 시간, 광선 백만 개당 시간: `"camera=129600 bounce=77810 mirror=3187 shadow=78536 ms=3.13 msPerMillion=10.82"`. 첫 호출이 집계를 시작하며, 이때 프로그램을 하나 더 빌드하므로 추적이 조금 느려집니다. 첫 결과가 나올 때까지는 빈 문자열입니다. |

| 설정 | 값 |
| --- | --- |
| `"lights"` | `"one"`(기본값): 충돌마다 그림자 광선을 하나만 보내며, 그 지점에 더하는 양에 따라 고른 조명 하나로 향합니다. `"all"`: 조명마다 광선 하나. 조명이 많으면 더 느립니다. 둘 다 같은 화면에 도달합니다. |
| `"bounces"` | 가장 긴 경로, 1에서 8(기본값 8). 1이면 거울과 유리는 검게 되고 면은 직접광만 받습니다. |
| `"budget"` | 프레임당 GPU 밀리초, 0.5에서 1000(기본값 9). |
| `"ranges"` | `true`이면 AddLightRanged와 CreateLight의 각 조명이 자기 range에서 끝납니다. 기본값 `false`. 선형 광에서는 항상 켜져 있습니다. |
| `"view"` | `"cost"`는 픽셀당 상자와 삼각형 테스트 수를 검정에서 파랑, 초록, 빨강을 거쳐 흰색까지로 보여 줍니다. `"normal"`(기본값). |

## 패스 트레이서 재질과 프리미티브

객체, 모델의 파트, 프리미티브는 CreateMaterial과 LoadMaterial의 재질을 받습니다([재질](3d.md) 참고). 재질이 없는 객체는 텍스처와 플랫 색을 보여 줍니다. 프리미티브와 하늘 그라디언트는 패스 트레이서만 그립니다. 프리미티브 id는 0부터 시작합니다.

- 같은 메시를 보여 주는 객체는 그 삼각형을 공유하므로, 한 모델의 복제본이 많아도 메모리가 거의 들지 않습니다.
- 삼각형이 4096개 이상인 메시의 탐색 트리는 프레임과 별도로 만들어집니다. 첫 트리들이 준비될 때까지 래스터 화면이 표시되고, 이후의 메시는 완료되는 대로 나타납니다.
- 형태, 상자, 구도 트리로 탐색합니다. 평면만 모든 광선이 테스트합니다.

재질을 읽는 방식:

- 사용하는 키: `color`, `opacity`, `colorMap`, `roughness`, `metalness`, `ormMap`, `normalMap`, `normalScale`, `normalGreenDown`, `emissive`, `emissiveStrength`, `emissiveMap`, `specular`, `specularColor`, `ior`, `clearcoat`, `clearcoatRoughness`, `transmission`, `alphaMode`와 `model`의 값 `"unlit"`. 다른 키 중에서는 아래의 `ray` 키만 유효합니다. 재질을 그릴 때 빠진 맵, 레이어, 코드는 로그에 이름이 나옵니다.
- 모델은 ObjSetMaterial로 지정한 재질만 보여 줍니다. 모델 파일의 재질은 GPU 래스터라이저용입니다.
- 모든 맵은 스케일, 오프셋, 회전을 가진 첫 번째 맵의 값과 첫 번째 UV 세트를 공유합니다. `cut`은 항상 0.5에서 잘라냅니다. 블렌딩하거나 디더링한 면은 빛의 일부를 그대로 통과시킵니다.
- `transmission`이 있으면 빛이 `ior`만큼 꺾이고 지나가는 동안 재질의 색을 띱니다. `roughness`가 0보다 크면 젖빛 유리가 됩니다. 유리 메시의 삼각형은 MatSetType에 적힌 순서여야 합니다.
- 검은 `color`에 `emissive`를 주면 램프가 됩니다. 씬을 비추고 점광원을 가리지 않으므로 점광원을 그 전구 안에 둘 수 있습니다.
- `rayColor`와 `rayEmissive`는 패스 트레이서에서만 `color`와 `emissive`를 대신합니다. `emissiveStrength`는 그대로 곱해집니다.
- `roughness` 0.1 이상의 금속은 점광원과 태양을 보여 주고, 더 매끄러운 금속은 거울에 비치는 것만 보여 줍니다. 유리는 둘 다 꺾지 않고 자신의 색으로 통과시킵니다.
- 발광하는 객체, 상자, 토러스, 구는 적은 노이즈로 씬을 비춥니다. 텍스처에서 나오는 발광이나 구멍이 있는 객체의 발광은 노이즈가 더 많습니다. 씬의 발광 삼각형이 4096개를 넘으면 그 이후의 빛도 마찬가지입니다.
- `rayPattern`은 텍스처 없이 면을 무늬대로 굴곡지게 합니다: `"none"`, `"wood"`, `"perlin"`, `"waves"`. `"wood"`는 색도 고리 모양으로 어둡게 합니다.
- ObjAddQuadFlat의 쿼드는 재질에 ObjSetPass의 색을 곱하며, 이 색은 처음에 검정입니다.

씬의 빛과 톤 설정:

- `"image"`나 `"gradient"`의 SetEnvironment는 하늘 그라디언트를 대신합니다. 씬을 벗어난 광선이 이를 보며, 그 안의 밝은 부분은 부드러운 그림자를 드리웁니다. 또한 `diffuse` 비율(기본값 1)만큼 SetAmbient를 대신합니다. `"sky"`, `"scene"`, 없는 텍스처, 강도 0에서는 SetSky의 그라디언트가 유지됩니다.
- SetExposure와 SetToneMap의 커브는 `custom`을 제외하고 GPU에서 적용됩니다. CPU 패스 트레이서에는 노출만 있습니다.
- 자동 노출, `table`, `bloom`은 여기서 아무 효과가 없습니다.
- 커브가 없으면 패스 트레이서는 밝은 빛을 압축합니다. SetLinearLight나 SetToneMap의 `hdr = true`를 쓰면 압축하는 대신 1을 넘는 빛을 잘라냅니다.
- SetCameraOrtho가 동작합니다.

패스 트레이서는 스프라이트를 알파 테스트한 쿼드로 그리고, 텍스처와 스프라이트의 잘라낸 텍셀에서는 광선을 통과시키며, ObjSetTint, ObjSetColor, ObjSetEmissive를 적용합니다. 실제 그림자를 드리우므로, 그림자와 데칼을 대신하는 바닥에 평평하게 놓인 스프라이트(billboard 3)와 cutout이 0인 ObjAddSpriteQuad 스프라이트는 생략합니다. 점광원 외에도 SetSun은 그림자가 있는 방향광으로, SetAmbient는 확산 면에 모든 방향에서 오는 빛으로 씬을 비춥니다. 둘 다 하늘에는 보이지 않습니다.

NewMaterial과 MatSet 호출은 패스 트레이서 전용의 간단한 재질을 만들며, 색은 선형 광입니다.

| 메서드 | 설명 |
| --- | --- |
| `scene:SetSky(tr, tg, tb, br, bg, bb, strength)  -> nil` | 위 색에서 아래 색으로의 하늘 그라디언트(선형 0-1)에 `strength`를 곱합니다. 광선이 벗어날 때 씬을 비춥니다. 강도 0은 검은 스튜디오가 됩니다. |
| `scene:NewMaterial()  -> id` | 간단한 재질(기본값 디퓨즈, 색 0.8, 0.8, 0.8)을 만들고 0부터 시작하는 id를 반환합니다. |
| `scene:MatSetType(id, type)  -> nil` | `"diffuse"`, `"metal"`, `"glass"`, `"emissive"`. 유리 메시는 바깥에서 볼 때 삼각형의 꼭짓점 a, b, c가 화면에서 시계 방향으로 놓여 `(b - a) × (c - a)`가 유리 바깥쪽을 향해야 합니다. 패스 트레이서는 이 방향으로 안쪽을 판단합니다. |
| `scene:MatSetAlbedo(id, r, g, b)  -> nil` | 기본 색(선형 0-1). 금속에서는 반사에 틴트를 줍니다. |
| `scene:MatSetRoughness(id, rough)  -> nil` | 0 = 선명한 거울 또는 투명 유리, 1 = 완전히 거침. |
| `scene:MatSetIOR(id, ior)  -> nil` | 유리의 굴절률(1에서 3). |
| `scene:MatSetEmission(id, r, g, b, strength)  -> nil` | 발광 색 곱하기 강도. 발광 표면은 씬을 비춥니다. 점광원을 가리지 않으므로 조명을 전구 안에 둘 수 있습니다. |
| `scene:MatSetTexture(id, texId)  -> nil` | UV로 샘플링되는 알베도 텍스처(등록된 텍스처 id). -1 = 없음. |
| `scene:MatSetNormalMap(id, preset)  -> nil` | 절차적 노멀 맵: `"none"`, `"wood"`, `"perlin"`, `"waves"`. |
| `scene:MatSetNormalMapTexture(id, texId)  -> nil` | 텍스처 지오메트리용 탄젠트 공간 노멀 맵 텍스처(RGB 인코딩 법선). 프리셋을 덮어씁니다. -1은 해제합니다. |
| `scene:AddSphere(cx, cy, cz, r, mat)  -> id` | 구 프리미티브. `mat`은 재질 또는 NewMaterial의 번호입니다. nil이나 -1 = 없음. |
| `scene:AddPlane(px, py, pz, nx, ny, nz, mat)  -> id` | 한 점을 지나고 지정한 법선(자동 정규화)을 가진 무한 평면. |
| `scene:AddBox(minx, miny, minz, maxx, maxy, maxz, mat)  -> id` | 축 정렬 상자 프리미티브. |
| `scene:AddTorus(cx, cy, cz, R, r, axis, mat)  -> id` | 주 반지름 `R`, 부 반지름 `r`, 축 0 = X, 1 = Y, 2 = Z인 토러스. |
| `scene:AddSDF(preset, cx, cy, cz, sx, sy, sz, mat)  -> id` | 레이 마칭 부호 거리 형태: `"sphere"`, `"roundbox"`, `"torus"`, `"capsule"`, `"gyroid"`, `"octahedron"`, `"gem"`, `"diamond"`. `"roundbox"`는 반폭 (sx, sy, sz)를 받습니다. `"torus"`는 고리 반지름 sx, 관 반지름 sy로 Y축을 둘러 눕습니다. `"capsule"`은 둥근 끝을 뺀 반길이 sx, 반지름 sy로 Y축을 따라 섭니다. 나머지는 sx만 사용합니다. |
| `scene:CreateShape(options)  -> shape` | 셰이더 코드로 작성한 형태로, GPU 패스 트레이서용입니다. 코드로 만드는 형태를 참고하십시오. 알 수 없는 옵션은 오류입니다. |
| `scene:AddSDF(shape, cx, cy, cz, sx, sy, sz, mat)  -> id` | CreateShape의 형태를 중심이 (cx, cy, cz)이고 반폭이 (sx, sy, sz)인 상자 안에 배치합니다. 면은 상자에서 끝납니다. |
| `scene:ClearPrimitives()  -> nil` | 모든 프리미티브를 제거합니다. |
| `scene:ClearRaytraceModel()  -> nil` | CreateMaterial과 CreateLight의 것까지 포함해 모든 재질, 점광원, 프리미티브를 제거합니다. |

### 코드로 만드는 형태

CreateShape의 옵션:

| 옵션 | 기본값 | 설명 |
| --- | --- | --- |
| `code` | 필수 | `p`에서 면까지의 거리를 반환하는 GLSL 함수의 본문. 안쪽은 0 미만입니다. `vec3 p`는 형태의 중심이 원점이고, `vec3 size`에는 반폭이 들어 있습니다. |
| `globals` | `""` | 코드가 사용하는 함수와 상수. |
| `step` | 1 | 거리에 곱하는 계수, 0 초과 1 이하. 면에 구멍이 생기면 낮추십시오. 비틀리거나 물결치는 형태는 너무 긴 거리를 반환합니다. |

| 메서드 | 설명 |
| --- | --- |
| `shape:GetError()  -> string` | 셰이더 컴파일러가 보고한 내용. 형태가 정상이거나 아직 그려지지 않았으면 비어 있습니다. |
| `shape:Dispose()  -> nil` | 형태와 씬 안의 모든 배치를 제거합니다. |
| `shape.Disposed  -> boolean` | 제거되었으면 true. |

```lua
local blob = scene:CreateShape{
    code = "return length(p) - size.x * 0.85 - bumps(p) * 0.06;",
    globals = "float bumps(vec3 q){ return sin(9.0 * q.x) * sin(9.0 * q.y) * sin(9.0 * q.z); }",
    step = 0.8,
}
scene:AddSDF(blob, 0, 1, 0, 0.9, 0.9, 0.9, gold)
```

- 한 형태를 여러 번 배치할 수 있습니다. 형태는 스테이지를 로드할 때 만드십시오. 하나를 더 만들면 프로그램을 다시 빌드합니다.
- `globals`에 있는 이름을 `globals`가 다른 형태에서 쓰면 안 됩니다.
- 코드가 컴파일되지 않는 형태는 빠지고 로그에 한 줄이 남습니다. 씬의 나머지는 그려집니다.
- CPU 패스 트레이서는 코드로 만든 형태를 생략합니다.
- 프리미티브를 제거하면 그 뒤에 있는 프리미티브의 id가 바뀝니다.
