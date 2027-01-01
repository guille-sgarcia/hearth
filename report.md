# Review of `swarm/terrain` 2edb9845

**FIX FIRST.** Base: `swarm/next` 323e0e35. Also merged with `swarm/next` f64c20e3 (no conflicts).
The ground itself is good: nobody is shut in, the lawn has no holes, feet sit on it. Faults 1 and 2 block. 3 and 4 break what the branch promises and should be mended with them. The rest does not block.

## Faults, worst first

### 1. On LEVEL ground a laid path now vanishes under the planting (blocks)
- Seen: `fault-1-path-under-planting.jpg`. Same save, no ground edit in it. Base: the path runs over the green to the door. Branch: it stops at the green. More grass also comes through the whole path.
- Again: a yard with `Plant` and a path across it. Build, Yard, Plant, then Path to the door.
- Where: `HouseholdView.cs:1141` (`PathTop = 0.025f`), used at 1167 and 1173. The planting's top is 0.045 (1199 and the box after it). The base's path top was 0.05.
- Base: does not have it. It changes yards that were never shaped. On shaped ground the order is the same wrong way round.

### 2. Every ground edit costs one long frame, about 27 ms longer than the base's (blocks by the speed rule)
Longest frame after each of ten edits, one run a side, High, 1280x720:

| edit | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | median |
|---|---|---|---|---|---|---|---|---|---|---|---|
| base | 69 | 42 | 33 | 69 | 24 | 43 | 39 | 35 | 73 | 37 | 41 ms |
| branch | 69 | 62 | 61 | 67 | 66 | 56 | 71 | 73 | 82 | 81 | 68 ms |

- Undo: 62 to 74 ms against 27 to 33. Redo: 52 to 84 against 34 to 55. An earlier run with three edits: 88, 68, 80 against 48, 40, 35. In each pair the branch ran first; these were not alternated ABBA.
- The base also passes 30 ms on most edits. The branch does so on every one, and the tenth edit takes 81 ms against 37.
- Timed inside: `Land.Shape` takes 10 to 40 ms an edit (mostly 16 to 30) on the main thread, redrawing the house 8 to 32 ms.
- Where: `Land.cs:372` and `:386`. Inferred: the cached squares are reused, but all vertices, normals and the vertex table of every shaped square are made again at each edit.

### 3. A rug on a hill is under the grass
- Seen: `fault-3-rug-on-hill.jpg`. Only two corners show. Clicks on the bare grass there take the unseen rug.
- Test: `ARugOnTheToolsHillIsNotUnderTheGrass`. 417 of 425 points are more than 3 cm under the lawn, the deepest 27 cm, on the tool's own 1.1 m rise.
- Where: `YardGround.Under` (`YardGround.cs:35`): a flat plane with its lowest corner on the grass. Right for legs, wrong for what lies flat. Part of a rug across a slope goes under planting in the same way (`seen-plot.jpg`).
- Base: a rug stays at street level there, inside the hill's dome (from the code; not looked at).

### 4. The steps of a door the player built are buried
- Seen: `fault-4-built-doorstep.jpg`. The lower step is gone, the grass stands against the upper one, the planter beside it is mostly covered.
- Test: `TheStepsOfABuiltDoorAreNotBuried`. The lawn is 0.44 m high at the front of a step 0.17 m high, with one rise the tool accepts.
- Where: `FieldTerrain.Standing` (`Occupy.cs:69`) keeps the lawn level round the lane's own doorsteps only. The steps drawn in `HouseholdView.Walk.cs` reach 0.93 m out from the sill; the wall's level apron is 0.2 m.
- People still get in and out. The base draws its dome over the same place.

### 5. The pointer goes through hills and stops over hollows
The hills have no collision and the old level sheet still has it. Counted on a grid of 24 pixels, as a click would land:
- Play: the crest of a hill with the house behind it gives the foot of the house wall. 10 of 154 visible lawn points from a low camera, 3 of 195 from the usual one. Example: lawn 41.0,-15.3 seen, 39.7,-18.4 taken.
- Build mode, low camera: 7 of 97. The point lands on the floor inside the house (40.4,-16.1 seen, 39.0,-19.5 taken), so a piece would be put there.
- Hollow: what lies below street level is taken as ground. 1 to 7 of the sampled points a view, among them the seat of a bench in the tool's own 0.7 m hollow.
- Where: `PlayInput.cs:134` and `:140` (pieces and walls are asked first, the lawn only when the ray ends at height 0); `BuildMode.cs:725` (a flat point on a floor is returned before the lawn is asked).
- Base: its walk field had the same hills, and its pointer knew nothing of them. Not a step back, but the branch says the pointer follows.

### 6. Old saves: bushes come apart over a dip
- Seen: `fault-6-bush-hearts.jpg`. Before Ash House the bushes stay up and their dark inner boxes sink, standing as black boxes in the grass. Dips of the tool's size (3.2 m, -0.7) across the front garden.
- Where, inferred: `FloraShaders.cs:126`. The heart asks the height at its own corner, the leaves at `root`, which is not the same point.
- Today's lot rule keeps the tool off these bushes. It came in on 30 December, so a save from before may have this. The base shows black patches there instead, which is worse.

### 7. Furniture is skewed, not upright
- Seen: `fault-7-sheared.jpg`. On a steep bank a round grill becomes an egg, table tops and bench seats slope with the plates on them, and whoever sits on such a bench hovers over its low end. The document says furniture "stays upright". The feet do meet the ground.
- Where: `HouseholdView.Ground.cs:48` (`Lean`). A matter of taste; longer legs under a level top would look right.

### 8. Old saves: a very large dip under the pavement leaves it hanging
- Seen: `fault-8-dip-under-pavement.jpg`, 6 m in radius and 2.2 m deep. The tool never made one that size. Dips of the tool's size beside the pavement look right. A hill of 14 m also covers the road with grass.

### 9. The Ground tool is hard to find (base has the same)
No category of the build shelf lists it (`Cards.cs:123`). It is only found by typing in the search box, and it has no ghost.

## Checked and good
- **Nobody shut in.** 60 random stubborn yards of up to 12 edits for each of the seven ready-made houses: no reachable cell lost. The base loses cells in 26 to 36 of the 60. On the bare plot 10 of 60 lose a few cells on hilltops, never the doorstep (base: 31, and the doorstep 14 times). Standing in the middle of stacked hills, hollows or a ring: there is a way out (base: none).
- **250 random old saves** (radius up to 14 m, height up to 2.2 m): in none does the branch lose a cell the base could reach. Doorstep shut in 1 against 6.
- **Two days lived** in five shaped lanes: nobody stuck, no piece out of reach, the house the same after save and load.
- **Feet.** Walking over the hill the lower ankle is 8 to 13 cm over the lawn (8.5 to 9.3 on level ground). Standing, sitting in a hollow, cooking and watering on slopes look right apart from 7.
- **Edges.** No hole or dark seam seen at any house, on a raised foundation, or with overlapping edits. Fences, hedges, paths and lanterns follow. No grass through floors.
- **Undo, redo, cancel, done.** Each picture shows the right ground.
- **Kept memory.** 30 loads with ten edits: nodes, objects, resources and picture memory level on both sides. 40 times undo and redo: level. No frame over 30 ms in the loads sampled (the lawn was the same each time).
- **Frame time, 3840x2160 window (drawn 2940x1658), 100 %, ABBA, four rounds.** Level lawn: street -1.2 %, yard -0.4 %. With ten edits: street -2.0 %, close to the yard +2.2 % (quieter of two measurements a run). Single rounds of that last one went from +0.3 to +3.9 %, and two earlier rounds gave about +6 %. So it is near the limit and not settled. The pictures of the two sides differ there by nature.
- **The diff.** No resource loaded or mesh read on a thread of its own, no lock held across the engine, no new static left behind.
- **Merged with f64c20e3.** Merges cleanly, starts, same pictures, 293 tests of building, walking and the Green pass.

## Not checked
- The full test run on the merged tree was stopped after 400 s without a failure up to there.
- Windows; rain, snow and night on shaped ground; children on slopes; lying down outdoors.
- The first load of a shaped house from a level one, by itself. Graphics time: this Mac reports 0, so frame time was used.
- The Mac load test that stalled, as asked.

Pictures `seen-*.jpg` show the rest. The failing tests are on `review/terrain-2edb9845`.
