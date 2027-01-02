# Hearth on Godot 4 (C#)

For new 3D assets, follow the [model standard](../docs/MODEL-STANDARD.md).

This is the game. It was ported from the TypeScript and Three.js build in `../src`, which stays in the tree for reference. A smaller parallel Godot rewrite (`godot/` and `sim/`) was retired in its favour; what it had that this build lacked (residents for the four empty houses and their shifts, the clinic and reading-room shells) was ported here.

## Why

The web build draws through WebGL2 inside a webview and steps the sim in a JavaScript worker. The native build gets:

- **Rendering:** Vulkan Forward+, global illumination from signed distance fields (SDFGI), screen-space occlusion, indirect light and reflections, volumetric fog, a physical sky, 4-split shadows and the AgX tonemap.
- **Physics:** Jolt, for bodies, doors and props, and SpringBoneSimulator3D for hair and hems.
- **Simulation:** .NET 8 runs it compiled, on its own thread, with no worker message copies.

## Layout

| Path | What |
| --- | --- |
| `project.godot`, `Hearth.csproj` | The Godot game: rendering, input, UI. |
| `core/` (`Hearth.Core`) | The simulation, economy, building model, looks and saves. Pure C# that never references Godot. Ported file by file from `src/sim`, `src/economy` and `src/building`, with the same names in PascalCase. |
| `tests/` | xUnit tests for `Hearth.Core`, ported from `../test`. Run `dotnet test tests`. |
| `src/` | Godot nodes: `Main`, `Atmosphere` (sky, sun, moon, GI, fog), `OrbitCamera`, and later the view, people, HUD, build mode and creator. |
| `models/` | A git-ignored copy of `../public/models` (with `shells/`) and of the building kit, filled by `tools/sync-models.sh`. Godot writes import files beside its sources, so it never imports straight from `public/`. |

## Rules

- **TypeScript parity is retired.** Until the lane got its nine residents, the C# sim matched the TypeScript one from the same seed within 1e-6, checked by golden traces the TypeScript exported. At that commit the traces in `tests/fixtures/golden-*.json` and the sim-made saves in `tests/fixtures/snapshot-save-*.json` became C#-owned regression snapshots. `rng` is still bit for bit, steps still use the 50 ms substep and the maths still uses `double`, so a snapshot only moves when the sim's rules do. When a change is meant to move them, rewrite them and read the diff before committing:

  ```bash
  HEARTH_REGEN_GOLDEN=1 dotnet test tests --filter "FullyQualifiedName~GoldenTests|FullyQualifiedName~SaveTests"
  ```

- **Same saves.** `System.Text.Json` with camelCase names reads and writes the `hearth-save` JSON schema (version 2) the TypeScript build wrote. The TypeScript saves in `tests/fixtures/save-seed*.json` stay as they were written and must keep loading: a save from before the nine residents loads with the five people it had.
- **The view never decides for the sim**, as in `docs/architecture.md`.
- **Never load a resource from a thread of our own** (`GD.Load`, `ResourceLoader.Load`), nor take the meshes and materials out of a loaded one there: two threads taking the same resource can bring the engine down. Load on the main thread, or let Godot's own threaded loader do it and take the result on the main thread. `MainThread.Only` checks this in debug builds where the figures' thread could come to it.

## Run

```bash
dotnet build
dotnet test tests
tools/sync-models.sh                 # copy ../public/models into models/ (git-ignored)
godot --path .                       # the game (Godot 4.7 .NET build; Hearth.csproj targets 4.7.2)
godot --path . -- --shot=out.png --hour=18.5 --overcast=0.3   # render a still and quit
```

### Measure it (`src/Play/Bench.cs`)

```bash
dotnet build && godot --path . -- --bench=bench.json   # one command; a window opens, tours the lane and closes
```

The bench loads the same lane with the same seed at noon, waits until everyone is in, then stands the camera at five stops (`street`: the lane from above; `ash`: the Ash House cut away; `people`: three of them close to; `rain`: nine people out in the rain; `night`: the street after dark). At each it lets the picture settle, samples 300 frames and prints a line: frame time and fps (middle and slowest one in a hundred), what the scripts, physics and render setup cost the processor, what the frame cost the GPU, draw calls and triangles in the picture and in the shadow maps, video memory, and garbage a frame. At the end: the time to the first frame, until everyone was in, each figure's build, and the sim's cost a step. It turns vertical sync off, so the frame times are the machine's own.

- Run it at the window size and picture setting you play at: `godot --path . --resolution 2560x1440 -- --bench=bench.json --picture=high`. An exported game takes the same flags after `--`.
- `--bench-shots=DIR` also saves a still at each stop, from the same cameras every time, for comparing the picture before and after a change. `--bench-stops=street,rain` runs only those. `--bench-moves=N` (with `--fixed-fps 60` before the `--`) adds N stills a frame apart at each stop with the camera turning, to see what shimmers. `--bench-frames=SETTLE,SAMPLE` shortens it (default `90,300`).
- Fps, frame and GPU times only mean something on a real graphics card. On a software renderer (the report says `"software": true`) read the counts and the processor times only; it draws at half scale while measuring there.
- `--bench-effects` also turns each effect off in turn at the close stop and prints what the card saves without it: the way to see what a picture setting costs on your card.
- `--bench-tries="NAME:changes;NAME:changes"` runs every stop once for each: a preset with some of its numbers changed (`PictureRecipe`: `scale=0.75,msaa=1,ssao=0`, or `preset=low`), or something left out of the picture (`hide=Flora`). Stills go in a folder of each name.
- To see what a part of the speed work does, turn it off: `--batches=off` (every lane mesh draws itself), `--figure-lods=off`, `--figure-cache=off` (cut everyone again). `--timings` prints where each figure's cut went, its LODs and a fingerprint of its body field.
- `bench/baseline.json` is the lane before the speed work and `bench/now.json` after it, on a four-core machine with no graphics card, busy with other work: compare their counts, not their times. `bench/paired-night-before.json` and `-after.json` are the night stop alone, run one after the other with the same frames.
- Bounced light takes about 30 frames to settle after a stop's light changes. Stills taken after fewer keep some of the last stop's daylight, so compare stills only between runs with the same `--bench-frames`.
- To look at one lighter copy of a person close up, the Studio takes `--tier=1` or `--tier=2`, and `--lods=off` for the full cut at any distance.

### Speed (what keeps it cheap)

- **The lane is drawn in batches (`LaneBatches`, `LanePaint`).** After the first frame each structure's still meshes are merged by material into a shell (what the cutaway moves) and a body, the street into 32 m stretches; plain painted surfaces share one shader that reads colour, roughness, metal and wetness from the vertices, closed ones without back faces. Each batch throws its shadow from one mesh of bare positions. The nodes stay in the tree, visible, off the render layers: picking, collision, the cutaway, bounced light and built-in furniture editing work on them as before. When a node is hidden, moved, cut or tinted its batch steps aside in the same frame and the nodes draw themselves. New lane geometry added later goes through `Batches.Also(root)`.
- **People have LODs (`FigureMesh`, `FigureCut`).** Whatever the cut makes gets coarser index lists over its own vertices, so bones, weights, shapes and custom streams carry over; from 9 m and 26 m a lighter copy with fewer vertices stands in, because every vertex of a mesh is skinned whichever LOD is drawn. The finer copy's `VisibilityParent` is the coarser one, so exactly one of them is drawn; two visibility ranges that only meet at the same number leave a gap, as each is measured to the middle of its own mesh's box. A print painted on the vertices, and hair over a scalp, hold their detail longer.
- **Cut figures are kept (`FigureCache`, `Freezer`).** `user://figures/*.figure`, up to 700 MB, the oldest dropped first. The key holds the look, the style's step (`Style`, asked anew for each figure), `human.bin`, the heads (`people/heads.bin`) and a hash of the code that cuts figures (`FigureCode` in `Hearth.csproj`: add any new file outside `src/People` that has a say in it), so other changes to the game keep them. An exported game carries the first residents ready-cut in `figures/` (`scenes/BakeFigures.tscn`). Delete the folder at will.
- **Cutting gives way to the picture (`Quiet`).** The threads that cut run at a lower priority.
- **Far people are posed less often (`PeopleView.Attend`, `Person.Every`):** every frame near by, 30 a second past 22 m, 15 past 45 m, 10 out of the picture.
- **Resolution: Auto (`FrameKeeper`, `core/View/ResolutionGovernor`).** While the graphics card cannot hold the screen's rate (up to 60 a second) the render scale steps down, to 60 % at most, and back up when there is room. It goes by the card's own time for the frame. Preset, 75 % and Full in the Picture panel hold still. The presets also differ in how far off a lighter mesh may be (1, 1.5 and 2.5 pixels on High, Medium and Low), and Medium works its bounced light out at half resolution.

## World view (`src/View`)

`LaneView` takes the imported `cinder-lane.glb` and a `LaneState` (hour, weather, where the people stand, which lamps are switched on, play walls) and draws it. The sim will fill `LaneState` later; the view never writes back.

- **Metadata.** Blender custom props reach Godot as one node meta entry, `extras` (a Dictionary; numbers arrive as floats, so `hearth_exterior` is `1.0`). `HearthMeta` reads them. Godot turns dots in node names into underscores (`Seat.kit.003` becomes `Seat_kit_003`). `LaneIndex` builds the lane from them: structures (plan rectangles from each `*_floor`), walls, roofs, doors, sockets, lanterns, panes, chunks and furniture by `hearth_id`.
- **Workplace shells.** The bakery and the clinic are places of their own: `art/fittings/shops.py` (with `shopkit.py`, and the shared painted sheet of `shop_atlas.py`) writes `../public/models/shells/ID.glb`, and `WorkplaceShells` stands it on the site's centre and takes the baked lane's own pieces there away. Node names say what a part is: `w_SIDE_*` walls, `roof_*`, `ceiling_*`, `door_l`/`door_r` leaves, `front_*` (goes with the street wall in the cutaway), `goods_*` (small things, without collision), anything else furniture. Where whoever works there is drawn is `core/Sim/Work/WorkSpots.cs`; what blocks the floor is the site's `Tools` (`src/sim/workplaces.ts` and `core/Sim/Workplaces.cs`, then `bun game/tools/gen-sim-data.ts`). The reading room is still the Sculta shell. The lane's other workplaces are baked. What hangs on any workplace's street wall (awnings, trim, `LaneIndex.IsShopSign`) is found by where it is and goes with that wall (`WallCutaway.FrontDown`), as do its doors and the lamps beside them.
- **Pieces.** `LaneMaterials` (PBR by material name, wet streets, window glow, distance fade), `LaneLights` (sockets, porch sconces, lanterns, `LampClock.Darkness`), `LaneDoors` (sprung hinges, kinematic leaves), `LaneCollision` (layer 1 world, 2 exterior walls the camera respects, 4 doors), `WallCutaway`, `InteriorProbes`, `Rain`, `Wind`, `LaneSky` (the web build's sky as a sky shader), `HouseNumbers`, `LaneFixtures`, `LanePick`, `PictureSettings` (`user://picture.json`).
- **Flags.** `--weather=clear|cloudy|fog|rain|storm`, `--picture=low|medium|high`, `--walls=cut|down|up`, `--at=x,z`, `--frames=N`, besides `--shot`, `--hour` and `--overcast`.
- **Camera.** `OrbitCamera` chases the played person on a critically damped spring (`Anim.Spring`, 0.22 s half-life; a jump over 6 m snaps) and leans 0.45 s ahead of their walk, capped at 1.2 m. A sphere cast keeps it out of walls. C starts a slow cinematic orbit (a drag stops it). When the played person starts a talk, `Pull` leans the focus to the pair, closes in by about a fifth, lowers the angle and blurs the far distance for a few seconds.
- **Sound (`src/Audio`).** `Soundscape` makes its buses at start (Music, Ambience, Outside with a low-pass that closes indoors, Effects, Interface) and plays: day and night beds (birds fade in with daylight, crickets at night, wind following `Wind.Now`, rain following the weather), footsteps by surface from each figure's `Footfall` (floor indoors, street, grass, by the ray-cast material), doors as `LaneDoors` swing and shut, a click on every button and a chime on notices, and a calm day and night score that crossfade. The rules are Godot-free (`SoundRules`, tested). Every sound is synthesized by `tools/make-audio.py` (numpy and ffmpeg, about 20 s) into `audio/*.ogg`, so nothing is licensed. Volumes (All, Music, Ambience, Steps and doors, Interface) are sliders in the Picture and sound panel, saved to `user://sound.json`, quiet by default.
## People (`src/People/`)

The figure pipeline from `../src/view/figure` and `../src/view/character.ts`. A body comes from the baked MakeHuman asset (`models/human.bin`):

- `HumanAsset` loads it, `HumanMorph` applies the macro and slider targets, `PersonShape` shapes the body (house style, trunk, shoe lift) and measures its landmarks.
- `BodyMesh` makes a `Skeleton3D` with 17 body bones (and the added ones below, "Bodies and clothes in motion") and a skinned `ArrayMesh`. The six face moves, the blink and the hand shapes are blend shapes.
- `SkinPaint` paints the lips, brows, liner and blush as vertex colour. `Materials` holds the skin, cloth and hair shaders.
- `Outfit` and `Hair` cut clothes and hair from the body's distance field (`Field`). `Shoes` are lofted meshes as in shoes.ts: a last of rounded cross-sections fitted to the person's own (tipped) foot, the upper cut along a smooth topline, the sole the footprint stood up as a wall, patches, laces and straps as tubes, and a real stiletto under a pump. A shoe's parts are one mesh, each part's colour and finish picked in the shader by the part number in its UV (`Materials.Shoe`). `--row=shoes --view=feet` shows them.
- `FacePaint` paints the face as in facepaint.ts, on a 1024² image over the face (a halved multiply layer and an RGBA over layer): light planes, blush, contour, lid shadow styles (wash, crease, halo, smoky, cut), liner styles (tight, wing, graphic, lower, classic), lashes, and brows hair by hair in five shapes. The skin shader reads it by rest position, masked to the front of the head. `Wear` adds glasses (round, rect, cat, aviator, with tinted lenses), studs and hoops at the ear lobes, and a chain, pendant or pearls laid on the body field. `--row=faces --view=heads` shows them; `HEARTH_FACE_DEBUG=<dir>` saves the paint layers.
- Lying and standing are measured on the posed body (`Lying.cs`: point sets of the seat, the shoulder blades and each sole, carried by their bones). Asleep, each knee bends until its sole meets the seat's plane and the back eases down until the shoulder blades do (settleLyingLegs/Back in character.ts); the seat is put on the mattress (`Person.BedHeight`). In a skirt or dress the legs lie long instead: each leg is lowered at the hip until its heel rests on the seat's plane (`Lying.SettleLyingStraight`, a bisection in `Anim/LieSolve`); the cloth lies over them and out onto the bed by itself (`SkirtCloth`). Standing on uneven ground (`Person.Ground`), the leg over the higher ground is bent by two-bone IK so each sole stands on the ground under it. `--pose=sleep` lays the row on beds; `--ground=step:0.1` or `--ground=slope:0.25` tests the planting and prints each sole's gap.
- `Posing` ports the poses as the base each clip is added to. Skirts, dresses and hair move on extra bones of their own, in the `Wind` (see below).
- **Motion (`src/Anim`, Godot-free and tested; `People/Animator`).** Clips are keyframes authored in code (`Clips`): idle with weight shifts, stroll, walk and run in a 1-D blend space by speed, sit down and stand up, sitting, talking, working and sleeping loops, and gestures (beat, open hands, shrug, point, nod, tilt, laugh, sigh, look up, stretch, stir, rub neck, bite, wave, look away, comfort). `Mixer` crossfades base states, `OneShots` plays gestures with envelopes over them, and additive layers add breathing, a mood slump, and a spring-smoothed head and eye look-at (the talk partner's head, the object in use, a passer-by). `Gait` measures each walk clip's stride by forward kinematics, so the cycle runs at ground speed; the standing foot is locked by IK until it lifts, and each footfall raises `Person.Footfall`.
- **Faces (`Anim/Face`).** `FaceMap` is the read-only table from the sim's emotion (content, cheerful, happy, flirty, hungry, tired, bored, grubby, lonely, sad, restless, uneasy, tense, angry, asleep) and its strength to an `Expression` (smile, frown, brows, pucker, jaw, lids, saccade rate, droop, slump, energy). Unknown emotions read as content, so new sim emotions plug in by adding a row. On top: blinks (sometimes doubled), saccades, lip flap from `Babble` while speaking (`Turns` takes turns in a talk), a listening smile, chewing, and a smile or a wince for a few seconds when a new memory lands (`AgentSnapshot.MemoryStamp`/`MemorySlant`).
- **Skin and hair shading.** Skin wraps light with a tint of its own colour, has region roughness (T-zone shinier, body and cheeks duller), and deep skin keeps the face's sheen with the neck's: its region roughness is turned down (`SkinParams.Regions`), the lights' highlight fades with the skin's depth (`SkinParams.Sheen`; at full strength it whitened the forehead and the lower lids) and the face paint's light planes are balanced so their mean lift over the face stays near 1 (`FaceBalance`). Hair has a two-lobe strand highlight with jitter along the strands, normals that face away bent to the view, and locks that are drawn to a point by their shape, with only the last few per cent cut strand by strand.
- Every top and bottom of the web build is cut (`Outfit`): tee, tank, sweater, a cropped V over a collared layer, an open cardigan over a scoop top, a shirt with a stand-and-fall collar laid round the neck as a two-sided sheet (it shades the cloth under it), a hoodie with its hood rolled round the neck and two drawstring cords, and a dress whose skirt is cloth (`SkirtCloth`). A belt is a leather band drawn crisp by the cloth shader between two rest heights (`Materials.Band`), standing out from the cloth where it shows, with a metal buckle (frame, bar, prong) on the hips. `--row=tops` shows them all.
- **Held things (`Held.cs`, `Anim/HeldProps`).** `Person.Held` takes the sim's `AgentSnapshot.Held` and hangs an existing prop GLB on a hand bone: a book is `props/study/open-book.glb` and a plate the plate of `props/dining/place-setting.glb`, both carried in the left hand with the forearm held level in front (`Posing.CarrySide`); groceries are a paper bag with bread, leeks, apples and a carton at the top (`props/outdoor/grocery-bag.glb`, from `art/sculta/grocery-bag.sculta`, `npm run model:grocery-bag`), hanging upright by its handles from the right hand. An open umbrella (`props/outdoor/umbrella.glb`, from `art/sculta/umbrella.sculta`, `npm run model:umbrella`) stands upright in the left hand, gripped by its handle (`Prop.Grip`, `Posing.CarryGrip`), while someone walks, stands or talks outdoors in rain. Its cloth is the person's own colour, one of seven picked by their id (`HeldProps.UmbrellaColour`, `Person.HeldOwner`). A carried prop marked `Level` (the plate) is set flat in the world after each pose, so it lies on the palm whatever the wrist does. `--held=book,plate,groceries,umbrella` in the Studio puts them in the row's hands, and `--held-owners=mira,jonah` says whose they are.
- Hair (`Hair`, `HairLocks`) is a groomed volume with clumped locks grown over it as locks.ts grows them: rooted on the head, combed from the part (the back of the head falls straight), falling over the hair and ears, tapered, shaded leaning to the hair's mass; curls are coils, crop and side part brushed tufts. As in hairrig.ts, hanging hair rides a fan of five chains round the head (each vertex between its two nearest chains, at the link at its height) and a pony (tied high) or tie (tied low at the nape) hangs its tail, a sheaf of locks, on its own chain; each chain is a strand of the cloth solver (`Hair.cs`), kept out of the head, neck, shoulders, chest, back and upper arms. Below the chin long hair hangs in its own column (`Anim/HairFall`): it goes over the top of a shoulder to the back or the chest and never slides out along its slope; what lies on the chest swings less than what hangs behind. Locks that lie on the body (over the shoulders) are lifted a little more per layer, so layers don't cut through each other, and below the chin the highlight runs along the fall rather than along each lock's twist; together these removed the dark, blocky patches over the shoulders.

A build runs across the cores: the body's blend shapes and paint, the body's field, then the top, the bottom, the shoes and the hair side by side; only the Godot meshes and materials are made on the main thread (`SkinnedPiece` makes them on first use). The shaped body and its fields are kept per shape (`PersonShape.ShapeKept`, `BodyFields`, like `remember` in build.ts), so a new outfit, hair, colour or height rebuilds only what changed. The field's far side is the distance through the nearest band cell (separable, parallel) in place of the web build's serial chamfer and flood. `--stages` prints where the time went.

### Bodies and clothes in motion

Beds: `BedShape` measures a bed from its drawn mesh (top, head end, pillow, length), `BedFinder` finds the mesh in play, and `Person.LieOn` puts the back on the top, the head on the pillow and the feet on the bed. `tests/Anim/BedTests.cs` lists the bed models: add a new one there.

`Puppet` is a person without the engine: motion, pose, feet and hands. `Person` ticks one and copies it to the skeleton; the motion meter (`tools/motion`) and the tests tick the same one on the CPU.

- **The solver (`Anim/ClothSolver`)** is position-based and Godot-free: points, ties that pull and push by different amounts, a straight-line reach to an anchor, capsules, a seat or bed (`Ledge`), and fences no point may cross. It steps 90 times a second whatever the frame rate and draws between steps. After a stall of more than 0.12 s, a leap or a teleport the cloth is carried along rigidly and settled. It allocates nothing in a frame.
- **Skirts and dresses (`SkirtCloth`)** are a grid of 14 columns by 6 rows (4 for a mini) sewn to the hips at the top. Capsules stand for hips, thighs and shins (`BodyShell`). Seated, the cloth spans the lap and lies on the seat or hangs off its edge. Skin under the upper part is not drawn, down past the crease of the lap (`Outfit`, `Bare`).
- **Hair** uses the same solver with four passes and the shell `BodyShell.ForHair`.
- **Arms (`ArmRoom`)** are pushed out of trunk, thighs and skull at the shoulder and elbow after each pose. Clips can send a hand to the neck, heart or mouth of this very body (`HandPlace`, channels `Ch.Neck/Heart/Mouth`).
- **Elbows and knees (`HalfJoints`)** have a bone turned half way, so the limb keeps its width where it bends.
- **Feet (`Puppet.Stand`)**: each foot has its own eased ground, a whole shoe stands on a whole tread, and the standing foot is held.
- **Far off** (`Nearness`): full motion within 12 m of the eye (for a 50 degree lens), none past 16 m or out of sight, with a third of a second's fade. At none the solver does not run and the grid follows the skinned pose.

**Bone order** (anything that makes a cheaper copy of a figure must keep it): 0-16 the body (`Bone`); 17-20 `elbowL`, `elbowR`, `kneeL`, `kneeR`, children of the upper bone; then the skirt's grid if there is one, without parents, row by row from the top, each row from the front toward the figure's left (`skirt0_0`...); then the hair's. All are translation-only at rest. Vertices have four bones. Below the hips a skirt's vertex rides the four grid points round it; a cheaper copy may keep these weights as they are.

**Looking and measuring**

```bash
dotnet run -c Release --project tools/motion -- meter --looks=dress,skirt --motions=walk,sit   # skin and layers showing, stretch, jitter, arms, hair, pops
dotnet run -c Release --project tools/motion -- sheet --looks=dress --motions=walk,sit --out=out.png --cols=8 --zoom=2 --yaw=0.6
dotnet run -c Release --project tools/motion -- feet|joints|pops|cost|list
godot --path . res://scenes/Studio.tscn -- --shot=out.png --motion=walk,sit,stairs --cols=8 --view=three   # the same motions in the engine
```

The meter needs no engine, GPU or display.

`Person` is the node the game uses:

```csharp
var p = Person.Build(look);          // look: People.LookData.Appearance (Hearth.Core's type later)
p.SetPose(PoseKind.Sit);             // Idle and Walk follow the speed by themselves
p.MoveTo(x, z, heading);             // every frame: alpha-beta filtered, with a leaning spring
p.Express("smile", 0.6f);            // jaw, smile, frown, browUp, browDown, pucker, blink
Wind.Target = Wind.BaseFor("rain");  // scaled for each person by p.Shelter
```

`scenes/Studio.tscn` shows three figures on a plain backdrop, like the web `studio.html`:

```bash
godot --path . --fixed-fps 30 res://scenes/Studio.tscn -- --shot=out.png --view=three \
  [--pose=walk --live --frames=60] [--pose=sit] [--only=1 --view=face --express=smile:0.6] [--set=bottomStyle:skirt]
```

More studio flags: `--sheet=N,STEP` writes N frames STEP apart (`out-00.png`, ...), `--speed=M/S` and `--clip=NAME` (with `--live`), `--emotion=NAME:STRENGTH` and `--emotions=a,b,c` (one figure per emotion), `--look=x,y,z`, `--variants=key:value,...;key:value` (the first figure once per variant), `--rise=N` (the camera's height) and `--views=NAME:YAW:RISE:DIST:X:Y:Z;...` (more stills of the same figures from other cameras, `out-NAME.png`), `--talk` (lip flap), and `--feet` (prints the ankles per frame of a live walk, to check for sliding).

## Play (`src/Play/`)

`Main` starts the sim and plays it: `PlaySession` runs a `SimThread` on `CreateLane(7)` (see World) (or the newest quick save), and each frame its newest snapshot fills the `LaneState` (the hour at the season's sun, the sky, lamp switches, bodies for the doors). The drawn sun is the sim's (`Time.SunDirection` of `Seasons.SolarMinute`).

- **People.** `PeopleView` keeps one `Person` per agent. Figures take one to two seconds each, so they are cut on a builder thread, the played person and the nearest first. A look change takes the creator's fast path (the core `LookRoute`): colours and height are set in place (`Figure.Edit`) on the same frame; one shape key is morphed live and the exact figure cut once the morph is on; only other changes wait for a new figure. `scenes/PeopleViewCheck.tscn` drives `PeopleView` with made-up snapshots (recolour, a shape key, a held book; `--who=ada` changes the long-haired one's shape) and prints `CHECK` lines with the timings, the packed memory and how many figures were cut. So that a morph need not read meshes back from the renderer, residents keep their arrays packed (`MeshSource.Packing`, `PackedMesh`, the core `StreamPack`: 16-bit deltas, deflated), 2-5 MB a figure, with the clothes' and hair's bindings to the body made on the builder thread; the passers-by, whose looks never change, keep nothing (`PeopleView.KeepsShapes`). `Placing` poses them from the action and channels as `character.ts` does: walk and idle from the speed, a use played toward its hold point, sat on the seat's cushion with its facing, lying in bed, talking toward the partner, working at a desk or shift. `LookBridge` turns the sim's look into the figure's.
- **Input.** Left click: a person, a piece or the floor opens the HUD's card (without a HUD: the piece's first offer, or a walk). Tab plays the next household member (Shift+Tab back). Space or P holds the day, 1-3 set the pace, F5 saves, F9 loads, F3 shows fps, the sim's substep time, the agents and the build queue. Right drag turns the camera, the wheel zooms; the camera follows the played person.
- **HUD.** `PlaySession` is the HUD's `IHudSession`; it also gives `Snapshot`, `Controlled`/`ControlledId`, `Post(Func<World, World>)`, `Use`/`Walk`/`Stop`/..., `Control(id)`, `Click` and `Notice`.
- **Memory.** `--mem[=SECONDS]` prints a `Mem:` line every few seconds from a timer thread (so it still prints while a frame is stuck compiling): RSS and its peak, Godot's static memory, video memory (textures, buffers), the managed heap, objects and resources, and the pipeline compile counters. The F3 overlay shows the same line. `--census` prints the lane's meshes, materials and distinct shaders (by feature set) and quits; with `--mem` the census is also printed at the still. Figures free their build-time data once cut (`Dressing.Release`, the skinned pieces' makers, the surface arrays), and the builder thread collects after each figure, so the managed heap stays near 130–220 MB with every figure in. On the software-Vulkan render machine the play scene still needs 8–10 GB, nearly all of it compiled pipelines (about 15 MB each); `PictureSettings` turns anisotropic filtering off on Low (16x High, 4x Medium), which also saves sampling code there. `MaterialVariants` folds the lane's materials onto fewer shader feature sets (texture filter and cull mode), since each feature set is its own shader with its own pipelines. The portrait viewport draws only the people (render layer 11) with a light environment of its own: no SDFGI, fog or screen-space effects; it aims at the face from where the head looks.
- **Flags.** `--sim-minutes=N` runs the sim ahead before the first frame, `--hour=H` sets its clock, `--new` skips the save (a `--shot` does too, unless given `--saved`), `--play=ID`, `--seed=S`, `--sync-builds`, `--debug`. For stills: `--social=ID:OFFER`, `--walk=X,Z`, `--use=OBJECT` (the played person takes its first offer), `--build=OPS` (opens build mode and runs `BuildScript` ops), `--hud=off`. A still's `--picture` is not saved. A `--shot` waits for every figure before it settles, and also writes the HUD portrait beside it (`NAME-portrait.png`); `--shot-pace=F` sets the sim pace while it settles. `--views="NAME@X,Z[,Y[,YAW[,PITCH[,DIST]]]];..."` takes one still per camera in the same run (`FILE-NAME.png`); a name that opens with a sky (`rain-street`) forces it. `--then-walk=X,Z` sends the played person off once the scene has settled and prints the path walked and how near it came to each piece. With `--pick=raised` it prints, at every view, for each piece placed in build mode, where it is on screen and what a click there picks. Rays from a click pass through what the cutaway has hidden (`LanePick.Ray`): the roof's collision stays for the camera.

## World (`core/Sim/Town/`, `src/View`, `src/Play/TownLife.cs`)

The street lives on its own. `createWorld(seed)` houses all nine people and stays the parity world the golden snapshots replay, with the base sim's compressed day. Play opens `Worlds.CreateLane(seed)`, which is the same world with the town's daily rhythm switched on and the beds and sinks the four newer houses lacked (`Furnish`). Lunch at work is the base sim's packed lunch (`Shift.TakeLunch`). The life layer's story lines (`Life.Tell`) also post to the town feed.

- **A day for everyone** (`Rhythm`). Night sleep lasts until a wake time set by tomorrow's shift (about 100 minutes before it, or 6:30 and later at weekends). Needs drain slower asleep. Workers eat lunch and talk with colleagues on shift, and bed, breakfast and supper are offered as choices. An intent that starts nothing (for example, a desk someone else is using) is marked used and becomes a wander instead of a freeze. `Furnish` adds the beds and sinks the newcomers' houses were missing. Everyone runs the full sim. Headless, the nine-person lane runs about 1.1–1.4 sim days a second in Release, measured before the life layer merged in; the earlier five-person lane ran about 0.8–1.0 both before and after the town was added. At play pace that is under 1 ms of sim per real second, so no cheaper far tick was needed (`HEARTH_BENCH=1 dotnet test tests -c Release --filter TownBench`).
- **Calendar and seasons** (`Seasons`). Each season lasts 7 days by default (`Town.SetSeasonDays`, 1–120, saved). Seasons set sunrise and sunset, how high the noon sun climbs, the temperature (a seasonal mean, a daily swing and the sky), the weather odds, and snow in winter. Spring keeps the TypeScript sky exactly. Cold and storms make outdoor choices score lower; a warm clear day makes them score higher. Below 2 °C, being outdoors costs comfort.
- **Happenings** (`Happenings`). Each week has:
  - Wednesday: music under the pavilion.
  - Friday: a bonfire.
  - Saturday: a market.
  - Sunday: planting, a picnic, cider or a lantern evening, by season.
  
  Residents also throw house parties and suppers. People choose whether to go from their social and fun needs, their friends there, the distance, the hour and the weather. Rain, snow or hard cold moves an event on the Green under the pavilion. `Happenings.HostGathering(world, hostId, kind, title, day, start, end, venue, invited)` is the hook other systems (birthdays) call to throw one.
- **Notices** (`Town.Post(world, kind, text, who)`). This is the lane's feed. It records who is at a happening and who came, new friendships, promotions, the turn of a season, the first snow and storms. Any system can post into it. It keeps the latest 60.
- **The snapshot** carries `Town` (a shared, immutable `TownView`: the date, the happenings on now and to come, and the notices), `Sky` and `Celsius`.
- **The view** (`TownLife`). It draws:
  - The sun at the date's hours.
  - Leaves and lawns tinted through the year (`SeasonLook`).
  - Snow lying on lawns, roads, paths and roofs (a soft pass over their materials, from the sim's `Seasons.SnowCover`). Lawns and roofs keep the whole cover (pitched roofs a thinner coat); the road keeps 60% and paths 80%, worn into grey runs along the lane with the ground showing. Fresh snow is no brighter than paper, and it is shaded as drifts (the pass gives the flat meshes a gently rolling normal, with bluer hollows). The pass reads each face's own slope, because the yards' lawn slabs share vertex normals with their sides and stayed green. The baked street sheet keeps the whole cover on its grass and only wears on the road. With snow lying the glow drops and contrast rises a little (`Atmosphere.SnowLying`); falling snow has a lighter mist and a longer view than rain. Nothing changes without snow.
  - Falling snow (`Snowfall`, the rain's GPU approach). Neither rain nor snow is drawn under a building's wall tops, and no rain is drawn at any height over a house whose roof the cutaway has taken off (`Rain.Open`).
  - Under **Settings → Picture → Cab occupants** or **More → Picture → Cab occupants**, choose **All qualities** to see drivers and passengers up close and watch passengers get in and out on Low and Medium. **High only** is the default and saves work on slower machines. Both choices take effect immediately and are saved in `user://picture.json`. Doors, routes and travel times work the same on every setting.
  - What a happening puts on the Green (`HappeningProps`: stalls, a ringed fire, lanterns, blankets, planting beds, all in-code geometry).
  - The houses' front flights (`FrontSteps`).
  - Passers-by. `Townsfolk.At` is a stateless, hashed schedule: more people in the morning and evening, fewer at night, in rain, snow or cold, and some stop by the Green when something is on. They are drawn through a second `PeopleView` from a fixed pool of ten figures, at most ten on the lane, and those over 70 m away are hidden.
- **The board** (`TownBoard`, top right; the life panel has the top left). It shows the date, the air and the sky, what's on now or next, and the last few notices. N (or a click) opens the week's calendar and the longer feed.
- **Flags:**
  - `--day=N` starts on that day.
  - `--season-days=N` sets the season's length.
  - `--snow=0..1` forces the snow lying (stills only).
  - `--weather=snow` forces the sky.
  - `--passers=off` hides the passers-by.
  - `--max-passers=N` caps them.
## Life (`core/Sim/Life/`)

People on the lane have lives on top of their needs. The life layer reads and nudges the base sim and never calls out: every choice is local, seeded and cheap. `World.LifeOff` turns it off (the TypeScript parity traces run that way).

- **Memories that matter.** A notable `Memory` has a `Kind` (good talk, argument, gift, turned away, meal, promise kept or broken, raise, lost job, crush, first kiss, together, breakup, moved in or out, birthday, want met, heard), who it is `About`, a slant, a weight and its own slow `Fade`. Up to 14 are kept beside the journal's 16 plain lines. Once a day they settle into friendship, trust and resentment. They bias who a resident seeks out or avoids (`Life.SeekBias`) and what they raise (`Life.OfferFor`). In a talk, a strong memory about someone who is not there can pass on as gossip: a weaker second-hand memory (`Heard`, `From`) that shifts the listener's view. Each memory is passed on once.
- **Moods with causes.** Mood is the sum of labelled moodlets: the needs, the strongest memories (one per line), the surroundings (rain, sunshine, the dark, a tidy or messy home, a cosy or dark house at night, company) and timed events (a birthday, a want met, a fear touched). The emotion keeps the nine base names and adds `happy`, `sad`, `angry`, `tense` and `flirty`. It leans the decision scores and how offers are answered: an angry person snaps, a sad one wants kindness more than a joke, a cheerful one says yes more easily.
- **Wants and fears.** Each person has one or two fears from their traits (being alone, losing the job, being turned away, a messy home, the dark) and three rolling wants from traits, bonds and the day ("Talk to Jonah", "Cook something good", "Get promoted", "Fix up the house", "Flirt with Ren"...). A met want gives a moodlet and purpose. A pinned want stays until it is met, and meeting it gives a bigger moodlet and more purpose. Unpinned wants lapse after a day and a half.
- **Life goals.** `LifeGoals`: each person can hold one long-term goal of three or four steps (best cook, a real home, mend things or find a friend in someone, build a life with someone, rise at work, bring the street together, be good company, write, learn, save; and an open table, a showpiece house and being the one the lane leans on, which open after the first ones). A step reads real state: skill points, `HomeRooms` scores, tenure, the axes between two people, gatherings that were really held, shifts kept, raises, the purse. Steps come true in any order, one at a time.
  - `Suggest` gives three to five goals from the person's traits, skills, job, home and people, each with its reason. The player picks for the household. Residents pick their own within their first hours, rest a day after finishing one and give up after 24 days.
  - A step pays in a moodlet, a memory, and marks or a perk. `Perks` are permanent and each has one real effect: skills grow 25% faster, cooking leaves less mess, meals come out better, a tidier house, +4 mood, fading grudges, a warmer start with new people, fuller gatherings, better standing at work, a mark more per paid hour. Finishing a goal is told through `Life.Tell`, remembered as `goal_done` and felt for three days.
  - Changing goals keeps the steps, counts and perks. The open step's next move is offered as a want, and it leans a resident's choices by a few points.
  - `LifeGoals.HostOne` has people round for supper (14 marks; 6 in a save from before homes cost anything), for the player.
  - Left to themselves, residents set another goal aside once for a romance that has started.
- **The purse.** `HomePurse`. In a new game (`TownState.Costs`) each morning at six takes food (3 marks a person, 2 a child), upkeep of an owned home (a third of its rent), 1 mark a day for each grade of better piece, and dues of a third of what the last day's wages came to over 24. What the purse cannot meet is gone without (a poor day's eating, or a less tidy house) and never owed. A home costs 25 days' rent and sells for three quarters of it.
  - Marks buy better versions of what stands in the home, good then fine, kept by object id in `LifeState.Purse`: beds rest faster and shorten the night, baths and sinks wash faster, seats, sets and books are more fun, the kitchen cooks better and spills less, the desk teaches more. Also a supper sent in, a treat (each once a day), and a present for someone they know. Residents buy now and then, and keep 45 marks by.
  - Older saves keep their prices and have no morning bill, but may buy.
- **Something to enjoy.** `Furnish.Enjoy` gives each lane house one to three pieces that suit who lives there (a set, a record player, books, an armchair), and a desk where someone's job or traits ask for it. Only `Worlds.CreateLane` calls it, so older saves and edited houses are untouched.
- **Lines, alerts and the guide.** `Feedback` gathers what changed (friendships, skills, wants, goals, marks, mood swings), merges what happens together into one line per person with its reason, and paces them: one a person per 2.4 s, two at once, and only for the played household and the people they deal with. `Attention` lists what needs an eye: someone at home starving or worn out, rent owed or about to be missed, a guest at the door. `Guide` is the first day's seven things to try. It exists only in a new game (`PlaySession.OpenWorld`), each step is done by doing it, and it is gone for good once finished or skipped.
- **Bonds and romance.** `LifeState.Bonds` keeps where each pair stands: friendship stage (stranger → acquaintance → friend → good friend → close friend, with a drop margin), a feud (rivals, enemies), and a romance (crush → flirting → dating → partners → living together, or ex). Romance moves on offers (flirt, kiss, ask to be partners, ask to move in, break up) and on chemistry, a per-pair hash. It needs no kin, no children, teens only with teens, and an age gap of 16 years or less. Breakups come from soured memories. Moving in merges households through the economy: members, employment, purse and envelopes, and the lease. A breakup sends the one who moved back to their old home if it still stands. Promises made in a heart-to-heart are kept by talking again, or broken.
- **Pacing.** A crush starts at attraction 46 (and fades below 26); flirting must run 12 sim hours before a kiss, dating 4 days before partners, and partners a week before moving in. A visitor turned away at the door holds it against whoever was home (less for a near stranger), and grudges ease every day (more between housemates and kin). `tests/Sim/RomanceFeudTests.cs` runs two seeds for three weeks and checks the counts stay in range; `HEARTH_MEASURE=1` prints three seeds. With everyone autonomous, three seeds over 21 days gave 4 crushes, 5 flirtations, 4 datings, 4 partnerships, 1 move-in, 3 rivalries and 2 enemies (before: 3, 4, 4, 2, 2, 25 and 14).
- **Work.** Shifts kept build standing and missed ones cost it. The played person's first paid hour of the day at their own job counts as the shift kept. A run of good weeks can bring a raise, and a raise pays: wages follow the rung (they stayed on the first one before). Too many misses lose the job, which can be got back after two days. A resident on a long shift who is hungry eats lunch at work.
- **Life stages.** `LifeStages`: child (under 13), teen, young adult (18–29), adult, elder (65+). Each stage has its own need rates. Children and teens have no job, and elders nap in the afternoon. `World.AgeYearsPerDay` is one lane year a sim week by default and can be changed with `Aging.SetAgeSpeed`. A birthday is noticed once, with a moodlet, a memory, and a want for friends and kin to wish them well.
- **Saves.** Everything is optional in a save (`Agent.life`, `World.life`, the new `Memory` fields). An old save grows a life on its first tick. What each person used in the last two and a half hours is saved too (`AgentLife.Used`), so a loaded lane goes on as the saved one would. `LifeSave` repairs broken life data.
- **For the view.** `AgentSnapshot.Emotion` is unchanged (now one of 14 names). `EmotionStrength`, `MoodScore`, `MoodCause`, `LifeStage` and `PartnerOf` are added. `HudState.Life` carries the emotion, its top causes, the wants, the fears, the stage and the age. `HudBond.Stage` and `HudCard.Memo` carry the pair's stage and the memories of a person. `HudCommand.PinWant` pins a want.
- **HUD.** `LifePanel`, top left: the emotion and its top causes, stage and age, the wants (press one to pin it) and the fears. It folds to one line. The shelf's mood word shows the emotion. A person's card shows where the pair stands and the memories of them. The bonds list shows stages. `HudPreview --advance=S --lived` lets the played person live the time as a resident, for stills.
- **Tests.** `tests/Sim/LifeTests.cs`: memories, gossip, moods and causes, answers by emotion, fears and wants, friendship stages, a full courtship through moving in and breaking up, kin and teens, enemies, promises, job loss and rehire, stages and birthdays, save migration and repair, determinism. `AWeekOnTheLaneTellsAStory` runs 7 days for seeds 7 and 42. It checks that nobody starves or freezes, that memories form, that a bond changes stage and that wants are met, and it prints the lane's log. `LifeGoldenTests` keeps two-day traces of the sim with lives. Regenerate them with `HEARTH_REGEN_GOLDEN=1` only after reading the new behaviour.
- **Cost.** With every resident autonomous, a sim day took about 540 ms without lives and about 580 ms with them, on this machine. Both figures are noisy.

## Live (`core/Sim/Live/`)

Live mode is the moment-to-moment loop on top of the life layer: what people say to each other, what they do with the pieces at home, and how much they decide for themselves. Like the life layer it is local, seeded (`Life.Hash`) and cheap, with no outside calls, and off when `World.LifeOff`.

- **Conversations** (`Chatter`, `Topics`). Every talk group gets a `ChatState`. Every 3 sim minutes it has a beat: one member raises a topic and the others react. Topics are small talk, the weather and season, work, a hobby (from traits, better when shared), the town event, gossip (only from a notable memory the speaker holds about someone who is not there), a shared memory ("remember the bonfire"), flirting, deep talk, complaining, a joke and teasing. Which are offered and how likely depends on the pair's stage, romance, feelings, moods and traits. Recent topics are down-weighted. Each listener's reaction (`Chatter.Outcome`: lands, falls flat, awkward, offends) comes from the topic, their mood and feelings, the speaker's charisma and a hash. Reactions move the feelings axes, write memories ("good talk", "offended", "heard" for passed-on gossip) and moodlets, grow charisma, and stretch or cut the talk. Passers-by who like the group may join. A bored or upset member drifts off. Talk tires: after about 2½ hours of talking lately a resident takes their leave and turns away new chats for a while.
- **The player's topics.** A person's card lists "Talk about" topics (`Chatter.TopicsFor`). Picking one (`topic:ID` through the `social` command) starts a chat if needed, and the played person raises it on the next beat.
- **Pieces** (`LiveOffers`). Extra offers on top of `ObjectActions`, some only in a mood or with a trait:
  - larder and counter: cook something quick, cook a proper meal, cook for the household, cook angrily (when angry)
  - bed: relax, cuddle with your partner, brood (when low), cry it out (when sad)
  - sofa: sit and chat (pulls in someone nearby), cry it out
  - desk: study, write, plan the week (diligent)
  - bookcase: browse, read a cookbook, read poetry (night owl)
  Each has its own needs and mood effects when finished.
- **Skills** (`Skills`): cooking, charisma, writing and logic, 0–5, stored in the existing `Agent.Skills` list with part `life`. They grow with use, with diminishing returns. A level up gives a moodlet, a memory and a notice. Cooking quality (skill, care, mood and a hash) decides the meal's word ("lovely", "decent", "burnt") and the eaters' moodlet.
- **Shared meals.** Cooking for the household leaves a `SharedMeal` (one serving per member, kept 6 hours). Household members who eat at home take a serving: a moodlet "Ate Adele's lovely stew" and a memory of who cooked. The cook gets a memory and a moodlet. Residents cook for the household at meal times. Servings left after 6 hours keep in the fridge as leftovers for a day (`SharedMeal.Leftover`): a member who eats from the fridge later still gets the meal, with a smaller moodlet.
- **Lines** (`Lines`). Each topic and reaction has a bank of templates (several dozen for the common ones), some only when they fit (rain, a season, a job, a romance, a feud), filled from real context: names, the weather, the season, the job, the event, the memory being raised, how the speaker feels. A pair remembers the last 24 lines it heard (`LifeState.Said`) and a line is not picked again while it is in that list. All picks are by `Life.Hash`.
- **Plants** (`Plants`). A plant (placed, or a builtin) gets thirsty two days after it was last watered and wilts after four; a thirsty one offers "water" more strongly and a resident who notices waters it. Watering is saved (`LifeState.Watered`).
- **Autonomy** (`Autonomy`). Each person has a level, saved as `AgentLife.Autonomy`: full (default), low (only pressing needs: hunger, sleep, washing, comfort, fun, company, and going to work) or off (they never start anything themselves, the commute included). The played person is never autonomous; when they are sent to work and get there, the shift begins. A household member's card has a toggle (`HudCommand.Autonomy`).
- **Interruptions.** A resident who is starving or exhausted, or swept by strong anger or sadness, breaks off. A polite person (sociable or diligent) finishes the current line and leaves at the next beat. Others walk off mid-sentence, and the speaker gets a "cut me off" moodlet. An urgent need also stops a use in progress, but never sleep, eating, cooking or a trip. The played person only gets a notice.
- **The why.** `Decisions` keeps the parts each option's score was made of (need, nature, mood, goal, life, other). `Autonomy.Explain` names the top two for the chosen one ("Nap — Tired", "Talk to Jonah — Fancies a chat · Wants: Bring Jonah a small gift"). A resident's card shows it.
- **Queue.** Waiting uses in the HUD queue get a move-up arrow (`HudCommand.Raise`, `Live.RaiseQueued`), besides Drop and Stop. The list is the played person's own. What a household member is doing now is on their card, under Now, with a Stop (`HouseholdSay`, `HudCard.Doing`); other people cannot be stopped.
- **For the view.** `AgentSnapshot` adds `TalkTopic`, `TalkLabel`, `TalkLine`, `TalkReaction`, `TalkSpeaker`, `TalkStamp`, `Held` ("groceries", "plate", "book", "umbrella"), `Autonomy`, `WhyWhat` and `Why`. `PeopleView` lets the speaker hold the floor during a beat and plays a gesture by topic (`Play/LiveGestures.cs`: point for gossip, hand on heart for deep talk or flirting). Listeners nod, smile, tilt their head, rub their neck or look hurt. `HudState.Talks` feeds `TalkBubbles`: the topic and line over the speaker, and a one-word reaction over each listener, fading as the line ages. `Held` is not drawn yet.
- **Saves.** All new fields are optional (`Conversation.chat`, `AgentLife.autonomy`/`talked`/`carry`, `LifeState.meals`). `LifeSave` and `Save.CleanSkills` repair them. Old TypeScript saves load and live.
- **Stills.** `HudPreview --talk` stands three people together and runs their conversation. In play, `--social=jonah:topic:joke` raises a topic.
- **Tests.** `tests/Sim/LiveTests.cs` covers outcomes moving relationships, outcomes depending on the listener, gossip only from known memories, the player's topic, mood-only pieces, cooking skill and meal quality, a shared meal, low and off autonomy, the why, polite and rude interruptions, an urgent need breaking an activity, talk stamina, save round trip, repair and old saves, and a week of conversations with content.

### Reactions, standing and the journal

- **Sight** (`Live/Sight`). Two people see each other within 11 m on the same floor when no wall stands between (the lane's walls, or an edited house's own `WalkField.Walls`; doorways and furniture don't block). Pairs are checked every 2 sim minutes, distance first.
- **Reactions** (`Live/Reactions`). In sight of each other people nod, wave (friends) or greet warmly (partners, close friends), stop for a word with a friend, turn their face and their way from someone they resent, or go to someone sad they care about and comfort them. A row, a flirt, a kiss and a break-up are `Scene`s for 7 minutes: whoever sees one keeps a memory (`saw_row`, `saw_breakup`, `saw_couple`, `heartache`, `jealous`), and gossip passes it on like any other. Only someone dating, partnered or living with one of the two is jealous. Work, sleep, pressing needs and autonomy come first, the played person is never moved, and every reaction has a cooldown per pair (`LifeState.Glances`, saved).
- **Standing** (`Life/Repute`). What the lane says of someone (good cook, kind, welcoming, quarrelsome, unreliable, a flirt, stand-offish...) is worked out from the memories people hold now and never stored: at least two holders, one of them first-hand; hearsay counts half. It colours a first meeting (only by what that person has heard), who is invited, and who turns up. The person card and the life panel show it with its reason.
- **Journal** (`Life/Journal`, `JournalWords`). Things are written down as they happen, with their cause when one is held in memory. When the played person goes to bed after 19:00, or at midnight, up to six lines are picked for the recap by weight, by whom they concern and by whether they are news; small talk and visits are gathered into one line. A save keeps 28 days of at most 10 lines and 26 week summaries. `HEARTH_MEASURE=1 [HEARTH_SEEDS=7,42] [HEARTH_DAYS=14] dotnet test tests --filter JournalReading --logger "console;verbosity=detailed"` prints the recaps to read.
- **For the view.** `AgentSnapshot.ReactKind`, `ReactTarget` and `ReactStamp` drive `LiveGestures.React` (new clips: wave, look away, comfort) and where `PeopleView` turns the eyes.
- **HUD.** `JournalPanel` has the evening's card (bottom right, leaves by itself after 45 s, steps aside for any pop-up) and the Journal (shelf button or J): days, week summaries, a filter by person. Pressing a line sends `HudCommand.Focus` and the camera stays with that person until Follow or Upper. Preview: `--open=journal [--person=ID]`, `--open=recap [--read]`, `--open=card --card=standing`.
- **Tests.** `ReactionTests`, `JournalTests`.

## HUD (`src/Hud/`)

The play HUD from `../src/hud` (`hud.ts`, `action-menu.ts`, `picture.ts`) and the HUD side of `main.ts`, as Godot Control UI. `GameHud` is a `CanvasLayer`; add it, then `hud.Attach(session)`:

```csharp
var hud = new GameHud();
AddChild(hud);
hud.Attach(playSession);                       // any IHudSession
hud.Project = (p) => camera.IsPositionBehind(p) ? null : camera.UnprojectPosition(p);   // places the action card
hud.PictureChanged += (s) => s.Apply(GetViewport(), env, sun);
hud.OpenCard("ash-bed");                      // or "person:nia", "stair:ID", or OpenCard("", floorPoint, story)
hud.PortraitTexture = portraitViewport.GetTexture();   // optional live portrait; else a painted face
```

- **Session.** `IHudSession` is all the HUD needs: `State` (a `HudState`), `CardTarget`, `Post(HudCommand)` and the `Notice` event. Commands keep main.ts's names: `pace`, `use`, `stop`, `drop`, `stairs`, `walk`, `social`, `dress`, `duty`, `tenure`, `switchHome`, `money`, plus `save`, `load`, `follow`, `floor`, `walls` and `makeOver` for the app and view (`HudCommand.IsSim` tells them apart). A real session builds the state on the sim thread with `HudCapture.Capture(world, controlledId, CardTarget)` and runs sim commands there with `HudSimCommands.Apply(world, command, notice)`, so the HUD never touches the `World`. `FakeHudSession` does both in-process.
- **Parts.** The shelf (mood, portrait, purse that counts, rent note, Buy/Play, need bars that ease, pace and clock, Follow/Upper/Cut, bonds, the journal), `DutyPanel` (the workplace board), `ActionCard` (object, person, stair and floor cards, and the Stop/Drop pills), toasts, `HouseholdMenus` (People and Homes) and `PicturePanel`.
- **Goals, lines, alerts, guide.** `LifePanel` shows the goal and its open step, and ▾ opens every cause of the mood. `GoalsPanel` (from the life panel) has the household's goals, steps, perks, the goals on offer and Have people round. `PopLines` draws the small lines over heads (Picture panel, Lines over people: Show or Hide), with the short `ui-*` sounds. `AsideColumn`, bottom right, holds the alerts (press one to go there) and the first-day guide. The queue keeps clear of it. The evening's recap has the bottom of that corner and the column stands on it; when the town board comes down to meet it, the guide shows only its head and then only the most pressing alerts stay. `PursePanel` opens from the marks under the portrait; a piece's card offers a better one too.
- **Pop-ups.** As in hud.ts: opening one closes the others, Escape closes them all, a click outside closes People and Homes. Tab starts keyboard focus on the shelf (or the open pop-up); focus rings show only while moving with the keyboard. Space holds or lets the day run, 1–3 set the pace.
- **Look.** `ui/hearth.theme` is `HudTheme.Build()` saved: Outfit for text and Bricolage Grotesque for titles (`ui/fonts`, OFL). There are two grounds. Anything opened over the street is clear paper with green for what is chosen; the shelf is a dark evening strip (`HudTheme.Night`, set on the shelf over the main theme) with lamp amber for what is on. Each panel has at most one `PrimaryButton`; the rest are tinted or plain. Icons (`HudIcons`, `ui/icons`, Phosphor, MIT) are white pictures tinted where they are shown; `HudIcons.Action` picks one from an action's words, so a new action gets a fitting picture or a plain sparkle. Edit `HudTheme.cs`, then re-save with `godot --headless --path . res://scenes/HudPreview.tscn -- --write-theme`.
- **Scale.** The layer scales with the window (height / 900, so 1.2 at 1080p and 2.4 at 4K; text stays sharp through Godot's font oversampling). The Picture panel's Interface size overrides it (`user://hud.json`); its Quality and Resolution edit `View.PictureSettings`.
- **Fit.** When the shelf's full button grid would run off the right edge (at 1280×720, and at 1920×1080 with the bonds shown), it folds: Journal, Build and People stay, and the rest move into a More pop-up. If it is still too wide (1024×768, a large Interface size), the bars shorten, the parts close up and long lines end in "…" with the whole line in the tooltip. The bonds hide under 1300 logical px. The duty board and the alerts step aside while a pop-up lies over them; the queue keeps to the free part of the row over the shelf; the action card takes the nearest free place (`CardPlace`). The Picture panel scrolls when the window is short. Talk bubbles follow the speaker's drawn position and fade every frame from the sim clock and pace.
- **Check the fit.** `--fit` prints an `OVERFLOW` line for everything off the edge, cut short or lying over another panel (`HudFit`). `godot --path . res://scenes/HudPreview.tscn -- --tour=$PWD/tools/hud-tour.txt --into=OUTDIR` takes 18 stills in one run, each checked. Run it after any change to the HUD.

`scenes/HudPreview.tscn` shows the HUD alone over a still of the lane:

```bash
godot --path . res://scenes/HudPreview.tscn -- --shot=out.png --hour=11 [--open=picture|people|homes|card|more] [--queue] \
  [--toast=Saved] [--keys=Tab@10,Escape@20] [--scale=1.5] [--advance=30 [--lived]] [--pace=2] [--seed=S] [--talk] \
  [--open=goals] [--goal=cook|first] [--guide[=look,pace]] [--alerts] [--talk --pops]
```

## Families (`core/Sim/Family/`)

The design is in [docs/families.md](../docs/families.md).

- `core/Sim/Family/`: `Grown` (the one adults-only gate for romance), `Lifespan` (the calendar and its setting), `Expect` (wanting,
  asking, pregnancy, adoption, birth), `Care` (babies and toddlers), `Upbringing` (school, homework, what home leaves behind),
  `Passing` (birthdays, death, grief, what is left), `Lodging` (moving out, newcomers), `Family`/`FamilyTree` (kin and
  the tree), `FamilySave`, `LittleView` (what the view is told of the smallest). State: `LifeState.Family`, `AgentLife.Youth`.
- `core/Sim/Look/YoungLook.cs`: the body and clothes of someone under eighteen, laid over any finished look in `LookApply`. The
  render key `years` carries their age; grown people do not have it, so their figures are unchanged.
- `src/People/Growth.cs`: the same mesh and rig with shorter limbs, a larger head and a straight trunk. `person.glb` is untouched.
- `src/Play/LittleOnes.cs`: babies in the cot (a wrapped bundle), two to four year olds as small figures. In arms a baby is
  `Held` "baby" (`HeldProps`, `Posing.Cradle`).
- `src/Hud/FamilyPanel.cs`, `FamilyCapture.cs`: the Family sheet (F) and the question card.
- Props: `npm run model:cot`, `npm run model:baby` (Sculta), then `game/tools/sync-models.sh` and an import.

Trying it:

- Studio: `--row=ages` (5 to 17 and grown), `--variants="years:7;years:12"`, `--held=baby`.
- HudPreview: `--family --open=family` (the sheet), `--family=ask` (a partner asks).
- Play script: `given couple A B`, `given child A B YEARS [name]`, `given hungry ID`; `scripts/family.txt` runs the whole path.
- `HEARTH_MEASURE=1` with `--filter FamilyTests` prints a long run.

Building on it:

- Ask `Grown.Is`, `Grown.Allows` or `LifeStages.RomanceFits` for anything romantic; never compare ages again elsewhere.
- Under-fives are not in `world.Agents`; from five they are, with `Life.Youth` set. Jobs must skip anyone `!Grown.Is`.
- `Family.Relation(world, a, b)` gives "daughter", "aunt"...; `Family.Private` marks memories that are not gossip.
- The society's kept index (`SocialModel.Settled`) nudges equal feelings apart. It must go on asking `Grown` for attraction.
- `Actions.StepClear`: someone pressed into a corner tighter than their body steps to free floor on their own side of the wall.

## Creator (`src/Creator/`)

Make a Person, from `../src/creator` (`ui/shell.ts`, the panels, `library-panel.ts`, `stage/`, `mode.ts`). The model and viewmodel are in `core/Creator/` (no Godot). The Godot side only renders `CreatorVM.BuildVM(draft, flags, ui, ctx)` and runs the actions it returns.

```csharp
CreatorMode.Open(this, playSession, hud);   // Main's MakeOver: holds the pace, hides the HUD, commits on Done
// or, on its own:
var layer = CreatorLayer.Open(parent, members, focus, commit: (ms) => true, store: new FileLibraryStore());
layer.Closed += (done) => { };
```

- **Shell.** `CreatorShell` has the top bar (members with add, copy and remove; names; frame; undo/redo; shuffle with its parts menu; saved looks; Cancel; Done), the zone rail, the stage with framing and pose bars and turn buttons, and the drawer. The drawer has the crumb, title, dice, padlock and reset, tabs, search and filters, and every section kind: build pad, sliders with live preview, tiles, swatches with a free colour picker, presets, layers, body map, chips and buttons. The library shows people, outfits and styles, with Apply to, Use, Add as new person, Copy as text and Paste a look. Below are the outfit strip and dialogs. Toasts sit under the top bar, clear of the stage's feet, and the key hint shown on opening fades after 4.5 s. When the window is too small for the shell at its scale (1280×720 at the HUD scale), `CreatorLayer` shrinks it to fit, down to 0.6. `run()` follows shell.ts: several ops are one undo step, a new outfit gets selected, and changing zone resets the filters.
- **Keys.** Ctrl+Z undo (Shift for redo), Ctrl+Y redo, 1–9 zones, R shuffle, F face front, ←/→ turn, `,`/`.` step outfits. Tab and the arrows move focus. Esc closes a menu or dialog first. Unchanged, it needs a second press within 1.5 s; with changes, it asks before leaving. No key reaches the game while the creator is open.
- **Stage.** `CreatorStage` is a SubViewport with its own world: a studio backdrop and one `Person`. Looks go through the core `Pump`: one build runs on a worker, the newest look waits, and a waiting look that matches the finished one is dropped. An edit the figure on show can take is shown in place, with no new figure (`Figure.Edit`, classified by the core `LookPalette.Live`):
  - **Colours.** Skin, lips, eye sockets, cloth, hair and shoe colours are inks on a small palette: the fixed part is the vertex colour, the palette weights are in CUSTOM1, and the materials hold the palette (`core/Sim/Look/Palette.cs`). A swatch pick sets a few material parameters (under 1 ms). The face's painted layer (brows, blush, liner) is repainted on a worker and lands about 0.35 s later.
  - **Height** is the figure's world scale.
  - **One shape key** (a slider, the build pad, a sculpt drag) morphs live (`LiveShape`): the body is shaped at the key's two ends on a worker and copies of the meshes take two blend shapes; clothes, hair and lashes follow the nearest body point. The stage keeps each figure's mesh arrays (`MeshSource`) and binds the followers to the body on a worker as soon as the figure is shown (`Figure.WarmLive`, a flat grid in `LiveShape.Nearest`), and the key's two ends shape positions only, so a drag starts following in about 0.3 s (it was about 5 s, nearly all of it reading the meshes back from the renderer). Each drag step then costs about 0.25 ms. When the drag ends, the figure is cut properly in the background.
  - Anything else (a new cut, style or frame, or two keys at once) is built once the preview has rested for 250 ms.
  - The camera is the core `Turntable`, with framings aimed at the figure's joints, drag to turn and the wheel to zoom.
- **Poses.** Stand, walk, sit on a stool, and lie down on a daybed (side-on to the camera).
- **Shape by hand.** In the body and face zones, the "Shape by hand" switch shows the core `Regions` as rings on the figure, placed from its bones (face regions from its eyes). The region under the pointer lights up with its name and what a drag does. A drag moves its keys one at a time (`SculptDrag`), so the figure morphs live, and the release is one undo step. Alt-click resets a region. With the switch off, hovering the head, a hand, the legs or the feet offers chips that jump to what is worn there.
- **Story.** The ninth zone writes where a person starts (`ViewModel.Story.cs`):
  - who they are: a trait per axis, up to two fears, and a starting want with its person;
  - how they know each other member and each neighbour on the lane, e.g. old friends, siblings, exes, rivals from school or secretly fond of (romance only where ages fit);
  - up to two memories in their own words.
  - Suggest rolls a plausible story, the same every time for the same people; the drawer's dice roll another. On Done, `CreatorDraft.CommitMembers` seeds it as life data through `Life.SeedBackstory`: feelings both ways, bond stage, romance or feud, kin, memories with weight and age, fears and a pinned want.
- **Picture tiles.** A choice the figure draws is shown on the person: hair, brows, makeup, glasses, necklaces, earrings (studs and hoops, with the hair tied back), tops, bottoms, full-body wear, shoes and belts, the body, face, feature and styled presets, and the saved looks. `core/Creator/TilePictures` picks the slots, the framing, the look and a cache key; clothes are keyed without the face and makeup, so new lipstick does not redraw every garment. `TilePainter` renders them one at a time in an offscreen SubViewport, reusing its figure in place where it can, and keeps them in memory and in `user://tile-pictures/`. A glyph shows until the picture lands. Piercings, beards, face paint, hats and the other earrings keep their glyphs, because the figure does not draw them. `CreatorPreview --drawers=clothes/shoes,body/presets` takes a still of each drawer in one run.
- **Library.** Saved looks are kept in the save slot (the world's `looks`, Hearth-only) as well as `user://looks.json`. The game reads the slot first and writes both (`SlotLibraryStore`).
- **Look.** `CreatorStyle` copies the HUD theme and adds the creator's kinds (`Cr*`). Icons are drawn as strokes (`Glyph`), so they need no icon font.

`scenes/CreatorPreview.tscn` shows the creator alone with a three-person household:

```bash
godot --path . res://scenes/CreatorPreview.tscn -- --shot=out.png [--zone=face] [--tab=eyes] [--framing=head] \
  [--shuffle=4242] [--library[=outfit|styled]] [--filters] [--members=1..4] [--frames=20] [--dump] \
  [--zone=story --suggest[=SEED]] [--pose=lie] [--sculpt --hover=waist] [--live=weight:0.9,top:#2f6f4f [--exact]] [--turns=90,180] [--bench]
```

`--bench` times each kind of edit, both as a full rebuild and in place, then quits; `--bench=shape` (or a kind or key) runs only those, `--repeats=N` repeats each. `--live` applies edits in place, as a drag would; with `--exact` they are cut as a new figure, for comparison. `--turns` adds a still of the figure turned to each angle (`out-90.png`).

### A scripted player

`--script=FILE` (or the steps themselves, with `;` between) plays the running game through Godot's own input queue
(`src/Play/PlayScript.cs`): it moves the pointer, clicks and presses keys, so a step passes only if a hand could do it.
Each step prints PASS or FAIL with the reason, the end a count, and the exit code is 1 if any failed.

```
cd game && HEARTH_SHOTS=/tmp/shots godot --path . --rendering-driver vulkan --resolution 1280x720 -- \
  --script=$PWD/scripts/first-day.txt --new --hour=11 --picture=low --max-people=3 --faces=jonah,adele --passers=off
```

- Input: `click hud NAME` (a button's text, tooltip or node name; `Goals/Close` looks inside a node), `click person ID`,
  `click object ID`, `click ground X,Z`, `hover hud NAME`, `key B`, `drag right DX,DY`, `wheel up N`.
- Checks, waited for up to 40 s (three minutes for what somebody has to walk to): `expect [not] open NODE | text T | guide STEP | goal KEY | card NAME | alert ID | pop ID |
  near ID | doing ID WHAT | reaction A B | listed WHAT | pace N | build on | clear A B` (two parts that do not overlap).
- Set-up, which is not input: `given ...` (a need, the purse, a place, a guest at the door, the hour) and `see X,Z,...` (the camera).
- `shot NAME.png` saves a still in `HEARTH_SHOTS`; `wait N` frames, `wait N minutes` of the sim.
- `--max-people=N` draws few people and `--faces=ID,ID` says who. The day moves slowly while the pointer works, so a slow machine gives the same run.
- In `scripts/`: `first-day` (all seven guide steps, a goal chosen and changed), `alerts-and-cards` (each alert, a line over someone,
  Stop on a housemate's card), `purse`, and `stories` (a reaction, the recap at bedtime, the journal).

## Build (`src/Build/`)

Build mode is a port of `src/view/build-mode.ts` plus the Three.js parts of
`src/building/` (view, preview, settle, kit loader). `tools/sync-models.sh` also
copies the building kit (`src/building/assets/*.glb`) into `models/building/`.

In play, B or the HUD's Build button opens it (`Play/PlayBuild`): the sim holds (`SimThread.Pace` 0),
build mode edits a copy of the sim's world taken between substeps (the save round trip of the web
build's `play.sim.replace`), and on Done a changed house goes back with `SimThread.ReplaceWorld`.
Play's input, HUD and camera rest meanwhile. The top bar's view buttons (undo, redo, story, walls, plan) wrap to a second line when the bar would not fit the window, so Done stays on screen at 1280×720. `--build=OPS` on a play still opens it once the figures
are cut and runs `BuildScript` ops (the preview's `--script` ops below), e.g.
`--build="wait:20"` or `--build="tool:bed;click:8,6;done"`.

Entry point (sim paused while it is open):

```csharp
var build = new BuildMode();            // Node3D; add it once under the lane scene
AddChild(build);
build.Closed += keep => { var changed = build.Exit(keep); /* resume sim */ };
build.Enter(world, playCamera, laneView); // laneView optional
```

- `Enter(World world, Camera3D camera, LaneView? lane = null)` snapshots the
  household model, economy and purse, adopts the house the player stands in when
  the model has no walls (as the web build does), stands the lane's walls up and
  pauses the `LaneView`, hides the baked mesh of the adopted house, and swaps to
  its own `BuildCamera` and `BuildHud` (CanvasLayer 12).
- `Exit(bool keep = true)` returns whether the world changed. `keep: false`
  restores the snapshot (Cancel). It restores the play camera and the lane view.
- `Closed(bool keep)` fires on Done / Cancel / Escape; the caller calls `Exit`.
- Edits go through `Play.ApplyEdit/UndoEdit/RedoEdit` and bump
  `world.BuildRevision` and `BuildLife.PublishHousehold`, so the sim sees them.
- In play, `Play/PlayHouse` draws the household's house: `HouseholdView.Sync(model)` on a copy
  of `world.Building` each time the sim's `buildRevision` or world changes, plus
  `HouseholdView.HideAdopted(...)` handed to `LaneView.Retire` (kept hidden and out of physics),
  because `LaneView` only knows the baked house. Before Ash House is edited, the same drawing (`DrawnHouse`, `AshParts`)
  adds what the lane file lacks: the bathroom's wall and door, the stair, and the loft's floor, walls and furniture, which show
  once the played person is up there. It cuts the house for play as `WallCutaway` cuts the lane.

**Build to play.** A piece placed, moved or finished in build mode is a sim object
(`raised-<pieceId>`, `BuildLife.PublishHousehold`), and its node carries `hearth_use` so
`LanePick` clicks it in play like any baked object: it offers its actions, and residents path to
it, claim it and use it where it now stands. A cleared or moved piece is let go of mid-walk
(`BuildLife.LetGoOf`). When a duty needs a piece laid out (a duty post's `WantsBuild`), play opens build
mode by itself. `tests/Sim/BuildPlayTests.cs` covers a placed bed, a moved fridge, a cleared piece and
the Furnish shelf's actions.

**What the house came with.** Adopting a lane house (`BuildLife.AdoptStructure`, and on entry for an
older save) takes its furnishings into the shell as pieces with `FurniturePiece.Builtin` set, listed in
`HouseholdModel.Builtins` (`core/Sim/Town/Builtins.cs`): the beds, cupboards, larder, desk, lounge,
table, chair and lamp the lane file draws, the sinks and beds `Furnish` gave the newer houses (and any newcomer's bed), each
house's rug and Ash House's plant. Ash House's pieces that the lane file only knew as boxes (counter,
washer, dryer, phone, table, grill, yard bench, tv, bookcases, seat, stereo and the whole bathroom) are
taken in too, drawn from the building kit (`Builtins.KIT`, `LaneFixtures.PlaceKit`, also before the
house is adopted), and so are the loft's sofa and bookcase once the house is adopted. They are moved, turned, finished and cleared like placed pieces.
`BuildLife.SyncBuiltins` moves the layout's sim object and its use spot with the piece (residents let
go), takes a cleared one out (and `Furnish.Ensure` leaves it out), and puts it back on undo; room scores
count the piece where it now stands. A rug and Ash's plant become placed objects (the plant gets
thirsty). In the view `View/BuiltinDrawing` moves, hides and tints the lane file's nodes. An adopted
save without `builtins` loads as baked, and one saved with fewer of them gains the rest on entry.
`LaneFurniture` lifts the lane file's furniture onto the houses' raised floors (it was baked 0.2-0.34 m
low, which buried the plant pot and half of each sofa). A selected piece gets a gold
edge, and drops onto the floor on a spring, whichever way it is drawn. Not editable: Ash's extra yard
boxes (`ASH_SOLIDS`, no sim piece behind them). A rug can't lie on another rug.

**Ash House's bathroom** (`core/Building/AshBath`). In a new game (`Worlds.CreateLane` sets `TownState.AshBath`) a wall
from the partition to the back wall closes the tub, basin, toilet and shower in, with a door to the living room. The
walk field, the room scores and build mode's adopted shell all have it, and it can be moved or taken down like any
wall. A save from before it has no `ashBath`, and keeps its open room, edited or not. The parity world has none.

**Newcomers** (`Furnish.Settle`). When someone moves in with a household (a couple moving in together, or a person made
in the creator), the house gains a bed if it has fewer beds than people, and food storage and a sink if it has
none. A house as the lane has it takes a bed from the places set aside in it (`Furnish.SPARES`). The household's
edited house gets an ordinary placed piece instead, stood against a wall where there is room, else out in the room,
on any floor; nothing already there moves and what the player cleared stays cleared. If no place is free for a bed,
the player is told, and it is tried again each morning.

**Pieces in the way.** Placed pieces that stand on the floor are solids in the walk field
(`Occupy.FieldFromModel`, shrunk by `PIECE_CLEARANCE` each side so use spots stay clear); rugs and
pictures are not. Taken-in builtins replace their baked footprints (`WalkField.OmitPieces`).
`core/Building/Reach.cs` floods every floor on a 0.2 m grid, the ground floor from outside and the upper
ones from the stairs that lead there, with baked pieces nobody has taken in as solids too; `Validate` refuses a
placement or move that cuts a sizeable part of the house off (`furniture-walls-off`) or leaves a piece
someone could use with no reachable side (`furniture-blocks-use`). `tests/Sim/BuiltinTests.cs` covers
both.

**Rooms that matter.** `core/Building/RoomScore.cs` scores every room from the model's walls:
light (glass and lamps for the floor), size (cramped, crowded, roomy), decor (each piece's
`Catalog.DecorOf`, finish included, for the room's size) and whether it has a window. A room's
kind comes from what stands in it. `core/Sim/Life/HomeRooms.cs` scores every house on the lane
(baked houses once, edited ones on each `BuildRevision`, never per tick) and gives whoever is
indoors a moodlet ("Cosy living room +4", "Dark bedroom −4"). Build mode shows a card over each room
of the story being edited with its score and top reasons, toasts what an edit did, and shows
"Rooms +x (was +y)" under the purse. After a renovation that lifts a home 1.5 or more, a friend who
visits remembers it ("Loved what Tess did with the place"), feels it, and the lane hears of it
(`Town.Post`); renovations are saved in `LifeState.Renovations` (null on an unedited lane).

**Furnish shelf.** `Catalog.FURNISH_SHELF` (the ❦ Furnish category): bookshelf (read), two
plants (water), three rugs (shake out), two pictures (admire), a radio (listen, dance), armchair,
loveseat, two floor lamps (light) and side, coffee, night tables, dresser and wardrobe. They are the
Sculta-authored GLBs in `models/props/`, which `BuildKit` falls back to. Rugs lie under other pieces
and pictures hang over them (`Validate`). Each piece has a decor value and swatch groups
(`core/Building/Swatches.cs`: wood tones, fabrics, paints); picking a piece with Move shows its
swatches over the catalogue, "Original" first (it puts back the authored colours and drops the saved
finish, so old saves are unaffected), and the finish is saved on the piece and drawn in play
(`HouseholdView.TintProp` tints the wood or fabric surfaces by material name).

Keys as in the web build: drag to draw a wall (0.25 m / 15° snap, Shift free),
`z`/`y` undo/redo (also mid-drag: the dragged piece goes back first), `r` rotate,
`h` cycle walls (hip roof with the roof tool), `c` chimney, `Alt+d` dormer,
PageUp/PageDown story, `t` plan camera, Esc leave. Camera: right-drag orbit,
Shift+right / middle drag pan, WASD/arrows, Q/E turn, wheel zoom. Ghosts are green
or red from `Validate`, with the refusal and live `Cost` in the tooltip; the check
is throttled at 100 ms with the core `Throttle`. Placed pieces drop in on a spring.

Preview: `res://scenes/BuildPreview.tscn` opens build mode on Ash House in
`createWorld(7)`. Flags after `--`: `--shot=PATH`, `--frames=N`, `--tool=ID`,
`--hour=H`, `--picture=Q`, `--house=ID` (another lane house), `--furnish=early|late` (the newcomers' beds
and sinks, before or after build mode opens), `--script="op;op;..."` with ops `tool:ID`, `cat:ID`, `hover:X,Z[,Y]`,
`down:`/`up:`/`click:X,Z`, `drag:X,Z>X,Z` (held), `key:K`, `story:N`,
`walls:up|cut|down`, `cam:top|free`, `view:YAW,PITCH[,DIST]`, `focus:X,Z`, `wait:N`, `shot:PATH`, `print`, `done`, `cancel`,
`finish:SWATCH|original` (the piece in hand), `drawn` (where the piece in hand is drawn, its mark and
tints) and `rooms` (prints the room scores). On a play still, `--pick=raised`
projects each placed piece to the screen and prints whether the play picker hits it.
