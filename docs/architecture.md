# Architecture

The simulation does not import the renderer. `src/sim` advances a `World`. `src/view` and `src/hud` read that world and never decide what an NPC wants.

## Time

Real time is chopped into 50 ms substeps. The default clock runs at 1.5 sim-minutes per real second, so a day is about sixteen real minutes. Needs decay per sim-minute and pause while the matching action is underway. A pace of zero holds the clock, the walk, and those decays. A higher pace multiplies the clock, the decays, and resident walking against that default. The controlled person's own step stays in real time so steering does not race ahead.

## Space

The playable slice is one `World`. Chunks are distance gates around Ash House, Birch House, Cedar House, Cinder Lane, and Cinder Green. The resident set uses an enter radius and a slightly larger leave radius so a chunk does not flicker on the boundary. Play uses a wide radius, so this small neighborhood stays resident. Tests use a tight radius to prove the gate. Simulation stays full fidelity. Rendering hides chunk roots that are not resident. People are not culled with chunks yet.

Movement is grid A* on half-meter cells. A cell is blocked when its rectangle meets a wall, a solid prop, a tree, or a lamp, so thin walls still stop a path. Door gaps stay open.

## Decisions

Residents score eat, sleep, work, sit, seek a person, and wander. Distance is a cost. Affinity at 55 or higher adds a bonus that sends someone across the lane. Below 8, and with company still above 55, they decline a talk. The player is never given an autopilot intent. There is no language-model call on this path.

## Household objects

A bed restores rest. A fridge or cupboard spends a serving and restores hunger. A desk pays a little money and restores purpose. A sofa, bench, or counter is company. Talks raise a single affinity number and both people remember that they spoke.

## People

`src/sim/appearance.ts` is the data: a frame, colours, styles, and sliders from 0 to 1. It has no drawing code and is what a save stores.

`src/view/figure` turns an appearance into meshes:

- `field.ts` samples rounded volumes on a grid, blends them, and meshes the surface. Everything below is built on it.
- `body.ts` places the joints and the trunk, limbs, and feet. The same volumes decide which bones move each point.
- `head.ts` sculpts the skull, jaw, nose, lips, lids, ears, and neck, lays the brows and lashes on the finished skin, and paints lips, blush, and the lash line.
- `locks.ts` grows each hairstyle as thick clumps rooted on the head and swept into rounded, tapering bands; `hair.ts` sculpts the thin dark layer under them and the buzz cut.
- `headcolumn.ts` and `fieldblocks.ts` hold the sectioned face column and shared shapes that `head.ts` builds the head from.
- `hand.ts` sculpts a relaxed hand with separate fingers.
- `facepaint.ts` paints the face on a canvas from the same measurements as the sculpt; the skin surface multiplies by it. It also draws the iris.
- `swing.ts` is the pendulum physics for hair and hems.
- `foot.ts` sculpts each foot with toes and an arch on a finer grid, and the shoe on it. A raised heel tips the rear of the foot and leaves the toes flat.
- `outfit.ts` cuts clothes and shoes from the body: the body's surface is pushed out by the cloth's thickness and kept inside the garment's outline. Skin under cloth is removed.
- `materials.ts` holds the skin, cloth, and hair surfaces. Weave, stitching, prints, pores, and freckles are drawn in the shader from the sculpted position, and hair and loose cloth are bent by a sway the animation supplies.
- `build.ts` assembles the skeleton and the skinned meshes, and shades creases into the vertex colours by stepping out from each point and seeing how soon the sculpt closes in.

The head carries six face moves as offsets from the sculpt (`faceMoves` in `head.ts`): jaw, smile, frown, brows up, brows down, and rounded lips.

`src/view/character.ts` sets those from mood and action, runs the sway spring, and poses the skeleton each frame for standing, walking, sitting, sleeping, talking, and working, and rebuilds the figure when the appearance changes. `studio.html` shows figures on a plain backdrop.

## Persistence

Schema version 1. A save is `{ schemaVersion, savedAt, world }`. Load rejects a different version, clamps needs, reads each look into sliders (older saves described a look in words), and clears the live control stick so a saved "walk forward" does not stick. The browser keeps it under `hearth.save.v1`.
