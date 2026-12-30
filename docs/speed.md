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

- Only a piece with a *first* lighter copy is ever let go. One whose first step misses the 4.5 mm limit by a little (up to 6 mm:
  trousers, shirts) still gets a copy; a finely dotted skirt (12 mm) does not, and stays in memory.

## Shadows (`FigureShade`)

One merged mesh a person, positions and bones only, a few millimetres under the surface; a second, coarser one from the first
swap distance on. Its coarser levels are the pieces' own LODs. Which level goes in is chosen by the shape error alone
(`FigureMesh.Sizes`); where a piece only has its LODs' errors those are used (a third of them for hair). A live morph goes back to the drawn meshes until the next cut.

## Measuring

`res://scenes/ArrivalCheck.tscn`, no lane, small memory:

| flag | |
|---|---|
| `--people=6` | how many residents |
| `--stands=34,14,3.4,34` | camera distances; draws, triangles, shadows and memory are printed at each |
| `--shot=out.png` | a still at each |
| `--figure-cache=off` | always cut |
| `--shades=off` | shadows from the drawn meshes |
| `--pieces` | each piece's triangles, near and in both copies, with every coarser level |
| `--beards` | everyone bearded; says how many of the face's moves the beard follows |
| `--surfaces` | hold every mesh against the engine's own layout |
| `--trace` | say what went before each main-thread stall |
| `--work` | processor time by build stage (Linux) |

For a clean first launch give it an empty `XDG_DATA_HOME`. The full game's `--bench` is described in `game/README.md`.

### 24 December, after the new skin, hair and clothes

Six residents, `ArrivalCheck`, 480x270, software renderer. "Before" is the branch as merged (5a37b8d); "with hair" adds the
hair work's own far cuts (accc722), which most of the triangles hang on.

| | before | this | this, with hair |
|---|---|---|---|
| 34 m: triangles / shadow triangles | 278k / 264k | 278k / 274k | 55k / 40k |
| 3.4 m: triangles / shadow triangles | 660k / 1,179k | 660k / 809k | 234k / 272k |
| shadow draws, 34 m / 3.4 m | 55 / 76 | 10 / 16 | 10 / 16 |
| video memory, 34 m | 289 MB | 247 MB | 204 MB |
| 8 people, first launch: processor time | 28.5, 27.0 s | 28.0, 28.3 s | 24.8, 24.6 s |
| 8 people, second launch: processor time | 3.9, 3.2 s | 2.9, 2.7 s | 1.7, 1.7 s |

Full game, `--bench`, High, 1280x720, with the hair work merged and its shape errors passed on to the shadow
(`game/bench/far-steps-24dec.json`; a busy machine, so its times mean nothing):

| | before the new surfaces (`now.json`) | with them (`looks-24dec.json`) | now |
|---|---|---|---|
| street: triangles / shadow triangles | 254k / 314k | 615k / 675k | 196k / 253k |
| three people close up | 573k / 1,225k | 847k / 1,983k | 505k / 555k |
| video memory, street | 1,704 MB | 1,616 MB | 1,184 MB |

## Comparing release builds on the GTX 1050 Ti

On the shared tower, run `/srv/bulk/artifacts/hearth-swarm/speed/compare.sh BRANCH`
with a pushed branch name. The script records both revisions, exports them on
GitHub using the diagnostic workflow on `swarm/speed-export`, then queues
interleaved base, branch, branch, base runs under the graphics lock. Each
group has a five-minute limit. The live-play check uses twelve 50-second
segments per build. It cannot detect a leak that needs ten uninterrupted
minutes to develop. A timeout, missing data or competing build invalidates
the comparison. Inspect the saved load, CPU and frame logs before interpreting
a failure. Main-thread CPU includes driver time. GPU and CPU work overlap.

Keep the two presentation modes separate. In a Linux diagnostic with twelve
people at Medium, 28 of 1,120 frames exceeded 100 ms with a full virtual
screen. None did when presenting a 1920×1080 viewport in a 160×90 window.
No new pipelines or resource growth coincided with those 28 frames.
The stalls were most likely the virtual screen's copying. This remains
unconfirmed on a real display. The small window still reached 66 ms p99
in one run. The initial diagnostic also drew about 23 fewer objects and
fewer shadow triangles because figure detail depended on window height.
Later diagnostic exports use the 3D viewport height instead. External CPU
use was 1.17–1.61 cores across the four runs, above the merge threshold.
Use this evidence to investigate presentation, never as a merge result.
