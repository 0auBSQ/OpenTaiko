<!-- modules/world.md -->

# World <span class="badge-exp">実験的</span>

## World.OWM3d

マイルームと同梱スキンのストーリーシーンを支える 3D ワールドエンジンで、エンジンの[ラスタライザーの世界](../api/3d.md)と[物理](../api/3d-physics.md)の上に作られています。マップデータを遊べる場所に変えます。衝突判定が一致するグリッドまたはハイトマップの地形、glTF モデル、衝突して滑るキャラクター、壁を突き抜けないカメラ、トリガー、昼夜のサイクル、天候、水。

<div class="callout">
OWM3d は、その土台の 3D エンジンと同じく実験的です。関数、マップ形式、既定値は、非推奨期間なしにリリース間で変わることがあります。これを使うスキンは、アップデートのたびにテストし直してください。
</div>

`require("World.OWM3d")` は、ステージが自分で作成する部品を持つファサードを返します。

| フィールド | 内容 |
| --- | --- |
| `World` | ワールド (`World.OWM3d.core`)。`World.new{ rw, rh, screenW, screenH, gridW, gridH, lit, hour, yaw, pitch, fov, dist }` がシーンとすべてのサブシステムを作ります。 |
| `Camera` | カメラリグ (`iso`、`interior`、`orbit`、または `yaw`、`pitch`、`fov`、`dist` のテーブル)、追従、周回、ズーム、そして衝突ブーム (`world.cam.collide = true` にするまでオフ)。 |
| `Json` | マップファイルのリーダー。`Json.loadMap(dir)` は `<dir>/map.json` を、既定値を適用したプレーンな Lua テーブルに読み込みます。 |
| `IsoMap` | グリッドマップ。セルのグリッドの床、スロープ、壁、建物を、同じ三角形の衝突判定とともに作ります。 |
| `Terrain` | ハイトマップのマップ。高さフィールドからのメッシュ、スプラットテクスチャ、草。 |
| `NPC` | ホーム地点の周りを歩き回る、または待機するキャラクター。`setTalking(true)` で立ち止まり、`faceTowards(x, z, world)` でプレイヤーの方を向きます。 |
| `ModelIcon` | 3D モデルのサムネイル。小さなシーンに一度レンダリングし、その後はテクスチャのように描画します (カタログやショップのアイコン)。 |
| `Light` | ライトの表示値を SetLinearLight 用のリニア値に変換します: `Light.sun`、`Light.point`、`Light.glow`。 |
| `Bloom` | 明るい部分の輝き。[ラスタライザーのページ](../api/3d.md) の「トーンカーブと露出」を参照。 |
| `Rays`, `Focus`, `Air` | 光の筋、被写界深度、空。「フォグと空」を参照。 |
| `Water` | 下にあるシーンが透けて見える水。「水」を参照。 |
| `Foliage` | CreateScatter 用の植物。「植物」を参照。 |
| `version` | ファサードのバージョン番号 (1)。 |

`World.new` で作ったワールドは、残りをフィールドとして持ちます。`world.phys` (名前付きコライダーグループ、キャラクターコントローラー、レイキャスト)、`world.models` (モデルのインスタンス)、`world.triggers` (グループの切り替え、カメラリグの変更、テレポート、マップの変更、関数の実行を行うボリューム)、`world.particles`、`world.weather` (`clear`、`rain`、`storm`、`snow`、`sakura`、`embers`)、`world.water`、`world.daynight`、`world.cam`。各部品はそれ自体も `World.OWM3d.<part>` というモジュールです。`phys` は `World.OWM3d.physics`、`cam` は `World.OWM3d.camera` です。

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
    world:update(dt, px, py, pz)   -- プレイヤーの位置 (トリガー、ドア、天候用)。カメラは world.cam:follow(x, y, z) で動かす
end

function draw()
    world:render()
    world:blit()
end
```

マップフォルダ、モデル、テクスチャはステージのファイルです。相対パスは呼び出し元のステージのフォルダを基準に解決されます。ステージがワールドを使い終えたら `world:dispose()` を呼び出してください。

### ワールドのメソッド

| メソッド | 説明 |
| --- | --- |
| `world:registerMap(id, def)`, `world:loadMap(id, spawn)`, `world:unloadMap()`, `world:currentMap()` | 名前で扱うマップ。`sky.hour` のないマップは PC の時計に従います。`World.new` の `hour` は最初の loadMap まで有効です。 |
| `world.daynight:setHour(hour)  -> nil` | 時刻、0 から 24。 |
| `world:setLight(yaw, pitch)  -> nil` | 昼夜のサイクルがないワールドでの太陽の方向 (度)。 |
| `world:setLinearLight(on)  -> boolean` | ワールドのライトを変換したうえでの SetLinearLight。`World.new` の直後に呼んでください。 |
| `world:glow(r, g, b, lit)`, `world:lampNumbers(r, g, b, k)  -> numbers` | 自分で置く輝きとランプの表示値を、シーン用の数値に変換します。 |
| `world:setFog(on, near, far)  -> nil` | 地平線の色の距離フォグ。 |
| `world:setSolidSky(r, g, b)  -> nil` | 空を 1 色 (0-255) にします。nil で昼の空に戻ります。 |
| `world:setTransparentSky()  -> nil` | ステージが `blit` の前に描いたものの上に描画します。 |
| `world:setDiorama(tilt, sat, vig, bloom)  -> nil` | シーンの SetDiorama。nil で無効。 |
| `world:setShadowFilter(soft, fade)`, `world:setCelShade(k)  -> boolean` | 柔らかい影の縁。段階的な光、強さ `k` は 0 から 1。 |
| `world:setPostShader(src)`, `world:setPostUniform(slot, a, b, c, d)  -> nil` | シーンの同名の呼び出しと同じです。 |
| `world:project(x, y, z)  -> x, y, depth` | 点の画面上の位置。 |
| `world:screenToCell(mx, my)  -> c, r` | 画面上の位置に最も近いグリッドセル。近くになければ nil。 |
| `world:cellToWorld(c, r)`, `world:worldToCell(x, z)`, `world:footprintCenter(c, r, w, h)` | グリッドセルとワールド位置の変換。`world:setGridSize(w, h)` でグリッドを設定します。 |
| `world:texIdFor(name)  -> number` | 名前ごとに専用のテクスチャ id。 |
| `world:getMemoryStats()  -> table` | Lua のメモリ、テクスチャ、オブジェクト、物理の三角形。 |

| カメラとトリガー | 説明 |
| --- | --- |
| `world.cam:follow(x, y, z, k)`, `world.cam:setTarget(x, y, z)  -> nil` | 点へ向かって速さ `k` (8) で動かすか、すぐに移します。 |
| `world.cam:setRig(rig)`, `world.cam:blendRig(rig, seconds)  -> nil` | リグをすぐに、または時間をかけて変更します。 |
| `world.cam:orbit(yaw, pitch)`, `world.cam:zoom(d)`, `world.cam:setYaw(yaw)`, `world.cam:setPitch(pitch)  -> nil` | 回転とズーム。 |
| `world.triggers:interactHere(x, y, z)  -> trigger` | その場所にある `"interact"` トリガー、または nil。`world.triggers:fire(trigger)` で実行します。 |

### フォグと空

ワールドのこれらのメソッドは呼ぶまでオフで、nil で再びオフになります。エンジンの対応が必要です。対応がなければ、フォグのメソッドは false を、ほかは nil を返します。各部品は、ワールドのないシーンでも使えます。

| メソッド | 説明 |
| --- | --- |
| `world:setHeightFog(values)  -> boolean` | シーンの SetHeightFog。[ラスタライザーのページ](../api/3d.md) を参照。 |
| `world:setVolumetricFog(values)  -> boolean` | シーンの SetVolumetricFog。 |
| `world:setRays(opts)  -> rays` | 光の筋。昼夜のサイクルが太陽を動かします。 |
| `world:setFocus(opts)  -> focus` | 被写界深度。`distance` がなければカメラのターゲットに従います。 |
| `world:setAir(opts)  -> air` | 太陽の高さに応じた空。昼夜のサイクルがその光を使います。 |

1 つのシーンが持てる rays、focus、air はそれぞれ 1 つです。新しく作ると前のものと置き換わります。シーンがリニアライトを使うときは、`new` に `linear = true` を渡してください。ワールドのメソッドでは、先に `world:setLinearLight(true)` を呼んでおけば自動で渡されます。

| メソッド | 説明 |
| --- | --- |
| `OWM.Rays.new(scene, opts)  -> rays` | 太陽の影、または画面上の明るい空から作る光の筋。 |
| `rays:setSun(x, y, z, r, g, b)  -> nil` | 太陽への方向とその光。 |
| `rays:setAmount(amount)  -> nil` | 強さ。0 でなし。 |
| `OWM.Focus.new(scene, opts)  -> focus` | 丸いハイライトを持つ被写界深度。 |
| `focus:set(distance, zone, strength, size)  -> nil` | 値を変更します。nil の値はそのままです。 |
| `focus:lookAt(x, y, z)  -> nil` | ある点にピントを合わせます。カメラを設定した後に呼んでください。 |
| `OWM.Air.new(scene, opts)  -> air` | 空シェーダを取り付けます。 |
| `air:setSun(height, turn)  -> light` | 地平線からの高さと水平方向の角度 (度。0 = +z、90 = +x)。 |
| `air:apply()  -> nil` | SetSun と SetAmbient に送ります。 |
| `air:update([aspect [, fov]])  -> nil` | カメラを設定した後、毎フレーム呼んでください。 |
| `OWM.Air.colours(height, opts)  -> light` | シーンを使わず、数値だけを返します。 |
| `rays:dispose()`, `focus:dispose()`, `air:dispose()  -> nil` | 取り除きます。 |

`light` は `sun` と `ambient` (SetSun と SetAmbient 用の数値)、および 0-1 の色 `fog`、`horizon`、`zenith`、`glow` (太陽のそば) を持ちます。

```lua
local air = OWM.Air.new(scene, {})
local light = air:setSun(12, 90); air:apply()
scene:SetHeightFog { color = light.fog, sunColor = light.glow }
scene:SetEnvironment { from = "sky" }
-- 毎フレーム
air:update(scene.Width / scene.Height)
```

| Rays のオプション | 既定 | 説明 |
| --- | --- | --- |
| `from` | `"shadow"` | `"shadow"` には SetShadows と太陽が、`"sky"` には空シェーダが必要です。 |
| `color`, `amount` | 太陽の色、1 | 色と強さ。 |
| `steps`, `scale` | 品質による | サンプル数、画像の大きさ。 |
| `length`, `density` | 40, 0.03 | `"shadow"` 用: 届く距離、1 単位あたりのもやの量。 |
| `side`, `power`, `outside` | 0.15, 6, 0 | `"shadow"` 用: 太陽に対して直角の方向で見える光の割合、輝きの狭さ、シャドウマップの外での光。 |
| `size`, `reach` | 0.35, 0.8 | `"sky"` 用: 太陽の周りの輝きの大きさ (画の高さが単位)、光の筋の長さ。 |

| Focus のオプション | 既定 | 説明 |
| --- | --- | --- |
| `distance`, `zone` | 10, 1 | ピントの合う深度、ピントの合う範囲の大きさ。 |
| `strength`, `size` | 1, 0.012 | ぼけが強くなる速さ、最大半径 (画の高さが単位)。 |
| `bright` | 2 | 明るい点の重み。 |
| `samples`, `scale` | 品質による | サンプル数、画像の大きさ。 |

| Air のオプション | 既定 | 説明 |
| --- | --- | --- |
| `exposure`, `strength` | 1, 20 | 明るさ、太陽の光。 |
| `blue`, `haze` | 1, 0.7 | 澄んだ空気、もや。 |
| `ozone` | 1.2 | 太陽が低いときに緑を減らします。 |
| `lean` | 0.8 | 太陽の方向へのもやの偏り、0-0.95。 |
| `disc`, `size` | 1, 1.2 | 太陽の円盤の明るさ、幅 (度)。 |
| `night`, `ground` | {.004, .007, .016}, {.35, .33, .3} | 夜空と地平線より下のリニアの色。 |
| `sunLight`, `skyLight` | 1, 1 | 太陽と環境光の数値に掛ける係数。 |
| `steps` | 品質による | サンプル数。 |

### 水

不透明なシーンの上に重なる水です。ワールドでは `world:addWaterSurface(opts)` を使ってください。`update` も呼んでくれます。

```lua
local lake = OWM.Water.new(scene, {
	rect = { -20, -20, 20, 20 }, y = 0, reflection = "mirror",
	waves = { { length = 6, height = 0.1, turn = 10 } },
})
-- 毎フレーム、カメラの後、Render の前
lake:update()
```

| メソッド | 説明 |
| --- | --- |
| `world:addWaterSurface(opts)  -> water` | 下で説明する水を、ワールドと一緒に描画します。エンジンの対応がなければ nil。 |
| `OWM.Water.new(scene, opts)  -> water` | シーン用の同じもの。 |
| `water:set(looks)  -> nil` | 数値と色を変更します。波は、作成時に波があった場合だけ変更できます。 |
| `water:update([r, g, b])  -> nil` | この背景 (0-255) で鏡の画像を描画します。`"mirror"` でのみ必要です。 |
| `water:setVisible(on)  -> nil` | 表示または非表示にします。ObjSetVisible の代わりに使ってください。 |
| `water:heightAt(x, z, time)  -> number` | 波の高さ。`time` は SetTime と同じです。 |
| `water:dispose()  -> nil` | 取り除きます。 |

| オプション | 既定 | 説明 |
| --- | --- | --- |
| `rect`, `y` | {-10, -10, 10, 10}, 0 | {x0, z0, x1, z1} と高さ。 |
| `object` | なし | `rect` の代わりに使う自分の平らなオブジェクト。 |
| `shallow`, `clear` | {.55, .85, .8}, 3 | 水を `clear` 単位通った後の白い光の色。 |
| `deep` | {.04, .2, .26} | 深い水の色。 |
| `refraction`, `distort` | 0.25, 0.35 | 水底と鏡の画像の歪み。 |
| `roughness`, `glint` | 0.06, 1 | 光の斑点の幅と強さ。 |
| `ripples`, `rippleSize`, `rippleSpeed`, `rippleFade` | 0.12, 1.2, 0.6, 0.03 | 高さのない小さな波。最後の値は、距離に応じて波を静めます。 |
| `foam`, `foamAmount`, `foamScale` | {.95, .98, 1}, 1, 3 | 泡の色、覆う量、細かさ。 |
| `foamWidth`, `crest` | 0.35, 0 | この深さまで泡が出ます。`y` からの高さ 1 単位あたりの泡。 |
| `edge` | 0.04 | 水際がフェードインする深さ。 |
| `waves`, `steep` | なし、0.6 | `{length, height, turn, speed}` を 4 つまで。`turn` は度で、0 は +z、90 は +x です。`steep`: 波のとがり具合。 |
| `cells` | 1、`waves` があれば品質による | 長辺のグリッドのセル数。 |
| `reflection` | `"sky"` | `"sky"` (単色)、`"environment"` (SetEnvironment)、`"mirror"` (RenderViewReflect)。 |
| `sky` | {.6, .75, .9} | `"sky"` の色、および鏡の背景。ワールドは、鏡には自分の空の色を渡します。 |
| `texture`, `mirrorScale` | 空いている id、変更なし | 鏡の画像の id と大きさ。 |
| `flowMap`, `flowSpeed` | なし、0.5 | テクスチャ id。マテリアルの同名のキーと同じように読みます。1 秒あたりの単位数。 |
| `surface`, `material` | なし | 水のコードの後に加える GLSL、CreateMaterial に渡す追加のキー。 |

- 色は表示値です。`reflection`、`flowMap`、`cells`、位置は `new` の後は変更できません。
- `"mirror"` は 1 つごとにシーンをもう 1 回描画します。1 つのビューに 1 つだけ使い、残りは `"environment"` にしてください。
- この水は上から見るためのものです。下から見ると鏡の画像はありません。
- 自分の `object` を使う場合、`waves` はその頂点を動かします。十分な数の頂点を持たせてください。

### 植物

CreateScatter 用の植物です。

| メソッド | 説明 |
| --- | --- |
| `OWM.Foliage.scatter(scene, kind, values, plant)  -> scatter, parts` | `kind` は `"grass"`、`"bush"`、`"tree"` のいずれかです。`values` は CreateScatter のキー、`plant` は形を変えます (`height`、`blades`、`leaves`、`seed` など。`Foliage.defaults` を参照)。 |
| `OWM.Foliage.free(parts)  -> nil` | 散布を、そのメッシュとマテリアルと一緒に解放します。 |
| `OWM.Foliage.grass(scene, plant, detail)  -> mesh` | メッシュ 1 つだけ。`bush` と `tree` もあります。`detail` は 0 から 1。 |
| `OWM.Foliage.material(scene, values)  -> material` | マテリアルだけ。 |
