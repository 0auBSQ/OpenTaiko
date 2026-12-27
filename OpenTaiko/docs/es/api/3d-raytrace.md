<!-- api/3d-raytrace.md -->

# Motor 3D: mundo del trazador de rutas <span class="badge-exp">Experimental</span>

El trazador de rutas renderiza los mismos datos de escena que el rasterizador, con sus materiales y su entorno, y añade primitivas analíticas y un degradado de cielo. Cambia una escena a él con `scene:SetMode("raytrace")`; [Motor 3D: mundo del rasterizador](3d.md) describe las escenas, los objetos, las texturas y las convenciones compartidas.

## Llamadas de escena usadas por el trazador de rutas

| Método | Descripción |
| --- | --- |
| `scene:GetRaytracerStatus()  -> string` | Lectura del backend en modo raytrace (tiempos de cómputo GPU, alternativa CPU, o trazador de rutas CPU); vacío en los modos raster. Mientras se compilan los shaders empieza por `"preparing ray tracing"`, seguido de los programas terminados, y la escena muestra su imagen rasterizada. |
| `scene:SetRaytraceSetting(name, value)  -> nil` | Cambia un ajuste del trazador de rutas de la tabla de abajo. Un nombre o un valor incorrecto lanza un error. |
| `scene:GetRaytraceCounters()  -> string` | Rayos de un fotograma reciente por tipo, su tiempo de GPU y el tiempo por millón de rayos: `"camera=129600 bounce=77810 mirror=3187 shadow=78536 ms=3.13 msPerMillion=10.82"`. La primera llamada inicia el recuento, lo que compila otro programa y ralentiza un poco el trazado; vacío hasta el primer resultado. |

| Ajuste | Valores |
| --- | --- |
| `"lights"` | `"one"` (por defecto): cada impacto lanza un rayo de sombra, hacia una luz elegida según cuánto aporta allí. `"all"`: un rayo por luz, más lento con muchas luces. Ambos terminan en la misma imagen. |
| `"bounces"` | Ruta más larga, de 1 a 8 (8 por defecto). Con 1, los espejos y el cristal son negros y las superficies solo reciben luz directa. |
| `"budget"` | Milisegundos de GPU por fotograma, de 0.5 a 1000 (9 por defecto). |
| `"ranges"` | `true` termina cada luz de AddLightRanged y CreateLight en su alcance; por defecto `false`. Con luz lineal está siempre activado. |
| `"view"` | `"cost"` muestra las pruebas de cajas y triángulos por píxel, de negro a blanco pasando por azul, verde y rojo; `"normal"` (por defecto). |

## Materiales y primitivas del trazador de rutas

Los objetos, las partes de los modelos y las primitivas aceptan los materiales de CreateMaterial y LoadMaterial (consulta [Materiales](3d.md)); sin material, un objeto muestra su textura y su color plano. Solo el trazador de rutas dibuja las primitivas y el degradado de cielo. Los ids de primitiva empiezan en 0.

- Los objetos que muestran la misma malla comparten sus triángulos, así que muchas copias de un modelo ocupan poca memoria.
- El árbol de búsqueda de una malla con 4096 triángulos o más se construye en paralelo al fotograma. La imagen rasterizada se muestra hasta que los primeros están listos; los posteriores aparecen cuando terminan.
- Las formas, las cajas y las esferas también se buscan con un árbol. Solo los planos se prueban con cada rayo.

Cómo se leen los materiales:

- Claves usadas: `color`, `opacity`, `colorMap`, `roughness`, `metalness`, `ormMap`, `normalMap`, `normalScale`, `normalGreenDown`, `emissive`, `emissiveStrength`, `emissiveMap`, `specular`, `specularColor`, `ior`, `clearcoat`, `clearcoatRoughness`, `transmission`, `alphaMode` y el valor `"unlit"` de `model`. De las demás claves solo cuentan las `ray` de abajo. El registro nombra los mapas, las capas y el código sin los que se dibuja un material.
- Los modelos solo muestran los materiales establecidos con ObjSetMaterial. Los del archivo del modelo son para el rasterizador GPU.
- Todos los mapas comparten la escala, el desplazamiento y el giro del primer mapa que los tenga, y el primer conjunto de uv. `cut` siempre recorta en 0.5. Las superficies con mezcla o tramado dejan pasar en línea recta parte de la luz.
- Con `transmission` la luz se desvía según `ior` y toma el color del material al atravesarlo. Un `roughness` por encima de 0 da cristal esmerilado. Los triángulos de una malla de cristal necesitan el orden indicado en MatSetType.
- Un `color` negro con `emissive` es una lámpara: ilumina la escena y no bloquea las luces puntuales, así que una puede estar dentro de su bombilla.
- `rayColor` y `rayEmissive` sustituyen a `color` y `emissive` solo en el trazador de rutas. `emissiveStrength` sigue multiplicando.
- Los metales con `roughness` de 0.1 o más muestran las luces puntuales y el sol; los más lisos solo lo que muestra un espejo. El cristal deja pasar ambos con su color, sin desviarlos.
- Los objetos, cajas, toros y esferas emisivos iluminan la escena con poco ruido. La emisión de una textura, o en objetos con agujeros, tiene más ruido. También la luz a partir de 4096 triángulos emisivos en la escena.
- `rayPattern` deforma la superficie con un patrón sin textura: `"none"`, `"wood"`, `"perlin"` o `"waves"`. `"wood"` además oscurece el color en anillos.
- Un quad de ObjAddQuadFlat multiplica el material por su color de ObjSetPass, que empieza en negro.

Ajustes de luz y tono de la escena:

- SetEnvironment con `"image"` o `"gradient"` sustituye al degradado de cielo: los rayos que salen de la escena lo ven, y sus puntos brillantes proyectan sombras suaves. También ocupa el lugar de SetAmbient, según su parte `diffuse` (1 por defecto). `"sky"`, `"scene"`, una textura ausente y la intensidad 0 conservan el degradado de SetSky.
- SetExposure y las curvas de SetToneMap se aplican en la GPU, salvo `custom`. El trazador de rutas CPU solo tiene la exposición.
- La exposición automática, `table` y `bloom` no hacen nada aquí.
- Sin una curva, el trazador de rutas comprime la luz intensa. Con SetLinearLight, o `hdr = true` en SetToneMap, recorta en su lugar la luz por encima de 1.
- SetCameraOrtho funciona.

El trazador de rutas dibuja los sprites como quads con prueba alfa, deja pasar los rayos por los téxeles recortados de texturas y sprites, y aplica ObjSetTint, ObjSetColor y ObjSetEmissive. Proyecta sombras reales, así que omite los sprites planos sobre el suelo (billboard 3) y los sprites de ObjAddSpriteQuad con cutout 0, que sustituyen sombras y calcomanías. Además de las luces puntuales, SetSun ilumina la escena como una luz direccional con sombras, y SetAmbient como luz desde todas las direcciones sobre las superficies difusas; ninguna de las dos se ve en el cielo.

NewMaterial y las llamadas MatSet crean materiales sencillos solo para el trazador de rutas, con colores en luz lineal.

| Método | Descripción |
| --- | --- |
| `scene:SetSky(tr, tg, tb, br, bg, bb, strength)  -> nil` | Gradiente de cielo (lineal 0-1) del color superior al color inferior, escalado por `strength`; ilumina la escena cuando los rayos escapan. Una intensidad 0 da un estudio negro. |
| `scene:NewMaterial()  -> id` | Crea un material sencillo (por defecto difuso, color 0.8, 0.8, 0.8) y devuelve su id, desde 0. |
| `scene:MatSetType(id, type)  -> nil` | `"diffuse"`, `"metal"`, `"glass"` o `"emissive"`. Una malla de vidrio necesita triángulos cuyas esquinas a, b, c giren en sentido horario en pantalla vistas desde fuera, de modo que `(b - a) × (c - a)` apunte hacia fuera del vidrio: el trazador de rutas usa esta dirección para saber qué lado es el interior. |
| `scene:MatSetAlbedo(id, r, g, b)  -> nil` | Color base (lineal 0-1); tiñe el reflejo en el metal. |
| `scene:MatSetRoughness(id, rough)  -> nil` | 0 = espejo nítido o cristal transparente, 1 = completamente rugoso. |
| `scene:MatSetIOR(id, ior)  -> nil` | Índice de refracción para el cristal (de 1 a 3). |
| `scene:MatSetEmission(id, r, g, b, strength)  -> nil` | Color de emisión por intensidad; las superficies emisivas iluminan la escena. No bloquean las luces puntuales, así que una luz puede estar dentro de su bombilla. |
| `scene:MatSetTexture(id, texId)  -> nil` | Textura de albedo (un id de textura registrada) muestreada por UV; -1 = ninguna. |
| `scene:MatSetNormalMap(id, preset)  -> nil` | Mapa de normales procedural: `"none"`, `"wood"`, `"perlin"` o `"waves"`. |
| `scene:MatSetNormalMapTexture(id, texId)  -> nil` | Textura de mapa de normales en espacio tangente (normal codificada en RGB) para geometría texturizada; sobrescribe el preajuste. -1 lo elimina. |
| `scene:AddSphere(cx, cy, cz, r, mat)  -> id` | Primitiva esfera. `mat` es un material o un número de NewMaterial; nil o -1 = ninguno. |
| `scene:AddPlane(px, py, pz, nx, ny, nz, mat)  -> id` | Plano infinito que pasa por un punto con la normal indicada (normalizada automáticamente). |
| `scene:AddBox(minx, miny, minz, maxx, maxy, maxz, mat)  -> id` | Primitiva caja alineada con los ejes. |
| `scene:AddTorus(cx, cy, cz, R, r, axis, mat)  -> id` | Toro con radio mayor `R`, radio menor `r`, eje 0 = X, 1 = Y, 2 = Z. |
| `scene:AddSDF(preset, cx, cy, cz, sx, sy, sz, mat)  -> id` | Forma de distancia con signo trazada por ray marching: `"sphere"`, `"roundbox"`, `"torus"`, `"capsule"`, `"gyroid"`, `"octahedron"`, `"gem"` o `"diamond"`. `"roundbox"` toma los semitamaños (sx, sy, sz). `"torus"` yace alrededor de Y con radio de anillo sx y radio de tubo sy. `"capsule"` está de pie a lo largo de Y con semilongitud sx, sin contar los extremos redondos, y radio sy. Las demás solo usan sx. |
| `scene:CreateShape(options)  -> shape` | Una forma escrita en código de shader, para el trazador de rutas GPU. Consulta Formas a partir de código. Una opción desconocida es un error. |
| `scene:AddSDF(shape, cx, cy, cz, sx, sy, sz, mat)  -> id` | Coloca una forma de CreateShape con su centro en (cx, cy, cz), en una caja de semitamaños (sx, sy, sz). La superficie termina en la caja. |
| `scene:ClearPrimitives()  -> nil` | Elimina todas las primitivas. |
| `scene:ClearRaytraceModel()  -> nil` | Elimina todos los materiales, luces puntuales y primitivas, también los de CreateMaterial y CreateLight. |

### Formas a partir de código

Opciones de CreateShape:

| Opción | Por defecto | Descripción |
| --- | --- | --- |
| `code` | obligatorio | Cuerpo de una función GLSL que devuelve la distancia de `p` a la superficie, menor que 0 en el interior. `vec3 p` parte del centro de la forma, `vec3 size` contiene sus semitamaños. |
| `globals` | `""` | Funciones y constantes que usa el código. |
| `step` | 1 | Factor de la distancia, mayor que 0 y hasta 1. Bájalo cuando la superficie tenga agujeros: las formas retorcidas u onduladas devuelven distancias demasiado largas. |

| Método | Descripción |
| --- | --- |
| `shape:GetError()  -> string` | Lo que informó el compilador de shaders; vacío cuando la forma funciona o aún no se ha dibujado. |
| `shape:Dispose()  -> nil` | Elimina la forma y todos los lugares que ocupa en la escena. |
| `shape.Disposed  -> boolean` | Verdadero una vez eliminada. |

```lua
local blob = scene:CreateShape{
    code = "return length(p) - size.x * 0.85 - bumps(p) * 0.06;",
    globals = "float bumps(vec3 q){ return sin(9.0 * q.x) * sin(9.0 * q.y) * sin(9.0 * q.z); }",
    step = 0.8,
}
scene:AddSDF(blob, 0, 1, 0, 0.9, 0.9, 0.9, gold)
```

- Una forma se puede colocar muchas veces. Crea las formas cuando se carga el stage: una más vuelve a compilar los programas.
- Otra forma con un `globals` distinto no debe usar un nombre que ya esté en `globals`.
- Una forma cuyo código no compila se omite, con una línea en el registro. El resto de la escena se dibuja.
- El trazador de rutas CPU omite las formas hechas con código.
- Eliminar primitivas cambia los ids de las que van detrás.
