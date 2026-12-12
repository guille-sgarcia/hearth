# Godot port: done and left to do

Status on 11 Dec 2026, branch `claude/kind-dijkstra-qv527b` (PR #182). The TypeScript build in `src/` is still the reference. It stays until everything below the "Left" heading is done. Then `src/`, `index.html`, Vite and the Tauri webview shell are removed.

`cd game && dotnet build && dotnet test tests` passes with 536 C# tests.

## Done

| Area | Where | Notes |
| --- | --- | --- |
| Project and renderer | `project.godot`, `src/Atmosphere.cs` | Forward+ on Vulkan, Jolt physics, SDFGI, SSAO, SSIL, SSR, volumetric fog, AgX. The sun follows the sim's `Time.SunDirection`. |
| Simulation | `core/Sim/` | All of `src/sim`. The rng is bit-exact. Golden traces match the TS within 1e-6 for 2 days on 2 seeds. A sim day takes about 1.1 s in C# against 4 s in TS. |
| Sim thread | `core/Sim/SimThread.cs` | Own thread, 50 ms substeps, lock-free snapshot, command queue. Replaces the web worker. |
| Saves | `core/Sim/Save.cs` | Same JSON as `serializeWorld`, byte for byte, so old saves load. Wrong-typed values are repaired as the TS does. |
| Building model | `core/Building/` | All of `src/building` except its Three.js files. |
| Economy | `core/Economy/` | All of `src/economy`. |
| Looks | `core/Sim/Look/` | Catalogue, project, validate, migrate, edit, filter, genetics, library, random, presets, stages and shape keys. Checked byte for byte against a TS fixture. |
| Relationships, character mind | `core/` (Deps replaced) | Full ports with their node:test cases. |
| World view | `src/View/` | Lane index from glTF extras, lights by the clock, PBR materials, wet surfaces, interior reflection probes, sprung doors, wall cutaway, rain, wind, the sky shader, picture presets, house numbers, sinks, picking. |
| People | `src/People/` | MakeHuman body with blend-shape face moves. Skin shader with painted face, makeup, glasses and jewellery. Clothes cut from the body field (tees, tops, sweater, cardigan, shirt, hoodie, dress, trousers, shorts, skirts, belts). Lofted shoes with real heels. Locks hair with swinging chains. Poses for idle, walk, sit, sleep, talk and work, with IK feet. Builds off the main thread. |
| HUD | `src/Hud/`, `ui/hearth.theme` | Shelf, needs, mood, bonds, money, clock and pace, duty board, action cards, People and Homes menus, toasts, picture panel. Scales to 4K. Keyboard focus, Esc closes pop-ups. |
| Build mode | `src/Build/`, `scenes/BuildPreview.tscn` | Every tool and key from build-mode.ts. Ghosts are green or red from `Validate`, with live cost. Throttled drag. Catalogue thumbnails. Kit GLBs synced to `models/building/`. Free and top-down build camera. Pieces drop in on a spring. |
| Play | `src/Play/`, `src/Main.cs` | The sim drives the lane and people. Clicking opens HUD cards. Tab switches person, pace keys, F5/F9 quick save and load, follow camera, F3 debug overlay. |

## Left

### Must have before the web build can go

1. **Build mode hookup.** The build mode UI is ported (`src/Build/`, see the README's Build section). Still to do:
   - Done: B or the HUD's Build button opens build mode from play (`src/Play/PlayBuild.cs`). The sim holds, build mode edits a copy of its world, and on Done a changed house goes back with `ReplaceWorld`. `--build=OPS` takes a still of it.
   - Done: play draws the household's house with `HouseholdView` (`src/Play/PlayHouse.cs`), re-read from the sim whenever `buildRevision` or the world changes (an edit, a load, a switched home). The lane's own drawing of the adopted house is retired (`LaneView.Retire`: hidden each frame after the cutaway, out of physics). The house is cut for play like the lane's: inside, camera-side walls and partitions stub and the stories above go.
   - Done: the edited house has collision on the lane's layers (1 world: walls, floors and tile floors, stairs, roofs, window frames, pieces; 2 street walls, which the camera respects unless the person is in or beside the house; 4 door leaves on kinematic bodies). Added doors swing on the lane's sprung hinge. Hidden upper stories and put-away openings leave physics. The adopted house has no doors of its own (its doorways are gaps), so only doors placed in build mode swing.
   - Done: only the story being edited shows, as in the web build (roofs with the walls up).
   - Done: the roof's shingle or slate covering is laid as 1 m kit modules instead of one module stretched over the whole roof (which smeared its tabs into stripes with the deck between).
   - Done: every catalogue card has its picture (the kit GLBs in `models/building/` were missing; `tools/sync-models.sh` copies them). The pictures render one at a time, so at very low frame rates they fill in over several seconds. `scroll:PX` scrolls the catalogue in scripts. Toasts and painting (inside paint, floor finishes) checked in stills.
2. **Creator (Make a Person).**
   - Done: the model in `core/Creator/` (40 tests), the viewmodel (`ViewModel*.cs`, from `viewmodel.ts`) with its 37 cases (creator-viewmodel, creator-labels, creator-review-fixes), the Godot UI and stage in `src/Creator/`, and the Play hookup: the HUD's "Make over" opens the creator for the played person's household, Done commits through `CreatorDraft.CommitMembers` on the sim thread, Cancel changes nothing.
   - Missing: colour changes rebuild the figure, because People bakes colours into vertex colours (no recolour fast path). Shape drags also rebuild once the drag rests (the web morphs the skin live). The old figure stays on show meanwhile.
   - Missing: shaping by hand on the body (sculpt), stage hotspots and region highlights, and the Lie pose.
   - Missing: tile drawings for hair, makeup and accessories. Those tiles show a coloured disc; garments have silhouettes.
   - Missing: the save slot does not keep the library. Saved looks live in `user://looks.json`.
3. **Tests that need a renderer.**
   - The look suites are ported: 87 TS cases became 111 C# tests.
   - Still unported because they test three.js or the DOM: creator-hair-bounds, the creator mode and stage tests, and the figure suites (wear, wear-fit, wear-hang, human, key-stage). They need Godot-side tests against `src/People`, or render checks.
4. **Desktop packaging and CI.**
   - Godot export presets for Windows and macOS.
   - A CI job that runs `dotnet test` and exports.
   - The `models/` sync done in CI, since the art still lives in `public/models`. Move it into `game/` when the web build goes.
   - Save-file location: `user://` against the Tauri app-data path. Migrate the existing `hearth-save.json`.
5. **Remove the web build:** `src/`, `test/`, `index.html`, `studio.html`, Vite, `src-tauri`. Then rewrite `docs/engine.md`, `docs/architecture.md` and `docs/desktop.md` for Godot.

### Play and view gaps

- **Missing objects:**
  - Ash House's upper floor, porch, stoop, stairs, bathroom and bookcase kit pieces from `src/building/assets`: copy them in through `tools/sync-models.sh`. The build-mode work is adding this.
  - Furniture that vanishes in some views: the sofa disappeared in an old conversation still. Not reproduced: with `--social=adele:chat --sim-minutes=0.4` (Adele on the sofa, Mira talking to her) and other conversation stills the sofa draws. `--use=OBJECT` stages a seated person for such stills.
- **Not yet drawn:**
  - Riders: there is no cab in the view yet (`src/view/street-ride.ts`).
  - Front steps (`front-steps.ts`).
- **People and objects:**
  - Held and carried items aren't shown.
  - Seat, appliance and yard contact probes are missing (`seat-contact.ts`, `appliance-contact.ts`, `yard-contact.ts`, `clip-contact.ts`).
  - Stair picking.
- **Bugs:**
  - Fixed: rain drew indoors. The streak shader now drops any drop under a building's wall tops, whatever the particle collision did (fast drops stepped through the shelter boxes, and the height field saw the floor with the roof cut away). Drops above the wall line over a cut-away house still show, as they should.
  - Fixed: the "floating bars" were doorway heads (`ash_door_head`, trim over the partition doorway at 2.2 m) left standing when the partitions round them came down. Door heads now cut with the jambs.
- **Picture:** the washed-out play stills were the Low preset, not the HUD: a still's `--picture=low` was saved to the shared `user://picture.json`, so later stills ran on Low (no SDFGI or SSAO; the sky's full ambient flattened every surface). A still's `--picture` is no longer saved, and Low takes less sky ambient (`PictureSettings.AmbientScale`). Still to check: Low shows no sun shadows in stills. `--hud=off` takes a still without the HUD for comparisons.
- **Content:** with seed 7 the street is empty (5 residents). Add more walkers, or test a seed with more people.

### People gaps

- **Faces:**
  - Deep skin renders lighter and shinier than the neck.
  - Base-layer makeup is faint.
- **Hair:** the buzz cut has a dark patch on the crown.
- **Clothes:** the dress shows a slit on one side.
- **Sleep:**
  - The side-lying nap and its arm solver aren't ported.
  - The head isn't fitted to the pillow (`LieFit`).
  - Knees stand high.
- **Feet:** planting runs only while standing, not while walking.
- **Build time:** 0.5–1.1 s per figure on a quiet machine. Aim for under 0.5 s by caching more per shape.

### Quality bar (after parity)

- Authored or motion-captured animation clips in an AnimationTree, in place of procedural poses. Facial animation and lip shapes.
- Baked lightmaps for the static street, keeping SDFGI for interiors. Hand-placed reflection probes.
- Audio: an adaptive score, ambience, footsteps by surface, and a gibberish voice.
- Telemetry, crash reports, controller support and accessibility options.
- A frame-time budget, for example 60 fps at 1080p on a mid-range GPU, checked in CI.

## How to check the port

- **Golden traces:** `npx tsx game/tools/golden.ts` writes `tests/fixtures/golden-*.json`. The C# must match within 1e-6.
- **Save fixtures:**
  - `game/tools/save-fixture.ts`
  - `game/tools/export-fixtures.ts`
  - `game/tools/save-repair-fixture.ts`
- **Look fixture:** `game/tools/look-modules-fixture.ts`.
- **Stills:**
  - Command: `godot --path game -- --shot=out.png --hour=H --weather=W --sim-minutes=N`
  - `scenes/Studio.tscn` for people.
  - `scenes/HudPreview.tscn` for the HUD.
  - `scenes/BuildPreview.tscn` for build mode, once it lands.
