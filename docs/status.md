# Status

Verified on 10 Nov 2026 in this workspace. Anything not in the verified list is open.

## Verified

- `npx vitest run`: 20 tests passed. They cover the clock, the Ash-to-Cinder-Green path, door and wall cells, chunk streaming at a tight radius, hunger choosing food, night choosing sleep, morning work, low affinity using a seat, high affinity seeking a person, talk refusal and acceptance, the player not being autopiloted, a conversation raising affinity, save/load round-trip, a rejected schema version, and determinism for a fixed seed.
- The same run printed `sim 120s real (180 sim-min) in 21.1 ms`. That is the headless simulation only. The number moves a little between runs.
- `npx tsc --noEmit` succeeded, and `npx vite build` produced the production bundle.
- `npm run assets` (Blender 4.0.2, background) printed `HEARTH_ASSETS_OK` and wrote the three `.blend` sources and the three glTF files. The glTF generator string contains Blender. Nodes are tagged `hearth_status=stylized`. Draco compression was unavailable; the export still completed.
- `npm run dev` served the slice. Headless Chrome loaded it and wrote a screenshot from inside Ash House, on the wood floor, under a flat ceiling. The bedroom and the north room are both in the frame. The bedroom has the bed, nightstand, and writing desk, and Adele sits on the mattress with both feet on the floor. A doorway opens into the north room, where a table and chair sit on the rug. The walls in that frame are flat plaster, not the exterior siding, with white baseboards and a darker lip along the floor. The bedroom windows have open curtains. A bedside lamp is on and casts a warm pool on the bed and the nightstand. The capture was software WebGL on this machine. It is not a frame-rate result for Apple Silicon or Windows.

## Open

- The interior frame shows both of Ash's rooms: wood floor, bed, nightstand, desk, a flat ceiling, and a doorway into the north room with a table. Adele sits on the mattress with both feet down. The sit is still a few joint bends, the ceiling is a flat plane, and the plaster is a flat color. The baseboards are boxes, the curtains are flat panels, and the lamp is one unshadowed point light. The forms are still simple. This is not past The Sims 4, and the visual bar is not met.
- No dynamic global illumination. One shadowed sun. Point lights are unshadowed.
- No create-a-person screen, build mode, careers, shops, aging, or pregnancy. Money does not buy anything. Fridge servings do not restock.
- Relationships are one affinity number.
- Characters stay visible when their chunk is hidden.
- Furniture in the city file is copied, not linked.
- The whole slice stays streamed in during play. The streaming test uses a smaller radius than the game.
- Walk cycles, door swing, and light levels are tuned by eye from the capture, not from a character sheet.
