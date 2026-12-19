# Hearth on Godot 4 (C#)

This is the native rewrite of Hearth. The TypeScript and Three.js build in `../src` is the reference while the port runs. Once this build covers it, that build goes away.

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
| `models/` | A git-ignored copy of `../public/models`, filled by `tools/sync-models.sh`. Godot writes import files beside its sources, so it never imports straight from `public/`. |

## Rules for the port

- **Same behaviour.** The C# sim must produce the same world as the TypeScript one from the same seed. That holds because `rng` is ported bit for bit, steps use the same 50 ms substep, and floating-point maths uses `double`, as JavaScript does. Golden traces exported from the TypeScript build (`tests/golden/`) check this.
- **Same saves.** `System.Text.Json` with camelCase names reads and writes the same `hearth-save.json` schema, so saves carry over.
- **The view never decides for the sim**, as in `docs/architecture.md`.

## Run

```bash
dotnet build
dotnet test tests
godot --path .                       # the game (Godot 4.5 .NET build)
godot --path . -- --shot=out.png --hour=18.5 --overcast=0.3   # render a still and quit
```

## World view (`src/View`)

`LaneView` takes the imported `cinder-lane.glb` and a `LaneState` (hour, weather, where the people stand, which lamps are switched on, play walls) and draws it. The sim will fill `LaneState` later; the view never writes back.

- **Metadata.** Blender custom props reach Godot as one node meta entry, `extras` (a Dictionary; numbers arrive as floats, so `hearth_exterior` is `1.0`). `HearthMeta` reads them. Godot turns dots in node names into underscores (`Seat.kit.003` becomes `Seat_kit_003`). `LaneIndex` builds the lane from them: structures (plan rectangles from each `*_floor`), walls, roofs, doors, sockets, lanterns, panes, chunks and furniture by `hearth_id`.
- **Pieces.** `LaneMaterials` (PBR by material name, wet streets, window glow, distance fade), `LaneLights` (sockets, porch sconces, lanterns, `LampClock.Darkness`), `LaneDoors` (sprung hinges, kinematic leaves), `LaneCollision` (layer 1 world, 2 exterior walls the camera respects, 4 doors), `WallCutaway`, `InteriorProbes`, `Rain`, `Wind`, `LaneSky` (the web build's sky as a sky shader), `HouseNumbers`, `LaneFixtures`, `LanePick`, `PictureSettings` (`user://picture.json`).
- **Flags.** `--weather=clear|cloudy|fog|rain|storm`, `--picture=low|medium|high`, `--walls=cut|down|up`, `--at=x,z`, `--frames=N`, besides `--shot`, `--hour` and `--overcast`.
- **Camera.** `OrbitCamera` chases the played person on a critically damped spring (`Anim.Spring`, 0.22 s half-life; a jump over 6 m snaps) and leans 0.45 s ahead of their walk, capped at 1.2 m. A sphere cast keeps it out of walls. C starts a slow cinematic orbit (a drag stops it). When the played person starts a talk, `Pull` leans the focus to the pair, closes in by about a fifth, lowers the angle and blurs the far distance for a few seconds.
- **Sound (`src/Audio`).** `Soundscape` makes its buses at start (Music, Ambience, Outside with a low-pass that closes indoors, Effects, Interface) and plays: day and night beds (birds fade in with daylight, crickets at night, wind following `Wind.Now`, rain following the weather), footsteps by surface from each figure's `Footfall` (floor indoors, street, grass, by the ray-cast material), doors as `LaneDoors` swing and shut, a click on every button and a chime on notices, and a calm day and night score that crossfade. The rules are Godot-free (`SoundRules`, tested). Every sound is synthesized by `tools/make-audio.py` (numpy and ffmpeg, about 20 s) into `audio/*.ogg`, so nothing is licensed. Volumes (All, Music, Ambience, Steps and doors, Interface) are sliders in the Picture and sound panel, saved to `user://sound.json`, quiet by default.
## People (`src/People/`)

The figure pipeline from `../src/view/figure` and `../src/view/character.ts`. A body comes from the baked MakeHuman asset (`models/human.bin`):

- `HumanAsset` loads it, `HumanMorph` applies the macro and slider targets, `PersonShape` shapes the body (house style, trunk, shoe lift) and measures its landmarks.
- `BodyMesh` makes a `Skeleton3D` with 17 bones and a skinned `ArrayMesh`. The six face moves, the blink and the hand shapes are blend shapes.
- `SkinPaint` paints the lips, brows, liner and blush as vertex colour. `Materials` holds the skin, cloth and hair shaders.
- `Outfit` and `Hair` cut clothes and hair from the body's distance field (`Field`). `Shoes` are lofted meshes as in shoes.ts: a last of rounded cross-sections fitted to the person's own (tipped) foot, the upper cut along a smooth topline, the sole the footprint stood up as a wall, patches, laces and straps as tubes, and a real stiletto under a pump. A shoe's parts are one mesh, each part's colour and finish picked in the shader by the part number in its UV (`Materials.Shoe`). `--row=shoes --view=feet` shows them.
- `FacePaint` paints the face as in facepaint.ts, on a 1024² image over the face (a halved multiply layer and an RGBA over layer): light planes, blush, contour, lid shadow styles (wash, crease, halo, smoky, cut), liner styles (tight, wing, graphic, lower, classic), lashes, and brows hair by hair in five shapes. The skin shader reads it by rest position, masked to the front of the head. `Wear` adds glasses (round, rect, cat, aviator, with tinted lenses), studs and hoops at the ear lobes, and a chain, pendant or pearls laid on the body field. `--row=faces --view=heads` shows them; `HEARTH_FACE_DEBUG=<dir>` saves the paint layers.
- Lying and standing are measured on the posed body (`Lying.cs`: point sets of the seat, the shoulder blades and each sole, carried by their bones). Asleep, each knee bends until its sole meets the seat's plane and the back eases down until the shoulder blades do (settleLyingLegs/Back in character.ts); the seat is put on the mattress (`Person.BedHeight`). Standing on uneven ground (`Person.Ground`), the leg over the higher ground is bent by two-bone IK so each sole stands on the ground under it. `--pose=sleep` lays the row on beds; `--ground=step:0.1` or `--ground=slope:0.25` tests the planting and prints each sole's gap.
- `Posing` ports the poses as the base each clip is added to. Hair and skirt hems swing on extra bones (`HairSwing`) in the `Wind`.
- **Motion (`src/Anim`, Godot-free and tested; `People/Animator`).** Clips are keyframes authored in code (`Clips`): idle with weight shifts, stroll, walk and run in a 1-D blend space by speed, sit down and stand up, sitting, talking, working and sleeping loops, and gestures (beat, open hands, shrug, point, nod, tilt, laugh, sigh, look up, stretch, stir, rub neck, bite). `Mixer` crossfades base states, `OneShots` plays gestures with envelopes over them, and additive layers add breathing, a mood slump, and a spring-smoothed head and eye look-at (the talk partner's head, the object in use, a passer-by). `Gait` measures each walk clip's stride by forward kinematics, so the cycle runs at ground speed; the standing foot is locked by IK until it lifts, and each footfall raises `Person.Footfall`.
- **Faces (`Anim/Face`).** `FaceMap` is the read-only table from the sim's emotion (content, cheerful, happy, flirty, hungry, tired, bored, grubby, lonely, sad, restless, uneasy, tense, angry, asleep) and its strength to an `Expression` (smile, frown, brows, pucker, jaw, lids, saccade rate, droop, slump, energy). Unknown emotions read as content, so new sim emotions plug in by adding a row. On top: blinks (sometimes doubled), saccades, lip flap from `Babble` while speaking (`Turns` takes turns in a talk), a listening smile, chewing, and a smile or a wince for a few seconds when a new memory lands (`AgentSnapshot.MemoryStamp`/`MemorySlant`).
- **Skin and hair shading.** Skin wraps light with a tint of its own colour, has region roughness (T-zone shinier, body and cheeks duller), and deep skin keeps the face's sheen with the neck's. Hair has a two-lobe strand highlight with jitter along the strands, normals that face away bent to the view, and locks that thin out at their tips.
- Every top and bottom of the web build is cut (`Outfit`): tee, tank, sweater, a cropped V over a collared layer, an open cardigan over a scoop top, a shirt with a stand-and-fall collar laid round the neck as a two-sided sheet (it shades the cloth under it), a hoodie with its hood rolled round the neck and two drawstring cords, and a dress that sways on four hem bones like a skirt. A belt is a leather band drawn crisp by the cloth shader between two rest heights (`Materials.Band`), standing out from the cloth where it shows, with a metal buckle (frame, bar, prong) on the hips. `--row=tops` shows them all.
- Hair (`Hair`, `HairLocks`) is a groomed volume with clumped locks grown over it as locks.ts grows them: rooted on the head, combed from the part, falling and sliding over the hair, ears and shoulders, tapered, shaded leaning to the hair's mass; curls are coils, crop and side part brushed tufts. As in hairrig.ts, hanging hair rides a fan of five chains round the head (each vertex between its two nearest chains, at the link at its height) and a pony (tied high) or tie (tied low at the nape) hangs its tail, a sheaf of locks, on its own chain; each chain is a `HairSwing` kept out of the head, neck and back.

A build runs across the cores: the body's blend shapes and paint, the body's field, then the top, the bottom, the shoes and the hair side by side; only the Godot meshes and materials are made on the main thread (`SkinnedPiece` makes them on first use). The shaped body and its fields are kept per shape (`PersonShape.ShapeKept`, `BodyFields`, like `remember` in build.ts), so a new outfit, hair, colour or height rebuilds only what changed. The field's far side is the distance through the nearest band cell (separable, parallel) in place of the web build's serial chamfer and flood. `--stages` prints where the time went.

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

More studio flags: `--sheet=N,STEP` writes N frames STEP apart (`out-00.png`, ...), `--speed=M/S` and `--clip=NAME` (with `--live`), `--emotion=NAME:STRENGTH` and `--emotions=a,b,c` (one figure per emotion), `--look=x,y,z`, `--talk` (lip flap), and `--feet` (prints the ankles per frame of a live walk, to check for sliding).

## Play (`src/Play/`)

`Main` starts the sim and plays it: `PlaySession` runs a `SimThread` on `createWorld(7)` (or the save slot in `user://save.json`), and each frame its newest snapshot fills the `LaneState` (hour, `weatherAt`, lamp switches, bodies for the doors). The drawn sun is the sim's (`Time.SunDirection`).

- **People.** `PeopleView` keeps one `Person` per agent. Figures take one to two seconds each, so they are cut on a builder thread, the played person and the nearest first, and cut again when a look changes. `Placing` poses them from the action and channels as `character.ts` does: walk and idle from the speed, a use played toward its hold point, sat on the seat's cushion with its facing, lying in bed, talking toward the partner, working at a desk or shift. `LookBridge` turns the sim's look into the figure's.
- **Input.** Left click: a person, a piece or the floor opens the HUD's card (without a HUD: the piece's first offer, or a walk). Tab plays the next household member (Shift+Tab back). Space or P holds the day, 1-3 set the pace, F5 saves, F9 loads, F3 shows fps, the sim's substep time, the agents and the build queue. Right drag turns the camera, the wheel zooms; the camera follows the played person.
- **HUD.** `PlaySession` is the HUD's `IHudSession`; it also gives `Snapshot`, `Controlled`/`ControlledId`, `Post(Func<World, World>)`, `Use`/`Walk`/`Stop`/..., `Control(id)`, `Click` and `Notice`.
- **Flags.** `--sim-minutes=N` runs the sim ahead before the first frame, `--hour=H` sets its clock, `--new` skips the save, `--play=ID`, `--seed=S`, `--sync-builds`, `--debug`. For stills: `--social=ID:OFFER`, `--walk=X,Z`, `--use=OBJECT` (the played person takes its first offer), `--build=OPS` (opens build mode and runs `BuildScript` ops), `--hud=off`. A still's `--picture` is not saved. A `--shot` waits for every figure before it settles.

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
- **Pop-ups.** As in hud.ts: opening one closes the others, Escape closes them all, a click outside closes People and Homes. Tab starts keyboard focus on the shelf (or the open pop-up); focus rings show only while moving with the keyboard. Space holds or lets the day run, 1–3 set the pace.
- **Look.** `ui/hearth.theme` is `HudTheme.Build()` saved: Outfit and Fraunces (`ui/fonts`, OFL), style.css's paper, ink and greens, rounded panels and pill buttons with hover, press and focus styles. Edit `HudTheme.cs`, then re-save with `godot --headless --path . res://scenes/HudPreview.tscn -- --write-theme`.
- **Scale.** The layer scales with the window (height / 900, so 1.2 at 1080p and 2.4 at 4K; text stays sharp through Godot's font oversampling). The Picture panel's Interface size overrides it (`user://hud.json`); its Quality and Resolution edit `View.PictureSettings`.

`scenes/HudPreview.tscn` shows the HUD alone over a still of the lane:

```bash
godot --path . res://scenes/HudPreview.tscn -- --shot=out.png --hour=11 [--open=picture|people|homes|card] [--queue] \
  [--toast=Saved] [--keys=Tab@10,Escape@20] [--scale=1.5] [--advance=30] [--pace=2]
```

## Creator (`src/Creator/`)

Make a Person, from `../src/creator` (`ui/shell.ts`, the panels, `library-panel.ts`, `stage/`, `mode.ts`). The model and viewmodel are in `core/Creator/` (no Godot). The Godot side only renders `CreatorVM.BuildVM(draft, flags, ui, ctx)` and runs the actions it returns.

```csharp
CreatorMode.Open(this, playSession, hud);   // Main's MakeOver: holds the pace, hides the HUD, commits on Done
// or, on its own:
var layer = CreatorLayer.Open(parent, members, focus, commit: (ms) => true, store: new FileLibraryStore());
layer.Closed += (done) => { };
```

- **Shell.** `CreatorShell` has the top bar (members with add, copy and remove; names; frame; undo/redo; shuffle with its parts menu; saved looks; Cancel; Done), the zone rail, the stage with framing and pose bars and turn buttons, and the drawer. The drawer has the crumb, title, dice, padlock and reset, tabs, search and filters, and every section kind: build pad, sliders with live preview, tiles, swatches with a free colour picker, presets, layers, body map, chips and buttons. The library shows people, outfits and styles, with Apply to, Use, Add as new person, Copy as text and Paste a look. Below are the outfit strip, dialogs and toasts. `run()` follows shell.ts: several ops are one undo step, a new outfit gets selected, and changing zone resets the filters.
- **Keys.** Ctrl+Z undo (Shift for redo), Ctrl+Y redo, 1–8 zones, R shuffle, F face front, ←/→ turn, `,`/`.` step outfits. Tab and the arrows move focus. Esc closes a menu or dialog first. Unchanged, it needs a second press within 1.5 s; with changes, it asks before leaving. No key reaches the game while the creator is open.
- **Stage.** `CreatorStage` is a SubViewport with its own world: a studio backdrop and one `Person`. Looks go through the core `Pump`: one build runs on a worker, the newest look waits, and a waiting look that matches the finished one is dropped. Hover and drag previews wait 250 ms, then build. The camera is the core `Turntable`, with framings aimed at the figure's joints, drag to turn and the wheel to zoom.
- **Look.** `CreatorStyle` copies the HUD theme and adds the creator's kinds (`Cr*`). Icons are drawn as strokes (`Glyph`), so they need no icon font.

`scenes/CreatorPreview.tscn` shows the creator alone with a three-person household:

```bash
godot --path . res://scenes/CreatorPreview.tscn -- --shot=out.png [--zone=face] [--tab=eyes] [--framing=head] \
  [--shuffle=4242] [--library[=outfit|styled]] [--filters] [--members=1..4] [--frames=20] [--dump]
```

## Build (`src/Build/`)

Build mode is a port of `src/view/build-mode.ts` plus the Three.js parts of
`src/building/` (view, preview, settle, kit loader). `tools/sync-models.sh` also
copies the building kit (`src/building/assets/*.glb`) into `models/building/`.

In play, B or the HUD's Build button opens it (`Play/PlayBuild`): the sim holds (`SimThread.Pace` 0),
build mode edits a copy of the sim's world taken between substeps (the save round trip of the web
build's `play.sim.replace`), and on Done a changed house goes back with `SimThread.ReplaceWorld`.
Play's input, HUD and camera rest meanwhile. `--build=OPS` on a play still opens it once the figures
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
  because `LaneView` only knows the baked house. It cuts the house for play as `WallCutaway` cuts the lane.

Keys as in the web build: drag to draw a wall (0.25 m / 15° snap, Shift free),
`z`/`y` undo/redo (also mid-drag: the dragged piece goes back first), `r` rotate,
`h` cycle walls (hip roof with the roof tool), `c` chimney, `Alt+d` dormer,
PageUp/PageDown story, `t` plan camera, Esc leave. Camera: right-drag orbit,
Shift+right / middle drag pan, WASD/arrows, Q/E turn, wheel zoom. Ghosts are green
or red from `Validate`, with the refusal and live `Cost` in the tooltip; the check
is throttled at 100 ms with the core `Throttle`. Placed pieces drop in on a spring.

Preview: `res://scenes/BuildPreview.tscn` opens build mode on Ash House in
`createWorld(7)`. Flags after `--`: `--shot=PATH`, `--frames=N`, `--tool=ID`,
`--hour=H`, `--picture=Q`, `--script="op;op;..."` with ops `tool:ID`, `cat:ID`, `hover:X,Z[,Y]`,
`down:`/`up:`/`click:X,Z`, `drag:X,Z>X,Z` (held), `key:K`, `story:N`,
`walls:up|cut|down`, `cam:top|free`, `view:YAW,PITCH[,DIST]`, `focus:X,Z`, `wait:N`, `shot:PATH`, `print`, `done`, `cancel`.
