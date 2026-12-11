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
## People (`src/People/`)

The figure pipeline from `../src/view/figure` and `../src/view/character.ts`. A body comes from the baked MakeHuman asset (`models/human.bin`):

- `HumanAsset` loads it, `HumanMorph` applies the macro and slider targets, `PersonShape` shapes the body (house style, trunk, shoe lift) and measures its landmarks.
- `BodyMesh` makes a `Skeleton3D` with 17 bones and a skinned `ArrayMesh`. The six face moves, the blink and the hand shapes are blend shapes.
- `SkinPaint` paints the lips, brows, liner and blush as vertex colour. `Materials` holds the skin, cloth and hair shaders.
- `Outfit`, `Shoes` and `Hair` cut clothes, shoes and hair from the body's distance field (`Field`).
- `Posing` ports the poses. Hair and skirt hems swing on extra bones (`HairSwing`) in the `Wind`.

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

## Play (`src/Play/`)

`Main` starts the sim and plays it: `PlaySession` runs a `SimThread` on `createWorld(7)` (or the save slot in `user://save.json`), and each frame its newest snapshot fills the `LaneState` (hour, `weatherAt`, lamp switches, bodies for the doors). The drawn sun is the sim's (`Time.SunDirection`).

- **People.** `PeopleView` keeps one `Person` per agent. Figures take one to two seconds each, so they are cut on a builder thread, the played person and the nearest first, and cut again when a look changes. `Placing` poses them from the action and channels as `character.ts` does: walk and idle from the speed, a use played toward its hold point, sat on the seat's cushion with its facing, lying in bed, talking toward the partner, working at a desk or shift. `LookBridge` turns the sim's look into the figure's.
- **Input.** Left click: a person, a piece or the floor opens the HUD's card (without a HUD: the piece's first offer, or a walk). Tab plays the next household member (Shift+Tab back). Space or P holds the day, 1-3 set the pace, F5 saves, F9 loads, F3 shows fps, the sim's substep time, the agents and the build queue. Right drag turns the camera, the wheel zooms; the camera follows the played person.
- **HUD.** `PlaySession` is the HUD's `IHudSession`; it also gives `Snapshot`, `Controlled`/`ControlledId`, `Post(Func<World, World>)`, `Use`/`Walk`/`Stop`/..., `Control(id)`, `Click` and `Notice`.
- **Flags.** `--sim-minutes=N` runs the sim ahead before the first frame, `--hour=H` sets its clock, `--new` skips the save, `--play=ID`, `--seed=S`, `--sync-builds`, `--debug`. A `--shot` waits for every figure before it settles.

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
