<!-- api/3d-raytrace.md -->

# 3D engine: raytracer world <span class="badge-exp">Experimental</span>

The path tracer renders the same scene data as the rasterizer, with its materials and environment, and adds analytic primitives and a sky gradient. Switch a scene to it with `scene:SetMode("raytrace")`; [3D engine: rasterizer world](3d.md) describes scenes, objects, textures and the shared conventions.

## Scene calls used by the path tracer

| Method | Description |
| --- | --- |
| `scene:GetRaytracerStatus()  -> string` | Backend readout for raytrace mode (GPU compute timing, CPU fallback, or CPU path tracer); empty in raster modes. While the shaders build it starts with `"preparing ray tracing"`, followed by the programs done, and the scene shows its raster picture. |
| `scene:SetRaytraceSetting(name, value)  -> nil` | Change a path tracer setting from the table below. A wrong name or value raises an error. |
| `scene:GetRaytraceCounters()  -> string` | Rays of a recent frame by type, its GPU time and the time per million rays: `"camera=129600 bounce=77810 mirror=3187 shadow=78536 ms=3.13 msPerMillion=10.82"`. The first call starts the counting, which builds another program and slows tracing a little; empty until the first result. |

| Setting | Values |
| --- | --- |
| `"lights"` | `"one"` (default): each hit sends one shadow ray, to a light picked by how much it adds there. `"all"`: one ray per light, slower with many lights. Both end in the same picture. |
| `"bounces"` | Longest path, 1 to 8 (default 8). With 1, mirrors and glass are black and surfaces get direct light only. |
| `"budget"` | GPU milliseconds per frame, 0.5 to 1000 (default 9). |
| `"ranges"` | `true` ends each light of AddLightRanged and CreateLight at its range; default `false`. With linear light it is always on. |
| `"view"` | `"cost"` shows the box and triangle tests per pixel, from black over blue, green and red to white; `"normal"` (default). |

## Path tracer materials and primitives

Objects, parts of models and primitives take the materials of CreateMaterial and LoadMaterial (see [Materials](3d.md)); without one, an object shows its texture and flat colour. Primitives and the sky gradient are drawn by the path tracer only. Primitive ids start at 0.

- Objects that show the same mesh share its triangles, so many copies of one model cost little memory.
- The search tree of a mesh with 4096 triangles or more is built beside the frame. The raster picture shows until the first ones are ready; later ones appear when they are done.
- Shapes, boxes and spheres are searched through a tree as well. Only planes are tested by every ray.

How materials are read:

- Used keys: `color`, `opacity`, `colorMap`, `roughness`, `metalness`, `ormMap`, `normalMap`, `normalScale`, `normalGreenDown`, `emissive`, `emissiveStrength`, `emissiveMap`, `specular`, `specularColor`, `ior`, `clearcoat`, `clearcoatRoughness`, `transmission`, `alphaMode` and the value `"unlit"` of `model`. Of the other keys only the `ray` ones below count. The log names the maps, layers and code a material is drawn without.
- Models show only materials set with ObjSetMaterial. Those from the model file are for the GPU rasterizer.
- All maps share the scale, offset and turn of the first map that has them, and the first uv set. `cut` always cuts at 0.5. Blended or dithered surfaces let part of the light straight through.
- With `transmission` light bends by `ior` and takes the colour of the material on its way through. A `roughness` above 0 makes frosted glass. The triangles of a glass mesh need the order given at MatSetType.
- A black `color` with `emissive` is a lamp: it lights the scene and does not block point lights, so one can sit inside its bulb.
- `rayColor` and `rayEmissive` replace `color` and `emissive` in the path tracer only. `emissiveStrength` still multiplies.
- Metals from `roughness` 0.1 up show point lights and the sun, smoother ones only what a mirror shows. Glass lets both through in its colour, without bending them.
- Emissive objects, boxes, tori and spheres light the scene with little noise. Emission from a texture, or on objects with holes, is noisier. So is light beyond 4096 emissive triangles in the scene.
- `rayPattern` bends the surface in a pattern without a texture: `"none"`, `"wood"`, `"perlin"` or `"waves"`. `"wood"` also darkens the colour in rings.
- A quad of ObjAddQuadFlat multiplies the material by its colour from ObjSetPass, which starts black.

Light and tone settings of the scene:

- SetEnvironment from `"image"` or `"gradient"` replaces the sky gradient: rays that leave the scene see it, and bright spots in it cast soft shadows. It also takes the place of SetAmbient, by its `diffuse` share (default 1). `"sky"`, `"scene"`, a missing texture and strength 0 keep the gradient of SetSky.
- SetExposure and the curves of SetToneMap apply on the GPU, except for `custom`. The CPU path tracer has the exposure only.
- Automatic exposure, `table` and `bloom` do nothing here.
- Without a curve the path tracer compresses bright light. With SetLinearLight, or `hdr = true` in SetToneMap, it cuts light above 1 instead.
- SetCameraOrtho works.

The path tracer draws sprites as alpha-tested quads, lets rays through the cut-out texels of textures and sprites, and applies ObjSetTint, ObjSetColor and ObjSetEmissive. It casts real shadows, so it leaves out ground-flat sprites (billboard 3) and ObjAddSpriteQuad sprites with cutout 0, which stand in for shadows and decals. Besides the point lights, SetSun lights the scene as a directional light with shadows, and SetAmbient as light from every direction on diffuse surfaces; neither of the two shows in the sky.

NewMaterial and the MatSet calls make simple materials for the path tracer only, with colours in linear light.

| Method | Description |
| --- | --- |
| `scene:SetSky(tr, tg, tb, br, bg, bb, strength)  -> nil` | Sky gradient (linear 0-1) from the top colour to the bottom colour, scaled by `strength`; it lights the scene when rays escape. Strength 0 gives a black studio. |
| `scene:NewMaterial()  -> id` | Create a simple material (default diffuse, colour 0.8, 0.8, 0.8) and return its id, from 0. |
| `scene:MatSetType(id, type)  -> nil` | `"diffuse"`, `"metal"`, `"glass"` or `"emissive"`. A glass mesh needs triangles whose corners a, b, c run clockwise on screen when seen from outside, so that `(b - a) × (c - a)` points out of the glass: the path tracer uses this direction to tell which side is inside. |
| `scene:MatSetAlbedo(id, r, g, b)  -> nil` | Base colour (linear 0-1); tints the reflection for metal. |
| `scene:MatSetRoughness(id, rough)  -> nil` | 0 = sharp mirror or clear glass, 1 = fully rough. |
| `scene:MatSetIOR(id, ior)  -> nil` | Index of refraction for glass (1 to 3). |
| `scene:MatSetEmission(id, r, g, b, strength)  -> nil` | Emission colour times strength; emissive surfaces light the scene. They do not block point lights, so a light can sit inside its bulb. |
| `scene:MatSetTexture(id, texId)  -> nil` | Albedo texture (a registered texture id) sampled by UV; -1 = none. |
| `scene:MatSetNormalMap(id, preset)  -> nil` | Procedural normal map: `"none"`, `"wood"`, `"perlin"` or `"waves"`. |
| `scene:MatSetNormalMapTexture(id, texId)  -> nil` | Tangent-space normal-map texture (RGB-encoded normal) for textured geometry; overrides the preset. -1 clears. |
| `scene:AddSphere(cx, cy, cz, r, mat)  -> id` | Sphere primitive. `mat` is a material or a number of NewMaterial; nil or -1 = none. |
| `scene:AddPlane(px, py, pz, nx, ny, nz, mat)  -> id` | Infinite plane through a point with the given normal (normalised automatically). |
| `scene:AddBox(minx, miny, minz, maxx, maxy, maxz, mat)  -> id` | Axis-aligned box primitive. |
| `scene:AddTorus(cx, cy, cz, R, r, axis, mat)  -> id` | Torus with major radius `R`, minor radius `r`, axis 0 = X, 1 = Y, 2 = Z. |
| `scene:AddSDF(preset, cx, cy, cz, sx, sy, sz, mat)  -> id` | Ray-marched signed-distance shape: `"sphere"`, `"roundbox"`, `"torus"`, `"capsule"`, `"gyroid"`, `"octahedron"`, `"gem"` or `"diamond"`. `"roundbox"` takes the half sizes (sx, sy, sz). `"torus"` lies around Y with ring radius sx and tube radius sy. `"capsule"` stands along Y with half length sx, without the round ends, and radius sy. The others use sx only. |
| `scene:CreateShape(options)  -> shape` | A shape written in shader code, for the GPU path tracer. See Shapes from code. An unknown option is an error. |
| `scene:AddSDF(shape, cx, cy, cz, sx, sy, sz, mat)  -> id` | Place a shape of CreateShape with its middle at (cx, cy, cz), in a box of the half sizes (sx, sy, sz). The surface ends at the box. |
| `scene:ClearPrimitives()  -> nil` | Remove all primitives. |
| `scene:ClearRaytraceModel()  -> nil` | Remove all materials, point lights and primitives, those of CreateMaterial and CreateLight too. |

### Shapes from code

Options of CreateShape:

| Option | Default | Description |
| --- | --- | --- |
| `code` | needed | Body of a GLSL function that returns the distance from `p` to the surface, below 0 inside. `vec3 p` starts at the middle of the shape, `vec3 size` holds its half sizes. |
| `globals` | `""` | Functions and constants the code uses. |
| `step` | 1 | Factor for the distance, above 0 to 1. Lower it when the surface has holes: twisted or wavy shapes return distances that are too long. |

| Method | Description |
| --- | --- |
| `shape:GetError()  -> string` | What the shader compiler reported; empty when the shape works or was not drawn yet. |
| `shape:Dispose()  -> nil` | Remove the shape and every place it has in the scene. |
| `shape.Disposed  -> boolean` | True once it is removed. |

```lua
local blob = scene:CreateShape{
    code = "return length(p) - size.x * 0.85 - bumps(p) * 0.06;",
    globals = "float bumps(vec3 q){ return sin(9.0 * q.x) * sin(9.0 * q.y) * sin(9.0 * q.z); }",
    step = 0.8,
}
scene:AddSDF(blob, 0, 1, 0, 0.9, 0.9, 0.9, gold)
```

- A shape can be placed many times. Create shapes when the stage loads: another one builds the programs again.
- A name in `globals` must not be used by another shape with different `globals`.
- A shape whose code does not compile is left out, with a line in the log. The rest of the scene is drawn.
- The CPU path tracer leaves out shapes from code.
- Removing primitives changes the ids of those behind them.
