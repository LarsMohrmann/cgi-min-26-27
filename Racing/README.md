# Racing

A small arcade racing game in low-poly style, made with the course engine: three laps against five opponents.

```
dotnet run --project Racing
dotnet run --project Racing -- --evening
```

| Key | |
|---|---|
| arrow keys or WASD | drive |
| C | camera (near, far, hood) |
| N | day / evening |
| B | the test driver takes over |
| R | new race |
| P, Escape | pause, quit |

## How it works

- `Assets/coast.track.json` describes the track: a few points `[x, height, z, width of the road]` and
  where the tunnel and the bridge are.
- `Blender/track.py` calculates a smooth curve through them and builds the road, the landscape, trees, houses
  and lamps around it (`coast.glb`). It also writes the calculated center line for the game
  (`coast.points.json`), so the car drives exactly on the road that is drawn.
- `Blender/lowpoly.py`: all colors are fields of one tiny palette image. Every face points to one field, so the
  whole landscape needs only three materials.
- `Track.cs` answers where a point is on the track, how high the road is there and whether it is grass.
- `Car.cs` is the driving. The numbers at the top are the character of the car.
- `Driver.cs` calculates the ideal line and drives along it; it overtakes slower cars and stays behind if there
  is no room. The opponents and the test driver use it.
- `Effects.cs`: grass, sparks and tire marks are single colored triangles, smoke and dust are transparent low-poly
  clouds (`SmokeMaterial`, sorted from back to front). Everything is calculated on the CPU and
  drawn with one draw call per material (`Mesh.CreateDynamic`).
- `Scenery.cs` moves the crowd, wind turbines, Ferris wheel, balloons, seagulls and clouds.
- `Race.cs` is one race: grid, countdown, collisions, positions. It works without graphics, so a whole race can be
  tested in a second: `dotnet run --project Racing -- --report-race` (or `--report 3` for a single car).

After a change of the track, build it again (a few seconds, tested with Blender 5.3):

```
blender --background --python-exit-code 1 --python Racing/Blender/track.py -- Racing/Assets/coast.track.json
```

`car.py`, `props.py` and `sky.py` make the cars, the moving things and the skies:
`... --python Racing/Blender/car.py -- Racing/Assets`

To look at something without playing: `--screenshot out.png --time 20` lets the test driver drive for 20 seconds,
`--look x,y,z,x,y,z` sets camera position and target, `--clumsy` drives on the grass.

Parts of the track should be at least 50 meters apart from each other and must not cross.
