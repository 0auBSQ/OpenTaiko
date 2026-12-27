<!-- api/3d-raytrace.md -->

# 3D-Engine: Raytracer-Welt <span class="badge-exp">Experimentell</span>

Der Pathtracer rendert dieselben Szenendaten wie der Rasterizer, mit dessen Materialien und Umgebung, und ergänzt analytische Primitive und einen Himmelsverlauf. Schalten Sie eine Szene mit `scene:SetMode("raytrace")` um; [3D-Engine: Rasterizer-Welt](3d.md) beschreibt Szenen, Objekte, Texturen und die gemeinsamen Konventionen.

## Vom Pathtracer genutzte Szenenaufrufe

| Methode | Beschreibung |
| --- | --- |
| `scene:GetRaytracerStatus()  -> string` | Backend-Anzeige für den Raytrace-Modus (GPU-Compute-Timing, CPU-Rückfall oder CPU-Pathtracer); leer in Raster-Modi. Solange die Shader gebaut werden, beginnt sie mit `"preparing ray tracing"`, gefolgt von den fertigen Programmen, und die Szene zeigt ihr Rasterbild. |
| `scene:SetRaytraceSetting(name, value)  -> nil` | Ändert eine Einstellung des Pathtracers aus der Tabelle unten. Ein falscher Name oder Wert löst einen Fehler aus. |
| `scene:GetRaytraceCounters()  -> string` | Strahlen eines der letzten Frames nach Art, dessen GPU-Zeit und die Zeit pro Million Strahlen: `"camera=129600 bounce=77810 mirror=3187 shadow=78536 ms=3.13 msPerMillion=10.82"`. Der erste Aufruf startet die Zählung; sie baut ein weiteres Programm und bremst das Tracing ein wenig. Leer bis zum ersten Ergebnis. |

| Einstellung | Werte |
| --- | --- |
| `"lights"` | `"one"` (Standard): Jeder Treffer sendet einen Schattenstrahl zu einem Licht, das danach gewählt wird, wie viel es dort beiträgt. `"all"`: ein Strahl pro Licht, langsamer bei vielen Lichtern. Beide ergeben am Ende dasselbe Bild. |
| `"bounces"` | Längster Pfad, 1 bis 8 (Standard 8). Mit 1 sind Spiegel und Glas schwarz, und Flächen erhalten nur direktes Licht. |
| `"budget"` | GPU-Millisekunden pro Frame, 0.5 bis 1000 (Standard 9). |
| `"ranges"` | `true` beendet jedes Licht von AddLightRanged und CreateLight an seiner Reichweite; Standard `false`. Mit linearem Licht ist es immer an. |
| `"view"` | `"cost"` zeigt die Quader- und Dreieckstests pro Pixel, von Schwarz über Blau, Grün und Rot bis Weiß; `"normal"` (Standard). |

## Pathtracer-Materialien und -Primitive

Objekte, Teile von Modellen und Primitive nehmen die Materialien von CreateMaterial und LoadMaterial an (siehe [Materialien](3d.md)); ohne Material zeigt ein Objekt seine Textur und flache Farbe. Primitive und den Himmelsverlauf zeichnet nur der Pathtracer. Primitiv-IDs beginnen bei 0.

- Objekte, die dasselbe Mesh zeigen, teilen sich dessen Dreiecke; viele Kopien eines Modells kosten daher wenig Speicher.
- Der Suchbaum eines Meshes mit 4096 oder mehr Dreiecken wird neben dem Frame gebaut. Bis die ersten fertig sind, ist das Rasterbild zu sehen; spätere erscheinen, sobald sie fertig sind.
- Auch Formen, Quader und Kugeln werden über einen Baum gesucht. Nur Ebenen testet jeder Strahl.

So werden Materialien gelesen:

- Verwendete Schlüssel: `color`, `opacity`, `colorMap`, `roughness`, `metalness`, `ormMap`, `normalMap`, `normalScale`, `normalGreenDown`, `emissive`, `emissiveStrength`, `emissiveMap`, `specular`, `specularColor`, `ior`, `clearcoat`, `clearcoatRoughness`, `transmission`, `alphaMode` und der Wert `"unlit"` von `model`. Von den übrigen Schlüsseln zählen nur die `ray`-Schlüssel unten. Das Log nennt die Maps, Schichten und den Code, ohne die ein Material gezeichnet wird.
- Modelle zeigen nur Materialien, die mit ObjSetMaterial gesetzt wurden. Die aus der Modelldatei sind für den GPU-Rasterizer.
- Alle Maps teilen sich Skalierung, Versatz und Drehung der ersten Map, die solche hat, und den ersten UV-Satz. `cut` schneidet immer bei 0.5. Überblendete oder geditherte Flächen lassen einen Teil des Lichts gerade hindurch.
- Mit `transmission` wird Licht um `ior` gebrochen und nimmt auf seinem Weg die Farbe des Materials an. Eine `roughness` über 0 ergibt Milchglas. Die Dreiecke eines Glas-Meshes brauchen die bei MatSetType angegebene Reihenfolge.
- Eine schwarze `color` mit `emissive` ist eine Lampe: Sie beleuchtet die Szene und verdeckt keine Punktlichter, sodass eines in seiner Glühbirne sitzen kann.
- `rayColor` und `rayEmissive` ersetzen `color` und `emissive` nur im Pathtracer. `emissiveStrength` multipliziert weiterhin.
- Metalle ab `roughness` 0.1 zeigen Punktlichter und die Sonne, glattere nur, was ein Spiegel zeigt. Glas lässt beides in seiner Farbe durch, ohne es zu brechen.
- Emissive Objekte, Quader, Tori und Kugeln beleuchten die Szene mit wenig Rauschen. Emission aus einer Textur oder auf Objekten mit Löchern rauscht stärker. Ebenso Licht jenseits von 4096 emissiven Dreiecken in der Szene.
- `rayPattern` verbiegt die Oberfläche in einem Muster ohne Textur: `"none"`, `"wood"`, `"perlin"` oder `"waves"`. `"wood"` verdunkelt auch die Farbe in Ringen.
- Ein Quad von ObjAddQuadFlat multipliziert das Material mit seiner Farbe aus ObjSetPass, die anfangs schwarz ist.

Einstellungen der Szene für Licht und Tonwerte:

- SetEnvironment aus `"image"` oder `"gradient"` ersetzt den Himmelsverlauf: Strahlen, die die Szene verlassen, sehen die Umgebung, und helle Stellen darin werfen weiche Schatten. Sie tritt mit ihrem `diffuse`-Anteil (Standard 1) auch an die Stelle von SetAmbient. `"sky"`, `"scene"`, eine fehlende Textur und Stärke 0 behalten den Verlauf von SetSky.
- SetExposure und die Kurven von SetToneMap wirken auf der GPU, außer `custom`. Der CPU-Pathtracer hat nur die Belichtung.
- Automatische Belichtung, `table` und `bloom` bewirken hier nichts.
- Ohne Kurve staucht der Pathtracer helles Licht. Mit SetLinearLight oder `hdr = true` in SetToneMap schneidet er Licht über 1 stattdessen ab.
- SetCameraOrtho funktioniert.

Der Pathtracer zeichnet Sprites als alpha-getestete Quads, lässt Strahlen durch die ausgeschnittenen Texel von Texturen und Sprites und wendet ObjSetTint, ObjSetColor und ObjSetEmissive an. Da er echte Schatten wirft, lässt er flach am Boden liegende Sprites (Billboard 3) und ObjAddSpriteQuad-Sprites mit cutout 0 weg, die als Ersatz für Schatten und Decals dienen. Neben den Punktlichtern beleuchtet SetSun die Szene als gerichtetes Licht mit Schatten und SetAmbient als Licht aus allen Richtungen auf diffusen Flächen; keines von beiden ist im Himmel zu sehen.

NewMaterial und die MatSet-Aufrufe erzeugen einfache Materialien nur für den Pathtracer, mit Farben in linearem Licht.

| Methode | Beschreibung |
| --- | --- |
| `scene:SetSky(tr, tg, tb, br, bg, bb, strength)  -> nil` | Himmelsverlauf (linear 0-1) von der oberen zur unteren Farbe, skaliert mit `strength`; er beleuchtet die Szene, wenn Strahlen entkommen. Stärke 0 ergibt ein schwarzes Studio. |
| `scene:NewMaterial()  -> id` | Erzeugt ein einfaches Material (standardmäßig diffus, Farbe 0.8, 0.8, 0.8) und gibt seine ID zurück, ab 0. |
| `scene:MatSetType(id, type)  -> nil` | `"diffuse"`, `"metal"`, `"glass"` oder `"emissive"`. Ein Glas-Mesh braucht Dreiecke, deren Ecken a, b, c von außen gesehen auf dem Bildschirm im Uhrzeigersinn laufen, sodass `(b - a) × (c - a)` aus dem Glas heraus zeigt: An dieser Richtung erkennt der Pathtracer, welche Seite innen liegt. |
| `scene:MatSetAlbedo(id, r, g, b)  -> nil` | Grundfarbe (linear 0-1); färbt bei Metall die Reflexion. |
| `scene:MatSetRoughness(id, rough)  -> nil` | 0 = scharfer Spiegel oder klares Glas, 1 = vollständig rau. |
| `scene:MatSetIOR(id, ior)  -> nil` | Brechungsindex für Glas (1 bis 3). |
| `scene:MatSetEmission(id, r, g, b, strength)  -> nil` | Emissionsfarbe mal Stärke; emissive Flächen beleuchten die Szene. Sie verdecken keine Punktlichter, sodass ein Licht in seiner Glühbirne sitzen kann. |
| `scene:MatSetTexture(id, texId)  -> nil` | Albedo-Textur (eine registrierte Textur-ID), per UV abgetastet; -1 = keine. |
| `scene:MatSetNormalMap(id, preset)  -> nil` | Prozedurale Normal-Map: `"none"`, `"wood"`, `"perlin"` oder `"waves"`. |
| `scene:MatSetNormalMapTexture(id, texId)  -> nil` | Normal-Map-Textur im Tangentenraum (RGB-kodierte Normale) für texturierte Geometrie; überschreibt das Preset. -1 hebt auf. |
| `scene:AddSphere(cx, cy, cz, r, mat)  -> id` | Kugel-Primitiv. `mat` ist ein Material oder eine Nummer von NewMaterial; nil oder -1 = keines. |
| `scene:AddPlane(px, py, pz, nx, ny, nz, mat)  -> id` | Unendliche Ebene durch einen Punkt mit der angegebenen Normalen (wird automatisch normalisiert). |
| `scene:AddBox(minx, miny, minz, maxx, maxy, maxz, mat)  -> id` | Achsenparalleles Quader-Primitiv. |
| `scene:AddTorus(cx, cy, cz, R, r, axis, mat)  -> id` | Torus mit Hauptradius `R`, Nebenradius `r`, Achse 0 = X, 1 = Y, 2 = Z. |
| `scene:AddSDF(preset, cx, cy, cz, sx, sy, sz, mat)  -> id` | Per Raymarching gerenderte Signed-Distance-Form: `"sphere"`, `"roundbox"`, `"torus"`, `"capsule"`, `"gyroid"`, `"octahedron"`, `"gem"` oder `"diamond"`. `"roundbox"` nimmt die halben Größen (sx, sy, sz). `"torus"` liegt um Y mit Ringradius sx und Rohrradius sy. `"capsule"` steht entlang Y mit der halben Länge sx, ohne die runden Enden, und Radius sy. Die anderen verwenden nur sx. |
| `scene:CreateShape(options)  -> shape` | Eine in Shader-Code geschriebene Form für den GPU-Pathtracer. Siehe Formen aus Code. Eine unbekannte Option ist ein Fehler. |
| `scene:AddSDF(shape, cx, cy, cz, sx, sy, sz, mat)  -> id` | Platziert eine Form von CreateShape mit ihrer Mitte bei (cx, cy, cz), in einem Quader mit den halben Größen (sx, sy, sz). Die Oberfläche endet am Quader. |
| `scene:ClearPrimitives()  -> nil` | Entfernt alle Primitive. |
| `scene:ClearRaytraceModel()  -> nil` | Entfernt alle Materialien, Punktlichter und Primitive, auch die von CreateMaterial und CreateLight. |

### Formen aus Code

Optionen von CreateShape:

| Option | Standard | Beschreibung |
| --- | --- | --- |
| `code` | erforderlich | Rumpf einer GLSL-Funktion, die den Abstand von `p` zur Oberfläche zurückgibt, innen unter 0. `vec3 p` geht von der Mitte der Form aus, `vec3 size` enthält ihre halben Größen. |
| `globals` | `""` | Funktionen und Konstanten, die der Code verwendet. |
| `step` | 1 | Faktor für den Abstand, über 0 bis 1. Verringern Sie ihn, wenn die Oberfläche Löcher hat: Verdrehte oder wellige Formen geben zu große Abstände zurück. |

| Methode | Beschreibung |
| --- | --- |
| `shape:GetError()  -> string` | Meldung des Shader-Compilers; leer, wenn die Form funktioniert oder noch nicht gezeichnet wurde. |
| `shape:Dispose()  -> nil` | Entfernt die Form und alle ihre Platzierungen in der Szene. |
| `shape.Disposed  -> boolean` | True, sobald sie entfernt ist. |

```lua
local blob = scene:CreateShape{
    code = "return length(p) - size.x * 0.85 - bumps(p) * 0.06;",
    globals = "float bumps(vec3 q){ return sin(9.0 * q.x) * sin(9.0 * q.y) * sin(9.0 * q.z); }",
    step = 0.8,
}
scene:AddSDF(blob, 0, 1, 0, 0.9, 0.9, 0.9, gold)
```

- Eine Form kann mehrfach platziert werden. Erzeugen Sie Formen beim Laden der Stage: Eine weitere baut die Programme neu.
- Einen Namen in `globals` darf keine andere Form mit anderen `globals` verwenden.
- Eine Form, deren Code nicht kompiliert, wird mit einer Zeile im Log weggelassen. Der Rest der Szene wird gezeichnet.
- Der CPU-Pathtracer lässt Formen aus Code weg.
- Das Entfernen von Primitiven ändert die IDs der nachfolgenden.
