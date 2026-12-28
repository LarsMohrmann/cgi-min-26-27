# Landscape

A mountain lake as an example for terrain, and a motif for the painted styles of `Painting`.

```
dotnet run --project Landscape                                    (a ride along the shore; key C = walk yourself)
dotnet run --project Landscape -- --walk --style finebrushstrokes
dotnet run --project Landscape -- --style watercolor --evening
```

| Key | |
|---|---|
| V | normal / oil / watercolor / brushstrokes / finebrushstrokes |
| R | vignette (darker corners) for oil and brush strokes on/off (option `--no-vignette`) |
| N | day / afternoon / evening / night / storm (option `--time-of-day NAME`) |
| G | lake / people around the campfire (option `--group`) / door of a hut (option `--hut`) |
| F | people with or without faces (option `--no-faces`) |
| C | ride along the shore / walk (option `--walk`): mouse, WASD, Shift = faster / fly: right mouse button + mouse, WASD, Q/E, Shift = faster |
| Tab | text on/off |
| Escape | quit |

Normal, oil, watercolor and brush strokes: [day](Pictures/day.jpg), [evening](Pictures/evening.jpg),
[meadow](Pictures/meadow.jpg), [people around the fire](Pictures/people.jpg).
[Huts](Pictures/huts.jpg) from outside and inside, normal and with fine brush strokes.
[Walking](Pictures/walk.jpg) at the height of the eyes. [Afternoon, night and storm](Pictures/moods.jpg).
Brush strokes and fine brush strokes: [comparison](Pictures/fine_brushstrokes.jpg).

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
- **Grass** (`Grass.cs`, `grass.vert.glsl`): patches of 16 x 16 meters with 2800 tufts each, only around the camera. New
  ones are made in front of it, old ones are removed behind it. The vertex shader gives a tuft the color of the ground,
  lets the wind bend it and makes it smaller in the distance, so that no patch appears suddenly.
  With brush strokes the grass is left out: blades are smaller than a stroke and would only flicker.
- **People** (`FigureShapes.cs`, `People.cs`): tubes and balls. The head is a ball whose surface is pushed in and out for
  nose, eye sockets and chin; hair, beard, hood and helmet are shells around it. They do not move.
- **Huts** (`HutShapes.cs`, `Huts.cs`): boxes and cylinders. The walls are built around the holes for door and windows;
  the patterns of wood, straw and stone are calculated in `hut.frag.glsl`. Surfaces in the room get only a little light of
  the sky, more of it near the door: this is stored in the vertices.
- **Light in the huts** (`hutlight.frag.glsl`): point lights of the engine have no shadows and would shine through the
  walls. This light knows the room as a box and calculates for every pixel where the line to the fire passes the wall.
  It only arrives if a door or a window is there. The furniture casts no shadows.
- **Walking** (`Walker.cs`, `Obstacles.cs`): seen from above, a person is a circle and every obstacle a rectangle with round
  corners; a tree is a rectangle of size 0. If they overlap, the obstacle pushes the person away to the nearest side.
  So one slides along a wall instead of sticking to it. Deep water and steep slopes only allow the way along them. The
  height of the eyes follows the ground or the floor of a hut.
- **Mirror image** (`LandscapeWindow.Render`, `water.frag.glsl`): the scene is drawn a second time, by a camera that is as
  far below the water as the real one is above it, with its own `DeferredRendering` in half the size. The water reads
  this image; the flatter the view, the more it mirrors (Fresnel). Waves shift the image a little.
- **Flat clouds** (`flatclouds.frag.glsl`), the normal case: a pattern of noise on a flat layer in 1200 meters. One place per
  pixel, one more towards the sun for the shaded side. Below painted strokes hardly anybody misses the depth.
- **Volumetric clouds** (`clouds.frag.glsl`, option `--volumetric-clouds`): no geometry either. For every pixel of the sky the shader walks through a layer of
  air in 48 steps ("ray marching") and asks 3D noise how dense the cloud is. Two more samples towards the sun make the
  shaded side. The pass is drawn with `DeferredRendering.DrawFullscreen`, also into the mirror image.
- **Shadows of the clouds**: the same shader, the other way round: how much cloud is between this place and the sun?
- **Time of day** (`LandscapeWindow.Moods`): only numbers change: sky, color and direction of the sun or moon, haze, clouds.
- **Storm** (`Lightning.cs`, `lightning.frag.glsl`): the clouds close, and every 9 seconds lightning strikes at a random moment.
  The line is noise that moves it sideways. For a moment lightning replaces the moon as directional light, so all shadows
  fall away from it. There is no rain: drops are smaller than a brush stroke, like the grass. There are never more than
  two flashes shortly after each other, because fast flickering is dangerous for some people.
- **Haze**: `DeferredRendering.DrawFog` in the color of the sky makes distant mountains paler.

## How much detail does a person need?

[With and without a face](Pictures/faces.jpg) from 2, 6 and 15 meters (field of view 50 degrees, 1920x1080). The head is
about 120, 45 and 18 pixels high. From 15 meters the face makes no difference, clothes and outline do. From 6 meters it is
noticed without the painted look, hardly in watercolor and not with brush strokes. From 2 meters it is needed always.

## Time per frame

GeForce RTX 4060, 1920x1080, `--benchmark 200`: without huts: normal 13.3 ms (75 fps), oil 16.6 ms (60 fps), watercolor 17.0 ms
(59 fps), brush strokes 19.1 ms (52 fps, without grass), fine brush strokes 20.8 ms
(48 fps). With the huts: normal 13.9 ms (72 fps), fine brush strokes 20.2 ms (50 fps).
These values are with volumetric clouds. With flat clouds and huts: normal 11.2 ms (89 fps), fine brush strokes 17.1 ms (58 fps).

## Still missing

There is no sound. The volumetric clouds do not close in a storm. The people have no animation. The grass casts no shadows and is missing in the mirror
image. Tiles and trees are equally fine, near and far (no level of detail). While walking, trees and walls stop one, but one
cannot jump, and doors do not move.
