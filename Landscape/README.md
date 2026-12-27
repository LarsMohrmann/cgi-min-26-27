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
- **Mirror image** (`LandscapeWindow.Render`, `water.frag.glsl`): the scene is drawn a second time, by a camera that is as
  far below the water as the real one is above it, with its own `DeferredRendering` in half the size. The water reads
  this image; the flatter the view, the more it mirrors (Fresnel). Waves shift the image a little.
- **Haze**: `DeferredRendering.DrawFog` in the color of the sky makes distant mountains paler.

## Time per frame

GeForce RTX 4060, 1920x1080, `--benchmark 200`: normal 6.5 ms (154 fps), oil 9.5 ms (105 fps), watercolor 9.9 ms
(101 fps), brush strokes 12.6 ms (79 fps).

## Still missing

Trees, bushes and stones. All tiles are equally fine, near and far (no level of detail).
