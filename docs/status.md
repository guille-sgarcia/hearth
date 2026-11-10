# Status

Verified on 10 Nov 2026 in this workspace. Anything not in the verified list is open.

## Verified

- `npx vitest run`: 20 tests passed. They cover the clock, the Ash-to-Cinder-Green path, door and wall cells, chunk streaming at a tight radius, hunger choosing food, night choosing sleep, morning work, low affinity using a seat, high affinity seeking a person, talk refusal and acceptance, the player not being autopiloted, a conversation raising affinity, save/load round-trip, a rejected schema version, and determinism for a fixed seed.
- The same run printed `sim 120s real (180 sim-min) in 22.9 ms`. That is the headless simulation only.
- `npx tsc --noEmit` succeeded, and `npx vite build` produced the production bundle.
- `npm run assets` (Blender 4.0.2, background) printed `HEARTH_ASSETS_OK` and wrote the three `.blend` sources and the three glTF files. The glTF generator string contains Blender. Nodes are tagged `hearth_status=stylized`. Draco compression was unavailable; the export still completed.
- `npm run dev` served the slice. Headless Chrome loaded it and wrote a screenshot of a running frame: Mira on the walk in front of Ash, facing the camera, with dark hair and a face (eyes and brows) that read at that distance. Ash's walls are clapboard and the roof is shingled. The green house beside it has vertical boards and a dark shingle roof, with a brown roof behind it. Shrubs and flowers sit in the yards. The door is open onto a wood floor. The capture was software WebGL on this machine. It is not a frame-rate result for Apple Silicon or Windows.

## Open

- Closed houses now have clapboard or board-and-batten, shingle courses, and yard shrubs. Mira's head is enlarged so the face and hair read from the street camera. The forms are still simple: the eyes are oversized, the siding is a repeating texture, and the standing pose is only slightly off a rest pose. This is not past The Sims 4, and the visual bar is not met.
- No dynamic global illumination. One shadowed sun. Point lights are unshadowed.
- No create-a-person screen, build mode, careers, shops, aging, or pregnancy. Money does not buy anything. Fridge servings do not restock.
- Relationships are one affinity number.
- Characters stay visible when their chunk is hidden.
- Furniture in the city file is copied, not linked.
- The whole slice stays streamed in during play. The streaming test uses a smaller radius than the game.
- Walk cycles, door swing, and light levels are tuned by eye from the capture, not from a character sheet.
