# Faces: the sculpt test

Players will fall in love with these people through their faces, and today they are generated mannequins: a stare, a permanent pursed smile, grey patches at the nose, hair like a cap, children with old faces. A critic's findings with causes are below. Two makers try the same test separately; the better one is developed further.

## Route
Sculpt original corrective heads on the existing CC0 MakeHuman base: keep vertex order, weights and UVs, export position deltas, no extra triangles. Free tools only (Blender, portable, in `~/tower-work/tools`), only your own shapes or CC0 sources, licence noted. Restrained, warm, slightly illustrated shading. Every creator slider, expression, age and old save must still work.

You cannot sculpt by hand: script it (bpy or numpy), look at renders at every step, and iterate many times. Study real facial proportions and good stylised characters for principles; copy no one's character or a real person's face.

## The test: one sheet
Mira, Jonah, Nia, Hugo and one child of about six, in the game's own renderer with identical light and camera: current beside new, front and three-quarter, neutral and smiling. Plus the four adults at the normal play distance. Hair and clothes may change only if the hairline needs it.

It passes when a stranger would say: these are charming, they are different people, the child is a child, nobody stares, nobody smirks, the skin is clean.

## What the critic found (game/src/People)
1. Stare: `Style.cs:29-40` opens eyes 28-36 % and pushes them forward; `PersonShape.cs:289-305` expands tissue around unchanged centres. Lids must fit the ball, the iris is partly covered at rest, sockets keep depth.
2. Pursed smile: `Style.cs:45`, `Person.cs:456,480` add a smile twice. Neutral corners, real lip planes.
3. Blotches: `FacePaint.cs:449-477` paints fixed shadows over real geometry; `Surface/SkinShader.cs:78-89` keeps pigment noise; mouth folds are engraved.
4. Sameness: `HumanLook.cs:206-228`, `Style.cs:42-56` push everyone to one silhouette. Distinct nose, jaw, cheeks, brow.
5. Hair and brows: broken fringe strips, hard seam, helmet edge (`Hair.cs:108-123,177`), stamped brows (`FacePaint.cs:373,647,683`).
6. Ears: angular rims (`HumanLook.cs:117-123`).
7. Children: adult lip folds on balloon cheeks (`Style.cs:60-65`, `PersonShape.cs:97-99`). Sculpt a child's midface, not a shrunken adult's.
