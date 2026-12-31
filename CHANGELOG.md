# Changelog

Each lecture state is tagged in Git. Update your own project with
`git fetch upstream --tags` and `git merge --no-edit lecture-XX`.
Changes that can break your own code are marked with **Breaking**.

## After lecture-12

- New: project `Engine.AI` (optional) with `Screenshot`, `SceneDump` and `AgentOptions`: an AI
  agent or a script can save a frame as PNG and the scene as JSON, without a visible window
  (`--screenshot`, `--dump`, `--view`, `--size`, `--time`, `--no-ui`). New package in this
  project: StbImageWriteSharp.
- New: project `Engine.Gltf` (optional) loads `.glb` and `.gltf` models with their materials, also in
  scene files. New package in this project: SharpGLTF.Core. New asset `lantern.glb`.
- New: project `Painting` (optional, experiment): `PaintingEffect` makes the finished image look like an oil
  painting or a watercolor. In `Example`, `Racing` and `SceneViewer`: key V or `--style oil|watercolor|brushstrokes|finebrushstrokes`; `Racing` can also
  save consecutive frames (`--frames`) and measure the time per frame (`--benchmark`).
- New: `OpenGlRenderer.Draw(..., instances)` draws a mesh many times with one call (`gl_InstanceID` in the shader).
- New: `DeferredRendering.ImageEffect` (`IImageEffect`): an own effect on the finished image, drawn by
  `EndFrame()`. `RenderTarget` is public now.
- New: `Landscape` (optional), a mountain lake: calculated terrain in tiles, a material without textures, a
  forest, a meadow, clouds (flat or volumetric) with shadows, a mirror image in the water and a group of medieval people around a campfire
  and two huts with lit rooms. One can walk around in it (key C), by day, at night or in a storm.
- New: `Village` (optional), a village of half-timbered houses at a flowing river to walk around in; one trim sheet has all its materials. It uses parts of `Landscape`.
- New: `DeferredRendering.DrawFullscreen(material, camera)`, an own fullscreen pass over the lit image, e.g. for clouds;
  with `additive: true` for an own kind of light.
- New: `new Mesh(data, instances)` draws the same geometry at many places with one draw call, with shadows. Existing
  meshes and own shaders are not affected. `new Mesh(shape, instances)` takes the geometry of an existing mesh, without a copy.
- New: skeletons and animations (`Engine/Animation`): `Skeleton`, `AnimationClip`, `Animator`; `Engine.Gltf` reads them from `.glb` files, and
  `GltfResources.CreateNode(name, animator)` gives a figure that moves, with shadows. `Animator.Turns` turns single bones in addition to the animation. Existing meshes and own shaders are not affected.
- New: `PointLight.Box` (optional): the light only shines inside of a box, e.g. a room, and not through its walls.
- New: `Racing`, a small racing game; track, landscape and cars are made by Blender scripts.
- New: `SpotLight` and `DeferredRendering.DrawSpotLight`: a light with a direction and a soft edge, drawn on a
  cone (`Primitives.CreateCone`). In scene files: `spotLights`. The cars in `Racing` use it as headlights.
- New: `Mesh.CreateDynamic` and `SetTriangles` for geometry that changes every frame (particles).
- New: `DeferredRendering.DrawFog(color, density, camera)` and `GltfResources.Materials`.
- New: project `Tests` (`dotnet test Tests`) with golden image tests.
- Fix: meshes without texture coordinates were black with materials that use a normal map.
- Fix: on very small triangles with mirrored texture coordinates, the normal map was turned around.
  Models with such triangles look slightly different now (about 0.15 % of the pixels in the example).
- New: project `Engine.Physics` (optional) with `PhysicsWorld` and `Collider`: rigid bodies for scene
  nodes. New package in this project: BepuPhysics.
- New: movement in scene files: `spin`, `move`, `light` and `body` (physics) of a node and `gravity`,
  `SceneSimulation` in `Engine.AI`, examples `physics.scene.json` and
  `exhibition.scene.json` (built by an AI assistant with the tools below).
- New: program `SceneServer`, an MCP server with which AI assistants build scene files and look at
  them (`open_scene`, `set_node`, `set_material`, `screenshot`, `simulate`, ...), and `.mcp.json` for Claude
  Code. New packages in this project: ModelContextProtocol, Microsoft.Extensions.Hosting.
- New: scenes and materials as JSON files. `SceneFile` (load, check, save, JSON schema) and
  `SceneBuilder` (makes a `Scene`, only loads changed files again) in `Engine.AI`, and the program
  `SceneViewer` with hot reload. `Example/Assets/steampunk.scene.json` is the scene of the example.
- New: `Application.Paused`, `Step(count)`, `StepsRemaining` and `UnscaledDeltaTime`: stop the time
  and move it forward in fixed steps, independent of the frame rate. Captures use this, so the
  same command always leads to the same image. Example: P = pause, . = one step.
- New: `Ui.IgnoreMouse` for screenshots.
- New: `MeshData.Bounds` and `Mesh.Bounds`, the box around a mesh.
- New: `Texture.Name` (set by `FromFile` and `FromColor`) and `Mesh.Name` for debug output.
- Fix (example): the glowing bulbs were drawn one frame behind their lights, because they were
  moved after `Scene.Update()`.

## lecture-12

- New: text and UI in `Engine/UI/`, drawn after `DeferredRendering.EndFrame()`
  (not tone mapped, not blurred by FXAA):
  - `Canvas`: positions and sizes in canvas units instead of pixels. With the default
    `MatchWidthOrHeight = 1` the canvas is always `ReferenceHeight` (1080) units high,
    the width follows the aspect ratio. Call `canvas.Resize(width, height)` in
    `FramebufferResized`. `WindowToCanvas` converts the mouse position,
    `WorldToCanvas` a 3D position (e.g. for names above objects).
  - `UiRect` and `Anchor`: position relative to the parent rectangle
    (`AnchorMin`, `AnchorMax` relative, `OffsetMin`, `OffsetMax` in canvas units), with
    the helpers `At`, `AtPosition`, `Relative`, `Fill` and `Row`.
  - `SpriteBatch`: `Begin(canvas)`, `Draw`, `DrawRectangle`, `DrawNineSlice`,
    `DrawText`, `End()`; quads with the same texture are drawn in one draw call
    (`DrawCalls`).
  - `Font.FromFile(path)`: a TrueType font as signed distance field atlas
    (characters 32-255, with kerning), `MeasureText`; `TextStyle` for outline and
    shadow. New package: StbTrueTypeSharp.
  - `NineSlice`: stretchable frames with fixed corners.
  - `Ui`: immediate mode UI with `BeginPanel`/`EndPanel`, `Label`, `Image`, `Button`,
    `Toggle`, `Slider`; `Begin`/`End` in `Update`, `Draw(spriteBatch)` in `Render`.
- New: `Texture.FromPixels`, `Texture.SetClampToEdge()`, `ShaderProgram.SetVector4`.
- Fix: `ShaderProgram.Dispose()` unbinds the program first if it is still active.
  Before, a shader compiled after `EnvironmentMap.FromHdrFile` could get the number of
  a deleted program, and the first object of the geometry pass was missing.
- Example: a settings panel (environment, exposure, bloom, tone mapping, gamma,
  FXAA, shadows, G-buffer views), a title, the frame rate and the names of the
  spheres; Tab hides the UI. New assets: `fonts/Roboto-Regular.ttf` (Apache 2.0),
  `ui_panel.png`, `ui_button.png`.

## lecture-11

- New: cascaded shadow mapping for the directional light. `CascadedShadowMap(splitDistances,
  resolution)` holds one depth texture per cascade (layers of a texture array);
  `Update(camera, lightDirection, aspectRatio)` in `Update` calculates the light view of every
  cascade (bounding sphere around its part of the camera frustum, moved in steps of whole texels
  against shimmering). Collect the casters per cascade with
  `scene.CollectVisible(shadows.GetFrustum(i), ...)`, draw them in `Render` with
  `DeferredRendering.DrawShadowMap(shadows, i, casters)` and pass the shadow map to
  `DrawDirectionalLight(camera, shadows)`. Settings: `CasterDistance`, `SlopeBias`,
  `NormalOffset`; soft edges with 3 x 3 PCF; casters in front of the light camera still cast
  shadows (depth clamping).
- New: `SceneNode.CastShadows` and `SceneNode.ReceiveShadows` (both `true` by default).
- New: emission. `GBufferMaterial.EmissionColor`, `EmissionStrength` and `EmissionMap`; the G-buffer
  has a fifth texture `GBuffer.EmissionTexture` (16-bit float), which `ToneMapToScreen()` adds to
  the light buffer before the bloom.
- New: `Frustum(viewProjection, includeNearPlane)`, `OpenGlRenderer.AspectRatio`.
- **Breaking** (only for your own G-buffer shaders): the alpha of `gMaterial` now says whether the
  surface receives shadows (use the uniform `uReceiveShadows`, set by the renderer), and the
  shader has to write the emission to `layout(location = 4) out vec4 gEmission` (zero for none).
- Example: three shadow cascades (H = shadows on / off), glowing bulbs at the point lights, glowing
  lines on the sci-fi sphere (new asset `scifi_emission.png`), key 6 = emission texture of the
  G-buffer.

## lecture-10

- New: image based lighting. `EnvironmentMap.FromHdrFile(path)` loads an HDR panorama
  and calculates the cube map, the irradiance map, the prefiltered specular map and the
  BRDF lookup texture on the GPU; `SunDirection` gives the direction of the sun.
  `DeferredRendering.DrawEnvironmentLight(environment, camera)` adds the environment
  light and draws the sky.
- New: bloom (`BloomThreshold`, `BloomIntensity`; mip chain with 6 levels),
  `ToneMappingOperator` (Reinhard, Exposure, ACES) and FXAA (`Fxaa`, `EndFrame()`)
  in `DeferredRendering`.
- New: `GBufferMaterial.MaskMap` (red = metalness, green = ambient occlusion,
  alpha = smoothness) and `OcclusionStrength`; the ambient occlusion is stored in the
  blue channel of `GBuffer.MaterialTexture`.
- New: `Texture.FromHdrFile`, `Primitives.CreatePlane(size, textureRepeat)`,
  `ShaderProgram.SetInt`.
- The light buffer is now cleared in `BeginGeometryPass()`; all light passes add their
  light (also the directional light), so the order of the lights does not matter.
- The default tone mapping operator is now `Exposure` (`1 - exp(-c * exposure)`)
  instead of Reinhard; set `ToneMappingOperator = ToneMappingOperator.Reinhard` for the
  look of lecture 9.
- Example: replaced by a steampunk gun and five spheres with mask maps in three HDR
  environments (polyhaven.com, CC0: `venice_sunset_2k.hdr`, `shanghai_bund_2k.hdr`,
  `studio_small_09_2k.hdr`), keys N, I, B, M, F. New assets: gun, rusted, sci-fi and
  stoneworks textures (from the template project) and `steampunk_gun.obj`. The PBR
  spheres are still available in the tag `lecture-09`.

## lecture-09

- New: physically based rendering (PBR) in the deferred light pass: the directional
  light and the point lights use the Cook-Torrance BRDF (GGX distribution, Schlick-GGX
  geometry with Smith's method, Fresnel-Schlick) instead of Blinn-Phong.
- New: `GBufferMaterial.Roughness` (0 = smooth … 1 = rough) and
  `GBufferMaterial.Metalness` (0 = non-metal, 1 = metal). `Shininess` still works,
  but is marked as obsolete and converted into a roughness.
- New: `GBuffer.MaterialTexture` (metalness in red, roughness in green) and
  `GBuffer.NormalTexture`; `NormalShininessTexture` is an obsolete name for it.
- New: `LightBuffer` (HDR, 16-bit float) and `DeferredRendering.ToneMapToScreen()`
  with Reinhard tone mapping and gamma correction, plus `Exposure`, `ToneMapping`
  and `GammaCorrection`. `BeginTransparentPass()` calls `ToneMapToScreen()` itself
  if it was not called before.
- New: `Texture.FromColor(r, g, b)` – a texture with a single pixel of one color.
- **Breaking:** the light passes now draw into the light buffer instead of the
  screen. If you call `DrawDirectionalLight` / `DrawPointLight` without
  `BeginTransparentPass()` (as in the example of lecture 7), add
  `_deferred.ToneMapToScreen();` after the lights, otherwise the screen stays empty.
- **Breaking (look):** the light colors are now used as radiance: the diffuse part is
  divided by π and point lights get weaker with 1 / distance² (fading out to 0 at the
  radius). Existing scenes look darker; use brighter light colors (values > 1 are fine).
  `SpecularColor` of the lights is not used by the deferred light pass any more.
- Example: replaced by the PBR spheres (gold, red plastic, marble; roughness 0 … 1;
  keys T, G, Page up/down, 5 = material texture); the scene graph and octree example
  is still available in the tag `lecture-08`.

## lecture-08

- New: scene graph (`Engine/Scenes/`): `SceneNode` (transformation relative to the
  parent, children, `WorldMatrix`, `IsStatic`), `Scene` (`Update()`, `CollectVisible`,
  `BuildOctree`, `UseOctree`), `RenderList` (opaque / transparent, sorted back to front)
  and `Octree<T>` (spatial index for the visibility test).
- New: `renderer.Draw(node, camera)` draws a scene node with its world matrix.
- New: transparency. `Material.BlendMode` (`Opaque`, `AlphaBlend`, `Additive`) and
  `Material.IsTransparent`; the renderer enables blending and disables depth writes for
  transparent materials. New materials `TransparentTextureMaterial` and
  `TransparentLitTextureMaterial` (lit by the directional light).
- New: `DeferredRendering.BeginTransparentPass()` copies the depth buffer of the
  G-buffer to the screen; transparent objects are drawn after the light pass.
  The depth buffer of the `GBuffer` is now `Depth24Stencil8` (needed for the copy).
- New: `Frustum.BoxInFrustum(min, max)`.
- New: `MouseCamera` – right mouse button + mouse = look around, WASD = move,
  Q/E = down/up, Shift = faster. `FlyCamera` is unchanged.
- Example: replaced by the scene graph scene (1000 static objects in an octree,
  transparent pyramids, a carousel with planets and moons, 800 point lights, key O
  switches the octree on/off); the example of lecture 7 is still available in the tag
  `lecture-07`. New assets `pyramid.obj` and `orange.png`.

## lecture-07

- New: deferred rendering (`Engine/Deferred/`): `GBuffer` (color, position,
  normal + shininess, depth) and `DeferredRendering` with `BeginGeometryPass()`,
  `DrawDirectionalLight(camera)`, `DrawPointLight(light, camera)`,
  `ShowGBufferTexture(texture, camera)` (debug view) and `Resize(width, height)`.
- New: `GBufferMaterial` (`Engine/Materials/Deferred/`) – color texture, normal map and
  shininess for the geometry pass.
- New: `PointLight` (`Engine/Lighting/`) with position, colors and radius.
- New: `Primitives.CreateFullscreenQuad()` and `Primitives.CreateSphere()`,
  `ShaderProgram.SetVector2`.
- The renderer sets `uModel`, `uView` and `uProjection` only if the shader uses them.
  Existing materials are not affected.
- Example: replaced by the deferred scene (wall, 200 objects, 200 point lights, keys 1–4);
  the forward example of lecture 6 is still available in the tag `lecture-06`.
  New asset `thin_wall.obj`.

## lecture-06

- New: `CubeTexture` (cube map from six images, +X, -X, +Y, -Y, +Z, -Z) and
  `ShaderProgram.SetCubeTexture`.
- New: `CubeReflectionMaterial` (normal map + cube map reflection) and
  `NormalMappingCubeSpecularMaterial` (normal mapping, cube map as specular part).
- New: `Frustum` with the sphere-in-frustum test, `renderer.GetFrustum(camera)` and
  `MeshData.BoundingRadius` / `Mesh.BoundingRadius` for frustum culling.
- New: `FlyCamera` – a camera steered with the keyboard.
- Example: 200 rotating objects with frustum culling, fly camera and three materials
  (keys 1/2/3); the hall scene of lecture 5 is still available in the tag `lecture-05`.

## lecture-05

- New: `NormalMappingMaterial` (color texture + normal map in tangent space, lit by the
  directional light like `AmbientDiffuseSpecularMaterial`).
- `Vertex` has two new fields, `Tangent` and `Bitangent` (attribute locations 3 and 4).
  `MeshData` calculates them automatically from positions and UVs and averages them at
  shared vertices. The existing `Vertex(position, normal, texCoord)` constructor still works.
- Example: a hall (`hall.obj`, `hall_color.png`, `hall_normal.png`) and a rotating cube
  (`blur_colors.png`, `pattern_normal.png`) with normal mapping; the camera circles around.
- The renderer resets the active texture unit to 0 after each draw call
  (materials may now use several textures).

## lecture-04

- New: `DirectionalLight` (`Engine/Lighting/`) with direction, ambient, diffuse and
  specular color; set it with `renderer.DirectionalLight = new DirectionalLight { … }`.
- New: `AmbientDiffuseSpecularMaterial` – texture lit by the directional light
  (ambient + diffuse + specular with the halfway vector, Blinn-Phong) and a `Shininess`.
- Example: the duck is drawn with `AmbientDiffuseSpecularMaterial` and the new
  `Assets/duck_texture.png`; the light is set in `Initialize`.
- New (pull request #1, thanks to Linus Parbel): `LitTextureMaterial` – texture with Phong
  lighting (reflection vector), plus `monkey.obj`, `monkey-smooth.obj` and `monkey.png`.
  It uses the directional light (`uLightDirection`) instead of the former `uLightPosition`.
- **Breaking:** `PhongMaterial` was removed, use `AmbientDiffuseSpecularMaterial`
  (it needs a texture).
- **Breaking:** `OpenGlRenderer.LightPosition` and the `uLightPosition` uniform were
  removed, use `OpenGlRenderer.DirectionalLight`.

## lecture-03

First tagged state of the engine.

- `Application` base class with `Initialize`, `FixedUpdate`, `Update`, `Render`, `Shutdown`
- Geometry: `Vertex`, `MeshData`, `Primitives.CreateCube`, `ObjLoader` (.obj files)
- OpenGL: `Mesh`, `Texture`, `ShaderProgram`, `ShaderSource`, `OpenGlRenderer`
- Materials: `UnlitTexture`, `WaveDistortion`, `ReflectionMapping`, `Phong`
- Example: own material in the application project (`Example/Materials/NormalColor`)
- `ShaderSource` also finds embedded shaders when the project's root namespace
  differs from the code's namespace (e.g. after copying `Example` to `MyGame`)
