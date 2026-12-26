# Painting

An experiment: post-processing that makes the image of the engine look painted, in oil or watercolor.

```
dotnet run --project Example                                                   (key V switches the style, in all three)
dotnet run --project Racing -- --track city --evening --style watercolor
dotnet run --project SceneViewer -- Example/Assets/steampunk.scene.json --style oil
```

In your own program:

```csharp
var painting = new PaintingEffect(renderer) { Style = PaintingStyle.Oil, Camera = camera };
deferred.ImageEffect = painting;        // null = off; EndFrame() draws it
```

Normal, oil and watercolor: [coast](Pictures/coast.jpg), [city](Pictures/city.jpg),
[canyon](Pictures/canyon.jpg), [steampunk](Pictures/steampunk.jpg).

## How it works

| Pass | Style | |
|---|---|---|
| `painting_noise` | both | random pattern, calculated from the world position in the G-buffer |
| `structure_tensor`, `blur` | both | direction of the brush: along the edges, on plain areas along the surface |
| `kuwahara` | both | areas of paint with sharp edges |
| `oil_strokes` | oil | traces of the brush hairs along the direction, and the height of the paint |
| `oil_light` | oil | light on the thick paint, canvas |
| `watercolor_wash` | watercolor | a few steps of brightness |
| `watercolor_edges`, `blur` | watercolor | borders of the areas, from normal, position and color |
| `watercolor` | watercolor | pigment on paper: wobbly and dark borders, paper grain, white paper |

## In motion

- The pattern moves with the surfaces, not with the screen. Its size changes in steps of 2 with the distance.
- Moving objects need an entry in `MovingObjects`, otherwise the pattern flows over them.
- What moves by more than 8 to 50 pixels per frame loses the pattern, it would only flicker. A fast road is
  therefore plain; a single screenshot does not show this, `--frames 4` does.
- Paper and canvas are fixed to the screen on purpose: they are the sheet, not the world.

Measured from one frame to the next in `Racing` at full speed: difference in brightness (0 to 255) after following
the movement of the surfaces. Smaller = calmer; the last column is the same effect with a pattern fixed to the screen.

| | normal | oil | watercolor | fixed oil / watercolor |
|---|---|---|---|---|
| coast | 0.9 | 4.5 | 5.7 | 7.0 / 7.0 |
| city | 1.0 | 3.3 | 6.4 | 6.0 / 7.8 |

## Time per frame

GeForce RTX 4060, 1920x1080, `Racing --benchmark 500`: about 3.5 ms for each style.

| | normal | oil | watercolor |
|---|---|---|---|
| coast | 4.2 ms (237 fps) | 7.6 ms (132 fps) | 7.7 ms (129 fps) |
| city, evening | 6.2 ms (160 fps) | 9.6 ms (104 fps) | 9.8 ms (102 fps) |

## What is missing

Every pixel is still calculated on its own: strokes never reach over the outline of an object, and they have no
beginning and no end. For that, real strokes are needed: many small textured quads on the surfaces.
