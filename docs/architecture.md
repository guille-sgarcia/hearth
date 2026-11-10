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

## Persistence

Schema version 1. A save is `{ schemaVersion, savedAt, world }`. Load rejects a different version, clamps needs, and clears the live control stick so a saved "walk forward" does not stick. The browser keeps it under `hearth.save.v1`.
