# Painting

An experiment: post-processing that makes the image of the engine look painted: in oil, in watercolor, or with thousands
of single brush strokes.

```
dotnet run --project Example                                                   (key V switches the style, in all three)
dotnet run --project Racing -- --track coast --style brushstrokes
dotnet run --project Racing -- --track city --evening --style watercolor
dotnet run --project SceneViewer -- Example/Assets/steampunk.scene.json --style oil
```

In your own program:

```csharp
var painting = new PaintingEffect(renderer) { Style = PaintingStyle.Oil, Camera = camera };
deferred.ImageEffect = painting;        // null = off; EndFrame() draws it
```

Normal, oil, watercolor and brush strokes: [coast](Pictures/coast.jpg), [city](Pictures/city.jpg),
[canyon](Pictures/canyon.jpg), [steampunk](Pictures/steampunk.jpg).

## How it works

| Pass | Style | |
|---|---|---|
| `steady` | fine brush strokes | mixes the image with the last frame, before all other passes |
| `painting_noise` | all | random pattern, calculated from the world position in the G-buffer |
| `structure_tensor`, `blur` | all | direction of the brush: along the edges, on plain areas along the surface |
| `kuwahara` | all | areas of paint with sharp edges |
| `oil_strokes` | oil | traces of the brush hairs along the direction, and the height of the paint |
| `oil_light` | oil, brush strokes | light on the thick paint, canvas |
| `watercolor_wash` | watercolor | a few steps of brightness |
| `watercolor_edges`, `blur` | watercolor | borders of the areas, from normal, position and color |
| `watercolor` | watercolor | pigment on paper: wobbly and dark borders, paper grain, white paper |
| `underpainting` | brush strokes | thin first layer of paint |
| `brushstroke` | brush strokes | the strokes, no fullscreen pass but real triangles |

### Brush strokes

Oil and watercolor calculate every pixel on its own. In the style `Brushstrokes`, every stroke is a bent strip of
triangles with a beginning and an end, one color and its own hairs. It can reach over the outline of an object.

- **Where?** The surfaces of the world are divided into cells, each with one stroke at a random place. A grid of points
  looks into the G-buffer to find the visible cells. The scene needs no preparation.
- **What does it look like?** It takes the color of the image at its center, follows the direction of the structure
  tensor and is lifted where the color changes.
- **In which order?** Three layers, from the broad brush to the fine one; the fine ones only paint details. Within a
  layer the order is random, but always the same. The depth buffer sorts by this order instead of the distance.
- **Too fast for the eye?** On a road below a fast car, strokes fixed to the screen take over that point in the
  direction of the movement: along a stroke, nobody sees it sliding. This looks like speed; for a game where one
  walks, `SpeedStrokes = false` turns it off.
- **What about dark or hazy places?** Contrast counts in relation to the brightness, and outlines also come from the distances in the
  G-buffer. Otherwise the brush would paint across the edge of a wall into the forest behind it at night.

`PaintingEffect.Brushes` sets the sizes of the brushes. The style `FineBrushstrokes` is the same with brushes of about
70 % of the size (`FineBrushes`): figures and small things are easier to recognize, but there are about twice as many strokes.

Things smaller than a stroke, especially moving ones like blades of grass, only flicker. Better leave them out of the
scene (`HasBrushstrokes` tells when), as `Landscape` does with its grass.

### Vignette

`PaintingEffect.Vignette` makes the corners darker, for oil and brush strokes: 0 = not at all (normal case), 0.55 in
`Landscape`. So the border of the screen cuts the painting less hard.

### Old paper

`PaintingEffect.WatercolorPaperAge` makes the paper of the watercolor yellow, with cloudy patches and brown borders: 0 = white (normal
case), 0.85 in `Village`.

## In motion

- The pattern moves with the surfaces, not with the screen. Its size changes in steps of 2 with the distance.
- Moving objects need an entry in `MovingObjects`, otherwise the pattern flows over them.
- Oil and watercolor: what moves by more than 8 to 50 pixels per frame loses the pattern, it would only flicker.
  A fast road is therefore plain; a single screenshot does not show this, `--frames 4` does.
- Paper and canvas are fixed to the screen on purpose: they are the sheet, not the world.

Measured from one frame to the next in `Racing` at full speed: difference in brightness (0 to 255) after following
the movement of the surfaces. Smaller = calmer; the last column is the same effect with a pattern fixed to the screen.

| | normal | oil | watercolor | brush strokes | fixed oil / watercolor |
|---|---|---|---|---|---|
| coast | 0.9 | 4.5 | 5.7 | 10.7 | 7.0 / 7.0 |
| city | 1.0 | 3.3 | 6.4 | 7.9 | 6.0 / 7.8 |

The brush strokes are the least calm. About half of their value comes from the measurement (it follows movements only
in whole pixels, and the strokes have strong contrasts). The rest is real: broad strokes stay on their surface, but the
outlines of small things change from frame to frame, as in a hand-painted animation.

`FineBrushstrokes` is calmer when the camera looks around:

- The image below the strokes is averaged over several frames (`steady`), so color and direction of a stroke hardly
  change. The strokes themselves are never mixed, they stay sharp.
- Only the way of the camera counts as "too fast for the eye", not its rotation. Otherwise the strokes that are fixed to
  the screen would take over with every quick look to the side.
- A denser grid finds the cells more reliably, and a stroke asks the surface at its own place for the height.

Pixels that change clearly (by more than 25 of 255) from one frame to the next while the camera turns in `Landscape`,
after following the rotation: 0.52 % before and 0.33 % now at 0.13 degrees per frame, 0.91 % and 0.42 % at 0.71 degrees.

## Time per frame

GeForce RTX 4060, 1920x1080, `Racing --benchmark 500`: about 3.5 ms for oil and watercolor, 7 to 8 ms for the brush strokes.

| | normal | oil | watercolor | brush strokes |
|---|---|---|---|---|
| coast | 4.2 ms (237 fps) | 7.6 ms (132 fps) | 7.7 ms (129 fps) | 11.3 ms (88 fps) |
| city, evening | 6.2 ms (160 fps) | 9.6 ms (104 fps) | 9.8 ms (102 fps) | 14.1 ms (71 fps) |
