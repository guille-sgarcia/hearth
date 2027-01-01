# Speed: people coming in, what they hold, what they cost to draw

## How a figure gets on the screen

1. `PeopleView` asks for the nearest first; one builder thread cuts them (`FigureCut.Of`) or reads them back (`FigureCache`).
2. `FigureSurface` lays each mesh out as the card reads it, on the builder's thread, and the mesh comes into being with its
   surface in place. `AddSurfaceFromArrays` from a worker queues the surface instead, and the main thread empties that queue.
3. One finished person a frame joins the scene.
4. `FigureShaders.Ready` makes the figures' shaders while the game loads.
5. Passers-by are cut once the residents are in (`PeopleView`, `_residentsPending`): side by side, everybody came late.

An exported game brings the nine first residents and the skin's relief maps ready-made (`res://figures`, 91 MB, made in 13 s by
`scenes/BakeFigures.tscn` in `game/tools/export.sh`). They are copied to `user://figures` as they are wanted. Run from the project
without that folder, the first launch works the relief maps out (`SkinRelief.Begin`) on every core, beginning as the first figure is
done, so the second one takes several times as long. Starting it earlier was tried: it held up the first person instead, and
everybody was in no sooner.

## Files on disk (`user://figures`)

- `*.figure`: everything needed to be seen from a few metres off. `*.near`: the full meshes, most of the size.
- Keyed by look, `human.bin`, the switches that change a cut (`FigureCache.Version`) and a hash of the files that cut figures (`FigureCode` in `Hearth.csproj`), not by the build: a change
  elsewhere keeps them. Each file also says how the types in it were laid out, and is cut again if that has changed.
  Both are dropped together, oldest first, past 700 MB. The skin's relief maps are keyed the same way.
- What belongs in that key is not left to memory. `FigureCodeTests` walks the compiled code from the cut and fails with the name of any
  file, switch or data file that is missing. (A constant from another file is the one thing it cannot see: the compiler copies it.) CI
  cuts the shipped figures a second time from nothing, and holds them against those of its last run: one name, one content.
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

## The picture (30 December)

GTX 1050 Ti, 1920x1080, `--bench`, the project's debug build, on the virtual display. Milliseconds the card takes a frame:

| | street | ash | people | rain | night |
|---|---|---|---|---|---|
| Low, before | 11.4 | 11.3 | 10.9 | 14.8 | 12.6 |
| **Low** | 9.0 | 9.7 | 9.5 | 10.9 | 10.9 |
| Medium, before | 34.4 | 33.5 | 30.3 | 40.9 | 33.2 |
| **Medium** | 12.9 | 14.6 | 14.7 | 16.2 | 14.9 |
| High, before | 51.0 | 60.5 | 55.4 | 70.1 | 51.2 |
| **High** | 29.3 | 37.0 | 34.3 | 38.3 | 29.2 |

An exported release build costs the card the same (Medium 12.9, 14.6, 14.6, 16.2, 14.9). `game/tools/export.sh OUT linux`, then
`OUT/linux/Hearth.x86_64 --resolution 1920x1080 -- --bench=medium.json --picture=medium`; before and after the same way, with
`--bench-shots=DIR` for the stills.

What did it, on Medium (from `--bench-tries` and Godot's `--gpu-profile`):

- **Leaves and hair were drawn with the glass.** An alpha-to-coverage material goes in the transparent pass, back to front, and each leaf
  is shaded however many lie before it: 7 ms on the street, 11 in rain. With one sample a pixel, or by `CleanCuts`, `CutOut` compiles the same shaders
  without it, and they go in the opaque pass behind the depth pass: 0.1 ms there.
- **Two thirds of the size, sharpened up (FSR 1), with one smoothing pass** instead of 2x MSAA at full size. (SMAA when the table was measured, FXAA since.)
- Since the table: a sun shadow map of 2048 with its first part reaching 15 m, and lit mist on a grid of 32 instead of 64, on Medium.
- **Rain redrew its height map every frame** (3 to 4 ms): the node moved with the camera. `GroundUnder` moves in strides.
- **Shadows in two parts, not four, and of one softness.** The shadows that widen with distance (a light of some size) take many reads;
  with few they are the dots that were all over people on Low. High keeps them.
- **The rooms' lamps are off by day** (up to 2 ms in a house). High keeps their faint glow.
- Bounced light at half size would save another millisecond, but leaves crumbs of light on sills and rails.

### What Medium gives up

Medium is what most players will see, so plainly:

- **It draws at 67% of the width and of the height**: 1280x720 on a 1920x1080 screen: 44% of the pixels. The rest is
  FSR 1's sharpening. Fine things (lashes, strands of hair, window bars, roof tiles far off) are drawn from fewer pixels than the screen has.
- **Two shadow cascades, not four.** Shadows are coarser from the middle distance on.
- **Shadow edges of one softness.** They do not grow softer with distance from what throws them.
- **No ceiling lamps by day.** A room at noon has the sun, the sky and the bounced light, not its lamp's glow.
- No reflections on the screen (High has them), and FXAA rather than MSAA on edges.

High is 80% of the size with 2x MSAA, clean-cut leaves and everything else on. `PictureRecipe` has all the numbers.

**In motion** (a slow turn, forty frames in a row on each preset, looked at frame by frame at twice the size):

- Hair, lashes, freckles and the shadows at people's feet hold still on Medium as on High.
- A picket fence stays whole. Its thin rails break into small steps that wander along them.
- **Roofs from far off.** The tiles are real ones; past 11 m they melt into a flat slope painted with the same tiles (`RoofSlopes`). Before that the
  gaps ran together into long dark bars that jumped as the camera turned. Same camera turn before and after, change between frames (mean, worst tenth):
  from the eaves 3.04 / 6.71 to 2.28 / 4.38 on Medium and 2.27 / 4.73 to 2.01 / 3.72 on High; from the street 3.77 / 6.82 to 3.18 / 6.44 and
  3.84 / 7.05 to 3.34 / 6.92. The picture card spends less on it: 11.96 to 11.68 ms and 11.51 to 11.19 ms on Medium, 22.09 to 21.22 ms and
  20.83 to 19.93 ms on High. What is left at the street is the rest of the lane.

What is left of the difference between two frames once the movement is taken out (levels of 255, average and worst tenth of the
blocks; not all of it is flicker, people and leaves also move):

| | street | house | people | noon | talk | fence | roof |
|---|---|---|---|---|---|---|---|
| Medium | 2.9, 6.1 | 2.5, 4.4 | 2.4, 5.7 | 3.4, 9.5 | 2.7, 7.2 | 1.8, 3.4 | 2.6, 5.7 |
| High | 3.2, 7.0 | 2.4, 4.3 | 2.9, 6.8 | 3.5, 9.1 | 3.0, 7.7 | 1.5, 3.1 | 2.3, 4.8 |

### The time outside the card

Low's frame lasted about 10 ms longer than the card worked. Most of it is the virtual display:

| | frame (middle) | card | rest |
|---|---|---|---|
| one box, 320x180 | 0.5 | 0.06 | 0.5 |
| one box, 1920x1080 | 6.3 | 0.7 | 5.6 |
| release build, Low, 480x270, street | 6.2 | 2.3 | 4.0 |
| release build, Medium, 1920x1080, street | 23.5 | 12.9 | 10.6 |

A picture of 1080p is copied to Xvfb by the processor: 5 ms and more, busier machine or not, which a real screen does not cost. The
game's own part is about 4 ms (scripts 1, setting up 0.3, handing over to the driver 1.1, and the engine's frame). So on a real screen
this card should hold 60 a second on Medium; that has not been seen on one.

### The first start

With no `picture.json` the game shows Medium, and once the lane stands and its shaders are made, times the card for 45 frames
(`FirstPicture`, `PictureChoice`): High if High would fit the screen's rate, Medium if it nearly fits, else Low. It takes about a second and is
kept. A card that cannot be timed gets Medium if it is a card of its own or Apple's, else Low; a software renderer gets Low.
This card gets Medium (14.1 ms). `--picture`, or any choice made in the settings, stands.

- The card, the window's size and whether the machine was on battery are kept with the choice. Another card, a window with half as many
  pixels again (or as few), or mains after battery, and it is made again. What the player chose never is.
- A window that is hidden, minimised or a stamp is not timed: the test waits until it is in sight.
- A `picture.json` that does not read counts as none. One another program holds is left alone.
- "Test my graphics again" in Settings, Picture runs the same test behind the menu.

From a clean data folder, seconds to the first frame and to the last of the 9 residents and 10 passers-by:

| | first frame | everybody |
|---|---|---|
| project, Low, before | 14.0 | 43.3 |
| project, Low, with the shipped figures | 6.6 | 11.5 |
| release build, Medium, passers-by cut beside the residents | 24.1 | 28.9 |
| release build, Medium, passers-by after | 22.1 | 33.7 |

These swing by several seconds with what else the machine does. In the last, reading the nine residents took 7.7 s in all and they were done
about when the first frame came. **Known cost:** the first start of an exported game has no compiled shaders, and that is most of its 22 s
(the project's own cache was warm). Since then the export translates them ahead: see "The first start" in `desktop.md`.

### How long the loading page stands still

GTX 1050 Ti, Linux, virtual display, 1920 × 1080, Medium, Godot 4.7.2 .NET project build.
Three alternating pairs per revision. Each cold run used a fresh player folder and driver cache with
the same translated Godot shaders copied in. The second run reused that pair's folder and cache.
The command in both cases was
`godot --path game --resolution 1920x1080 --audio-driver Dummy --verbose -- --new --hour=12 --picture=medium --weather=clear --passers=off "--script=wait 5 seconds;close"`.

| Revision | Start | Median time on page | Longest pause in each run |
| --- | --- | ---: | ---: |
| 8159fb2b | Cold | 58.9 s | 6.3, 5.7, 6.7 s |
| 93a02c79 | Cold | 58.2 s | 5.2, 5.3, 5.1 s |
| 8159fb2b | Second | 23.5 s | 3.3, 3.5, 3.4 s |
| 93a02c79 | Second | 24.7 s | 1.5, 1.5, 1.5 s |

Drawing the page during the street's first frame shortened the longest pause on all three second starts.
Total time varied with swapping. The cold pause still exceeds five seconds near 25% progress.
In all three cold logs the next node after that gap was `Far` in `television`. That identifies where
event handling resumed, without establishing what took the time.

All twelve runs reached play, passed both script steps and exited with code 0. After the window was
hidden the game spent another 5.00–5.03 s on its shader cache with work still pending. These runs
exercise the usual quit path. Use `--full-end` to check engine teardown separately.

Two additional cold launches of 93a02c79 used `--title` and the X11 window close button at 8 s
and 32 s. Both logged the request within 0.15 s and exited with code 0 after 0.55 s and 5.48 s
respectively. The latter spent 5.02 s on the shader cache. Neither left a running marker.

#### Cold launch with the glass HUD and lighting wait

The combined trial used the same Medium scene and a fresh player folder, **without** the translated
shader cache used in the table. At 1080p the loading page lasted 83.7 s. The longest pause was
8.4 s at 49%. At roughly 100 ms intervals, 78 of the 83 main-thread samples in that gap were
sleeping in Linux `futex_do_wait`. The thread used 0.16 CPU seconds and took no major page faults.
Shader cache misses and HUD icon requests preceded the wait. Window polling resumed at
`PlayHousehold` in `PlayHouse`. The samples identify a synchronization wait but cannot tell which
worker or resource held it up. This run measures the editor project with empty caches, not an export.

The first street lit from drawn frame 7 to 31. An F9 load at the same hour restarted the wait at
frame 186 and finished at 210. The HUD opened after both the light and the rest of the day were ready.

### Going out

- "Indexing did not unpair geometries from light" (34 a run) was the engine's: a mesh whose layers go to none while a light touches it is
  never taken off that light. `RenderLayers.Set` takes the mesh out of the scene for that moment. None since.
- The 7 textures "leaked" at the end are the engine's reflection probes: an empty project with one `ReflectionProbe` leaks the same 7.
- One quit in a few hung, never while it was being watched, so the cause is a likely one, not a proven one: a worker making meshes waits for
  the renderer, which nobody serves once the main loop is over. `WayOut` serves it until the figure threads are done (two seconds at most), and ends a process that still hangs after twelve. It starts only once every save is on the disk or given up by the player.
