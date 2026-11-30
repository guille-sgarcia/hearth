# Status

Verified on 10 Nov 2026 in this workspace. Anything not in the verified list is open.

## People on the MakeHuman mesh, stage 3 (review fixes), 30 Nov 2026

Fixed from the stage-2 review, each seen in a studio render or the game, or covered by a test:

- Seated skirts and dresses lie over the lap and fold onto the seat instead of turning into a flat disc round the knees (cloth shader: the front turns with the thighs and drops again past the knee; the back and sides fold forward at the seat). The skirt is skinned to the hips only, so a thigh weight no longer turns it twice.
- `seatFigure(figure, seat)` (character.ts) lowers a person onto a seat and folds the legs so the soles land on the floor, whatever the leg length. The game and the studio use it. Tested for four builds.
- The legs slider now changes standing height by a few centimetres (it was about 30 cm). Tested.
- The name tag sits 0.2 m above the measured top of the person, hair included, and moves when the look changes.
- The hoodie no longer shows a piece of cloth under the chin, and its hood lies behind the neck. The collar shirt's points lie on the chest at the neckline instead of floating behind the jaw.
- Painted hair is kept off the pinna only (it used to be kept off a 10 cm disc round the ear), so short cuts are painted behind and above the ears. Tested. The feminine hairline runs close round the ear. The head-space crown is the top of the skull mesh, not the head bone's tail.
- The rest mouth is closed (a little of the jaw unit run backwards in every look). Every face carries a house face under the sliders (larger eyes, smaller nose; softer feminine and squarer masculine outlines).
- A blink no longer unrolls brow and lid paint over the closed lid: paint fades off skin the blink moves, above the margin. Painted nostrils are gone.
- The fairest skin tones keep their warmth (`skinTone`), and skin has a warm, low specular with no clearcoat. Near-black hanging hair stays near black.
- The weight slider moves the belly about 8 cm on both frames, and low muscle no longer reads as weight. Tested.
- Shod feet: the sculpted foot stops just above the ankle, under the body's own shin. Boots under long trousers are short and slim, and the boot meets its shaft lower.
- Loose crumbs of cloth (cuff rings past the wrist) are dropped from every garment. The hoodie's elbow folds are softer.
- Each rebuild no longer leaks the skeleton's bone texture or the pearl strand's instance buffer.
- Tests restored: hips slider (hipHalf x1.2, seatHalf x1.3), the heel lift on the foot, cloth at the elbow taking both arm bones. The rest-pose elbow bound is tightened to 0.09 rad and the real per-frame bend is written up in human-asset.md.

## People on the MakeHuman mesh, stage 2, 30 Nov 2026

Every person in the game and the studio is now the MakeHuman body and head (CC0; `docs/human-asset.md`), one skinned mesh, dressed, haired and painted by Hearth's code. The sculpted body, head, hands, neck hand-over and the studio's `?raw` view are gone.

Verified in this workspace (studio renders and the game, seen, not only tested):

- The eight studio people front, profile, back, three-quarter; idle (four manners), walk and sit; smile, talk, angry, "oh" and the blink for a feminine and a masculine face. Clothes of every top and bottom style, shoes, necklaces, earrings and all hairstyles appear on them.
- The game boots with four people, sits one on a bed, opens the look editor and rebuilds on changes (`look.cjs`).
- `npx tsc --noEmit` is clean and `npx vitest run` passes; `test/figure.test.ts` now tests the measured marks, the slider responses, cloth weights, the sealed body field, every garment, shoe and hairstyle, and a whole built person driven by the pose code.
- Building one person takes about 1.3 to 2 s in a headless browser (the studio and the game log each stage in `lastBuild`): body field about 0.45 s, clothes 0.2 to 0.4 s, head space 0.2 s, hair 0.1 to 0.5 s. Four people at the neighbourhood start take about 6 s.

Open:

- A leg swinging forward or a hand hanging at the side can poke through a skirt or dress; hands can touch the hips' cloth in the idle pose.
- Masculine faces rest with the lips slightly apart, and their closed lashes read as dark bars.
- Small cloth bits at some long-sleeve cuffs, a boot top showing through jeans at the knee, and a hole in the bob's under-layer.
- No subdivision: the crown is faceted close up. The head space fit is per axis and approximate, so some hairlines sit a little off the skull and the masculine short cuts have uneven temples.
- Shod feet are Hearth's sculpted foot, not the MakeHuman foot, with a visible ankle overlap; barefoot uses the MakeHuman foot.

## People on the MakeHuman mesh, stage 1, 30 Nov 2026

People are moving from the in-browser sculpt to the MakeHuman base mesh, rig and targets (CC0; see `docs/human-asset.md`). Stage 1 adds the baked asset and the runtime core. The game still draws the sculpted people below.

Verified in this workspace:

- `npm run bake:human` writes `public/models/human.bin` (2.1 MB raw, 1.1 MB gzip): 14,517 render vertices, 26,756 triangles, Hearth's 17 bones, 107 targets, 33 joint and landmark points.
- `test/human.test.ts` (8 tests) covers:
  - the asset parses
  - default heights are 1.59 m (feminine) and 1.73 m (masculine), soles on y = 0
  - the rest arms are 0.56 rad out with straight elbows
  - every shape slider moves the right region the right way
  - the weights are normalised
  - joints follow the morphs
  - the jaw moves the chin but not the eyes or the back of the head
  - the blink closes the lid gap
  - the bare figure is driven by `poseFigure`
- In `studio.html?raw=1` (removed in stage 2), the following were seen rendered:
  - the bare morphed body, feminine and masculine, from the front, profile, back and face
  - idle (all four manners), walk and sit
  - each body slider at 0 and 1, and each face slider at 0 and 1
  - the six face moves and the blink
- Morphing and building one bare figure takes about 50 to 150 ms in the browser (the studio's build log).

Open:

- Clothes, hair, face paint, lashes, teeth and shoes are not yet fitted to the new body (stage 2).
- The existing sculpted figures bind their skins with an identity matrix. three.js "attached" skins then ignore the group's height scale: at height 0 or 1 the skinned body stays one size while the head and hands scale. Binding with `bind(skeleton)` fixes it (done in stage 2).

## People, 28 Nov 2026

People are no longer one Blender model with parts switched on and off. Each person is sculpted in the browser from their appearance, in `src/view/figure`. `public/models/person.glb` and `public/models/parts/` are still in the tree from the merged character branches, but the game does not load them.

Verified in this workspace:

- `npx vitest run`: 46 tests passed across 13 files. The figure tests cover a closed, outward-facing sphere from the mesher; a body that stands on the ground at human height; sliders moving the waist, hips, height, shoulders, heel lift, and eye spacing; arm and leg points weighted to their own bones; every top, bottom, shoe, and hairstyle producing a mesh; and a seeded stranger being repeatable. The save tests cover a slider look surviving a save and an older word-based look loading as sliders.
- `npm run test:economy` (13) and `npm run test:building` (23) passed. `npx tsc --noEmit` and `npx vite build` succeeded.
- Headless Chrome with software WebGL loaded the game and `studio.html`. In the opening frame Mira stands in a cropped red V-neck over a white collar, jeans, and sneakers, and Adele sits on the bed in a white shirt and a check skirt, both facing the camera. Holding D walked Mira to the right, facing right, with the knees bending and the arms swinging. In the Look panel, choosing a dress, a ponytail, and a larger eye size rebuilt Mira, Shuffle replaced her with a different person, and Save stored the new look.
- One figure is 280,000 to 290,000 triangles and took 1.2 to 1.6 s to build under Node on this machine. Four are built before the first frame.
- In the studio, a jaw-open, smile, frown, raised-brow, and rounded-lip face each rendered as expected, with teeth showing when the jaw drops. A gold pendant, a string of pearls, hoop earrings, a belt with a buckle, a heart print, freckles, gold stitching on jeans, strappy heels over bare toes, laced sneakers, and a knit weave were each seen up close.
- In the game, the portrait in the HUD is a view of Mira's own head and changed with her when the Look panel gave her a dress and a ponytail.

Open:

- No frame rate was measured on real graphics hardware. The software renderer here reported 0 to 1 fps for the whole scene, which says nothing about a GPU. The figures are heavy: four people are over a million triangles.
- Skin, cloth, and hair have no painted textures. Weave, stitching, prints, pores, and freckles are drawn from position in the shader, and broad colour is per vertex. A print is one of four shapes. There are no logos, patterns across seams, or wrinkle maps.
- Faces are a sculpt with a painted layer over it: brows drawn hair by hair, a lash line with lashes, lid shadow, shaped lips with a highlight, blush, and light and shadow on the planes of the face. The paint is tied to the surface, so brows and lips move with an expression; raised and lowered brows were seen. A blink closes a lid that carries the lash line. Eyes have a drawn iris, a clear cornea, and catch-lights, and glance about. The paint is drawn for a face seen from the front. Faces are still stylized and smooth.
- Faces move by sliding the sculpted surface: jaw, smile, frown, brows, and rounded lips. Mood sets the resting face, and talking, eating, and working play over it. Talking is a rhythm, not speech; there is no tongue or lower teeth.
- Hair is built from thick, rounded clumps per person (reworked 29–30 Nov 2026), rooted on the head, layered like tiles, tapering to fine points, each lit as a rounded tube with fine strand lines, darker roots and a darker part. Long hair and the bob are one continuous mass of broad sheets whose front-most sheet frames the face and meets the other side in a smooth arch at the part; short cuts are a brushed mass of overlapping tufts with a shaped, feathered hairline; the buzz is speckled stubble. Short cuts now fade into a low nape and short sideburns, the side part is a cut groove, and hanging hair hugs the head now that the ear obstacle matches the real ear. Still wrong: the crop's front hairline is ragged and its top reads as a cap; long hair still has little layering or movement and its strand lines are coarse; curls read as many noodles. Sway was not re-checked in motion.
- The head was reworked on 29–30 Nov 2026 against close-up face references, with face ratios measured against them: almond eyes with limbal ring, lid crease and lash line; slimmer brows; a flattened nose tip with small nostrils; lips drawn from one pair of corners with a soft bow and parting line; a softer feminine oval; a masculine face that tapers from the cheekbones to a squared chin. Masculine eyes are open almonds, the masculine mouth is fuller and rose-brown, the jaw has a U-shaped floor with the angle under the ear, the neck shade fades onto the chest, and the feminine lash line is thin. Still wrong: the masculine lower face is heavy and bucket-shaped, with jaw corners nearly as wide as the cheekbones; the masculine head is wide for its eye spacing; the nose is soft; the shut lid rim is slightly jagged; skin shading is flat.
- A skirt hangs from the hips and turns with the legs: the front with the thigh further forward, the back with the one further back. In the studio's scripted scene a knee-length skirt and a mini skirt covered a striding leg and lay along the lap when seated. The front and back are each one sheet, so the two legs do not shape the cloth separately, and a little of a long top can show through the waistband mid-stride.
- Clothes are cut from the standing body. Deep bends, such as sitting in a skirt, stretch them. A hand on the hip bends the sleeve sharply at the elbow.
- A necklace rests a centimetre off the cloth so that folds do not swallow it.
- Changing any slider rebuilds the whole figure, which takes over a second.
- The Look panel edits only the person you control.

The sections below are from 10 Nov 2026 and describe the people as they were then.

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
