# CGI-MIN 26/27

A small starting point for computer graphics with C# and OpenTK: deferred
rendering with physically based lighting (PBR, Cook-Torrance BRDF), image based
lighting from HDR panoramas, bloom, tone mapping and FXAA, a scene graph with an
octree for frustum culling and a mouse camera. The example shows a steampunk gun and
spheres with different materials in three environments. The engine also
contains forward materials for plain texturing, wave distortion, reflection
mapping, Blinn-Phong lighting, normal mapping, cube mapping and transparency.

## Structure

- `Engine/Application.cs` is the base class for a program. It separates logic
  and drawing, similar to Unity (see below).
- `Engine/Camera.cs` describes a view by position, target and projection.
  Multiple camera instances can exist independently of each other.
  `Engine/MouseCamera.cs` steers a camera with mouse and keyboard (right mouse
  button + mouse = look around, WASD = move, Q/E = down/up, Shift = faster),
  `Engine/FlyCamera.cs` with the keyboard only (arrow keys, W/S).
- `Engine/Frustum.cs` contains the six clipping planes of a camera's view frustum
  (Hessian normal form), the sphere-in-frustum test for frustum culling and the
  box-in-frustum test for the octree; `renderer.GetFrustum(camera)` creates it with
  the current aspect ratio.
- `Engine/Scenes/` contains the scene graph: `SceneNode` (name, optional mesh and
  material, position, rotation, scale relative to the parent, children, world
  matrix), `Scene` (root node, `Update()` calculates all world matrices,
  `CollectVisible` fills a `RenderList`, `BuildOctree` sorts the static nodes into an
  octree), `RenderList` (visible opaque nodes and transparent nodes sorted from back
  to front) and `Octree<T>` (spatial index: elements are sorted by their bounding
  sphere into areas; the query skips every area outside the frustum).
- `Engine/Materials/` contains the abstract base class `Material` and one
  subfolder per material type with its class and GLSL files: `UnlitTexture/`
  (texture without lighting), `WaveDistortion/` (texture without lighting,
  vertices displaced by a sine wave; the phase `Wobble` is increased in `Update`),
  `ReflectionMapping/` (texture coordinates calculated from the normal in view
  space, so an environment texture appears reflected on the surface) and
  `AmbientDiffuseSpecular/` (texture lit by a directional light: ambient, diffuse
  and specular with the halfway vector, Blinn-Phong), `NormalMapping/` (like
  AmbientDiffuseSpecular, but the normal of every pixel comes from a normal map in
  tangent space), `CubeReflection/` (mirror: the reflected view direction picks
  the color from a cube map), `NormalMappingCubeSpecular/` (normal mapping with
  the cube map reflection as specular part) and `LitTexture/` (texture with Phong
  lighting using the reflection vector, contributed by a student),
  `TransparentTexture/` (texture with an alpha value, without lighting) and
  `TransparentLitTexture/` (texture with an alpha value, lit by the directional
  light). Every material has a `BlendMode` (`Opaque`, `AlphaBlend`, `Additive`); for
  transparent materials the renderer enables blending and disables depth writes.
  The shaders are embedded into `Engine.dll` as `EmbeddedResource`.
- `Engine/Deferred/` contains deferred rendering with physically based lighting:
  `GBuffer` (framebuffer with four textures: color, world position, normal,
  metalness + roughness + ambient occlusion, and a depth buffer), `LightBuffer`
  (16-bit float texture in which the light passes add up the light, HDR) and
  `DeferredRendering` (geometry pass into the G-buffer; light pass into the light
  buffer: the directional light and the environment light (IBL, also draws the sky)
  on a fullscreen quad, every point light on a sphere and every spotlight on a cone as light volume, all added with
  additive blending; `ToneMapToScreen()` with bloom (a chain of smaller and smaller
  textures, as in Unity and Unreal), tone mapping (`ToneMappingOperator`: Reinhard,
  Exposure, ACES) and gamma correction; `BeginTransparentPass()` copies the depth
  buffer for transparent objects drawn afterwards; `EndFrame()` applies FXAA if
  `Fxaa` is switched on). The matching materials are in `Engine/Materials/Deferred/`:
  `GBufferMaterial` (color texture, normal map, `Roughness` and `Metalness`, or an
  optional `MaskMap` in the format of Unity's standard materials: red = metalness,
  green = ambient occlusion, alpha = smoothness) and the internal light pass and post
  processing materials.
- `Engine/Lighting/EnvironmentMap.cs` loads an HDR panorama (`.hdr`) and calculates
  the maps for image based lighting on the GPU (`Engine/Materials/ImageBasedLighting/`):
  the panorama as cube map, the diffuse irradiance (Riemann sum over the hemisphere),
  the specular map with one roughness per mip level (GGX importance sampling) and the
  BRDF lookup texture. `SunDirection` is the direction of the brightest point of the
  panorama, e.g. for a matching `DirectionalLight`.
- `Engine/Geometry/` contains geometry in main memory, without OpenGL: `Vertex`
  (position, normal, texture coordinate, tangent, bitangent), `MeshData` (vertices
  and triangle indices; it calculates the tangents and bitangents from positions
  and UVs and averages them at shared vertices, plus a bounding radius for
  frustum culling) and `Primitives` (`CreateCube()`, `CreateFullscreenQuad()`, `CreateSphere()`). `Loaders/ObjLoader` reads the
  geometry from Wavefront .obj files (`v`, `vt`, `vn`, `f`, including polygons and
  faces without UVs or normals) and also returns `MeshData`; `.mtl` files are ignored.
- `Engine/OpenGL/` contains `Mesh` (vertex and index buffer on the GPU),
  `Texture` (image as RGBA texture, loaded with StbImageSharp, an HDR image with
  `Texture.FromHdrFile`, or a single color with `Texture.FromColor`; `Texture.MaxAnisotropy` keeps floors
  sharp at a flat angle, 1 = off for slow graphics cards), `CubeTexture`
  (cube map from six images), `ShaderSource`
  (where a shader comes from), `ShaderProgram` (GLSL compilation and uniforms) and
  `OpenGlRenderer` (OpenGL state, shader management and draw call).
- `Engine/UI/` contains 2D drawing on top of the 3D image: `Canvas` (UI surface in
  canvas units instead of pixels, like Unity's Canvas Scaler: by default always 1080
  units high, the width follows the aspect ratio), `UiRect` and `Anchor` (position
  relative to the parent with anchors and offsets, like Unity's RectTransform),
  `SpriteBatch` (collects textured quads and draws them with few draw calls:
  sprites, `NineSlice` graphics and text), `Font` (TrueType font loaded with
  StbTrueTypeSharp into a signed distance field atlas; text stays sharp at every
  size, `TextStyle` adds outline and shadow) and `Ui` (immediate mode UI: panels,
  labels, buttons, toggles, sliders; built in `Update`, drawn in `Render`).
- `Engine.Physics/` (optional) contains `PhysicsWorld`: rigid body physics for scene nodes with
  the library BepuPhysics 2 (see "Physics").
- `Engine.Gltf/` (optional) loads 3D models with their materials from `.glb` and `.gltf` files
  (see "glTF models").
- `Engine.AI/` (optional, the engine does not need it) lets an AI agent or a script look
  at a program: `Screenshot` saves the image as PNG, `SceneDump` describes the scene as
  JSON (nodes, materials, lights, camera and the pixel at which every node is),
  `AgentOptions` reads the command line options for both (see "Looking at the scene
  without a window"). `SceneFile` reads, checks and writes scenes as JSON, `SceneBuilder`
  makes a `Scene` out of them (see "Scenes as JSON files").
- `SceneViewer/` (optional) shows a scene file and loads it again whenever it changes.
- `SceneServer/` (optional) is an MCP server: AI assistants build and look at scenes with it.
- `Example/` is the executable OpenTK application and references `Engine`, `Engine.AI` and `Painting`
  (key V: normal, oil, watercolor, brushstrokes, finebrushstrokes).
  Images and other files in `Example/Assets/` are copied next to the application
  during the build.
- `Racing/` is a small racing game in low-poly style (see its [README](Racing/README.md)).
- `Landscape/` (optional) is a mountain lake with calculated terrain (see its [README](Landscape/README.md)).
- `Village/` (optional) is a village at a river to walk around in (see its [README](Village/README.md)).
- `Painting/` (optional) makes the image look painted: oil, watercolor or single brush strokes (see its [README](Painting/README.md)).
- `CgiMin.sln` loads all projects together.

The example shows image based lighting, bloom and FXAA: a steampunk gun and five
spheres (gold, rusted metal, chrome, sci-fi panels, red plastic) on a stone floor. The
gun, the rusted metal, the sci-fi panels and the floor use mask maps. Three HDR
panoramas from polyhaven.com (CC0) can be switched: a sunset in Venice (with a
directional light from the direction of the sun), Shanghai at night and a photo
studio. Three colored point lights circle around the gun. In `Update` the world
matrices are calculated and the visible nodes are collected in a render list;
`Render` only draws them:

```csharp
_scene.Update();                                   // in Update: world matrices
_scene.CollectVisible(frustum, camera.Position, _renderList);

_deferred.BeginGeometryPass();                     // in Render: 1. geometry pass
foreach (SceneNode node in _renderList.Opaque)
    _renderer.Draw(node, camera);
_deferred.DrawEnvironmentLight(environment, camera); // 2. light pass into the light buffer (HDR)
_deferred.DrawDirectionalLight(camera);
foreach (PointLight light in _visibleLights)
    _deferred.DrawPointLight(light, camera);          // DrawSpotLight for a SpotLight
_deferred.ToneMapToScreen();                       // 3. bloom, tone mapping + gamma
_deferred.BeginTransparentPass();                  // 4. transparent objects, back to front
foreach (SceneNode node in _renderList.Transparent)
    _renderer.Draw(node, camera);
_deferred.EndFrame();                              // 5. FXAA onto the screen
```

With PBR the light colors are the "radiance": values greater than 1 are allowed, the
tone mapping brings the result into the range of the screen. Textures are stored in
sRGB; the light pass converts the albedo into linear values, and the gamma correction
converts the result back. The environment light replaces the ambient light.

Keys: right mouse button + mouse = look around, WASD = move, Q/E = down/up,
Shift = faster, N = next environment, I = environment light on/off, B = bloom on/off,
M = tone mapping operator, T = tone mapping on/off, G = gamma correction on/off,
F = FXAA on/off, Page up/down = exposure, 1 = final image, 2/3/4/5 = color, normal,
position and material texture of the G-buffer, Escape = quit. The PBR spheres of
lecture 9 are still available in the tag `lecture-09`, the scene graph and octree
example in `lecture-08`, the example of lecture 7 in `lecture-07`, the forward
rendering example in `lecture-06`.
A single mesh can still be drawn with
`renderer.Draw(mesh, material, modelMatrix, camera)`; the camera is not a global
static class, and materials and cameras do not draw themselves.

A material only holds surface values and refers to its `ShaderSource`. It only
references textures; whoever created a texture has to dispose of it. The renderer
compiles each material shader once on the first `Draw` and releases it in
`Dispose`. The renderer sets `uModel`, `uView`, `uProjection`, `uCameraPosition`
and the light uniforms only if the shader uses them (a fullscreen quad needs no
matrices).

The light of the scene is a `DirectionalLight` (`Engine/Lighting/`): a direction
towards the light and an ambient, diffuse and specular color. It is set on the
renderer (`renderer.DirectionalLight = …`), and the renderer passes it as
`uLightDirection`, `uLightAmbientColor`, `uLightDiffuseColor` and
`uLightSpecularColor` to every shader that uses these uniforms.

## Frame sequence

A program derives from `Engine.Application` and only overrides these methods:

| Method | When | What for |
|---|---|---|
| `Initialize()` | once at startup | create renderer, meshes, materials |
| `FramebufferResized(width, height)` | after `Initialize` and on resize | adjust the viewport |
| `FixedUpdate(fixedDeltaTime)` | 0…n times per frame, fixed time step `FixedDeltaTime` (default 1/50 s) | physics, simulation |
| `Update(deltaTime)` | once per frame | animation, input, game logic |
| `Render()` | once per frame, after `Update` | drawing only |
| `Shutdown()` | once on exit | release GPU resources |

`Paused = true` stops the time: `FixedUpdate` is not called and `Update` gets a `deltaTime` of 0.
`Step(n)` then moves it forward by exactly `n` steps of `FixedDeltaTime`, one per frame. What has
to work during a pause (e.g. the camera) uses `UnscaledDeltaTime`. In the example: P = pause,
. = one step.

`Render()` deliberately receives no time: everything that moves is calculated in
`Update` or `FixedUpdate`, and `Render` only draws it. The OpenTK callbacks
(`OnUpdateFrame`, `OnRenderFrame`, etc.) are sealed. If `FixedUpdate` would have
to catch up more than five steps after a stutter, the remaining time is discarded.

## Running

Requirements: .NET 10 SDK, a graphics driver supporting OpenGL 3.3 and NuGet
access for the first build.

```powershell
dotnet build CgiMin.sln
dotnet run --project Example/Example.csproj
```

In Visual Studio Code, open the **repository folder** and confirm that you trust
it. `Ctrl+Shift+B` builds both projects; `F5` with the configuration
"Example (OpenTK)" starts the example. `Engine` is a library and is not run on
its own.

## Looking at the scene without a window

For AI agents, scripts and tests the example can capture a frame without a visible window:

```
dotnet run --project Example -- --screenshot out.png --dump scene.json
dotnet run --project Example -- --screenshot normals.png --view normal --no-ui
```

`--view` is `final`, `color`, `normal`, `position`, `material` or `emission`, `--size
1920x1080` sets the image size, `--time 2.5` captures the moment 2.5 seconds after the start
and `--dump -` writes the JSON to the console. In the dump, `screen` is the pixel of the screenshot at which the center
of a node is; `inFrustum` means that the node is in the view, but it can still be hidden
behind another one.

The time does not run in real time here, but in fixed steps (`Application.Step`): the same
command always leads to the same image on the same computer. Another graphics card or driver
can calculate single pixels slightly differently.

## glTF models

glTF (`.glb`, `.gltf`) is the common exchange format of Blender, of asset shops and of AI model
generators. Unlike `.obj`, it contains the materials and images. Add a reference to `Engine.Gltf`, then:

```csharp
_lantern = GltfModel.Load(Asset("lantern.glb")).Upload();      // Initialize
_scene.Add(_lantern.CreateNode("Lantern"));                    // as often as you like
_lantern.Dispose();                                            // Shutdown
```

In a scene file: `{ "name": "Lantern", "mesh": "lantern.glb" }`, without material. Supported are
color, normal map, metalness, roughness, ambient occlusion and emission with PNG and JPEG images.
Not supported are animations, skeletons, transparency and compressed geometry (Draco);
`GltfModel.Warnings` says what was left out.

## Physics

`Engine.Physics` also works without scene files. Add a reference to the project, then:

```csharp
_physics.AddFixed(floor, new Collider.Box(new Vector3(20, 1, 20)) { Offset = new Vector3(0, -0.5f, 0) });
_physics.AddDynamic(ball, new Collider.Sphere(0.5f), mass: 2, bounciness: 0.6f);
_physics.AddMoved(elevator, new Collider.Box(new Vector3(2, 0.2f, 2)));   // you move it, it pushes others

protected override void FixedUpdate(float fixedDeltaTime)
{
    _physics.Step(fixedDeltaTime);
    _physics.ApplyPoses();      // writes position and rotation into the dynamic nodes
}
```

`_physics` is a `PhysicsWorld`; call `Dispose` at the end. The nodes must hang directly below the root
of the scene. Collider sizes include the scale of the node. `Collider.ConvexHull` takes the points
of any mesh, `Collider.Triangles` its exact triangles (only for objects that are not dynamic).

## Scenes as JSON files

A scene can also be described in a file instead of in code; `Example/Assets/steampunk.scene.json`
is the scene of the example:

```json
{
  "$schema": "scene.schema.json",
  "environment": "venice_sunset_2k.hdr",
  "directionalLight": { "color": [2, 1.6, 1.2] },
  "materials": {
    "gold": { "color": [1, 0.76, 0.33], "metalness": 1, "roughness": 0.2 },
    "rusted": { "file": "rusted.material.json" }
  },
  "nodes": [
    { "name": "Ball", "mesh": "sphere", "material": "gold", "position": [0, 1, 0] },
    { "name": "Gun", "mesh": "steampunk_gun.obj", "material": "rusted", "rotationDegrees": [0, 45, 0] },
    { "name": "Lantern", "mesh": "lantern.glb", "position": [2, 0, 0] }
  ]
}
```

```
dotnet run --project SceneViewer -- Example/Assets/steampunk.scene.json
dotnet run --project SceneViewer -- Example/Assets/steampunk.scene.json --check
dotnet run --project SceneViewer -- Example/Assets/steampunk.scene.json --screenshot out.png
```

- The first command opens a window. Save the scene file, a material file or an image, and the
  change appears immediately. If the file has an error, the last working scene stays and the
  message is shown.
- Nodes can move: `"spin": { "degreesPerSecond": [0, 45, 0] }` turns a node, `"move": { "points":
  [[0, 3, 0]], "speed": 1 }` moves it along a path, `"light": { "color": [5, 3, 1] }` attaches a
  point light and `"body": { "type": "Dynamic", "mass": 2 }` hands it over to the physics.
  `Example/Assets/physics.scene.json` shows all of them. In the viewer, R restarts, P pauses and
  . moves the time by one step; `--time 3` captures the state after three seconds.
- `Example/Assets/spotlights.scene.json` shows spotlights with soft and hard edges (`"spotLights"`).
- `--check` only checks the file, without graphics, and lists all problems.
- All options of the section above work as well (`--screenshot`, `--dump`, `--view`, ...).
- File names are relative to the folder of the scene file.
- `scene.schema.json` describes the format. Editors like VS Code use it for completion and
  explanations. It is generated from the classes in `Engine.AI/SceneData.cs`; after a change
  there, write it again with `SceneViewer --schema Example/Assets/scene.schema.json`.

In your own program: `new SceneBuilder().Build(SceneFile.Load(path))` gives you the `Scene`, the
lights and the environment, `new SceneSimulation(scene)` moves it (`Advance(deltaTime)`).

## Building scenes with an AI assistant

`SceneServer` offers the scene files to AI assistants as tools, over the Model Context Protocol
(MCP). The assistant works in a loop: change something, look at the image, correct it.

| Tool | What it does |
|---|---|
| `list_assets`, `get_format` | which files (meshes with their size) and properties can be used |
| `open_scene`, `get_scene` | open or create a scene file, read it |
| `set_scene`, `set_material`, `set_node` | change properties, create materials and objects |
| `remove_node`, `remove_material` | remove something |
| `screenshot` | image of the scene, also as G-buffer view or from another camera position |
| `dump_scene` | the drawn scene as JSON, with the pixel at which every node is |
| `simulate` | where every moving node is over time (movement and physics) |

Claude Code finds the server through the file `.mcp.json` in this folder and asks whether it may
use it. Build the solution first:

```
dotnet build
claude
> Build a small exhibition with three spheres in evening light.
```

`Example/Assets/exhibition.scene.json` was built this way. While an assistant is connected, the server
is running and Windows locks its files: close the assistant before the next `dotnet build`.

Other assistants start the same command: `dotnet run --no-build --project SceneServer --
Example/Assets`. To watch the assistant, open the scene in the `SceneViewer` at the same time:
every change is saved in the scene file and appears there.

The assistant can only read and change scenes inside the given folder, there is no tool for running
code, and a change that would break the scene is refused with an explanation. Changes are
saved immediately and there is no undo, so commit your scene before.

## Tests

```
dotnet test Tests
```

The tests check the scene files, the physics (with values that can be calculated by hand) and the
images: they draw the example scenes and compare them with the ones in `Tests/References`. If a
difference is intended, set the environment variable `UPDATE_REFERENCES=1`, run the tests once and
look at the new images before committing them. The references come from one computer; if your graphics
card draws clearly different pixels, the image tests can fail although nothing is broken.

## Your own project

Do not work in the course repository. Clone it once, keep it as `upstream` and
push your work to your own Git repository:

```bash
git clone https://github.com/LarsMohrmann/cgi-min-26-27.git MyGame
cd MyGame
git remote rename origin upstream
git remote add origin https://github.com/<your-name>/<your-game>.git
git push -u origin main
```

Create your game as a copy of the example and leave `Example/` unchanged:

1. Copy the folder `Example/` to `MyGame/` and rename `Example.csproj` to `MyGame.csproj`.
2. Add it to the solution: `dotnet sln CgiMin.sln add MyGame/MyGame.csproj`
3. Run it: `dotnet run --project MyGame` (for `F5`, change the path in
   `.vscode/launch.json` to `MyGame/bin/Debug/net10.0/MyGame.dll`).

### Engine updates

The engine grows with every lecture. Each lecture state is tagged (`lecture-03`,
`lecture-04`, …), see [CHANGELOG.md](CHANGELOG.md). Update to a tagged state on
purpose, not just to the newest commit:

```bash
git fetch upstream --tags
git merge --no-edit lecture-03
```

Treat `Engine/` as read-only: if you do not change engine files, updates merge
without conflicts. Extend the engine in your own project instead. For example,
write your own material like `Example/Materials/NormalColor`: derive from
`Engine.Materials.Material`, put the `.glsl` files next to the class and embed
them with `<EmbeddedResource Include="Materials\**\*.glsl" />` in your `.csproj`.

Want to add something to the engine itself? Contributions are welcome as pull
requests, see [CONTRIBUTING.md](CONTRIBUTING.md).

## License

The code is licensed under the [MIT License](LICENSE). The font
`Example/Assets/fonts/Roboto-Regular.ttf` is licensed under the Apache License 2.0
(see `Example/Assets/fonts/NOTICE.txt`).
