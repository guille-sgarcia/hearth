# Speed: people coming in, what they hold, what they cost to draw

## How a figure gets on the screen

1. `PeopleView` asks for the nearest first; one builder thread cuts them (`FigureCut.Of`) or reads them back (`FigureCache`).
2. `FigureSurface` lays each mesh out as the card reads it, on the builder's thread, and the mesh comes into being with its
   surface in place. `AddSurfaceFromArrays` from a worker queues the surface instead, and the main thread empties that queue.
3. One finished person a frame joins the scene.
4. `FigureShaders.Ready` makes the figures' shaders while the game loads.

Known cost: the first launch of each build of the game works out the skin's relief maps (`SkinRelief.Begin`) on every core,
beginning as the first figure is done, so the second one takes several times as long. Starting it earlier was tried: it held up
the first person instead, and everybody was in no sooner.

## Files on disk (`user://figures`)

- `*.figure`: everything needed to be seen from a few metres off. `*.near`: the full meshes, most of the size.
- Keyed by look, build of the game and `human.bin`. Both are dropped together, oldest first, past 700 MB.
- Written behind the figure: what can change is written down at once, the long mesh arrays (which nothing changes) later.

## Full meshes only near the camera (`Figure.KeepNear`, `FigureNear.cs`)

- Fetched on a worker when the camera is within `NearReach` (the first lighter copy's distance and 5 m), let go when it has
  been 4 m further off than that for 4 seconds. Until they are in, the lighter copy is drawn close by.
- The person whose portrait the HUD draws always has them. A live morph waits for them. If the file is gone the figure is cut again.
- With `--figure-cache=off`, or if the files cannot be written, they simply stay.

## Shadows (`FigureShade`)

One merged mesh a person, positions and bones only, a few millimetres under the surface; a second, coarser one from the first
swap distance on. Its coarser levels are the pieces' own LODs. A live morph goes back to the drawn meshes until the next cut.

## Measuring

`res://scenes/ArrivalCheck.tscn`, no lane, small memory:

| flag | |
|---|---|
| `--people=6` | how many residents |
| `--stands=34,14,3.4,34` | camera distances; draws, triangles, shadows and memory are printed at each |
| `--shot=out.png` | a still at each |
| `--figure-cache=off` | always cut |
| `--shades=off` | shadows from the drawn meshes |
| `--surfaces` | hold every mesh against the engine's own layout |
| `--trace` | say what went before each main-thread stall |
| `--work` | processor time by build stage (Linux) |

For a clean first launch give it an empty `XDG_DATA_HOME`. The full game's `--bench` is described in `game/README.md`.
