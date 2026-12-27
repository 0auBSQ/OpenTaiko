<!-- guides/3d-materials.md -->

# 3D マテリアルとリニアライト

マテリアルは、3D シーンの面が光をどう受けるかを表します。どれくらい粗いか、金属かどうか、どのマップを読むかを決めます。リニアライトとトーンカーブを使うと、シーンの明るい部分と暗い部分が自然に見えます。このガイドでは、これらをステージに設定します。すべてのキー、既定値、制限は [3D エンジン: ラスタライザーの世界](../api/3d.md) にあります。

## 始める前に

- 3D シーンを描画するステージ。[3D エンジン: ラスタライザーの世界](../api/3d.md) の最初のサンプルがその例です。ステージについては [モジュールの仕組み](../getting-started.md) で説明しています。
- メッシュ、モデル、クワッド、三角形でできたオブジェクト。スプライト、パーティクル、ObjSetTerrainSplat の地面にはマテリアルを使えません。
- ここで扱うものは、3D エンジンのほかの部分と同じくすべて実験的です。ゲームの更新後はステージをテストし直してください。

## 手順 1: ライトを有効にする

読み込み中に 1 回行います。

```lua
scene:SetLighting(true)          -- マテリアルに必要
scene:SetLinearLight(true)
scene:SetToneMap("neutral")      -- または "aces", "agx"
scene:SetAmbient(0.25, 0.28, 0.35)
scene:SetSun(0.4, 0.8, -0.4, 2.2, 2.0, 1.7)
```

- `SetLinearLight(true)` は、太陽、環境光、ポイントライトを実際の光と同じように足し合わせます。同じ数値では以前より淡い画になるので、環境光を減らすなどして数値を選び直してください。
- `SetToneMap` は 1 を超える光を保ち、切り捨てる代わりにカーブで画面に収めます。
- `SetExposure(k)` は画面全体を明るく、または暗くします。
- 空シェーダを使わない場合は、Render の前に毎回キャンバスを塗りつぶしてください。

各呼び出しは単独でも動作します。リニアライトなしでマテリアルを使うことも、マテリアルなしでカーブを使うこともできます。

## 手順 2: 最初のマテリアルを作る

```lua
local red = scene:CreateMaterial{ color = {0.8, 0.1, 0.1}, roughness = 0.4 }
scene:ObjSetMaterial(id, red)
red:Set("roughness", 0.2)        -- これを使う全オブジェクトが変わる
```

`roughness` は 0 (鋭いハイライト) から 1 (つや消し) までです。金属にするには `metalness` を 1 にします。その場合、`color` は反射に色を付けます。1 つのマテリアルをいくつのオブジェクトにでも使えます。

モデルでは、最初の Pose の後に `ObjSetMaterial(id, material, part)` で 1 つのパートを変更できます。マップを持つ glTF ファイルには独自のマテリアルが付いています。読み込んで `model:Register(scene)` を呼び、ポーズを付けてください。

## 手順 3: マップを加える

各画像を種類を指定して読み込みます。既定は色で、それ以外はすべて `"data"` です。

```lua
scene:LoadTexture(1, "wood.png")
scene:LoadTexture(2, "wood_normal.png", { kind = "data" })
scene:LoadTexture(3, "wood_orm.png", { kind = "data" })
local wood = scene:CreateMaterial{ colorMap = 1, normalMap = 2, ormMap = 3, metalness = 1 }
```

| マップ | チャンネル | 種類 |
| --- | --- | --- |
| `colorMap` | 色、穴用のアルファ | color |
| `normalMap` | 方向、緑が上向き (緑が下向きのマップでは `normalGreenDown = true`) | data |
| `ormMap` | 赤がオクルージョン、緑が粗さ、青が金属 | data |
| `emissiveMap` | 自発光。`emissive` の色が必要 | color |

数値はマップに乗算されます。ここで `metalness` を 1 にしているのはそのためで、既定の 0 では青チャンネルが何もしません。ほかのマップと、マテリアルとその画像をファイルに保存する JSON 形式は、[マテリアル](../api/3d.md) の節にあります。

## 手順 4: 周囲の環境を加える

金属やつやのある面には、映り込むものが必要です。SetEnvironment がその画像を与えます。

```lua
scene:SetEnvironment{ from = "gradient", top = {0.3, 0.5, 0.9}, horizon = {0.9, 0.85, 0.75}, bottom = {0.25, 0.22, 0.2} }
```

`from` には `"image"` (LoadTexture で読み込んだパノラマ。`.hdr` が最適)、`"sky"` (自分の空シェーダ)、`"scene"` (ある点の周囲にあるもの) も使えます。マテリアルでは、この画像が環境光の代わりにもなります。`diffuse = 0` なら SetAmbient のままです。マテリアルのないオブジェクトは変わりません。

## 手順 5: コードを加える

マテリアルには GLSL を入れられます。`surface` スロットは、ライトの前にピクセルごとに実行されます。`params` は Lua から変更できる数値です。

```lua
local striped = scene:CreateMaterial{
    color = {0.2, 0.5, 0.9},
    params = { uBands = 6 },
    code = { surface = "s.color *= 0.25 + 0.75 * step(0.5, fract(s.uv.y * uBands));" },
}
striped:Set("uBands", 10)              -- このマテリアルの全オブジェクト
scene:ObjSetParam(id, "uBands", 3)     -- 1 つのオブジェクト
```

コードに間違いがあると、マテリアルはコードなしで描画され、`scene:GetShaderError()` がスロットと行を示します。コード内の色はリニアライトです。画面上で選んだ色は `toLinear(vec3)` で変換してください。

## 手順 6: ローディング画面の裏で準備する

グラフィックカードは、機能の組み合わせが新しくなるたびにシェーダを構築します。プレイヤーがシーンを見る前に済ませてください。すべての設定が終わったら `scene:Warm()` を呼び、その後 `scene:WarmProgress()` が 1 を返すまで毎フレーム 1 回呼びます。環境の画像は最初の Render で作られるので、その間も Render を呼んでください。`scene:Warm(list)` は、モデルファイルの読み込みとテクスチャの事前転送も行います。

## ステージ全体のコード

床の上に 3 つの球を置きます。金、クリアコート付きの赤い塗装、コードによる縞模様です。ファイルは必要ありません。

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
    if ready then scene:Draw(0, 0) end   -- それ以外はローディング画像を描く
end

function onDestroy()
    if scene ~= nil then scene:Dispose() end
end
```

`uTime` を使うシェーダでは、`scene:SetTime(seconds)` も毎フレーム 1 回必要です。

## 古いシーンで変わらないこと

自分で有効にするまで何も変わりません。`SetLinearLight`、トーンカーブ、露出を使わないシーンは以前と同じように描画され、マテリアルのないオブジェクトも同じです。そのようなシーンでも、個々のオブジェクトにマテリアルを付けられます。シーンのライトがそのオブジェクト用に変換されるため、ほかの部分となじみます。

例外が 1 つあります。法線、金属などのマップを持つ glTF ファイルは、それらを表示するようになりました。ベース色だけにするには `MODEL:Load(path, { maps = false })` で読み込んでください。

## 非力なデバイスと古いデバイス

マテリアル、リニアライト、環境には OpenGL ES 3.0 で十分です。スクリプトはどこでも同じですが、画は簡略になることがあります。

- `SCENE3D:GetCaps().hdr` が false: カーブと固定の露出は動作します。カラーテーブル、ブルーム、自動露出、リニアのポストパスは省かれます。
- OpenGL ES 3.0 未満の場合、またはドライバの失敗後は、CPU ラスタライザがシーンを描画します。マテリアルの `color`、`colorMap`、自発光、不透明度を表示し、リニアライト、カーブ、環境はありません。
- 3D品質が低の場合、画像ファイルは幅、高さとも最大 512 ピクセル、環境は幅 256 ピクセルになります。

`SCENE3D:GetQuality()` はプレイヤーの設定を返します。`"low"` では、影や `clearcoat` などの追加レイヤーをステージ側で省いてください。

## トラブルシューティングと補足

- マテリアルが平坦に見え、光もハイライトもない: `SetLighting(true)` がないか、オブジェクトに `ObjSetLit(id, false)` が設定されています。
- 金属がほぼ黒い: 環境がないため、環境光の色とライトしか映りません。
- 凹凸が盛り上がらず、へこんで見える: 法線マップの緑が下向きです。`normalGreenDown = true` を設定してください。
- 面の粗さや暗さがおかしく、ログに「マップには `kind = "data"` が必要」と出る: その画像を data として読み込んでください。
- 背景がフレームごとに変わる: Render の前にキャンバスが塗りつぶされていません。
- パストレーサーはマテリアルのほとんどの値を読みますが、コードは読みません。[3D エンジン: レイトレーサーの世界](../api/3d-raytrace.md) を参照してください。
