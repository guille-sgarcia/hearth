# Architecture

The running simulation is `game/core` (`Hearth.Core`), stepped on its own thread by `SimThread` and played from `game/src/Play`. It does not import Godot. The view and the HUD read snapshots of the world and send commands; they never decide what an NPC wants. The notes below describe its rules. The modules they name in `src/` are the TypeScript the C# was ported from, file by file with the same names in PascalCase.

`src/sim` is the earlier simulation. It is no longer the reference for the C# one. `src/view` and `src/hud` read that world. The Godot project does not use them.

## Time

Real time is chopped into 50 ms substeps. The default clock runs at 1.5 sim-minutes per real second, so a day is about sixteen real minutes. Needs decay per sim-minute and pause while the matching action is underway. A pace of zero holds the clock, the walk, and those decays. A higher pace multiplies the clock, the decays, and resident walking against that default. The controlled person's own step stays in real time so steering does not race ahead.

## Space

The playable slice is one `World`. Chunks are distance gates around Ash House, Birch House, Cedar House, Cinder Lane, and Cinder Green. The resident set uses an enter radius and a slightly larger leave radius so a chunk does not flicker on the boundary. Play uses a wide radius, so this small neighborhood stays resident. Tests use a tight radius to prove the gate. Simulation stays full fidelity. Rendering hides chunk roots that are not resident. People are not culled with chunks yet.

Movement in the Godot simulation is grid A* on half-meter cells. House walls, door gaps, workplace shells, and furniture block cells. Door gaps stay open. A walk is those cell centers.

## Decisions

Residents score eat, sleep, work, sit, seek a person, and wander. Distance is a cost. Affinity at 55 or higher adds a bonus that sends someone across the lane. Below 8, and with company still above 55, they decline a talk. The player is never given an autopilot intent. There is no language-model call on this path.

## Household objects

A bed restores rest. A fridge or cupboard spends a serving and restores hunger. A desk pays a little money and restores purpose. A sofa, bench, or counter is company. Talks raise a single affinity number and both people remember that they spoke.

## People

`src/sim/appearance.ts` is the data: a frame, colours, styles, and sliders from 0 to 1. It has no drawing code and is what a save stores.

`src/view/figure` turns an appearance into meshes. Every person's body and head are one skinned mesh made from the MakeHuman base mesh, rig and targets (CC0), baked into `public/models/human.bin` (see `docs/human-asset.md`); clothes, shoes, hair, the painted face, eyes, lashes and teeth are made by Hearth's own code and fitted to that body.

- `human.ts` loads the asset once (`await loadHumanAsset()` in `main.ts` and `studio.ts`, a file read under vitest), maps an appearance to target weights with MakeHuman's macro maths, morphs the welded mesh and every joint and landmark point, and builds a skinned geometry for Hearth's 17 bones with the six face moves and the blink as morphs.
- `person.ts` shapes one person: the morph, the house style (head x1.1 on the head bone's weight, eyes x1.22 round each eye centre), the shoe lift, and the measured marks (waist, ribs, shoulders, neck, sit height, arm angle, thigh and ankle radii and so on) that clothes, shoes and poses are cut to. It also bakes a narrow-band signed distance field of the morphed skin at runtime (exact within two cells, a chamfer sweep and a flood fill beyond, eyes and mouth sealed with closers) in the sculpt's `Field` layout, and gives cloth the bone weights of the nearest skin vertices.
- `headplan.ts` defines head space, the frame the hair, face painting and freckles are made in (Hearth's old sculpted head's frame), fits each MakeHuman head into it per axis from the crown, the width above the ears, the back of the skull and the eyes, bakes a finer field of the head there for hair to lie on, and measures the eye openings, brows, nose and mouth into the `HeadPlan` the painting uses.
- `body.ts` holds the 17 bones (`BONE`, `BONE_NAMES`, `BONE_PARENT`) and the `BodyPlan` / `Landmarks` types.
- `field.ts` samples rounded volumes on a grid, blends them, and meshes the surface. Clothes, the hair layer and the shoes are built on it.
- `outfit.ts` cuts clothes from the body field (softened first, so cloth bridges small forms): the surface is pushed out by the cloth's thickness and kept inside the garment's outline. Skin under cloth is hidden by dropping the body's triangles whose corners are all covered.
- `foot.ts` sculpts a foot and the shoe on it on a finer grid; a shod person's MakeHuman foot is hidden and these ride the foot bone. A raised heel tips the rear of the foot and leaves the toes flat.
- `locks.ts` grows each hairstyle as clumps rooted on the head; `hair.ts` makes the thin layer under them and the hairline painted on the scalp.
- `facepaint.ts` paints the face on a canvas, front-projected in head space, from the measured features; the skin multiplies by it. It also draws the iris and the lashes' texture.
- `swing.ts` is the pendulum physics for hair and hems.
- `materials.ts` holds the skin, cloth, and hair surfaces. Weave, stitching, prints, pores, freckles and the scalp's hair are drawn in the shader (the skin's from its head-space rest position), the inside of the mouth is darkened by a per-vertex attribute, and hair and loose cloth are bent by a sway the animation supplies.
- `build.ts` assembles a `Figure`: the skeleton, the skinned body, clothes and shoes, hair in head space, eyes (rigid on the head bone at the measured centres), lashes on the upper lid margin carrying their own copy of the blink, teeth, jewellery, and the crease shading in the vertex colours. `lastBuild` holds the time each stage took.

The face moves (jaw, smile, frown, brows up, brows down, rounded lips) and the blink are MakeHuman expression targets on the body mesh. `express("jaw", v)` opens only past Hearth's resting -0.1.

`src/view/character.ts` sets those from mood and action, runs the sway spring, and poses the skeleton each frame for standing, walking, sitting, sleeping, talking, and working, and rebuilds the figure when the appearance changes. `studio.html` shows figures on a plain backdrop.

## Persistence

The Godot save is `{ runtime: "godot", schemaVersion: 1, savedAt, world }`. Load rejects any other runtime or version, clamps needs, and clears a pending click so a saved walk does not stick. F5 writes `hearth-save.json` in Godot's user data directory.

The earlier TypeScript save is `{ schemaVersion, savedAt, world }` at schema 2, including the look catalogue. It is a different file. The Godot project does not load it. Load there rejects an unsupported version, clamps needs, reads each look into sliders, and clears the live control stick.
