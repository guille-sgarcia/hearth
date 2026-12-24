# Godot port: done and left to do

Status on 11 Dec 2026, branch `claude/kind-dijkstra-qv527b` (PR #182), updated 19 Dec 2026 when `game/` became the game and the smaller `godot/` and `sim/` rewrite was removed. The TypeScript build in `src/` is no longer the reference for the sim: the golden traces are C#-owned snapshots now (see the README's Rules). It stays in the tree until everything below the "Left" heading is done.

`cd game && dotnet build && dotnet test tests` passes with 690 C# tests (20 Dec 2026) on Godot.NET.Sdk 4.7.2.

## Done

| Area | Where | Notes |
| --- | --- | --- |
| Project and renderer | `project.godot`, `src/Atmosphere.cs` | Forward+ on Vulkan, Jolt physics, SDFGI, SSAO, SSIL, SSR, volumetric fog, AgX. The sun follows the sim's `Time.SunDirection`. |
| Simulation | `core/Sim/` | All of `src/sim`. The rng is bit-exact. Golden traces matched the TS within 1e-6 for 2 days on 2 seeds until the lane got nine residents; they are C# snapshots since. A sim day takes about 1.1 s in C# against 4 s in TS. |
| Residents | `core/Sim/World.cs`, `Workplaces.cs`, `Link.cs` | Soren (Cedar), Maren (Willow), Tess (Moss) and Hugo (Orchard), from the retired `sim/` rewrite. They and Nia work the ferry, orchard, kiln market, clinic and reading room. A hungry resident eats lunch on shift. |
| Sim thread | `core/Sim/SimThread.cs` | Own thread, 50 ms substeps, lock-free snapshot, command queue. Replaces the web worker. |
| Saves | `core/Sim/Save.cs` | Same JSON as `serializeWorld`, byte for byte, so old saves load. Wrong-typed values are repaired as the TS does. |
| Building model | `core/Building/` | All of `src/building` except its Three.js files. |
| Economy | `core/Economy/` | All of `src/economy`. |
| Looks | `core/Sim/Look/` | Catalogue, project, validate, migrate, edit, filter, genetics, library, random, presets, stages and shape keys. Checked byte for byte against a TS fixture. |
| Relationships, character mind | `core/` (Deps replaced) | Full ports with their node:test cases. |
| World view | `src/View/` | Lane index from glTF extras, lights by the clock, PBR materials, wet surfaces, interior reflection probes, sprung doors, wall cutaway, rain, wind, the sky shader, picture presets, house numbers, sinks, picking. |
| People | `src/People/` | MakeHuman body with blend-shape face moves. Skin shader with painted face, makeup, glasses and jewellery. Clothes cut from the body field (tees, tops, sweater, cardigan, shirt, hoodie, dress, trousers, shorts, skirts, belts). Lofted shoes with real heels. Skirts, dresses and hair on a small cloth solver. Poses for idle, walk, sit, sleep, talk and work, with IK feet. Builds off the main thread. |
| HUD | `src/Hud/`, `ui/hearth.theme` | Life goals panel, purse panel, lines over people, alerts, first-day guide. Shelf, needs, mood, bonds, money, clock and pace, duty board, action cards, People and Homes menus, toasts, picture panel. Scales to 4K. Keyboard focus, Esc closes pop-ups. |
| Speed | `src/Play/Bench.cs`, `src/View/LaneBatches.cs`, `src/People/Figure{Mesh,Cut,Cache}.cs`, `src/View/FrameKeeper.cs` | `--bench` measures five stops. The lane is drawn in batches, people have LODs and a disk cache, and the render scale can follow the card. Numbers in `docs/status.md` (23 Dec 2026). |
| Build mode | `src/Build/`, `scenes/BuildPreview.tscn` | Every tool and key from build-mode.ts. Ghosts are green or red from `Validate`, with live cost. Throttled drag. Catalogue thumbnails. Kit GLBs synced to `models/building/`. Free and top-down build camera. Pieces drop in on a spring. |
| Play | `src/Play/`, `src/Main.cs` | The sim drives the lane and people. Clicking opens HUD cards. Tab switches person, pace keys, F5/F9 quick save and load, follow camera, F3 debug overlay. |
| Reactions, standing, journal | `core/Sim/Live/Reactions.cs`, `core/Sim/Life/Repute.cs`, `core/Sim/Life/Journal.cs`, `src/Hud/JournalPanel.cs` | New, not from the web build. People react to what they see and keep it as memories; the household gets an evening recap and a Journal panel. |

## Left

### Must have before the web build can go

1. **Build mode.**
   - Done: it is wired into play. B or the HUD's Build button opens it and holds the sim. The edited house goes back to the sim, is drawn in play with collision, and doors placed in build mode swing.
   - Fixed: the stripy roof, blank thumbnails, and lower stories showing. Details are in the README's Build and Play sections.
   - Done (20 Dec 2026): pieces placed or moved in build mode are clicked in play (`LanePick` reads the piece's `hearth_use`), offer their actions and are used by residents where they now stand; cleared ones are let go of. A duty that needs a piece laid out opens build mode by itself (`SimSnapshot.WantsBuild`). Rooms are scored and felt (`RoomScore`, `HomeRooms`), the Furnish shelf has swatches and decor values. Details are in the README's Build section.
   - Done (20 Dec 2026, gaps): the furniture a lane house came with is taken into the adopted shell (`Sim/Town/Builtins.cs`) and is moved, turned, finished and cleared like a placed piece; the sim and room scores follow it and saves keep it. Placed pieces block walking, and `Validate` refuses a piece that walls off part of the ground floor or the last way to a piece's use spot (`Building/Reach.cs`). Plants get thirsty.
   - Done (22 Dec 2026): the reach check covers every floor and pieces not taken in; "Original" undoes a recolour; Ash's mesh-less pieces and its loft are drawn and editable; the lane's furniture stands on its floors; built-ins show the selection mark and the drop; a placed piece seen walked around in play.
   - Left: dancing and watering have no animation of their own. Ash's extra yard boxes have no sim piece, so they aren't editable. The pieces `Furnish` adds have no footprint in the walk field, so people can walk through them.
2. **Creator (Make a Person).**
   - Done: the model in `core/Creator/` (40 tests), the viewmodel (`ViewModel*.cs`, from `viewmodel.ts`) with its 37 cases (creator-viewmodel, creator-labels, creator-review-fixes), the Godot UI and stage in `src/Creator/`, and the Play hookup: the HUD's "Make over" opens the creator for the played person's household, Done commits through `CreatorDraft.CommitMembers` on the sim thread, Cancel changes nothing.
   - Done (20 Dec 2026):
     - Colours are recoloured in place through a material palette. Height and one shape key are shown in place too; shape keys morph live as blend shapes, and the figure is cut properly when the drag ends.
     - Shape by hand, with region rings, hover hints, drags and Alt-click reset. Stage hotspots with chips. The Lie pose on a daybed.
     - The Story zone: a backstory seeded as life data on Done.
     - The library kept in the save slot as well as `user://looks.json`.
   - Missing: tile drawings for hair, makeup and accessories. Those tiles still show a coloured disc; garments have silhouettes. Offscreen-rendered, cached thumbnails were not done.
   - Weak:
     - A live morph's first frame comes late: the key's ends and the morphed meshes are made on a worker, which took about 5 s on the software-rendered test machine. The main thread stays free (about 0.5 ms to swap them in). Done on the main thread, it took about 1.2–1.7 s, all of it a freeze.
     - The face's painted layer lands about 0.35 s after a skin, hair or makeup colour change.
     - The play view (`PeopleView`) still rebuilds a figure on any look change.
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
- **Now drawn** (see the README's World section):
  - The lane cab under riders (`View/StreetRides.cs`, from `street-ride.ts`).
  - Front steps (`View/FrontSteps.cs`, from `front-steps.ts`). Unlike the web build, the front doors are not lifted onto the floor.
- **People and objects:**
  - Held items are drawn from existing GLBs on a hand bone: a book (`open-book.glb`) and a plate (from `place-setting.glb`, kept level in the world so it lies flat on the palm), a paper grocery bag (`props/outdoor/grocery-bag.glb`) and an open umbrella (`props/outdoor/umbrella.glb`) in the rain, both authored in Sculta. The umbrella's colour is the person's own.
  - Seat, appliance and yard contact probes are missing (`seat-contact.ts`, `appliance-contact.ts`, `yard-contact.ts`, `clip-contact.ts`).
  - Stair picking.
- **Bugs:**
  - Fixed: clicks into a cut-away house landed on its hidden roof (its collision stays); `LanePick.Ray` passes through hidden colliders. Adopted built-in pieces are picked as the sim's `raised-` pieces.
  - Fixed: a topic picked for someone across the room never came up (the chat's walk was dropped).
  - Fixed: snow lay as one flat white sheet over the road; roads and paths now wear into slush.
  - Fixed (22 Dec 2026): snow looked washed out in the distance; it is shaded as drifts, the lawns whiten, and the glow no longer veils the picture.
  - Fixed: from above, streaks over a house with its roof cut away read as rain falling indoors; no rain is drawn over that house at any height now (`Rain.Open`), seen in a play still.
  - Fixed: rain drew indoors. The streak shader now drops any drop under a building's wall tops, whatever the particle collision did (fast drops stepped through the shelter boxes, and the height field saw the floor with the roof cut away). Drops above the wall line over a cut-away house still show, as they should.
  - Fixed: the "floating bars" were doorway heads (`ash_door_head`, trim over the partition doorway at 2.2 m) left standing when the partitions round them came down. Door heads now cut with the jambs.
- **Picture:** the washed-out play stills were the Low preset, not the HUD: a still's `--picture=low` was saved to the shared `user://picture.json`, so later stills ran on Low (no SDFGI or SSAO; the sky's full ambient flattened every surface). A still's `--picture` is no longer saved, and Low takes less sky ambient (`PictureSettings.AmbientScale`). Still to check: Low shows no sun shadows in stills. `--hud=off` takes a still without the HUD for comparisons.
- **HUD:** fixed at 1280×720: the shelf folds Homes, money, picture, save and load into a More pop-up when its grid would run off the edge (it also folds at 1920×1080 while the bonds show), build mode's view buttons wrap to a second line so Done stays on screen, the creator shell scales to fit 1600 logical px (0.8 at 1280×720), its toasts sit under the top bar and the key hint fades, the person card steps off the action queue and the duty board, and the queue wraps clear of the board. Talk bubbles fade every frame.
- **Memory:** full play at High with everyone reaches its still on the software-Vulkan test machine at 8.7 GB (peak 10.2 GB while pipelines compile; before: peak 10.9 GB and killed). Most of it is the software renderer's compiled shader code (about 15 MB a pipeline), not the game's data: managed heap 1.4 GB → 130–220 MB, Godot static ~830 → ~220 MB, video at the still 1.7 GB on High. Not measured on a real GPU. See docs/status.md, 20 Dec 2026.
- **Content:** the lane has nine residents now. The clinic and reading-room shells stand past the end of the baked street and ground: the curb stops at x = 120 and the lawn at x = 126, so the reading room half stands on the field. They have no collision for the camera and no lights by the clock.

### People gaps

- Fixed: deep skin's face rendered lighter and shinier than the neck; base-layer makeup was faint; the buzz cut had a dark patch on the crown; the dress showed a slit on one side (the thigh pushed through the front).
- **Faces:**
  - Emotions have only the six face blend shapes to work with (no cheek raise, nose wrinkle or lip corners apart from the smile), so sad and tense read mostly through brows, lids and posture.
  - Lips on deep skin look pale.
- **Hair:** the buzz cut's hairline has a thin dark rim. Waves show pale highlight spots at the side of the head. A small clump can still end on the top of a shoulder, and long hair kicks forward for a moment when a figure sets off at full speed.
- **Clothes:** skirts, dresses and hair are cloth (`ClothSolver`). Left: a mini rides up to the top of the thighs when seated and shows a little skin at the front; a calf kicked back can come through a hem; tops, cardigan fronts and hoodie cords still have no motion of their own; loose sleeves bunch in rings; `ClothFall` (the old lying drape) is no longer used.
- **Sleep:**
  - The side-lying nap and its arm solver aren't ported.
  - The head isn't fitted to the pillow (`LieFit`).
  - Knees stand high.
- **Feet:** the walking foot is locked by IK while it stands; on lift-off it can drag back a few centimetres for a frame.
- **Build time:** 0.5–1.1 s per figure on a quiet machine. Aim for under 0.5 s by caching more per shape.
- **Play morphs:** a shape-key change is ready to show about 0.2 s after it is made (residents keep their mesh arrays packed, 2-5 MB each); measured in `PeopleViewCheck`, not in the full play scene or on a real graphics card.

### Quality bar (after parity)

- Partly done: clips authored in code with crossfades, additive layers and speed-matched walking (`src/Anim`), and facial animation from the sim's emotion with blinks, saccades and lip flap. Still to do: motion-captured or hand-animated clips, visemes, carry and use animations per object.
- Baked lightmaps for the static street, keeping SDFGI for interiors. Hand-placed reflection probes.
- Partly done: ambience beds, weather sound, footsteps by surface, doors, UI sounds and a day and night score, all synthesized (`tools/make-audio.py`). Still to do: a gibberish voice, an adaptive score that follows the story, appliance and prop sounds.
- Telemetry, crash reports, controller support and accessibility options.
- A frame-time budget, for example 60 fps at 1080p on a mid-range GPU, checked in CI. `--bench` gives the numbers; nobody has run it on a real graphics card yet, so the effects on High are not tuned to one.
- Speed left to gain: about 390 MB of vertices and face shapes for passers who are only seen from far; hair of up to 200,000 vertices a head; frames over 8 ms while figures arrive (50-120 ms each); a first cut is no faster than before.

## How to check the port

- **Golden traces and sim-made saves:** C#-owned snapshots. `HEARTH_REGEN_GOLDEN=1 dotnet test tests --filter "FullyQualifiedName~GoldenTests|FullyQualifiedName~SaveTests"` rewrites them.
- **Save fixtures (written by the TypeScript build; kept so old saves keep loading):**
  - `game/tools/save-fixture.ts`
  - `game/tools/export-fixtures.ts`
  - `game/tools/save-repair-fixture.ts`
- **Look fixture:** `game/tools/look-modules-fixture.ts`.
- **Stills:**
  - Command: `godot --path game -- --shot=out.png --hour=H --weather=W --sim-minutes=N`
  - `scenes/Studio.tscn` for people.
  - `scenes/HudPreview.tscn` for the HUD.
  - `scenes/BuildPreview.tscn` for build mode, once it lands.
