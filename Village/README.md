# Village

A medieval village at a river, to walk around in: for a walking simulator. Half-timbered houses around a
market square, a church, a mill and a wall. Sky, times of day and lightning come from `Landscape`.

```
dotnet run -c Release --project Village                                 (begins on the jetty, one can walk at once)
dotnet run -c Release --project Village -- --style finebrushstrokes
dotnet run -c Release --project Village -- --spacing 0.8                (everything closer together)
```

| Key | |
|---|---|
| mouse, WASD, Shift | look around, walk, faster |
| 1 to 6 | jump to jetty, market square, inn, church, mill, farm |
| 7 | the village from above, north at the top |
| C | walk / fly: right mouse button + mouse, WASD, Q/E = down/up, Shift = faster |
| V | normal / oil / watercolor / brushstrokes / finebrushstrokes (option `--style NAME`) |
| R | vignette on/off (option `--no-vignette`) |
| E | open and close a door (the tavern, the inn and its guest room, the bakery and the room of the daughter, and the side entrance of the church have one that opens) |
| N | day / afternoon / evening / night / storm (option `--time-of-day NAME`) |
| F | fullscreen on/off |
| Tab | text on/off |
| Escape | quit |

For screenshots without a window: `--screenshot FILE`, with `--place 0..6` (0 = from above), `--look X,Y,Z,X,Y,Z`, `--time` and
`--frames COUNT` for consecutive images; `--drift X,Y,Z` moves the `--look` camera between them, to see whether something flickers. `--benchmark FRAMES` measures the time per frame.

## How it works

- **All places** are in `Layout.cs`: buildings, walls, fences, ways, river, trees. `Layout.Spacing` moves everything towards the
  middle of the market square; buildings and the gate keep their size, so with small values neighboring houses
  overlap. 1 = as in the plan; now it is 0.95.
- **Houses** (`TimberHouse.cs`, `Shapes.cs`): built by code from the size in `Layout.cs`: floors, posts, braces, windows, a door towards
  the market square, gables, windows in the roof. Beams are real geometry and thicker than in reality, because thin things
  disappear below brush strokes.
- **Trim sheet** (`Assets/trimsheet_*.png`, `Trim.cs`): one texture with all materials as horizontal stripes: plaster, stone, tiles, thatch,
  beam, board, glass. So a whole house is one mesh with one material. `Assets/trimsheet.py` draws it; it can also be painted over
  by hand, as long as the stripes keep their places. Small details do not flicker more below the strokes, strong contrasts do.
- **Paving** (`Assets/paving_*.png`, drawn by the same script): 4 x 4 meters of stones with a normal map; their tops are smoother than the
  gaps and shine a little when one looks towards the sun.
- **Trees** (`TreeShape.cs`): a trunk, branches that divide twice, and tufts of real leaves at their ends. `Species` says how a kind grows (oak,
  linden, birch, apple, willow), a seed makes every tree different. Normals belong to the tuft, not to the single leaf, so light and shadow
  become calm areas. `Layout.Trees` places them.
- **Wind** (`tree.vert.glsl`): trunks bend, branches swing and leaves tremble a little, but only at night and more in the storm (`VillageMoods.Winds`); `Species.Sway` says how much a kind moves.
  The movement only depends on the place, so leaves stay at their branches. It is slow: brush strokes cannot follow small fast movements.
  Shadows, ivy and the obstacles for walking do not move.
- **Forest** (`Forest.cs`, `PlantGroup.cs`): spruces, pines, beeches, oaks, birches and bushes, thousands of trees but only nine different
  meshes (instancing). **Level of detail**: every mesh exists with three levels of detail, and a group of trees changes its mesh with the
  distance to the camera. Few large groups are faster than many small ones: the draw calls cost more than the triangles.
- **Light and air** (`Air.cs`, `air.frag.glsl`): day, afternoon and evening are warmer than in `Landscape`. The haze has the color of the
  sun when one looks towards it, and is cool on the other side; low above the river it is denser. Night and storm are those of `Landscape`.
- **Windows with light** (`TimberHouse`, `house.frag.glsl`): in the evening and at night, `VillageMoods.WindowLights` sets the color. Every house
  decides by its position which windows are bright: inn and tavern are full, some houses are dark. The windows glow (emission) and are
  mirrored in the river, but they do not light up the ground in front of them.
- **Lanterns, torches, fire baskets** (`Things.cs`, `FireLights.cs`): they burn in the evening and at night. Every one is a point light without
  shadows that flickers a little; `VillageMoods.FireColors` sets their color. Lanterns hang next to the doors of houses where somebody is awake.
- **Flames** (`fire.vert.glsl`, `fire.frag.glsl`): 90 particles per fire, one draw call. The place of a particle follows from the time and its random
  numbers, so nothing has to be stored. They are opaque and lie in the G-buffer like everything else, so the brush paints them, too.
- **Barrels, crates, firewood, benches, carts** (`Things.cs`): most of them are placed by the houses themselves, the others are in `Layout.Things`.
  Where something else stands, nothing is added. All together are one mesh.
- **Side entrance of the church** (`TimberHouse.SideSteps`): two steps that one can climb, `Buildings.FloorAt` knows their height. The door is a dummy.
- **Steps of the main portal** (`TimberHouse.PortalSteps`): three steps in front of the big door, which stays closed. The boy sits on the uppermost one.
- **Things in any color** (`Paints.cs`): flour sacks, stones, hay and goods use the plaster of the trim sheet, painted. Every color is one mesh.
- **Goods on the market** (`Goods.cs`): many by day, few in the evening, none at night and in the storm (`VillageMoods.Goods`).
- **Graveyard** (`Graveyard.cs`): rows of random stones and crosses with a path from the gate to a large cross.
- **Barn of the mill**: a wooden floor (`Buildings.BarnFloor`), because the bank goes down to the river there, and a heap of flour sacks.
- **Meadow of the farm**: a haystack, and an open gate at its back (`Layout.MeadowGate`). The stone in front of the town wall is in `Layout.Things`, with a
  second place behind the gate as a comment.
- **Houses one can enter** (`OpenHouse.cs`; `Inside` in `Layout.cs`): `Tavern.cs`, and `Inn.cs` with a counter, stairs, a corridor with five
  rooms, and one of them open: the guest room with a window to the market square. `Interior.cs` has the furniture both share.
  - `Nave.cs` is the church: pillars and a vault (the higher one of two crossing tunnels), altar, choir stalls, pulpit, pews. One comes in
    through the side entrance, which has two leaves; the main portal stays closed. The panes behind the altar are colored (`stainedGlass` in
    `house.frag.glsl`), all other windows are open to look out.
  - `Bakery.cs`: shop with an oven, a corridor to the left and the room of the daughter at its end. Outside one sees what it is by a
    pretzel out of wood and an open shutter with bread, which is sold until the evening (`VillageMoods.Goods`).
  - Windows: the walls have real holes, and the glass has only one side. From outside one sees the panes, from inside back-face culling removes
    them, and one looks at the village. Nothing is switched. The glass casts no shadow, so the sun shines on the floor.
  - Light: `house.frag.glsl` calculates for every point how much of the sky the windows and the door of its room let in. Rooms with the same
    number (`Room.Light`) share their light. Hearths and lanterns always burn; `PointLight.Box` keeps their light within the walls.
    `VillageMoods.RoomExposures`: the eyes get used to the dark room.
  - Floors: `OpenHouse.FloorAt` gives the highest floor the feet can reach, so one can walk above and below the same place.
  - What is inside is only drawn from inside or while the entrance is open. `--open-doors` opens all doors for screenshots.
- **Ivy and shrubs** (`Greenery.cs`): tendrils climb up the town wall, the church and some corners of low houses; leaves lie around them.
- **Mill wheel** (`MillWheel.cs`): its edge moves almost as fast as the river, in the same direction. For the painted looks it is a
  `MovingObject`, so the brush strokes turn with it.
- **Grass in the paving** (`Layout.Beds`, `ground.frag.glsl`): every stone has a random number in the alpha channel of its texture; the
  closer to the tree, the more stones are missing.
- **River** (`River.cs`, `river.frag.glsl`): only the northern bank is given. Cross sections of 55 meters make the southern bank and
  a ribbon with its own coordinates: meters downstream and meters from the bank. In them the river is straight, so the shader
  only moves its pattern along one axis, and it follows every bend. Speed and direction: `Layout.FlowSpeed` or `--flow 1.5`,
  negative = the other way. The pattern consists of long soft streaks, because small waves would flicker below brush strokes.
- **Ground** (`Terrain.cs`): almost flat in the village, hills from the edge of the forest on, and directly at the other bank.
  The market square rises by half a meter to its middle. Calculated once for a grid of 2 x 2 meters; drawing and walking use the same points.
- **People** (`Villager.cs`, `Layout.Villagers`): baker, priest, Agnes, the merchant Baxmann at the mill, the man with the blindfold at the gate, the guard at the jetty, the cloth merchant at his stall, Elsbeth in the bakery, the farmer Heinrich with his hoe at the meadow and his wife, the boy on the steps of the church, the innkeeper with his keys at the counter of the inn, the barmaid of the tavern with a jug, farmers and maids. The engine bends the figures in the vertex shader (`Engine/Animation`).
  Everything they are made of is CC0:
  - Bodies, skins and faces come from [MakeHuman](http://www.makehumancommunity.org) (MPFB in Blender). `Assets/makehuman.py` creates a person as a `.blend` file,
    `baker.py`, `priest.py`, `agnes.py`, `baxmann.py`, `blindman.py`, `guard.py`, `merchant.py`, `elsbeth.py`, `heinrich.py`, `farmwife.py`, `boy.py`, `innkeeper.py` and `barmaid.py` make their clothes. Then one can work on the file by hand, and `makehuman.py` exports it.
  - `Assets/humans.py` gives them cloth, leather and hair, a skeleton and the animations of [Quaternius](https://quaternius.com), and writes the `.glb` files.
  - Who sits (`agnes_sitting.glb`, `blindman_sitting.glb`) needs another skirt: `Assets/sitting.py` lets it fall over the legs, and a cloak from the shoulders, with a small simulation of cloth.
    `Assets/pose.py` makes a file for Blender in which one can set the pose by hand.
  - `farmer.glb` and `maid.glb` are older: `Assets/people.py` puts them together out of the free packs of Quaternius.

  `Villager.Way` is a closed way with round corners (`Stroll`). The speed belongs to the animation, otherwise the feet slide. Who walks waits
  for somebody who stands in the way, and nobody can walk through them (`Walker.Moving`).
  With `Villager.LooksAtHero` somebody turns the head to the hero who comes closer than 5 meters, but not more than 46 degrees (`Gaze`).
  `Villagers.LookAtHero(name, false)` switches it off during the game. `Villager.Times`: only at these times of day somebody is there; a farmer sits in the tavern in the evening.
- **Walking** (`Walker.cs`): as in `Landscape`, a circle against rectangles with round corners. One cannot leave the plan: thick bushes
  close the forest, and on the three ways out the hero has a thought.
- **Thoughts** (`Thoughts.cs`): the sentences belong to the story and are not in this repository. They are read from
  `Documents/bodenheuer/dorf.md`; without this file there is one short sentence in English.

GeForce RTX 4060, 1920x1080, on the jetty: fine brush strokes 16.3 ms (61 fps).

## Still missing

More houses one can enter, the kitchens and the upper floor of the tavern, more people, a boat, and everything at the other bank. There is no grass: blades are
smaller than a brush stroke.
