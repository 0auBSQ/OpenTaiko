<!-- api/3d-raytrace.md -->

# 3D エンジン: レイトレーサーの世界 <span class="badge-exp">実験的</span>

パストレーサーは、ラスタライザと同じシーンデータを、そのマテリアルと環境も含めて描画し、解析的プリミティブと空のグラデーションを加えます。シーンを `scene:SetMode("raytrace")` で切り替えます。シーン、オブジェクト、テクスチャ、共通の規約は [3D エンジン: ラスタライザーの世界](3d.md) で説明しています。

## パストレーサーが使うシーン呼び出し

| メソッド | 説明 |
| --- | --- |
| `scene:GetRaytracerStatus()  -> string` | レイトレースモードのバックエンドの状態 (GPU コンピュートのタイミング、CPU フォールバック、または CPU パストレーサー)。ラスタモードでは空。シェーダの構築中は `"preparing ray tracing"` で始まり、完了したプログラムが続きます。その間、シーンはラスタの画を表示します。 |
| `scene:SetRaytraceSetting(name, value)  -> nil` | 下の表にあるパストレーサーの設定を変更します。名前や値が間違っているとエラーになります。 |
| `scene:GetRaytraceCounters()  -> string` | 最近の 1 フレームの種類別のレイ数、GPU 時間、100 万レイあたりの時間: `"camera=129600 bounce=77810 mirror=3187 shadow=78536 ms=3.13 msPerMillion=10.82"`。最初の呼び出しで計数が始まり、別のプログラムが構築されてトレースが少し遅くなります。最初の結果が出るまでは空です。 |

| 設定 | 値 |
| --- | --- |
| `"lights"` | `"one"` (既定): ヒットごとにシャドウレイを 1 本、その場所への寄与に応じて選んだライトへ飛ばします。`"all"`: ライトごとにレイを 1 本飛ばします。ライトが多いと遅くなります。どちらも最終的に同じ画になります。 |
| `"bounces"` | 経路の最大の長さ、1 から 8 (既定 8)。1 では鏡とガラスが黒くなり、面は直接光だけを受けます。 |
| `"budget"` | 1 フレームあたりの GPU 時間 (ミリ秒)、0.5 から 1000 (既定 9)。 |
| `"ranges"` | `true` は AddLightRanged と CreateLight の各ライトをその範囲で終わらせます。既定は `false`。リニアライトでは常にオンです。 |
| `"view"` | `"cost"` はピクセルごとのボックスと三角形の判定回数を、黒から青、緑、赤を経て白までの色で表示します。`"normal"` (既定)。 |

## パストレーサーのマテリアルとプリミティブ

オブジェクト、モデルのパート、プリミティブは CreateMaterial と LoadMaterial のマテリアルを使えます ([マテリアル](3d.md) を参照)。マテリアルのないオブジェクトは、テクスチャと単色で表示されます。プリミティブと空のグラデーションを描くのはパストレーサーだけです。プリミティブの id は 0 から始まります。

- 同じメッシュを表示するオブジェクトは三角形を共有するため、1 つのモデルを多数複製してもメモリはわずかしか使いません。
- 4096 個以上の三角形を持つメッシュの探索木は、フレームと並行して構築されます。最初の分ができるまではラスタの画が表示され、後の分は完成したときに現れます。
- 形状、ボックス、球も木で探索されます。すべてのレイが判定するのは平面だけです。

マテリアルの読み方:

- 使うキー: `color`、`opacity`、`colorMap`、`roughness`、`metalness`、`ormMap`、`normalMap`、`normalScale`、`normalGreenDown`、`emissive`、`emissiveStrength`、`emissiveMap`、`specular`、`specularColor`、`ior`、`clearcoat`、`clearcoatRoughness`、`transmission`、`alphaMode` と、`model` の値 `"unlit"`。そのほかのキーで有効なのは下の `ray` のものだけです。マテリアルを描くときに省かれたマップ、レイヤー、コードはログに名前が出ます。
- モデルが表示するのは ObjSetMaterial で設定したマテリアルだけです。モデルファイルのマテリアルは GPU ラスタライザ用です。
- すべてのマップは、最初にマップを持つもののスケール、オフセット、回転と、最初の UV セットを共有します。`cut` は常に 0.5 で切り抜きます。ブレンドまたはディザの面は、光の一部をまっすぐ通します。
- `transmission` を使うと、光は `ior` に従って曲がり、通り抜ける間にマテリアルの色が付きます。`roughness` が 0 より大きいと、すりガラスになります。ガラスのメッシュの三角形は、MatSetType で説明した順序にする必要があります。
- 黒い `color` に `emissive` を付けたものはランプになります。シーンを照らし、ポイントライトを遮らないので、電球の中にライトを置けます。
- `rayColor` と `rayEmissive` は、パストレーサーでのみ `color` と `emissive` の代わりになります。`emissiveStrength` は引き続き乗算されます。
- `roughness` が 0.1 以上の金属にはポイントライトと太陽が映り、それより滑らかな金属には鏡に映るものだけが映ります。ガラスはどちらの光も自身の色を付けて、曲げずに通します。
- 発光するオブジェクト、ボックス、トーラス、球は、少ないノイズでシーンを照らします。テクスチャによる発光や、穴のあるオブジェクトの発光はノイズが増えます。シーン内の発光する三角形が 4096 個を超えた分の光も同じです。
- `rayPattern` はテクスチャなしで面に模様の凹凸を付けます: `"none"`、`"wood"`、`"perlin"`、`"waves"`。`"wood"` は色も輪の形に暗くします。
- ObjAddQuadFlat のクワッドは、マテリアルに ObjSetPass の色を掛けます。この色は最初は黒です。

シーンのライトとトーンの設定:

- SetEnvironment の `"image"` と `"gradient"` は空のグラデーションの代わりになります。シーンの外へ出たレイにはこの環境が見え、その中の明るい部分は柔らかい影を落とします。`diffuse` の割合 (既定 1) に応じて SetAmbient の代わりにもなります。`"sky"`、`"scene"`、テクスチャがない場合、強さ 0 では、SetSky のグラデーションのままです。
- SetExposure と SetToneMap のカーブは GPU で適用されます。ただし `custom` は除きます。CPU パストレーサーで有効なのは露出だけです。
- 自動露出、`table`、`bloom` はここでは何もしません。
- カーブがない場合、パストレーサーは明るい光を圧縮します。SetLinearLight、または SetToneMap の `hdr = true` を使うと、代わりに 1 を超える光を切り捨てます。
- SetCameraOrtho は動作します。

パストレーサーはスプライトをアルファテストしたクワッドとして描き、テクスチャとスプライトの切り抜かれたテクセルでは光線を通し、ObjSetTint、ObjSetColor、ObjSetEmissive を適用します。実際の影を落とすため、影やデカールの代わりとなる、地面に平らに置くスプライト (billboard 3) と cutout が 0 の ObjAddSpriteQuad スプライトは省きます。ポイントライトに加えて、SetSun は影付きの平行光源として、SetAmbient は拡散面にあらゆる方向から届く光としてシーンを照らします。この 2 つはどちらも空には現れません。

NewMaterial と MatSet の各呼び出しは、パストレーサー専用の簡単なマテリアルを作ります。色はリニアライトです。

| メソッド | 説明 |
| --- | --- |
| `scene:SetSky(tr, tg, tb, br, bg, bb, strength)  -> nil` | 上の色から下の色への空のグラデーション (リニア 0-1) を `strength` でスケールしたもの。レイが抜けたときにシーンを照らします。強さ 0 は黒いスタジオになります。 |
| `scene:NewMaterial()  -> id` | 簡単なマテリアル (既定は拡散反射、色は 0.8, 0.8, 0.8) を作成し、その id を返します。id は 0 から始まります。 |
| `scene:MatSetType(id, type)  -> nil` | `"diffuse"`、`"metal"`、`"glass"`、`"emissive"`。ガラスのメッシュでは、三角形の頂点 a、b、c が外から見て画面上で時計回りに並び、`(b - a) × (c - a)` がガラスの外側を向く必要があります。パストレーサーはこの向きで内側を判断します。 |
| `scene:MatSetAlbedo(id, r, g, b)  -> nil` | ベース色 (リニア 0-1)。金属では反射に色を付けます。 |
| `scene:MatSetRoughness(id, rough)  -> nil` | 0 = 鋭い鏡または透明なガラス、1 = 完全に粗い。 |
| `scene:MatSetIOR(id, ior)  -> nil` | ガラスの屈折率 (1 から 3)。 |
| `scene:MatSetEmission(id, r, g, b, strength)  -> nil` | 発光色に強さを掛けたもの。発光するサーフェスはシーンを照らします。点光源を遮らないので、ライトを電球の中に置けます。 |
| `scene:MatSetTexture(id, texId)  -> nil` | UV でサンプリングされるアルベドテクスチャ (登録済みのテクスチャ id)。-1 = なし。 |
| `scene:MatSetNormalMap(id, preset)  -> nil` | プロシージャルな法線マップ: `"none"`、`"wood"`、`"perlin"`、`"waves"`。 |
| `scene:MatSetNormalMapTexture(id, texId)  -> nil` | テクスチャ付きジオメトリ用のタンジェント空間の法線マップテクスチャ (RGB エンコードされた法線)。プリセットを上書きします。-1 でクリア。 |
| `scene:AddSphere(cx, cy, cz, r, mat)  -> id` | 球のプリミティブ。`mat` はマテリアル、または NewMaterial の番号です。nil または -1 = なし。 |
| `scene:AddPlane(px, py, pz, nx, ny, nz, mat)  -> id` | 点を通り指定した法線 (自動的に正規化) を持つ無限平面。 |
| `scene:AddBox(minx, miny, minz, maxx, maxy, maxz, mat)  -> id` | 軸に平行なボックスのプリミティブ。 |
| `scene:AddTorus(cx, cy, cz, R, r, axis, mat)  -> id` | 大半径 `R`、小半径 `r` のトーラス。axis は 0 = X、1 = Y、2 = Z。 |
| `scene:AddSDF(preset, cx, cy, cz, sx, sy, sz, mat)  -> id` | レイマーチングの符号付き距離形状: `"sphere"`、`"roundbox"`、`"torus"`、`"capsule"`、`"gyroid"`、`"octahedron"`、`"gem"`、`"diamond"`。`"roundbox"` は半幅 (sx, sy, sz) を取ります。`"torus"` は Y の周りに横たわり、輪の半径が sx、管の半径が sy です。`"capsule"` は Y に沿って立ち、両端の丸みを除いた半長が sx、半径が sy です。ほかは sx だけを使います。 |
| `scene:CreateShape(options)  -> shape` | シェーダコードで書いた形状。GPU パストレーサー用です。「コードによる形状」を参照してください。不明なオプションはエラーです。 |
| `scene:AddSDF(shape, cx, cy, cz, sx, sy, sz, mat)  -> id` | CreateShape の形状を、中心を (cx, cy, cz) に合わせて、半幅 (sx, sy, sz) のボックスの中に置きます。面はボックスの境界で終わります。 |
| `scene:ClearPrimitives()  -> nil` | すべてのプリミティブを取り除きます。 |
| `scene:ClearRaytraceModel()  -> nil` | すべてのマテリアル、ポイントライト、プリミティブを取り除きます。CreateMaterial と CreateLight のものも含みます。 |

### コードによる形状

CreateShape のオプション:

| オプション | 既定 | 説明 |
| --- | --- | --- |
| `code` | 必須 | `p` から面までの距離を返す GLSL 関数の本体。内側では 0 未満を返します。`vec3 p` は形状の中心を原点とし、`vec3 size` は半幅を持ちます。 |
| `globals` | `""` | コードが使う関数と定数。 |
| `step` | 1 | 距離に掛ける係数。0 より大きく 1 以下です。面に穴が開くときは下げてください。ねじれた形や波打つ形は、長すぎる距離を返します。 |

| メソッド | 説明 |
| --- | --- |
| `shape:GetError()  -> string` | シェーダコンパイラの報告。形状が動作しているとき、またはまだ描画されていないときは空です。 |
| `shape:Dispose()  -> nil` | 形状と、シーンに置いたすべての分を取り除きます。 |
| `shape.Disposed  -> boolean` | 取り除かれた後は true。 |

```lua
local blob = scene:CreateShape{
    code = "return length(p) - size.x * 0.85 - bumps(p) * 0.06;",
    globals = "float bumps(vec3 q){ return sin(9.0 * q.x) * sin(9.0 * q.y) * sin(9.0 * q.z); }",
    step = 0.8,
}
scene:AddSDF(blob, 0, 1, 0, 0.9, 0.9, 0.9, gold)
```

- 1 つの形状を何度でも置けます。形状はステージの読み込み時に作成してください。後から追加するとプログラムが再構築されます。
- `globals` 内の名前を、`globals` の内容が異なる別の形状で使うことはできません。
- コードがコンパイルできない形状は省かれ、ログに 1 行出ます。シーンの残りは描画されます。
- CPU パストレーサーはコードによる形状を省きます。
- プリミティブを取り除くと、それより後ろのプリミティブの id が変わります。
