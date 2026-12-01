# Status

Verified on 10 Nov 2026 in this workspace. Anything not in the verified list is open.

## Faces and skin on the MakeHuman mesh, third pass, 1 Dec 2026

The second pass's face shapes were reviewed as a regression (wide, puffy, sullen women; jowly men; duck profiles). Seen in studio renders next to the references:

- Feminine faces are back to a slim oval, now tapering to a smaller chin (inverted-triangle head, narrower chin and jaw, slimmer lower cheeks). The mouth is narrower than in the second pass, its corners lift, and the lips sit behind the line from nose tip to chin in profile, with the chin forward (new baked targets `mouth-depth`, `mouth-scale-depth`, `chin-prognathism`, `upperlip-ext`, `lowerlip-ext`, `cheek-trans`; human.bin 5.0 MB raw, 2.6 MB gzip).
- Feminine eyes are open again (the narrowing target is gone), with less under-eye bag. Feminine brows are thinner, lighter and higher off the lid, with the arch peaking about two thirds out. The lash strip is denser and longer, and reads as a dark line at game distance.
- Masculine faces are leaner: no cheek fill, a narrower head with a defined jaw angle (chin bones), a forward chin, and a balanced mouth (a visible upper lip, a thinner lower lip, a fine border line, less orange colour).
- The painted shading of the cheeks and jaw follows the measured outline of each face (`plan.sides`), so it stays on the face whatever the jaw and cheek sliders do. Under the eyes a soft lift keeps the cheek's warmth from ringing them; round the eyes the paint and the vertex occlusion are lighter on deeper skin and on the front of the face.
- Face sliders reach further (jaw, chin, eye tilt, nose, lips, mouth width), and the ten studio people have spread values. A grid with hair hidden tells them apart by face shape alone. randomAppearance already draws every face slider.
- Blink: the house eyes opened wider than the closure unit reaches, so the blink unit also runs a little of the lid-height target; the lids meet (tested).
- Mouth: the teeth wrap only as wide as the mouth (their ends showed past the corners), the lower row sits behind the lower lip so its gum stays hidden, and a dark tongue lies behind it. The lips' inner edges no longer show a row of dark dots when open. The studio's "oh" uses the game's largest jaw opening, and the brow raise is gentler, so the forehead ridges less.

Still wrong: the overall finish is still MakeHuman-real, not the references' airbrushed stylisation. The head is subdivided, but the silhouette of the cheeks at slider 1 is still lumpy, mostly on masculine faces. Masculine faces still read broad and plain next to face_ref_m, and the eyes are small. On mid and deep skin tones the eye sockets still read darker than the reference. The "oh" mouth still everts the lips, and a full smile shows hard nasolabial creases. Close up, a closed eye shows a pale band of lid between the lash line and the lower lid line.

## Faces and skin on the MakeHuman mesh, second pass, 1 Dec 2026

Seen in studio renders next to the two face references and the scene reference:

- Feminine eyes are larger (their own house eye scale, 1.3 against 1.2 for masculine) and narrower almonds, with the upper lid over the top of the iris. The upper lashes are near-black tapered clumps, longest and densest over the outer third, and the painted liner is fuller with a short wing. Feminine brows are fuller, softer-edged and sit lower over the lid; masculine brows taper to their tails.
- Feminine noses are shorter and narrower at the tip and nostrils, with lighter nostril shading. Feminine lips are fuller and wider, a muted berry-rose rather than salmon, matte (the bright lower-lip highlight is gone), and each studio woman has her own lip colour. Full lips no longer show a pale band where they roll out: the inner faces of the lips take the lip colour.
- Masculine faces are broader and squarer, with a wider mouth, a full lower lip in a slightly deeper, redder skin tone, and a shorter, wider chin. The concave cheek is filled.
- The dotted dark mark beside the mouth is gone. It was the cheek's inner wall poking through the skin near the mouth corners, not paint. The inside of the mouth is now drawn in a little near the lips.
- Teeth are painted: a pink gum, rounded ivory teeth with shaded gaps, darkening toward the back. A lower row follows the jaw. Upper teeth sit lower on masculine faces, so they show when talking. The studio's "oh" no longer pinches the open mouth into a small hole.
- The darkest skin tone is lifted toward a warm brown with less red, so its facial planes read. The under-eye shading is about half as strong.
- The studio people have wider-spread face sliders (each has several near 0.2 or 0.8). Every face slider was rendered at 0 and 1 on a feminine and a masculine face, and none breaks. The cheeks slider is gentler; the lips and nose-width sliders were trimmed where they broke.
- Head scale was left at 1.22. Measured in the scene reference, a woman is about 7.9 heads tall, hair included. Ours are about 6.4, so the heads are already relatively larger than the reference's.

Still wrong: the faces are still MakeHuman-real in their planes, not the references' smooth stylised finish. Feminine faces read young, and the eyes slightly sad. Masculine faces read boyish, with a large lower face. The painted shading spots are still in fixed head-space places, not anchored to landmarks. The painted upper liner hardly shows under the lash strip. The teeth are a stylised strip and look piano-key-like close up. With noseSize at 0, a faint ghost of the masculine nose-wing crease shows on the upper lip. The eyes in full-body shots still read small.

## Faces and skin on the MakeHuman mesh, 30 Nov 2026

Seen in studio renders next to the two face references and the scene reference:

- The head (with the eye sockets and the inside of the mouth) is subdivided once at bake time (Catmull-Clark, carried through every target, the skin weights and the landmarks). The nose, cheeks, crown and mouth corners shade smoothly; the neck faces take the edge midpoints, so there is no crack. human.bin is 4.9 MB raw (2.6 MB gzip).
- Lips are painted on the sculpted lips: their outline and the line between them come from the mesh's own rings round the mouth (`lipRings`, `plan.mouth.outline`). Colour no longer spills past the lips, and the dark ticks at the mouth corners are gone. Masculine lips are a natural deeper skin tone, not rose. The lower lid line follows the sculpted margin.
- House face: larger almond eyes whose upper lid covers the top of the iris (larger iris), a shorter, narrower nose, fuller lips with a bow, a softer oval feminine face; a narrower, leaner masculine head with a heavier brow, a broader shorter nose and the mouth closer under it. Heads are larger on the body (house head scale 1.22, about 6.9 heads tall). The eye's house scaling falls off more gently, which removed a ring pinched round each eye. Feminine brows sit lower, just over the lid.
- Skin has a warm wrapped-light term, so the turn of a form goes warm, not grey. Checked on all eight skin tones.
- The studio's ten people each have their own face-slider values; the jaw, cheeks, nose and lips sliders drive more targets (chin bones, nose volume, cupid's bow), so faces differ more.
- An open mouth shows the upper teeth and a dark inside; a blink closes on a clean lid line with the lash line on it.

Still wrong then (see the second pass above for what changed): faces are still MakeHuman-real rather than the references' smooth stylised finish (the nose and cheek planes, the masculine lower face is still long); masculine faces in the studio still look alike; the teeth are a flat white band with no lower teeth; the lash strip reads as a stiff fringe close up; the darkest skin tone loses its modelling; the painted shading (cheek, under-eye) was laid out for the old face and is only roughly on the new one.

## Hair on the MakeHuman head, 30 Nov 2026

Seen in studio renders (three-quarter, profile, back and front, both frames, every style) and covered by a test where noted:

- The ear is measured off each person's mesh (`HeadPlan.ear`, the box round the pinna) and hair clears that, not a fixed guess. The old guess sat about 1 cm inside the real pinna, so the ear poked through the bob and long hair as a dark lump ("the hole under the bob"). The layer under hanging hair no longer wraps the ear. Tested for both frames and head sizes 0 and 1.
- Locks are swept with rings every 4 mm along a rounded path (was about 9 mm on a polyline), so long hair and the bob bend smoothly where they leave the crown: no stair-step corners at the temple or down the sides.
- The bob is cut blunt and curls under over its last 5.5 cm; no spikes at the hem. Its clumps shade as one smooth shape, and its sides flare enough to pass over the measured ear in one curve.
- The framing layer of long hair never comes in past the end of the brow, so a wide masculine face keeps its eyes clear in three-quarter view.
- Strand lines on hanging hair are finer and lower in contrast, with fewer bright stray hairs.
- Hairline: the feminine temple comes down close behind the brow to a sideburn just in front of the ear (no bare triangle at the temple); the line over the ear follows the measured ear top on both frames; long and tied styles start a little lower. The buzz follows the same natural line as the crop (it was a deep M) with a crisper painted edge, and the masculine short-cut nape stops at the base of the skull instead of running down the neck.
- Tied styles: roots now cover the whole scalp (a sampling bug bunched them on top and left the back of the head as a smooth, strandless cap); near the temples the hair is combed back along the line.
- Short cuts: the body under the tufts is the tufts' own colour, so they read less as dark scales on a pale cap.
- Sway still works in `?demo` (long hair trails while walking, bob moves).

Second hair pass, 1 Dec 2026 (seen in studio renders, both frames):

- Pony and bun: the front of the hair fades in by where it lies inside the painted hairline (a per-vertex `hairEdge` the lock shader reads), not lock by lock, so the hairline is one soft line round the forehead, temples and behind the ears. The rows of square teeth, the stray sticks at the masculine temple and the pale sliver at the top corner of the forehead are gone. The layer under tied hair stops well inside the line so its voxel edge no longer shows. The pony tail is cut to nearly one length and tapers to a point.
- Crop and side part: the body under the tufts now lies about 3 mm under them, so the cut reads as brushed short hair, not commas stuck on a smooth cap.
- Long hair: the lock that lay flat across the shoulder in profile is gone (the pieces beside the neck now fall behind the shoulder). The face-framing piece is three narrower pieces cut to jaw, chin and collarbone, each in its own wave.
- Bob: the hem rounds up toward the face at the front corners and turns further under; a little more lift at the crown.
- Buzz: stubble keeps the hair's hue (a red buzz is red). The masculine short-cut temple recedes a little and the sideburn is narrower.
- Fair hair is drawn a little deeper and more golden, with darker warmer roots, per-lock tone variation and a weaker highlight.

Still wrong: long hair still meets the side of a masculine face in a straight vertical edge, and strand lines kink into a zigzag where a lock bends sharply (seen as a grid patch over the ear at a distance); the bob still reads as a helmet in profile with a flat hem from the side; a step remains where two bob layers' hems meet; crop and side part still show some darker tuft shapes at the back of the crown; the head-space fit is still per axis (no affine fit, no slider sweep rendered); curls unchanged.

Third hair pass, 1 Dec 2026 (seen in studio renders, both frames):

- Pony: the tail is one gathered mass (a core and overlapping staves round one shared path, with a twist), tight at the tie, full for most of its length and drawn in to a point, with a lock wound round the tie as a band and a few wisps only at the end. Tied masculine sideburns end higher, about the top of the ear.
- Bob: the hem is cut in chunks (each clump its own length, up to about 1 cm either way, each curled under its own amount), the nape is cut about 1 cm shorter than the sides so the hem slopes up behind, more and narrower clumps. Below the occiput the dome under it no longer bridges out over the nape. In profile it still reads as a rounded helmet: the rounded volume behind is about 1.5 to 2 cm of hair over the skull, and there are no visible layer breaks.
- Long and waves: the sheets nearest the face lie closer over the forehead corner, so the roll at the far temple is smaller (still visible). The sheet obstacle's front corners are rounded below the temple, so masculine long hair meets the cheek in a curve, not a flat wall. The two sides' roots overlap at the part, and fair hair has a deeper scalp tone there: no pale gap at the part.
- Locks are swept with about twice as many rings, and the push that keeps a lock over what is under it is now a smoothed field rather than a per-ring maximum.
- Crop and side part: the body under the tufts carries a fine brushed grain in the shader (back over the top, down the sides) and matches the tufts' tone; tufts fade into the painted short hair low on the back and sides.
- Buzz: finer, softer stubble over the whole hair zone, with a faint bump; the layer under it sits well under the skin so no smooth dome shows through on the crown.
- Curls: a full rounded under-mass at most of the curls' depth (no sky or scalp between coils), fewer and thicker coils, less scatter, and curls over the forehead tuck back into the mass instead of kinking up.
- Fit across sliders: long, bob and crop rendered on both frames at head size 0 and 1 × jaw 0 and 1 (three-quarter view). No gaps, no hair cutting into the forehead or ears, in any of the 24. The fit is still per axis (no affine landmark fit).
- Sway still works in `?demo` (long hair trails while walking, the bob moves).

Still wrong: the bob is still helmet-like in profile; fair long hair shows pale blank facets where locks are seen end-on near the part and a grid-like patch of kinked strand lines over the ear; a small roll of hair remains at the far temple on long hair in three-quarter view; one long lock behind the shoulder ends square in profile; a few curls still stick out of the outline on top; a faint pale speck can show at the forehead outline on the pony; nothing yet reaches the soft, layered finish of the references.

## Clothes, hands, feet and poses, third pass, 1 Dec 2026

Seen in studio renders (standard set; close-ups of feet and heels from the side, necklines, the hand on the hip, seated laps front and side, work and talk front and side), or covered by a test:

- Seated skirts and the dress are no longer a drum or slab. Seated, each skirt swaps in a second shape built at load (`lapShape`, build.ts): below the hips the cloth is drawn onto the skin a few millimetres off it, and between the thighs a web runs across. Toward the knees the web becomes one sheet that sags between them. The hem's flat underside is dropped. That shape is skinned to the body like trousers, so it follows the thighs onto the lap. The swap copies data into the same GPU buffers and swaps back on standing (tested). The navy dress no longer shows skin through tears.
- Edges: `crispEdges` (field.ts) was skipping any edge vertex that lay about a cell inside its cut. Its "is this a real edge" test stepped one cell from the vertex instead of one cell past the cut. Fixed, so whole stretches of edges that were left as raw marching-cube steps are now snapped crisp. This mattered most on the back and sides of every neckline, where it caused the notches and the "bite" in the tee. The neck cut also joins the collar-height and throat cuts smoothly, and a crew neckline has a slight rib rise.
- Heels are pumps now: a closed rounded toe box over the toes and the sides of the foot, a low topline over the arch, a thin heel and the ankle strap. There is no toe strap over splayed toes and no gold buckle that read as a gap. Foot skin inside heels and flats is not drawn, so it cannot show through at the shoe's edge.
- Sneakers are slimmer and lower, and the toe springs up about 1.4 cm. They have a toe-cap line, and their laces and tongue are grey on a pale shoe so they show. Boots and flats are less glossy, and flats are cut from a smoother foot.
- Shirt collar: the stand's ends nearly meet at the throat, with a top button. The diamond-shaped slot of skin is gone.
- Hoodie: the hood is one continuous roll that runs behind the neck, thins over the collarbones and crosses in a V on the breastbone. The drawstrings are now round 3D cords hanging from the V; they used to be painted strips.
- Jeans: the light wear on the thighs fades smoothly round to the back; a hard edge there read as a stain. Leg garments get a lighter crease shade between the thighs. The dark patch on the thigh in the work pose is the forearm's shadow.
- Poses: work keeps the elbows under the shoulders with the forearms sloping down, so the hands are at the belt about 12 cm in front of it, not reaching out level. Talk's gesturing arm is solved: the elbow is clear of the side, and the open palm-up hand is out toward the listener at the waist. The hand on the hip rests 6.5 cm below the waist (`HIP_REST_DROP`), on the top of the hip, above a long top's hem. Seated hands are tipped up a little, so the fingers rest over the knee instead of dipping into it.
- Speed (node, one person, loaded machine): shape 0.02-0.04 s, body field 0.37-0.45 s, outfit 0.2-0.38 s, head space 0.2-0.26 s, hair 0.12-0.46 s, skin with feet 0.22-0.36 s, clothes 0.07-0.1 s, total 1.3-1.9 s. A colour-only change (`figure.recolor`, used by character.ts) took 3-21 ms on the same looks. Build time itself was not cut this pass.

Still wrong (seen):

- Seated, the mini still drops a rounded mass behind and below the thighs, where the seat would be. From the front, the web between the knees is a flat sheet with a visible underside. Hem edges on the seated skirts are a little ragged at the knees.
- Sneakers still read as plain, slightly soft shapes from the front (on white, the shoe is pale grey on white). The heels' toe box is a little lumpy over the toes, and the back stay ends in a short prong under the strap.
- The thumb still stands off the hand. Fingers have no bones in the 17-bone rig, so no pose adds curl.
- Work still reads as hands held at the belt with nothing in them, and from the side the upper arm leans about 20 degrees forward.
- No corrective weight tuning at shoulder, elbow, knee or hip. Sleep was not seen lying down. There is still no jeans fly. The collar's fall still has no rolled edge.
- The hood has two small points where the roll crosses the tops of the shoulders.

## Clothes, hands, feet and poses, second pass, 1 Dec 2026

Seen in studio renders (standard set; close-ups of feet, hands, necklines, the hand on the hip, seated laps, work and talk front and side, sleep), or covered by a test:

- Relaxed hands: the rest hand (baked into human.bin by `scripts/bake-human.ts`, using MakeHuman's own CC0 finger weights) curls every finger a little at each joint, more toward the little finger. It also draws the fingers together and brings the thumb in. The rotations are fixed, so the targets stay additive. The asset format is unchanged.
- Poses: work holds the hands in front at the waist with the elbows by the sides and the palms turned down. Talk gestures with the elbow by the hip and the forearm forward at the waist, palm up. Seated hands lie palm down on the knees. These use forearm turns about the forearm's own axis (`forearm` in character.ts). The hand on the hip (manner 1) is solved: the palm lies flat on the side of the hip (measured on the clothes when built, `marks.hipReach`), the fingers point forward and down, and the elbow is out to the side and a little back. It no longer sinks into a hoodie on a broad waist.
- Shoes: soles stand straight up from the foot's own footprint, flush with the upper, so the flats, boots and sneakers lost their separate sole plates. The boot's foot comes up over a thinned shaft bottom, so no step shows at the ankle. Sneakers have a pale sole with a dark line at the upper. Heels lift 5.5 cm again (the foot is tipped further; the heel post shows), and their straps are thinner.
- Jeans hems come down 1.6 cm lower, onto the shoe, and turn under to a fine edge (no ragged rim, no gold stitch row at the hem, no gap above the shoe). The dark painted stain down the side of the jeans thigh is gone.
- The cropped V-neck shows two flat white collar points in the V, with no stand round the neck and no slit. The shirt collar's fall ends in points instead of round lobes.
- The hoodie's hood is a symmetric roll round the back of the neck with a flat panel down the back. It rides the chest, so it no longer swings to one shoulder when the head turns.
- The knit pattern on sweaters, cardigans and hoodies is about 60% fainter and fades out sooner with distance.
- Seated skirts: the lap is drawn down onto the thighs, the cloth between the knees sags, and the sides are gathered in over the thighs (cloth shader, `uSway[6]`). Seated shorts close onto the thigh at the leg opening.
- The body field bake skips the closest-point test for cells further from a triangle's plane than the band. The result is identical and it is a little faster. In node with a loaded machine the stages were: shape 0.03-0.15 s, body field 0.34-0.55 s, outfit 0.23-0.68 s, one foot 0.17-0.84 s. The headless studio built 4 people in 7.7 s at load 7.6 on 4 cores. Build time is not meaningfully lower.

Still wrong (seen):

- Seated minis and the black skirt are still a slab, thinner than before, with vertical side walls down to the seat. The seated navy dress shows skin through small tears at its sides.
- Sneakers are still a plain, swollen shape with a tall straight-walled sole. White-on-white hides the laces. Boots are glossy and a little lumpy at the toe. The heels' toe strap is lumpy.
- The thumb still stands a little away from the hand. Fingers are curled only in the rest pose; nothing poses them further per pose.
- No corrective weight tuning at the shoulder, elbow, knee or hip. Seated jeans are acceptable from the side, but the crotch was not checked close.
- There is no jeans fly. Cloth colour is per vertex at 8 mm, too coarse to paint one. The collar fall still has no thickness at its edge.
- Work hands still reach about 25 cm in front of the body from the side (forearms nearly level).
- Sleep was only rendered standing (the game lays the wrapper down).

## Clothes, feet and poses on the MakeHuman body, 1 Dec 2026

Seen in studio renders (standard set, neckline, feet, seated, walk, talk and work shots), or covered by a test:

- Garment edges are cut crisp: after meshing, vertices near a cut (neckline, hem, cuff, armhole, waistband, skirt hem) are moved onto the cut and onto the crease where it meets the cloth (`crispEdges`, field.ts). Necklines thin to a turned edge over their last 2 cm, so the tee, sweater and hoodie necklines are smooth, even bands on the neck. The hoodie's white frilled ring is gone (its neck trim is a darker rib of the hoodie's colour).
- The collar shirt has a real collar: a stand round the neck and a fall turned down over it, ending in two points either side of the opening, with a contact shadow on the shirt under its edge (`addCollar`, outfit.ts). The cropped V-neck's under-layer now shows a white collar in the V.
- Shorts close onto the thigh at the hem and lost the puffed rings near it (standing they read clean; seated, a thin rim at the leg opening still shows).
- Shoes are cut round the person's own MakeHuman foot; the sculpted foot and its ankle sleeve are gone. Heels and flats show the MakeHuman foot in them. In heels the foot is tipped at the ankle (the ball back on the sole, the toes bent level again), and heels lift the body 4 cm, not 7 (a 7 cm lift cannot be reached by the foot; tested). Closed shoes are cut from a smoothed foot, so toes do not show through. The right shoe is the mirror of the left.
- Poses: sitting rests the hands on the thighs near the knees; the hand on the hip (manner 1) rests on the side of the hip over the cloth instead of reaching into the waist; talking gestures with the elbow by the side and the forearm forward; working holds the hands in front at the waist; manner 2 lifts the forearm in front instead of reaching out sideways.
- A change of clothes' colour only (top, accent, bottom, shoes) repaints the cloth and shoes in place (`Figure.recolor`, used by `applyLook`) instead of rebuilding the person (it reuses the stored crease shading; not timed in the browser). Tested. Shades of a colour are live views of it, so trims and soles follow.
- Build time per person in the studio (headless, software GL, machine shared with other jobs): 1.3 to 2.1 s; feet about 0.2 to 0.3 s (the mirrored right shoe halves it). `smoothField` walks rows instead of dividing per cell.

Still wrong (seen):

- Seated minis still read as a thick block on the lap, with a vertical wall of cloth between the knees. Seated shorts show a thin rim at the leg openings.
- Boots: a step where the boot meets its shaft, and the sole shows as a thin plate at the sides. Sneakers are plain; their collar edge is uneven. Heel straps are a little thick, and the heel post is hard to see from the front.
- Hands on the thighs when seated sit near the knees, fingers a little splayed. The hand on the hip floats slightly off a broad masculine waist. No weight retuning was done at shoulders, elbows or knees; a seated jeans crotch bunches into a lump.
- The collar's fall is a single sheet drawn from both sides (no thickness at its edge); close up its edge is thin.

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
- Small cloth bits at some long-sleeve cuffs, a boot top showing through jeans at the knee, and a hole in the bob's under-layer.
- (Head subdivision added later the same day; see above.) The head space fit is per axis and approximate, so some hairlines sit a little off the skull and the masculine short cuts have uneven temples.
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
