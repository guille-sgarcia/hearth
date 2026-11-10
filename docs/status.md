# Status

Verified on 10 Nov 2026 in this workspace. Anything not in the verified list is open.

## Verified

- `npx vitest run`: 20 tests passed. They cover the clock, the Ash-to-Cinder-Green path, door and wall cells, chunk streaming at a tight radius, hunger choosing food, night choosing sleep, morning work, low affinity using a seat, high affinity seeking a person, talk refusal and acceptance, the player not being autopiloted, a conversation raising affinity, save/load round-trip, a rejected schema version, and determinism for a fixed seed.
- The same run printed `sim 120s real (180 sim-min) in 24.2 ms`. That is the headless simulation only.
- `npx tsc --noEmit` succeeded, and `npx vite build` produced the production bundle.
- `npm run assets` (Blender 4.0.2, background) printed `HEARTH_ASSETS_OK` and wrote the three `.blend` sources and the three glTF files. The glTF generator string contains Blender. Nodes are tagged `hearth_status=stylized`. Draco compression was unavailable; the export still completed.
- `npm run dev` served the slice. Headless Chrome loaded it and wrote a screenshot of a running frame looking down Cinder Lane: Ash, two houses further along the north side, a yellow house and the pavilion on the near corners. Mira stands in front of Ash with her weight on one leg and a hand at her hip. Her eyes are in proportion to her face at that distance. Siding and shingles still read. The capture was software WebGL on this machine. It is not a frame-rate result for Apple Silicon or Windows.

## Open

- Closed houses have clapboard or board-and-batten, shingle courses, and yard shrubs. Mira's face is proportioned for the street camera, and her idle stance shifts her weight and bends one arm to her hip. The forms are still simple: the siding is a repeating texture, the pose is a few joint bends, and the face is a stylized sculpt. This is not past The Sims 4, and the visual bar is not met.
- No dynamic global illumination. One shadowed sun. Point lights are unshadowed.
- No create-a-person screen, build mode, careers, shops, aging, or pregnancy. Money does not buy anything. Fridge servings do not restock.
- Relationships are one affinity number.
- Characters stay visible when their chunk is hidden.
- Furniture in the city file is copied, not linked.
- The whole slice stays streamed in during play. The streaming test uses a smaller radius than the game.
- Walk cycles, door swing, and light levels are tuned by eye from the capture, not from a character sheet.
