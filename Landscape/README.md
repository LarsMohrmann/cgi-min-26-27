# Landscape

A mountain lake as an example for terrain, and a motif for the painted styles of `Painting`.

```
dotnet run --project Landscape                                    (a ride along the shore; key C = steer yourself)
dotnet run --project Landscape -- --style watercolor --evening
```

| Key | |
|---|---|
| V | normal / oil / watercolor / brushstrokes |
| N | day / evening |
| C | ride along the shore or steer yourself: right mouse button + mouse, WASD, Q/E, Shift = faster |
| Tab | text on/off |
| Escape | quit |

Normal, oil, watercolor and brush strokes: [day](Pictures/day.jpg), [evening](Pictures/evening.jpg).

## How it works

- **Height** (`Noise.cs`, `Terrain.Height`): no file, everything is calculated. Large hills with smaller hills on them
  make the meadows; `1 - |noise|` makes the sharp ridges of the mountains. The lake is an ellipse, noise bends its shore.
- **Tiles** (`Terrain`): 20 x 20 tiles of 128 meters. The scene only draws the tiles in view (frustum culling).
- **Material** (`terrain.frag.glsl`): no textures. Steep ground is rock, high ground is snow, near the water is gravel,
  everything else is grass. Noise makes the borders irregular.
- **Plants** (`PlantShapes.cs`, `Plants.cs`): the shapes are built from cones and round lumps. For every tile there is one
  mesh per kind with the places of all its plants (`new Mesh(data, instances)`), drawn with one call ("instancing").
  Rules decide what grows where: no tree on a steep wall, above the tree line, or in the way of the view over the lake;
  noise makes forests and clearings; broadleaf trees only grow low in the valley.
- **Mirror image** (`LandscapeWindow.Render`, `water.frag.glsl`): the scene is drawn a second time, by a camera that is as
  far below the water as the real one is above it, with its own `DeferredRendering` in half the size. The water reads
  this image; the flatter the view, the more it mirrors (Fresnel). Waves shift the image a little.
- **Clouds** (`clouds.frag.glsl`): no geometry either. For every pixel of the sky the shader walks through a layer of
  air in 48 steps ("ray marching") and asks 3D noise how dense the cloud is. Two more samples towards the sun make the
  shaded side. The pass is drawn with `DeferredRendering.DrawFullscreen`, also into the mirror image.
- **Haze**: `DeferredRendering.DrawFog` in the color of the sky makes distant mountains paler.

## Time per frame

GeForce RTX 4060, 1920x1080, `--benchmark 200`: normal 11.3 ms (88 fps), oil 14.6 ms (68 fps), watercolor 14.9 ms
(67 fps), brush strokes 17.9 ms (56 fps).

## Still missing

The clouds cast no shadows on the ground. Tiles and trees are equally fine, near and far (no level of detail). The camera can fly through trees.
