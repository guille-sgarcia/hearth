# Status

Verified on 10 Nov 2026 in this workspace. Anything not in the verified list is open.

## Verified

- `npx vitest run`: 21 tests passed. They cover the clock, the Ash-to-Cinder-Green path, door and wall cells, chunk streaming at a tight radius, hunger choosing food, night choosing sleep, morning work, low affinity using a seat, high affinity seeking a person, talk refusal and acceptance, the player not being autopiloted, a conversation raising affinity, save/load round-trip, a rejected schema version, look choices surviving a save, and determinism for a fixed seed.
- The same run printed `sim 120s real (180 sim-min) in 26.0 ms`. That is the headless simulation only. The number moves between runs.
- `npx tsc --noEmit` succeeded, and `npx vite build` produced the production bundle.
- `npm run assets` (Blender 4.0.2, background) printed `HEARTH_ASSETS_OK` and wrote the three `.blend` sources and the three glTF files. The glTF generator string contains Blender. Nodes are tagged `hearth_status=stylized`. Draco compression was unavailable; the export still completed.
- `npm run dev` served the slice. Headless Chrome loaded it and wrote a 1600×900 screenshot from the follow camera inside Ash House. The occupied roof and ceiling are hidden, and the near exterior walls are cut away. Mira stands and Adele sits on the bed, both turned toward the camera. Heads are larger. Adele's hair is her own longer dark bob, matte, with a forehead hairline, a side part, and length past the ears and the nape. Mira wears waves. Jonah's hair is the long style and Ren's is a bun. The eyes sit in the sockets, with lids. Shirts have a waist, a hem, and seams. The Look panel changes the controlled character's height, build, skin, face, eyes, nose, mouth, hair, and clothes immediately, and Save keeps those choices. A small green faceted crystal sits on Mira's crown and is hidden on everyone else. A standing frame shows Mira and Jonah with clothes hidden so the bodies read. Mira is a heavier female frame with full hips. Jonah is a lean, muscular male frame with wide shoulders. Shoulders sit outside the head. Each hand has a palm, a thumb, and four fingers. The thighs taper through the knee, and the shoes are on the grass. Fat, muscle, shoulders, chest, waist, and hips change the mesh. It still does not match the life-sim reference. The life-sim panel still shows the clock, the place, funds, needs, and bonds. The capture was software WebGL on this machine. It is not a frame-rate result for Apple Silicon or Windows.

## Open

- The opening frame is a follow shot of Ash House with the roof and ceiling cut away. Heads are larger, and the eyes are spheres set into the sockets. Hair is one shell with a hairline and a back, not groomed strands. The crystal over Mira is a simple faceted gem. The shirt, shoulders, arms, waist, hips, and legs are one connected high-resolution surface, and the hands have a thumb and four fingers. The silhouette is still smoother and simpler than a life-sim adult. The face is unchanged. The nose and mouth are simple volumes. Clothes are constructed meshes with a generated weave, not simulated cloth. The sit is a few joint bends. The ceiling is a flat plane that hides with the roof while you are indoors. Plaster is a flat color. This is not past The Sims 4, and the visual bar is not met.
- No dynamic global illumination. One shadowed sun. Point lights are unshadowed.
- The Look panel is a small set of choices, not a full create-a-person: no traits editor, no genetics, no free-form sliders, no outfit layers. No build mode, careers, shops, aging, or pregnancy. Money does not buy anything. Fridge servings do not restock.
- Relationships are one affinity number.
- Characters stay visible when their chunk is hidden.
- Furniture in the city file is copied, not linked.
- The whole slice stays streamed in during play. The streaming test uses a smaller radius than the game.
- Walk cycles, door swing, and light levels are tuned by eye from the capture, not from a character sheet.
