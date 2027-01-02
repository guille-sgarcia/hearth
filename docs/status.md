# Status

The game is `game/`: the Godot 4.7 C# project (`game/project.godot`, `game/Hearth.csproj` on Godot.NET.Sdk 4.7.2) and its Godot-free core, `game/core` (`Hearth.Core`). The smaller rewrite in `godot/` and `sim/` was removed on 19 Dec 2026. What it had that `game/` lacked was ported first: residents for Cedar (Soren), Willow (Maren), Moss (Tess), and Orchard (Hugo), who with Nia work the ferry, orchard, kiln market, clinic, and reading-room shifts, and the clinic and reading-room shells on the lane.

On 19 Dec 2026, `cd game && dotnet build && dotnet test tests` built with 0 errors and passed 581 tests: simulation, golden traces and saves, economy, building model, relationships, character mind, looks, and the creator's model and viewmodel. A still rendered through Godot 4.7.2 (Forward+ on software Vulkan) showed the two shells standing on their sites. Anything the tests and that still do not cover is open; [game/PORT-STATUS.md](../game/PORT-STATUS.md) lists what is done and left.

The golden traces stopped being checked against the TypeScript sim at that change. They are C#-owned snapshots now (`HEARTH_REGEN_GOLDEN=1` rewrites them, see [game/README.md](../game/README.md)). Saves written by the TypeScript build still load.

## Routes that fit, and nights without a bed (`game/`), 2 Jan 2027

- **Routes:** a route only goes where a body gets all the way through (`Grid.GoesThrough`). In a crowded Ash House kitchen 336 of 2,832 routes had a gap too narrow to pass, and people stopped at it; now none do.
- **No bed:** whoever sleeps on the floor finds room for the whole body and holds no plate; asleep in a chair, their eyes are shut. Script: `scripts/no-bed.txt`.
- **Also:** somebody hungry and on the way to a meal at night is not turned round on the hour; the money shown is right at once when two purses are put together.

## Plants and furniture (25 Dec 2026)

- **Plants:** six species of tree with branches, leaves, blossom, autumn colour and bare winter crowns; clipped hedges, bushes, flower beds, ivy and roses on eleven walls; birds, butterflies, fireflies and falling leaves. The street view on High gains 30k triangles and 19 draws and loses 34k shadow triangles. `--flora=off` leaves them out. Notes: `docs/swarm/PLANTS.md`.
- **Furniture:** 62 Sculta models: eleven everyday kinds, each plain, good and fine, 27 pieces for decor, hobbies and the garden, and the rail round Ash House's stair hole. `npm run model:home` rebuilds them. Notes: `docs/swarm/HOME-OBJECTS.md`.
- **Checked:** 1,261 tests, and the build and first-hour play scripts.
- **Open:** frame time with the plants on a real graphics card; trees jump between near and far versions; nobody has been watched using the new pieces; lamp shades glow when off; pieces bettered from the purse keep their old look.

## Short hair (`game/`), 25 Dec 2026

- **Crop, buzz, side part:** no more scalloped edge round the temple and ear in high sun; triangles within 10% of before. **Bob:** a straight, blunt end.
- **Open:** hairlines are hard and sideburns square, like a wig's; a thin gap by the cheek behind the bob's front lock; darker patches at the back of the coarsest buzz cut when it is forced near.

## Light and ground, second round (`game/`), 25 Dec 2026

- **Weather:** fog and storm melt the hills into the sky; snow lies on trees and bushes and the road shows wheel runs; the far fields no longer repeat.
- **Low picture:** one undivided shadow map with a smaller bias, so shadows indoors have lost their teeth. Edges are still stepped close up, and a few dashes of light remain under a worktop.
- **Cost** (`docs/light-and-ground.md`, `--cost=`): the finished street costs 1.03 to 1.05 times a plain one, 1.07 to 1.18 before. Software renderer, screen effects off, a busy machine: ratios only, and nothing from a real GPU.
- **Open:** rings in the clay roof at a distance, worst in a storm; wheel runs too regular from above; the hill's outline faintly there in fog; dusk and night not compared.

## Careers, skills and money (`game/`), 25 Dec 2026

- **Careers** (`core/Sim/Work`, notes and the balance table in `docs/swarm/work-skills-money.md`): three posts at each workplace; standing from how shifts went; a boss and a coworker with opinions; warnings, promotions, being let go, changing jobs; small things to answer at work.
- **The Bellows** (`core/Sim/Town/Club.cs`, notes in `docs/swarm/CLUB.md`): a gym and social club between the Green and the harbour, on the played lane. Day entry or a week's membership, two treadmills, bike, bench, dumbbells, bar, punch bag and mats, showers, a lounge, and a club evening on Thursdays. Residents go by their own wish, and you can ask someone along. Treadmill, weights and better mats are on the build shelf. Training plays the general exercise movement until its own clips exist.
- **Skills:** nine, by doing or by paid lessons, with a perk at each level.
- **Trade and upkeep:** paintings, songs, herbs, carvings, preserves and stories to a dealer or the Saturday market; repairs for neighbours; things wear, break and get mended; three standards of living; rates on large purses.
- **Balance, 28 days, 5 seeds:** two earners who save end near 800 marks (1,870 before). A poor single who only spends stays near 0.
- **Panel:** key K (can be rebound), or Work on the shelf. The work card opens by itself at your own workplace until you join in.
- **Open:** nothing past 28 days is measured; the third post is rare in four weeks; painting is pen and paper at a desk and a picture cannot be hung; the same eight moments at every workplace; the "Rise at" goal counts shifts, not posts.

## Title screen, saves, settings; nobody stuck (`game/`), 25 Dec 2026

- **Menus** (`src/Menu`, `core/Menu`, notes in `docs/swarm/INTERFACE.md`): title screen, new game by household and person, named saves with pictures, quick save (F5/F9), three autosaves, settings kept between runs, any key rebound. Writes go to a temporary file first; a damaged save is listed as damaged.
- **Shelf:** all seven needs; the work card folds until the player's own shift wants something.
- **Walks:** 20 of 20 soak seeds clean over 28 days (17 before). `Headway` lets an errand go after 15 minutes without headway, moves nobody, and logs each use: 23 in the 20 runs, five of them from one placed sink in Ash House that leaves a gap the route grid takes and a body does not.
- **No bed:** sofa, else chair, else floor (`Makeshift`), with less rest and a line in the mood.
- **Also fixed:** invited guests turned away, the player's list stopping after a ride home, a crash on a damaged save.
- **Open:** sleeping in a chair or on the floor has not been seen on screen; gamepad, "Make them my own" into the creator, full screen and edge panning not tried in play; every new game is the same lane; autosaves of different games share three slots; that sink in Ash House.

## Interface restyle (`game/`), 24 Dec 2026

- The shelf is a dark evening strip with lamp amber for what is on. What opens over the street is clear paper with green for what is chosen, and at most one filled button a panel.
- The portrait stands in an arched window. Its ring and the word on its sill are the mood.
- Every action, need, alert, goal step and shelf button has an icon (Phosphor, MIT; `HudIcons`). Titles are in Bricolage Grotesque instead of Fraunces.
- The creator and build mode copy the HUD theme, so they follow it. The creator's sections have icons.
- Checked with `HudPreview --tour` (18 states: nothing off the screen or lying over something else). The menus being added on another branch have not been restyled.

## What people do with their hands and faces (`game/`), 24 Dec 2026

The table of acts, the numbers and the known faults are in [acts.md](acts.md).

- Every offer, shift, happening, talk tone, reaction and mood maps to an act of the body (`core/Sim/Live/Acts.cs`); a test fails if one has none. Cooking, eating, washing, reading, desk work, watering, dancing, rows, laughing, crying, and 24 faces.
- Hands are brought to places by each body's own arms: 8 mm off on average over three builds, where the bare poses were 303 mm off. Seventeen Sculta props in `public/models/props/acts`.
- **Weak:** no hug, and a comforting hand stops in the air; focus and a small smile barely show at play distance; sweeping, exercise and guitar have clips nothing asks for; the walk's 31 mm jolt has no known cause; frame time of the acts is not measured.

## Skin, eyes, hair and beards (`game/`), 24 Dec 2026

How it works, what it costs and where it is weak are in [surfaces.md](surfaces.md).

- Eyes with depth and lashes, skin with pores and zones of colour, strands and a real hairline, a weave per garment kind.
- Beards, hats, piercings, face art and separate earrings show on the person and on their creator tiles. Hats are chosen, never dealt.
- Someone who changes clothes no longer vanishes for a moment: the new figure is posed and in place in the frame it arrives (`Person.Appear`). Seen frame by frame in play, with getting into bed.
- **Dearer from far off, before the lighter hair** (`game/bench/looks-24dec.json` against `now.json`; counts, the times are a busy machine's): the street 254k to 615k triangles, three people close up 573k to 847k. Each person's full mesh is lighter than it was, so it is the distance steps. Video memory 1704 to 1616 MB.
- **Hair, second round:** long hair falls in separate tapering locks and the hairline meets the ear. A head of long hair is 62k triangles near (457k before) and about 1 to 3k from 9 m; the heaviest style is 76k. People blink about 18 times a minute within 10 m.
- **Weak:** curls lose their coils from 9 m; a few dark tufts stand over the ear on short black hair; the street's total with the lighter hair is not measured yet.

## Light, sky, ground and house materials (`game/`), 24 Dec 2026

How it works, how to look at it and what is weak are in [light-and-ground.md](light-and-ground.md).

- The street ends in fields, hills and sea; grass, asphalt and paving have grain, and puddles when it rains; houses have lapped boards and tiled roofs; rooms are warm; the sky, sun and exposure follow the hour. No rain falls in an open room.
- Seen in the full game at noon (room, street, eye level) and at 19:00.
- **Dearer to draw:** the street took 1886 ms of software GPU time against 728 before, on a busier machine. Being measured piece by piece and cut.
- **Wrong:** lying snow on the road is drawn as long grey dashes, distant snow repeats in blotches, trees stay green under full snow. Storm and fog have not been looked at.

## Bodies and clothes, third round (`game/`), 24 Dec 2026

How it works, the measuring tools and the known faults are in [bodies-in-motion.md](bodies-in-motion.md).

- **Worst jolt**, round 2's code against now, both on the new bodies and by the same measure: turning on the spot 35 and 11 mm, stopping dead from a run 68 and 63, start-stop 41 and 33, sitting 24 and 20, lying down 28 and 28, running 62 and 63, stairs 31 and 34, walking 25 and 31 (worse, cause unknown). An earlier version of this list compared two different measures and claimed more.
- **Seated skirts** bridge the lap; skin showing while eating seated went from 10.4 to 0.2 cm2.
- **Short beds:** people lie on one side, so no knee tents the cover, and get in and out over the foot of the bed.
- **Long hair** lies on the clothes: 20% of it is inside a cardigan, against 44%.
- **A seated dress** covers the thighs: 42 cm2 was bared, now 1.
- The skirt and hair figures compare the old bodies with the new life-size ones.
- Not seen in play: the portrait aimed anew (it was blank for a moment when someone woke), and getting into bed.

## A bug hunt by script and soak (`game/`), 24 Dec 2026

What was found, why, and what watches for it now is in [soak-and-saves.md](soak-and-saves.md).

- **Lists:** "Work, then Sleep" went straight to bed; for people off camera a list ran through at once and left its pieces taken.
- **Saves:** the save before the last is kept and fallen back to; damaged ones are repaired or refused; a loaded day goes on much as the saved one.
- **The day no longer stops for good** on one error: a command that throws is dropped, and a step that throws holds the day until a save is loaded.
- **Homes:** a newcomer to a full house is told of and gets a bed the day there is room; better things bought count towards how a room feels, so "A real home" can be had without building; a bought larder keeps what is left in it.
- **Talk:** nobody is in two conversations.

**Left**
- In a 28-day soak, 17 of 20 seeds now run clean (7 before): routes no longer go through thin walls or gaps too narrow for a body, a walk to a happening is not begun afresh every three minutes, nobody wakes into a bench or a shift elsewhere, and a loaded day goes on as the saved one did. **Still open:** one walk each on seeds 3, 9 and 14 gets nowhere for two to five sim hours.
- A household whose only bed is cleared stays exhausted and showers all night.
- After a load, someone's current walk or next listed thing can differ (3 of 20 seeds).
- Ash House's flower beds and planter, which had no model, no longer block steps on the lane.

## Families, a HUD that fits, pictured tiles (`game/`), 24 Dec 2026

**Families.** A committed couple can have or adopt a child; little ones need care, children go to school and take after both parents; people move out, retire, die in old age and are grieved. How it works is in `game/README.md` (Families).

Four lanes of 120 days (seeds 3, 7, 11, 42; the played person answers a partner's question by chance):

| Seed | Born | Adopted | Died | Newcomers | Fewest grown | Most people, little ones too | Homes at the end |
|---|---|---|---|---|---|---|---|
| 3 | 0 | 4 | 5 | 1 | 9 | 14 | 7 |
| 7 | 1 | 4 | 6 | 3 | 9 | 16 | 6 |
| 11 | 4 | 0 | 4 | 2 | 9 | 14 | 7 |
| 42 | 2 | 5 | 4 | 2 | 9 | 18 | 7 |

Nobody stood still for sixteen hours, and no crush, tie or other romance touched anyone under eighteen. Little ones cried 4 to 5 % of
the time, the longest for 134 minutes.

Those runs were made before the last one-line change to the corner fix. The family script (`game/scripts/family.txt`) was played in Ash House: the sheet, the care button, a parent with the baby in arms, and a child beside them. 34 of 35 steps passed; the last one looked for the baby back in the cot too soon, and now waits longer (not played again since).

Known faults:

- The lane starts with no children, and a first one usually comes after day 20 unless the player asks for one.
- Toddlers keep the shape of a small child: a face too old for two to four. They do not roam; they stand by the cot, walk beside whoever
  has them, and can jump when let go. Under two they are a wrapped bundle.
- Children on adult-height chairs and beds use the adult pose.
- The creator shows a child being made over at an adult's size.
- Elders tire and retire, but walk no slower.
- The Family sheet covers the corner of the lane where notices rise.
- More children are adopted than born in some lanes.

**People's shape.** Heads, eyes and limbs are near life size instead of enlarged, skin has folds, knuckles and collarbones that follow age and build, and each resident has their own face. Measures and known faults: [people-shape.md](people-shape.md). Not photoreal: hair is a solid cap, and skin and eyes are not done.

**Earrings** hung beside the thigh on everyone; they are at the lobe now, with a test.

**HUD.** `HudPreview --tour` listed 34 faults before (10 of them false alarms from the talk layers): the shelf ran off the right edge, the Picture panel off the bottom, and cards, pop-ups and the queue lay over each other. The evening recap has not been seen in the tour: the journal is empty on day one.

**Picture tiles.** Clothes, shoes, belts, earrings, presets and saved looks are shown on the person. Beards, face paint, hats, face piercings and drop earrings can be chosen but are not drawn on anyone.

## A cheaper lane (`game/`), 23 Dec 2026

How it works and how to measure it are in `game/README.md` (Measure it, Speed). The target was a tenth of each cost. Two stops got there for triangles; most costs fell to between a half and an eighth.

**Counts at the bench's stops, High, 1280x720** (`game/bench/baseline.json` → `now.json`). These do not depend on the machine.

| |street|Ash House|people|rain|night|
|---|---|---|---|---|---|
|draw calls|1,328 → 440|353 → 152|299 → 177|514 → 271|1,328 → 441|
|triangles|3.51M → 0.25M|1.20M → 0.16M|1.32M → 0.57M|3.49M → 0.57M|3.51M → 0.25M|
|shadow draw calls|1,355 → 196|1,183 → 368|586 → 123|1,359 → 467|626 → 72|
|shadow triangles|3.51M → 0.31M|5.13M → 1.00M|2.61M → 1.23M|10.24M → 1.72M|0.22M → 0.14M|
|garbage a frame, KB|168 → 11|398 → 9|79 → 9|77 → 11|76 → 11|

- The scene holds 1,160 surfaces (was 2,071), 632 materials (906) and 898 mesh nodes (1,889).
- Script time a frame without a renderer: 7.2/11.6/6.3/7.1/6.9 ms → 2.1/2.5/3.0/4.9/2.8. One sim substep: 224 → 154 µs, results identical.
- A second launch has everyone in after 19-34 s without a renderer (first launch 65-88 s; before the work 70 s). So a first launch is not faster.
- Video memory went up by about a tenth (1,603 → 1,781 MB at the night stop): the lighter copies and merged lane are held beside the originals.

**Bugs found on the way and fixed**
- At 9 m a person could lose their skin for a few centimetres of camera distance (neither copy drawn).
- Roof edge boards went missing when a house was merged while the cutaway had it squashed.
- A skirt's print smeared and buttons blurred in the first LODs.

**Weak or not known**
- Nothing here ran on a graphics card. Fps, GPU time, the automatic resolution's steps on a real card and the cost of each effect on High are unmeasured.
- Frames of 50-120 ms still happen while figures arrive.
- On the software renderer people arrive later than before (302 s against 115 s in one paired run), because cutting now gives way to the picture and there the picture takes every core.

## Bodies and clothes in motion (`game/`), 22 Dec 2026

How it works, the bone order and the tools are in `game/README.md` (Bodies and clothes in motion).

**What was wrong**, worst first, measured by the new motion meter on the build before the work (area of skin outside the garment that should cover it, mean over the motion):
1. Seated, a skirt or dress split open at the hip: 350-460 cm² of thigh showing, 620-800 in the eating pose.
2. Running and walking, the thigh came through the front: 230-470 cm² running, 34-120 walking, and the hem stretched to 3-5 times its length.
3. Long hair whipped sideways on a sharp stop, and a quarter of it lay inside the shoulders.
4. Bodies jumped between poses: a joint's path kinked by up to 514 mm in one frame getting into bed, 314 running, 224 sitting down.
5. Arms cut through the hips and belly of heavy people (up to 145 cm² seated, 106 on stairs).
6. Feet slid: 248 cm/s on average while down in a run. On stairs they hung or sank by 16-19 mm.
7. Bent elbows kept 35-54% of their width and knees 63%.
8. A bite stopped short of the mouth and "rub neck" crossed the chest.

9. In play, sleepers lay inside the bed: about 28 cm too low in every bed (the ground under them was lowered for the hip joint and the back was put on the mattress as well), and more in taller beds, whose height was taken to be 0.53 m.

**New**
- A bed is measured from its drawn mesh (`BedShape`, `BedFinder`): its top, its head end, its pillow and its length. A sleeper's back lies on its top, the head on a pillow, and the knees come up as far as a short bed needs. `BedTests` checks this on all ten bed models.
- Skirts, dresses and hair are cloth on a small solver of their own. Elbows and knees have half-turned bones. Arms keep out of the body, feet ease onto whole treads, and hands are placed on the body they belong to.
- `tools/motion` moves, skins, measures and draws dressed people on the CPU; the Studio films the same motions with `--motion=`.

**Skin showing, before → after** (mean cm², each from the same meter):

| |walk|run|run-stop|turn|stairs|sit|lie|wind|comfort|
|---|---|---|---|---|---|---|---|---|---|
| skirt |34 → 3.1|409 → 2.4|198 → 2.9|7 → 2.9|11 → 3.2|352 → 3.4|7 → 2.8|9 → 2.8|7 → 2.7|
| mini |6 → 0.4|57 → 0.1|41 → 0.0|0 → 0.0|2 → 2.4|182 → 24.9|1 → 0.0|0 → 0.0|0 → 0.0|
| dress |97 → 6.8|471 → 1.1|216 → 0.2|19 → 0.0|26 → 0.8|448 → 1.9|24 → 1.1|24 → 0.0|21 → 1.9|
| dress-heavy |93 → 14.7|456 → 5.6|227 → 7.1|7 → 6.6|12 → 8.6|462 → 6.0|4 → 3.6|11 → 6.6|7 → 7.1|
| dress-slim |120 → 5.3|225 → 13.0|177 → 5.3|74 → 5.0|30 → 3.7|420 → 1.5|29 → 0.9|87 → 0.0|80 → 1.5|
| skirt-heavy |42 → 1.8|259 → 1.8|186 → 1.4|4 → 0.1|13 → 1.2|369 → 3.5|5 → 0.8|6 → 0.0|7 → 3.3|
| jeans |3 → 3.1|2 → 2.4|3 → 2.8|3 → 3.1|3 → 2.9|4 → 3.5|3 → 2.8|3 → 2.8|3 → 2.7|
| cardigan |7 → 6.6|7 → 6.8|6 → 6.1|6 → 6.4|6 → 8.2|6 → 6.3|4 → 4.0|6 → 6.4|6 → 6.2|
| hoodie |2 → 2.2|4 → 3.9|5 → 5.3|8 → 8.2|4 → 4.0|4 → 4.0|4 → 4.0|8 → 8.3|8 → 8.0|
| shirt |7 → 6.7|5 → 4.7|4 → 4.1|3 → 2.7|7 → 6.4|3 → 3.5|4 → 3.9|3 → 2.8|4 → 4.0|

Over all 14 looks and 21 motions the mean fell from 40.3 to 3.3 cm². Knees and elbows keep over 82%. Running feet slide 99 cm/s on average.

**Cost** on one core of the test machine: 0.12-0.18 ms a frame for the cloth and hair of someone in a skirt or a dress with long hair, about 0.08 in a mini, 0.02-0.03 for long hair alone; 0.03-0.12 for the pose. Nearly every frame allocates nothing.

**Left**
- A mini rides up to the top of the thighs when seated and shows about 25 cm² of skin at its front.
- A calf kicked back can come through a hem for a frame or two, and on stairs a patch of the standing thigh.
- Tops, cardigan fronts and hoodie cords have no motion of their own. Wide sleeves bunch in rings.
- Getting into bed, one studio film shows a frame a few centimetres above the mattress. The CPU copy does not.
- Worse than before: on stairs the largest jolt of a joint is 107 mm a frame (64), and slim people's hands touch the hip a little more there (up to 48 cm², 34). Hands lying beside or on the body still press into it (up to 114 cm², 239 before).
- Someone in a mini lies with the legs long, so their feet stick out of the lane's short beds by 16 cm. Sleepers lie on the duvet, not under it. On the build kit's bed the head is 2-5 cm above its flat pillow.
- Rubbing the neck, the hand grazes the jaw on its way.

## Life goals, a purse worth minding, and a scripted player (`game/`), 22 Dec 2026

Details are in `game/README.md` (Life, HUD, A scripted player).

**Added**
- Each person can hold one life goal of three or four steps checked against real state. The player picks from three to five that suit the person. Residents pick their own. Steps pay in moodlets, memories, marks and permanent perks with a real effect. Changing a goal loses nothing. Finished goals and steps go in the journal.
- Small lines over people when a friendship, skill, want, goal, purse or mood changes, with the reason, merged and paced, with short sounds. They can be hidden in the Picture panel.
- Alerts, bottom right, for someone at home starving or worn out, rent owed or about to be missed, and a guest at the door. Pressing one goes there.
- A first-day guide of seven steps, in new games only.
- Have people round: a supper at home for 14 marks.
- Something to enjoy in every lane house, and desks for those whose job or traits ask for one. New games only.
- A morning bill (food, upkeep, dues) that is never owed, and things to buy: better beds, baths, kitchens, seats, sets, books and desks with real effects, a supper sent in, a treat, a present. New games only for the bill and the prices.
- `--script=`: a scripted player that clicks through Godot's own input and prints PASS or FAIL a step.

**Changed in the economy**
- A raise now pays. Wages stayed on the first rung whatever the job said.
- The played person's own shift counts as kept. Before, a player could never be promoted.
- A home costs 25 days' rent instead of 4, and sells for three quarters. Cause: owning ended the only cost there was, after four days, and nothing else could be bought.

**Balance** (a scripted player, 14 days on Ash, Birch, Maple and Cedar; `HEARTH_BALANCE=1`, see `GoalBalanceTests`)
- Average fun over 7 days, before and after the comforts, everyone living by themselves: Ash 84 and 84, Birch 41 and 80, Maple 25 and 69, Cedar 27 and 61, Willow 15 and 54, Moss 26 and 65, Orchard 24 and 68.
- Purse after 14 days, before, then saving, then spending: Mira 1162, 622, 21. Adele 590, 138, 0. Nia 346, 225, 5. Soren 253, 171, 9. Nobody owed anything.
- Whole goals: cook 4.5 to 7 days, friend 7 to 11, mend 4.5 to 6.5, work 9 to 11, street 6 to 13, savings 14 to 16 (over 20 for Adele, who buys the house on the way). First steps came within two days except for a few of the friend and romance goals.
- Romance and feuds over three weeks on 32 seeds: 42 pairs dating and 24 rivalries. Residents now turn to a romance that has started before their other goals, because without that the four test seeds fell to 3 dates.

**Left**
- The goal of a real home is not finished in any 14-day run: the scripted player does not build, and its room step needed building (since 24 Dec better things bought count too).
- A romance finished in 14 days for one of four scripted players. The other three stayed at flirting.
- A two-earner home that only saves still gains about 80 marks a day once it owns its house and buys nothing.
- Better pieces look the same as plain ones, and are lost if the piece is sold in build mode.
- The sounds were not listened to: this machine has no sound card.

## People react, a name on the lane, and the journal (`game/`), 22 Dec 2026

Details are in `game/README.md` (Reactions, standing and the journal).

**New**
- People who come into sight of each other nod, wave, look away or go over; they comfort a friend who is down, and a partner who sees a flirt or a kiss with someone else is jealous. Walls block sight. What they see is a memory they hold, so gossip can carry it.
- The person card and the life panel say what the lane thinks of someone and why. It is worked out from held memories, never stored. It affects first meetings, invitations and who turns up.
- An evening card tells the household's day in up to six lines. The Journal (shelf button or J) keeps 28 days and 26 week summaries, filters by person, and sends the camera to whoever a line is about.
- Clips: wave, look away, comfort.

**Fixed on the way**
- The golden regeneration helper recorded the base traces with lives on, though they are checked with lives off. The base goldens did not change; the two life goldens were regenerated on purpose.

**Measured**
- Romance and feuds over three weeks on 16 seeds, against the same build without reactions: 25 pairs dating (22), 15 partners (16), 18 rivalries in 12 seeds (9 in 6), 9 turned enemies (2), no break-ups. `RomanceFeudTests` now asks for two rivalries over its four seeds.

**Left**
- Comfort and jealousy are rare in an ordinary fortnight: none or one of each per seed.
- The idle "rub neck" clip lifts the forearm across the chest instead of behind the neck. Seen, not changed.

## Ash House bathroom, newcomers' beds, own action list (`game/`), 22 Dec 2026

Details are in `game/README.md` (What the house came with, Queue, Held things).

**Fixed**
- Ash House has a bathroom in new games: a wall and a door close in the tub, basin, toilet and shower, in the walk field, the room scores, the view and build mode. Older saves keep their open room, edited or not.
- Someone who moves in mid-game gets a bed, and food storage and a sink if the house has none. In a house the player has edited it is an ordinary placed piece in free space; nothing built or cleared is changed.
- The action list shows only the played person. It used to show every resident who was travelling. A household member's card now shows what they are doing, with a Stop.
- Groceries are a paper bag made in Sculta. Each person's umbrella is their own colour, one of seven.
- The white patches at the foot of Ash House's partition were wall ends cut off level with the raised floor. Cut walls now stop above the boards.
- Ash House's stair is drawn, and its loft (floor, walls, sofa and bookcase) shows when the played person is up there, without opening build mode first.
- A loaded game forgot what each person had used in the last two and a half hours, so people chose differently within minutes of loading. It is saved now.

**Tests**
- `dotnet test tests` and `taskset -c 0,1 dotnet test tests -c Release` both pass 819 tests. Stills from the play scene, the HUD preview and the Studio were looked at.
- `RomanceFeudTests` now runs four seeds instead of two. Rivalries are too rare for two: over 16 seeds 7 had one, and over 17 with the bathroom 4 did. Every limit doubled with the runs, except that one rivalry is still what is asked for, so that one check is looser per run than it was.
- No golden trace or save changed.

**Left**
- The pieces `Furnish` adds, newcomers' beds included, have no footprint in the walk field until the house is edited, so people can walk through them.
- If a house has no free place left, a newcomer gets no bed (since 24 Dec every floor and the open room are tried, the player is told, and it is tried again each morning).

## People gaps closed (`game/`), 22 Dec 2026

Details are in `game/README.md` (People, Play).

**Fixed**
- Skirts and dresses lie down with the person: over the thighs, down to the bed and flat under the legs, instead of standing off like a tube. It is a blend shape made with each skirt, used only while lying.
- Long hair falls over the shoulders to the chest and the back and ends in clean points. It used to slide out along the shoulders and end in a dithered fringe. A mistake in the hair's volume had also left the nape bare from crown to chin; that is closed. Long hair is swept with fewer rings, so it is about a fifth lighter in memory.
- A body-shape change in play is ready in about 0.2 s. Before, the morph had not started when the exact figure replaced it 6.8 s after the change.
- Deep skin no longer gets a pale forehead and pale lower lids. Fair skin's highlight is unchanged; medium skin gets slightly less.

**Morph timing** (`PeopleViewCheck`, software rendering)
- The worker takes 264 ms (long hair) and 168 ms (short hair) in a Debug build, and 178-217 ms and 131-145 ms optimised. The morph goes on in the next frame.
- A frame takes about 0.85 s on that machine, so the change was seen on screen after about 0.95 s there.
- Memory: 4.6 MB for the long-haired figure, 2.2 MB for the other. Packing adds roughly 0.2 s to a figure's build, on the builder thread. Passers-by keep nothing.

**Verified**
- `dotnet test tests` and `taskset -c 0,1 dotnet test tests -c Release` both pass 801 tests.
- Stills from the same cameras before and after: lying, standing, walking and sitting in a skirt, a mini skirt and a dress; the creator's Lie pose; long hair, waves and bob from the front, side and back; four skin tones.

**Left**
- The full play scene was not run with these changes, and nothing was measured on a real graphics card.
- Seen before and unchanged: a thigh comes through the front of a dress while walking, and a seated skirt opens at the hip.
- Long hair kicks forward for a moment when a figure sets off at full speed; a small clump can end on the top of a shoulder.

## Build-mode and snow gaps closed (`game/`), 22 Dec 2026

Details are in `game/README.md` (Play flags, World, Build).

**Build**
- The reach check covers every floor: upper floors are flooded from their stairs. Baked pieces nobody has taken in now count as solids there, as they do in the walk grid.
- "Original" is the first swatch. It puts a piece's authored colours back and removes the saved finish, so nothing about saves changes.
- The lane file's furniture was baked 0.2-0.34 m low, under the houses' raised floors. That buried Ash's plant pot (its leaves had also been removed by the lane loader) and half of each sofa and bed. `LaneFurniture` stands it on the floor in every house. Clicks also missed adopted pieces because they carried ids the sim doesn't use.
- Ash House's box-only pieces and its loft furniture are drawn from the building kit and editable. Shells saved with fewer pieces gain the rest when build mode opens.
- A selected piece shows a gold edge, and settles on its spring, whether the lane, the prop library or the kit draws it. A moved newcomers' bed or sink is drawn where it was moved to, also when a save is loaded.
- Cloth finishes reach duvets and blankets. Refusals name the house's own pieces instead of their ids. A click that moves nothing no longer adds an undo step.

**Snow**
- The haze was not fog: taking fog or glow away changed the picture by 0-6 levels of 255. The snow was one evenly lit near-white sheet at the top of the tonemap, and the yards' lawns under it stayed green. Now it has drift shading and bluer hollows, the lawns whiten, and the glow drops while snow lies.
- Clear and rainy stills from the same cameras differ from before by under 1 level on average where no furniture or traffic is in view.

**Verified**
- `dotnet test tests` and `taskset -c 0,1 dotnet test tests -c Release` both pass 782 tests. No goldens were regenerated.
- In play: a person crossed Ash's back room round a dresser placed in build mode and never came nearer than 0.35 m to it. The pick check hits 14 of the 16 pieces on screen; the other two are yard pieces standing behind the house's walls. Umbrellas show on a person outdoors in the rain.
- Snow was seen on Low (clear and snowing) and on High (one camera; the run was then killed for memory).

**Left**
- The loft looks empty until the house is adopted, because the lane file has no loft floor.
- White patches on the floor of Ash's back room, at the partition's foot, were there before and are not explained.
- The umbrella follows the sim's weather, so a still that only forces the sky (`--weather=rain`) can show rain without one.

## Play memory, HUD fit and play-scene checks (`game/`), 20 Dec 2026

The full play scene runs on the shared render machine again, so what tests covered was checked in real play stills. The README's Play, HUD, Creator, Build and World sections (`game/README.md`) have the details.

**Memory**
- Where it went (software Vulkan, `--mem` and `--census`): most of the play scene's RSS is the software renderer's compiled shader code, about 15 MB per pipeline and growing a little each frame as new texture and sampler pairs are drawn. The game's own data was the rest: a managed heap of about 1.4 GB that held every figure's build-time fields, 830 MB of Godot static memory, and about 930 MB of video memory at the first frame.
- Cut for everyone: figures drop their build data once cut, and the builder thread collects after each one (managed heap 1.4 GB → 130–220 MB with every figure in). Lane materials fold onto fewer shader feature sets (15 shaders → 9). The portrait draws only the people, with an environment that has no SDFGI or fog. The sun's shadow atlas is 4096, not 8192. Low turns anisotropic filtering off.
- Numbers on this machine (RSS sampled from `/proc`):
  - Full play at High with all 9 residents and 10 passers-by, before: peak 10.86 GB, then killed for memory before the still.
  - The same run after: it reaches the still at 8.7 GB, with a peak of 10.16 GB while pipelines compile. At the still: video 1.72 GB (textures 0.94 GB, buffers 0.69 GB), managed 140 MB, Godot static 219 MB.
  - Low with 2 to 5 people: 8.0–8.7 GB at the still. Headless with all 19 figures: peak 3.87 GB → 2.13 GB.
- Not measured on a real GPU, where pipelines cost far less.

**HUD fit (stills at 1280×720 and 1920×1080)**
- The play shelf folds Homes, money, picture, save and load into a More pop-up when its grid would not fit. It also folds at 1920×1080 while the bonds show.
- The action queue wraps clear of the duty board. A person's card steps off the queue and the board.
- Build mode's view buttons wrap to a second line when the bar is narrow. Done shows at both sizes.
- The creator shell scales to fit 1600 logical px, so at 1280×720 nothing is cut off. Its toasts sit under the framing bar, and the key hint fades after 4.5 s.
- Talk bubbles fade every frame and follow the speaker as drawn.

**Found and fixed in play**
- A topic picked for someone across the room did nothing. The chat's walk was dropped, so the pair sat in a group with nobody talking (`Chatter.Raise`; test added). With the fix, `--social=adele:topic:joke` shows Mira walking over, a "Joke" bubble over her and "Okay." over Adele.
- Clicks into a cut-away house landed on its hidden roof, whose collision stays. `LanePick.Ray` now passes through hidden colliders. The pick check now hits a radio placed in build mode.
- Built-in pieces of an adopted house carried the lane's old ids, which the sim no longer has. They now carry the sim's, and the plant and rugs get pick boxes.
- From above, rain streaks over a house with its roof off looked like rain indoors. Now no rain is drawn over that house.
- In snow the whole lane, road included, was one flat white sheet. Now the road and paths wear into grey runs with the asphalt showing, pitched roofs hold a thinner coat, and snow is no brighter than paper.
- The held plate stood on its rim. It is now kept level in the world.
- The portrait follows the head's facing, so someone turned to a talk partner is seen face on.

**Verified**
- `dotnet test tests` and `taskset -c 0,1 dotnet test tests -c Release` both pass 774 tests.
- Play stills: High with everyone; talk; rain; snow, with snow off for comparison; the pick check. Also HudPreview with a queue and the More menu, and BuildPreview and CreatorPreview at both sizes.

**Left**
- On the software renderer the portrait can be blank for the first frames, while its pipelines compile (seen with 6 settle frames, fine with 30).
- The adopted Ash plant was not visible at its spot in the pick still, and the pick check missed it (its drawn bounds sit at the floor). Not chased.
- Gestures over talkers were not judged from stills. Mira's arm is out mid-line, but one frame cannot show a gesture.
- At 1920×1080 the shelf folds into More because of the bonds. Showing the full grid there would mean hiding the bonds.
- The play scene still needs 8–10 GB on this machine. The VBCSCompiler servers that every agent's `dotnet build` leaves behind hold another 5–7 GB for about 10 minutes. Build with `-p:UseSharedCompilation=false -nodeReuse:false` on the shared machine.

## Gaps in build and live mode closed (`game/`), 20 Dec 2026

Follow-up to the build-mode and live-mode entries below. Details are in `game/README.md` (Build, Life, Live).

**Build**
- What a lane house came with can be moved, turned, finished and cleared in build mode once the house is adopted: beds, cupboards, larder, desk, lounge, table, chair, lamp, sinks, rugs and Ash's plant (`core/Sim/Town/Builtins.cs`). The sim moves the object and its use spot with it, residents let go, a cleared one stays gone, room scores follow, and saves keep it. Older adopted saves load as they were and take the furniture in when build mode opens.
- A rug can no longer be laid on the house's own rug.
- Pieces placed in build mode block walking. Build mode refuses a piece that would cut off part of the ground floor or the last way to something people use (`core/Building/Reach.cs`).

**Live**
- Conversation lines come from much larger banks with fill-ins from the pair's names, weather, season, jobs, the event and the memory raised. A pair doesn't hear the same line again while it is among their last 24.
- The commute respects autonomy off. A played person sent to work still starts the shift.
- The count of tries at catching a moving partner is saved.
- A household meal still counts for a member who eats it later from the fridge as leftovers (for a day).
- Plants get thirsty after two days and wilt after four; residents water them.

**Romance and feuds**
Measured over 3 seeds × 21 days with everyone autonomous.

| | Before | After |
|---|---|---|
| Crushes | 3 | 4 |
| Flirtations | 4 | 5 |
| Datings | 4 | 4 |
| Partnerships | 2 | 4 |
| Move-ins | 2 | 1 |
| Rivalries | 25 | 3 |
| Enemies | 14 | 2 |

Before, most of the feuds came from refused chats between near strangers flickering back and forth. Now:
- A near stranger keeping their distance is no snub.
- Turned-away visits count against whoever was home.
- Grudges ease daily.
- Crushes start a little more easily.

`RomanceFeudTests` checks the range over two seeds.

**Verified**
- `cd game && dotnet build && dotnet test tests` and `taskset -c 0,1 dotnet test tests -c Release` pass: 766 tests before merging the people and creator fixes, and 773 after.
- The two life golden traces were regenerated on purpose: visits are now remembered, and the lines, pacing and grudges changed. The base goldens and save snapshots are unchanged.
- BuildPreview stills show a built-in bed erased in build mode.

**Still open**
- The reach check is ground floor only.
- The reach check doesn't see baked pieces that weren't taken in (Ash's counter, washer, tv); the walk grid still does.
- Selecting a built-in piece doesn't settle or highlight it the way placed pieces do.
- Clearing a finish can't bring back the authored colours.
- Romance and feuds are still few per seed. One seed had no feud in three weeks.

## People fixes after the creator loop (`game/`), 20 Dec 2026

These fix gaps left by "Make a Person as a core loop" below. The README's People, Play and Creator sections (`game/README.md`) have the details.

**Fixed**
- **The play view takes the fast path.** A resident's colour or height change is set in place on the same frame (about 28 ms on the main thread in `scenes/PeopleViewCheck.tscn`). A single shape key morphs live, with the exact figure cut behind it. Other changes still cut a new figure. Before, every look change cut a whole figure.
- **The first frame of a live morph is fast.** A weight drag used to take 6.3 s on a worker before the figure followed: 5.0 s reading the meshes back from the renderer and 1.0 s binding the clothes and hair to the body. It now takes about 0.29 s. The stage keeps each figure's arrays, binds followers on a worker as soon as the figure is shown (about 0.45 s for 381,000 points, off the drag path), and shapes positions only at the key's ends. A jaw drag went from 5.4 s to 0.28 s. Drag steps still cost about 0.2–0.4 ms. These timings are on the software-rendered test machine, from `CreatorPreview --bench=shape`.
- **Picture tiles.** Hair, eye and face makeup, glasses and necklace tiles now show the person wearing that choice. They are rendered offscreen and cached in `user://tile-pictures/`. Earrings keep their glyphs, because the figure draws every earring alike.
- **Long hair over the shoulders.** The dark, blocky patches were lock highlights twisting into view and layers cutting through each other where they lay on the body, not shadows. Layers on the body now lie apart, and the highlight runs along the fall.
- **Lying down in a skirt.** The legs used to float above the bed. Now they lie long, each lowered at the hip until its heel meets the bed.
- **Deep skin.** The face still came out lighter and glossier than the neck. Its region roughness is now turned down, the light planes are balanced to the neck, and the nose streak is gone.
- **Held items** are drawn from existing GLBs only: a book (`open-book.glb`), a plate (from `place-setting.glb`) and groceries as a scaled-down `laundry-basket.glb` stand-in. They also show in play.

**Verified**
- `dotnet test tests` and `taskset -c 0,1 dotnet test tests -c Release` both pass 746 tests. New tests cover `LookRoute`, `FaceBalance`, `LieSolve`, `HeldProps` (the GLBs exist) and `TilePictures`.
- Before and after stills come from the Studio, the creator and `PeopleViewCheck`. The full play scene was not run.

**Left**
- Groceries need a real bag prop. (The umbrella is drawn since 22 Dec 2026: `art/sculta/umbrella.sculta`.)
- Play figures don't keep their mesh arrays, so a shape-key change in play still reads them back (seconds) before it morphs.
- Lying down, a skirt keeps its standing bell instead of draping.
- On some figures, long locks fan out sideways over one shoulder, with dithered tips.
- On deep skin, the forehead highlight and a pale lower-lid rim remain.

## Live mode on Cinder Lane (`game/`), 20 Dec 2026

The moment-to-moment loop is deeper (`game/core/Sim/Live`, see "Live" in `game/README.md`):

- Conversations have content. Topics come from the pair's history, moods, traits and stage: small talk, weather, work, hobbies, the town event, gossip from real memories, shared memories, flirting, deep talk, complaining, jokes and teasing. Each reaction (lands, flat, awkward, offends) moves the relationship and writes memories. Groups take people in and let them go, and talk tires.
- Bubbles over heads show the topic and line, and how each listener took it. Speakers gesture by topic, and listeners' faces follow.
- The player picks topics from a person's card.
- Pieces offer more: four ways to cook, relaxing, cuddling, brooding and crying it out, chatting on the sofa, studying and writing, browsing. Cooking, charisma, writing and logic grow with use, and cooking quality decides the meal's moodlet. Meals cooked for the household are shared and remembered.
- Autonomy can be set per person (full, low or off) and is saved. Urgent needs and strong feelings interrupt, and polite people finish the line first. A resident's card shows why they chose what they are doing. Queued uses can be moved up.

Checked in the worktree:

- After merging build mode, `cd game && dotnet build && dotnet test tests` passed 707 tests, and so did `taskset -c 0,1 dotnet test tests -c Release`.
- The life golden traces were regenerated with `HEARTH_REGEN_GOLDEN=1`, because lives now talk and cook differently. The base goldens are unchanged.
- The 7-day and 14-day liveness tests pass. Two problems found on the way were fixed: an exhausted person's trip upstairs to bed was being cancelled, and a popular resident held court in one spot for five hours.
- Speed (Release, headless, noisy shared machine), in sim days/s:

  | World | Before | After |
  |---|---|---|
  | Parity world | 0.62 | 0.59–0.66 |
  | Nine-person lane | 0.87 | 1.01–1.35 |
  | Lane, camera away | 1.00 | 1.06–1.26 |
  | Lane, no rhythm | 0.81 | 0.71–1.12 |

- HUD stills were rendered from `HudPreview --talk`.

Still open:

- Held items are in the snapshot but not drawn.
- A full play still was killed for lack of memory.
- Cuddling is a fond-talk invitation, not two people lying together.

## Make a Person as a core loop (`game/`), 20 Dec 2026

The creator is now quick enough to play with, and a new person arrives with a story already in motion. The README's Creator section (`game/README.md`) has the details.

**Fast**
- Colour edits no longer rebuild the figure. Skin, lips, cloth, hair and shoe colours are a material palette, set in under 1 ms; before, each edit was a full rebuild of 0.7–2 s.
- Height is set in place. One shape key morphs live as blend shapes, about 0.2 ms per drag step, and the figure is cut properly when the drag ends.
- The first frame of a morph is still slow: about 5 s on a worker on the software-rendered test machine, though the UI stays responsive. The face's painted layer is repainted on a worker.
- The creator preview's `--bench` prints the timings. Stills taken before and after (Studio, face close-up, creator) show the same colours. The jitter of hair locks and brow strokes changed slightly: those strokes are now seeded by style and face, not by colour.

**Expressive**
- Shape by hand on the stage, with region rings, hover hints and hotspot chips.
- Lie down on a daybed.
- Saved looks are kept in the save slot.

**Story**
- A Story zone sets traits, a want, fears, how this person knows each housemate and neighbour, and one or two memories. Suggest fills it in deterministically.
- On Done, `Life.SeedBackstory` turns the story into feelings, bond stages, memories, fears and a pinned want.
- Tests: seeded exes avoid each other, old friends seek each other out, and seeded memories show as mood causes.

**Verified**
- Both `dotnet test tests` and `taskset -c 0,1 dotnet test tests -c Release` pass: 722 tests, merged with the build-mode work.
- No golden traces were regenerated.

**Left**
- Picture tiles for hair, makeup and accessories.
- The play view's recolour path.

## Build mode as a core loop (`game/`), 20 Dec 2026

Building now changes how people live. The details are in the README's Build section (`game/README.md`).

**Build to play**
- Fixed: pieces placed or moved in build mode could not be clicked in play, because the picker only knew the baked lane. They are clicked now, offer their actions, and residents use them where they stand. Cleared pieces are dropped mid-walk.
- A duty that needs a piece laid out opens build mode by itself.
- Tests: a tired resident sleeps in a bed placed in build mode, a moved fridge is used at its new spot, a cleared piece is never used again, and a bored resident dances to a placed radio.

**Rooms that matter**
- Every room on the lane is scored from light, size, clutter, decor and windows, on each edit rather than each tick. Whoever is indoors feels their room ("Cosy living room +4", "Dark bedroom −4").
- Build mode shows a card over each room with its score and reasons, says what an edit did, and shows the house's score against when build mode opened.
- Friends who visit after a renovation remember it ("Loved what Tess did with the place"), and the lane hears of it. Renovations are saved; an unedited lane saves as before, and a saved renovation that no longer fits the world is dropped (migration test).

**Furnish shelf**
- Bookshelf, plants, rugs, pictures, a radio, armchair, loveseat, lamps and tables, from the existing prop GLBs. New actions: water, shake out, admire, dance.
- Each piece has a decor value and swatches (wood tones, fabrics, paints), saved on the piece and drawn in play.

**Verified**
- `cd game && dotnet build && dotnet test tests` and `taskset -c 0,1 dotnet test tests -c Release` pass with 690 tests. The two life golden traces were regenerated on purpose: room moodlets change moods, and so actions.
- Build-mode stills through `scenes/BuildPreview.tscn` show the room cards, the Furnish shelf, swatches and a tinted rug and runner.
- Not verified: a play still with the placed-piece pick check (`--pick=raised`). The play scene was killed for lack of memory on the shared render machine, with or without build ops.

**Open**
- Baked furniture can't be moved or cleared, and built pieces don't block walking.
- Baked houses' windows for scoring are estimated from the lane layout.
- Plants don't get thirsty. Watering and dancing have no animations of their own.
- ~~Finishes tint props by material name, so a new prop needs wood or fabric in its material names.~~ Since 1 January 2027 each model says which of its materials a swatch paints (`docs/MODEL-STANDARD.md`); the older models are looked up in one table (`game/src/Build/OlderPaint.cs`), and `art/fittings/paint-words.json` holds every piece to its words.

## Living world in `game/`, 19 Dec 2026

The street now lives on its own. The details are in the README's World section (`game/README.md`).

**Everyone lives**
- Play opens `Worlds.CreateLane`, which adds Soren, Maren, Tess and Hugo so all seven houses are lived in.
- A 14-day headless test on two seeds (`TownLivenessTests`) checks that every resident eats, sleeps and works on work days every day. It also checks that nobody's hunger falls to 5 and nobody stands still for 4 hours.
- What broke and was fixed:
  - Workers starved through their shifts.
  - Sleep lasted 15–30 minutes and people roamed all night.
  - Cedar had no bed.
  - Three houses had no sink.
  - A desk someone else was using froze people for an hour and a half.
- Speed (Release, headless):

  | World | Sim days/s |
  |---|---|
  | Nine-person lane | 1.1–1.4 |
  | Five-person TypeScript lane, before | 0.8–1.0 |
  | Five-person TypeScript lane, after | 0.8–1.0 |

  No far tick was needed.

**Public life**
- A weekly round on Cinder Green: music, a bonfire, a market and a Sunday happening by season. Residents also throw house parties and suppers.
- People choose whether to go from their needs, their friends, the distance and the weather. Rain and snow move events under the pavilion.
- `Happenings.HostGathering` is the hook for birthdays and parties.

**Seasons**
- Seasons last 7 days by default and the length is configurable. They set sunrise and sunset, the noon sun's height, the temperature and the weather odds.
- Snow falls only in winter. Cold keeps people in.
- The view tints leaves and lawns, lays snow on lawns, roads, paths and roofs, and draws falling snow.

**Street life**
- Passers-by walk the lane from a stateless, hashed schedule, drawn from a pool of at most ten figures.
- The lane cab is drawn under riders, and front flights are drawn on the houses.
- Happenings put stalls, a fire, lanterns, blankets or planting beds on the Green.

**Notices**
- `Town.Post` is the lane's feed.
- The board at the top right shows the date, what's on and the news. N opens the week's calendar.

**Saves and tests**
- Saves keep the date and the town. A save from before the town loads with a fresh one.
- `createWorld` and its golden traces are unchanged, and the TypeScript save comparisons still match.
- `dotnet test tests` passes.

**Still to do**
- Pets and birds.
- The cab rides along the south curb, where the sim's ride waypoints run.
- Passers and lingerers can stand inside the market stalls.

## Lives on Cinder Lane (`game/`), 19 Dec 2026

The `game/` sim now gives its people lives (`game/core/Sim/Life`, see "Life" in `game/README.md`). Stories come from state, not scripts:

- notable memories with a fade, and gossip
- moods built from labelled causes, with five new emotions
- fears, and three rolling wants that can be pinned
- friendship stages, rivals and enemies
- romance from crush to moving in together, with households merging and splitting
- standing at work, raises and lost jobs
- five life stages, a lane year each sim week, and birthdays

The HUD shows the emotion and its causes, the wants and fears, the memories in a person's card, and pair stages in the bonds list.

Checked in the worktree:

- `cd game && dotnet build && dotnet test tests` passed 602 tests.
- The TypeScript golden traces run with `World.LifeOff` and still match.
- The new life traces were regenerated with `HEARTH_REGEN_GOLDEN=1` after reading the behaviour.
- A 7-day storytelling test for seeds 7 and 42 found no starving or frozen residents, 45–57 notable memories, 45–54 wants met and several friendship stage changes.
- Speed: about 540 ms per sim day without lives and about 580 ms with them.
- HUD stills were rendered from `HudPreview`.

Still open:

- A full play still was killed for lack of memory while the figures were built.
- With five residents, romance is rare within a week, because chemistry is per pair and housemates are often kin.
- Feuds are rare because the base sim seldom argues.
- There are no children or pregnancy.
- A breakup out of a merged household whose old home is gone leaves the mover in place.

The rest of this file is an older log. It is not a description of how you run Hearth.

Verified on 10 Nov 2026 in this workspace. Anything not in the verified list is open for that earlier tree.

## Whole-game review fixes, 9 Dec 2026

Five read-only reviews (simulation, economy and building, HUD and input, 3D view, person creator), then fixes for each finding confirmed by a run or a trace. Worst first:

- Residents froze for good. A walk that arrived at a visit or a chat stayed on the posture channel and arrived again every substep. In a two-day headless run every resident stood frozen from about day 1, 15:00. One case re-asked for a chat for ever while starving at social 100. Walks to a visit, a chat or a group chat now end through `commit`. Every walk also has a progress watchdog: a walk that gets no closer for 8 s is given up. Before the watchdog, a resident rocked back and forth at a corner of the yard grill until starving. A carriage blocked for 3 s sets its rider down to walk the rest. `test/sim-liveness.test.ts` fails on the old code.
- Switching the played household cleared the new player's action by hand, so the piece they were walking to stayed claimed (`housing.ts`, `households.ts`). Both paths now go through `cancelAction`.
- The Homes menu and the Tracked/Simple money toggle changed only the window's copy of the world; the worker kept the old player and money mode. `hud.onWorldChanged` now sends the world to the worker.
- Purpose could only be met at Ash House's desk. Chores (cooking, tidying, laundry) now count, ranked below a reachable desk. A stroller no longer re-plans on every substep at night.
- Economy: arrears were only ever added to, which blocked every non-essential purchase, and moving, for good. Back rent is now paid from the purse once the week's rent is covered (`test/economy/arrears.test.ts`).
- Building:
  - Undo or redo pressed mid-drag no longer refunds a piece twice.
  - The room tool validates on the story it draws on.
  - New ids step past those a loaded save already holds, and the room-wall prefix match is exact (`room-1` no longer matches `room-12-*`).
  - Walls must stand on a story from 0 to `MAX_STORY`.
  - Copying a room copies only its own roof.
  - Stretching a wall, and adding a dormer or a chimney, re-price it.
  - Stair hit-boxes include the house's turn on the lane.
- HUD and input:
  - One exception no longer stops the frame loop for good.
  - Drags end on pointer cancel, on blur, and when no button is held, and a second finger no longer restarts them.
  - Keys held with Ctrl, Cmd or Alt, and keys typed into fields, are left alone. The context menu stays on text fields.
  - Leaving build mode clamps the camera to play's range. Wheel zoom follows the scroll's size.
  - The People, Homes and Picture pop-ups close each other, and Escape closes them from anywhere.
  - Needs and bonds rebuild only when they change, and names are escaped. The toast is a live region.
  - Picture settings persist in localStorage.
- View:
  - The sun and the moon hand over at the horizon, where both are dark: shadows no longer flip sides at 18:00 while lit. The moon light comes from where the sky draws the moon.
  - The tracked body no longer overshoots a stop and slides back. A rider is drawn where the cab is.
  - The wind on the last person updated no longer leaks into the creator's figure.
  - The outline is no longer resized in CSS pixels after a resize. The pixel ratio is set again on resize.
  - Build-tool and terrain meshes are disposed when rebuilt. The portrait no longer toggles fog (which recompiled the person's materials three times a second).
  - High-quality material tuning runs every 45 frames, not every frame. The shadow reach is quantised to 2 m. Rain wraps correctly after a camera jump.
  - The worker posts a snapshot only after a substep or a message (it posted every 16 ms against 50 ms substeps).
- Creator:
  - A new resident no longer copies the template's walk, queue, held piece, carried food, commute, goals and mood.
  - An edit that changes nothing makes no undo step.
  - Switching member ends the undo group.
  - "Both" earrings can make the right ear match the left.
  - A saved person with a repairable bad flag is no longer dropped from the library.

Fixed on 10 Dec 2026 (follow-up):

- **Simulation.**
  - Maple House and Birch House each got a sink sim object (`maple-sink`, `birch-sink`). Neither has a mesh yet.
  - Visits now end after 180 sim-minutes, at night, or when the guest goes home. The visit score is now 30 plus the social urge.
  - The window's tick now carries `visits`, `shiftRun`, `shiftBank`, and each agent's goals, `lastAct`, `dawn`, emotion and hands.
  - Running shifts pay, through `settleRunningShifts` each substep.
  - `dropMember`, a social "leave", and `resumePaused` free their seats.
- **Building.**
  - Room ids are stable, hashed from their walls, and old saves are migrated.
  - A doorway span only joins walls of one connected run.
  - Walls refuse furniture, stairs and doorways.
  - Drag validation is throttled to 100 ms.
- **Economy.** A short stall pays the keeper its purse and logs the shortfall. It reopens at midnight when the owner can stake a shift's wage.
- **Creator.**
  - Padlocks hold through a whole shuffle.
  - Changed-outfit marks are per member and undoable.
  - Saved styles respect "Apply to".
  - The Eyes tab covers eye shape and colour.
  - A redundant queued build is dropped.
  - `plainLook` is memoized.
  - Done checks every member first and rolls back on failure.

Still open:

- A room loses its finish when one of its own walls is redrawn.
- A failed Done can leave a bond-graph entry.
- The two new sinks have no mesh.
- The web view's sky reflections and AO on foliage are left as they are, because the Godot build replaces that renderer. See `game/README.md`.

## Sky, light, and motion, 9 Dec 2026

Seen in headless Chromium on software WebGL (before and after at the default view, a clear 22:00, and a wet dusk):

- The sky (`src/view/atmosphere.ts`): a horizon haze band, a sun disc and glow (wider low down), drifting two-octave clouds whose cover and weight follow the weather, stars and a moon at night, and a dither against banding.
- Night is dark now. The hemisphere light and the environment's reflections dim with the dark (they stayed at daylight strength, so 22:00 looked like noon), the hemisphere takes the sky's colours, and a cool moon casts the shadows once the sun is down. Bloom grows with the night, so lamps and porch lights glow.
- The sun's shadow map covers only what the camera can see (`shadowReach`: about 27 m each way at the default view, 48 m when far or low), snapped to whole texels so edges do not crawl during a walk. At the default view shadows are about 1.75 times sharper.
- A grade pass after tone mapping adds a light vignette, a touch of saturation and contrast, warmth at dusk, a cool tint late at night, and dither.
- Ambient occlusion (GTAO at half resolution) is a Picture option, and the High quality preset turns it on. It is off by default.
- Rain falls as streaks that the wind slants, in a box that wraps around the camera.
- Wind (`src/view/wind.ts`): its strength follows the weather (still in fog, a gale in a storm), with gusts and a heading that slowly changes. It blows hair (each lock flutters on its own beat) and hems, but only on people outdoors on the ground floor. It also moves the clouds and slants the rain.
- Walking: the drawn body follows the simulation's uneven steps with a tracking filter, so a walk no longer shudders and the stride does not flicker. The body leans with its momentum: forward when setting off, back when stopping, into a turn, on a slightly springy lean.
- The pendulum hems use semi-implicit, exactly damped steps, and their speed is corrected after each length constraint, so the constraint no longer adds energy. Long frames are capped.
- Doors swing on a sprung hinge: they overshoot once and settle, and never swing through the frame.

Not done: ambient occlusion makes tree foliage seen from above too dark. The environment map is still the room environment, not one rendered from the sky. Rain does not splash, and no surface looks wet. Frame times were not measured on a GPU.

## Make a Person, review fixes, 3 Dec 2026

Fixes from the two reviews of the integrated creator, worst first:

- Adding a person in the creator no longer stops the game after Done. New residents join the relationship graph (`addBondPerson` in `src/sim/link.ts`); a save made before the fix is repaired on load (`ensureBondPeople`), `noteMeeting` adds anyone missing, and `bondTitle` falls back to a neutral label instead of throwing inside the frame loop. A new resident no longer copies the template's `dressLock` and `lastWorn`.
- Load reconciles the drawn people with the world (`syncCharacters` in `src/view/neighborhood.ts`): residents made in the creator are drawn after a reload, and rigs of people not in the loaded save are removed and disposed.
- Shape drags (the build pad, sliders, sculpt) morph the skin live (`stage.previewShape` now calls the figure's `previewShape`, once a frame) and build the person once, on release. The duplicate stage subscriber and sculpt handler in `mode.ts` are gone; the shell is the one owner of sculpt drags.
- Alt-click in sculpt mode puts the region's keys back to their defaults (it set them to 0). Turning sculpt on from the whole-body view moves to the upper body, the hint says which way makes a part more, and picking a part opens its drawer tab.
- Occasion defaults: the gown, sleep set and swimsuit are live (drawn with the dress over a long slip, a tee over long legs, a vest over shorts), the jumper is no longer sleepwear, the short top and short skirt no longer swimwear, the open knit and ankle boots no longer dressy, and a masculine "Lace-up shoes" (drawn as the closed flat in black leather) fills dressy shoes.
- A styled look says where it went ("Applied to Dressy, Going out"), moves the view to an occasion it changed, and its chip shows as chosen. Switching frame now keeps the outfits of occasions the player changed (the session's `occasion:<o>` marks were never matched).
- Earrings: a new "ear" framing turns the head three-quarters and sets the hair aside while an ear tab is open; Overview says "Earrings (both)". In the world, an earrings change rebuilds the hair (the hair is shaped round them); jewellery edits in the creator use the figure's `dress()` fast path instead of a full build.
- The Hairstyle tab uses the upper-body framing and the head framing stands back to 1.1 m.
- Tabs with nothing live to choose (wrists, rings, hats, nails, legwear, tattoos) are hidden outside `?create=dev`.
- The hair "pole": the head's distance field kept 1000 m in face cells where a heavy neck is cut by the box floor, and the hanging hair was pushed out along it. Face cells now take their inward neighbour's distance (`meshDistanceField`); the stage also rebuilds once without caches if hair ever lands outside the body's bounds.
- Esc on an unchanged creator asks for a second Esc within 1.5 s. Arrow-key nudges within 600 ms are one undo step. The pad's dot stays inside the pad at the corners. The members row keeps its room from 900 to 1399 px (Shuffle and Looks drop their words); at 390 px the frame toggle wraps under the names. The creator's room environment is disposed after use.

Not done: thumbnails rendered from the figure for hair, face, body and styled presets (tiles are still drawn icons and text pills); Hot and Cold weather occasions; hover previews on swatch and jewellery tiles (the stage could take them now, the tiles do not send them); a wider fat range; a check of `renderer.info.memory` across long sessions.

## Make a Person (the person creator), integrated, 3 Dec 2026

The five creator packages (look model and saves, catalogue and presets, creator engine and stage, creator UI, figure wear and shape keys) are merged and wired together. "Make over" in the HUD, a member's "Change look", `?create` and `?look` open it. The old Look panel (`src/hud/look.ts`) and its direct write to `player.appearance` are gone; only `src/sim/look/apply.ts` writes `agent.appearance` now, and the guard test has no exemptions.

What a player can do, checked in headless Chrome on software WebGL (screenshots in the session scratchpad, `cas/accept/`):

- Edit any member of the household (four chips: Mira, Jonah, Adele, Ren), names and frame. The sim is held and the world hidden while the creator is open.
- Body: a softness-by-muscle pad, height and proportion sliders, presets, and regional detail (neck, torso, bust on the feminine frame, upper arm and forearm soft/muscle, legs, hands and feet). "Shape by hand" picks a region on the figure (it glows and names its two sliders) and drags them.
- Face: presets, and feature tabs with preset chips and sliders; the nose has ten sliders (length, width, projection, bridge width and profile, tip, nostrils, position).
- Hair: ten styles, a shared colour row with a custom picker, brow shapes and painted facial hair.
- Outfits for six occasions (Everyday, Dressy, Active, Sleepwear, Going out, Swim), one to five each, with prints, colours, full-body pieces and shoes; add, copy, rename, delete, re-roll.
- Accessories: earrings per ear (stud, hoop, small ring, long drop, ear chain), upper-ear pieces, face piercings (nose, septum, brow, lip) worn in every outfit, necklaces with a metal colour, glasses, belt.
- Makeup (shadow, liner styles and colour, blush colour, lip colour and finish, face art, contour), freckles.
- Shuffle per section or for the whole person with locks; undo and redo (a hair shuffle four times, then four undos and four redos, walked back and forward exactly).
- Done writes the look and outfit back; Save keeps `look`, `wearing` and `lastWorn` (schema 2, `appearance` not saved). After reload and Load the look was identical.
- A schema 1 save (flat `appearance`, as written before looks) loads and migrates: red waves, the dotted day dress over shorts, boots, pearls, hoops, black belt, lip colour, blush and liner all came through, and the person looked as before.

Integration fixes: migration now finds makeup, freckle and right-ear items that carry no `v1` flag; colour channels whose key may be empty (necklace, liner, blush, brow and beard colour) stay empty, meaning today's look, until a colour is picked; the library drops entries with no person or outfits instead of letting the validator invent one; the stage sits in the shell's stage frame (it was drawn behind the shell's opaque background, so the stage was black); the upper-body framing no longer cuts off the head; the sculpt hint uses slider labels; unselected member chips show initials so four members fit.

Not done or not checked:

- Hats, wrist pieces, rings, nails, tattoos, skin marks other than freckles, skin shade, odd eyes, garment sleeve/neck/length/fit and bottom length/cut variants, socks and tights: in the catalogue as planned and hidden, because the figure does not draw them yet. Tier C shape keys (neck length, arm length, bust firmness) are not baked.
- Changing makeup, brows or beard rebuilds the whole figure (no fast path). On software WebGL a creator rebuild took about 2.5 s of work, 6.5 s wall time; hover previews only exist for cloth colour and jewellery.
- The world figure updates only after its own rebuild; just after Done the old figure (with new jewellery) shows for some seconds on software WebGL.
- Not checked in a browser: going to bed and waking (sleepwear), the HUD "Change into" menu, Cancel's confirm, add-member-then-Done, Looks/library save, import and export, presets in use, the colour picker, keyboard-only use. These are covered only by unit tests.
- At 390 px the layout has no horizontal scroll, but the top bar and bottom sheet leave a small stage.
- Times are from software rendering here, not a GPU.

## Faces and skin on the MakeHuman mesh, twelfth pass, 2 Dec 2026

Seen in studio renders (the standard set, both rows cropped before/after, all eight tones on who=1 and who=4, cheeks/jaw/chin at 0 and 1 on who=1 and who=4, "oh", blink and smile on who=1, 4, 5 and 7, closed eyes on six people; scratchpad mh5/face3: rows_before_after.png, faces.png, tones.png, sliders.png, ex.png, closed.png):

- Hand shapes no longer undo the face. `handMorph` took its normal deltas against the person's smoothed, airbrushed rest normals, so any person with a hand shape (manner 1 and 2: three of every four people in a row) showed MakeHuman's raw, creased face at game distance. This was the main reason the last passes barely showed in the rows. It now takes the deltas between plain normals of the moved and the rest hand.
- The lips' and nose's masks were in the wrong place. `smoothFace` and `airbrushField` used MakeHuman's mouth joint, which sits nearly 4 cm below the lips after reshaping, so the lips were airbrushed flat (a sticker) and their lightly smoothed patch lay over the chin. Both now use the middle of the lip loop. The lips are spared inside an oval from corner to corner. The nose keeps all its own normals (`AIRBRUSH.masks` nose 1), so the nostrils and wings show again.
- Feminine eyes: house scale 1.45 (was 1.52), the upper lid over the top of the iris (`eye-height2-decr` 0.32), the lower lid up (0.35), the outer corner lifted more. Brows 1.5-2 mm higher, a fifth slimmer and crisper.
- Masculine face: broader and shorter (cheek bones 0.5, the head 0.2 wider, chin width 0.45, no inverted triangle, a shorter nose, mouth up 0.45, chin shorter 0.9, the cheek hollows mostly filled). The eyes are open a step more (`eye-height2-incr` 0.55, house eye 1.48). `FACE_ROLL` is wider and lighter (1.45 / 1.55 / 0.08), so the darker plane down each side of a man's face is gone. The man's lips have crisper edges.
- Closed eyes: the closed lid takes the painting of the skin round the closed eye (`lidUv`, `lidMix` attributes, blended in materials.ts) and the broad normal of the still skin next to where it closes, not the downward-facing normal of the fold where it lies open. Only skin that closes over the opening takes it (not the brow, nor the lower lid).
- Masculine "oh": jaw 0.1, corners in 0.9. It is now a small round "o". The inside of the mouth is a dark red-brown, not black (0.86 darkening, was 0.94).
- Skin: the deep-tone lift in `skinTone` ramps in over the whole lower half of the range, so tones 5 to 7 are distinct and no longer one tone (tone 5 used to render lighter than tone 4). The lips of mid-deep and deep tones are lighter and redder, more on men.
- The cheeks slider has less bone at 1 (0.4), so the mid-cheek bend is gone on the man. Volume is unchanged, since more pushed the cheek into the bob.
- Studio: `?abfront=`, `?near=`, and `?hide=` now works on groups (`hide=eye`).

Still wrong (blunt): the rows now change visibly (smooth faces on every person, rounder masculine faces), but the faces still read as realistic heads, not face_ref's stylisation. The closed masculine lid still shows as a slightly lighter almond patch close up. The tiny dark dots beside the mouth and chin at row distance persist: they are not the eyes, lashes, teeth, hair, shadows, the mouth interior, the skin's bump or the face paint's mips (each tested), and the cause is still unknown. The deepest tone is still dark, though its features read. The fairest man is still pale peach. The feminine smile corners and who=5's preset were not reworked. The bob still cuts away round the hand in manner 1 (hair area).

## Faces and skin on the MakeHuman mesh, eleventh pass, 2 Dec 2026

Seen in studio renders (standard set, both rows cropped before/after, flat-shaded and normal debug renders, all eight skin tones on who=1 and who=4, "oh", smile and blink on who=1, 4, 5 and 7, closed eyes on who=1, 3 and 4; scratchpad mh5/face2, rows_before_after.png, flat/, tones/, ex/):

- Airbrushed shading (`airbrushField`, human.ts, `AIRBRUSH`; studio `?airbrush=radius:strength`, `?abmask=`): the face's shading normals are taken from the head's surface direction averaged over a 26 mm ball (area-weighted Gaussian, summed through small cells, about 45 ms a person). Every vertex of the front of the face turns fully onto it, except the lids, the lips (15%) and part of the nose (65% kept). In flat-shaded renders the cheeks, forehead, chin and the turn round the muzzle are now one smooth form. Mesh smoothing and normal diffusion never got there: round the mouth the mesh is so fine that hundreds of rounds reached only about a centimetre. The masculine "fold from mouth corner to jaw" was the muzzle's own broad form, not a mask edge, and it is gone from flat renders.
- Masculine paint: the centre glow and the side shades that framed a lit muzzle box are removed. In their place, for both frames, one warm radial falloff from between the nose and the lip out to the outline (`FACE_ROLL`, at most 11% darker, smoothstep from 40% out; studio `?roll=`). The chin lights are softer. The nose-wing rings and crescents are fainter, since on the airbrushed face they read as drawn circles. A warm flush over the cheeks and nose tip, strongest on fair skin.
- Feminine faces: house eye scale 1.52 (was 1.36); a shorter midface (`nose-scale-vert-decr` 0.6, `mouth-trans-up` 0.3); a rounder lower face (`chin-height-decr` 0.4, `cheek-volume-incr` 0.4). Brows a third thicker and darker (capped at 0.24 of the skin's light, so blonde and red brows read at distance). A rosy flush on the cheek apples and the nose tip.
- Closed eyes: the closed lid takes the airbrushed socket's normals (no dome). The masculine lid is no longer a puffy bulge, and the feminine lid is no longer paler than the socket.
- Masculine "oh": less jaw (0.05, was 0.13) and the corners in less (0.6, was 0.9). The studio "oh" raises the brows 0.3, not 1, and uses jaw 0.2.

Still wrong (blunt): at game distance the step is real but moderate. The feminine eyes and brows are larger and the men lose the muzzle box, but the faces are still not face_ref's. The rows still read long-faced and slightly realistic. Tiny dark dots beside the mouth or on the chin at row distance are not the mouth interior (colouring it green showed nothing), and their cause is not found. who=5 keeps pale rings round the eyes at row distance. A faint outline of the closed lid's almond still shows. The masculine "oh" is now a small dark slit rather than a round "o". who=5's tucked corners and the feminine corners were not reworked. The deepest tones are still darkish and flat, and the fairest man is still pale (only a light flush was added). The smile on who=1 shows the bob's hair cut by the hand (hair area, not looked at). Face sliders at 0 and 1 were not swept this pass.

## Faces and skin on the MakeHuman mesh, tenth pass, 2 Dec 2026

Seen in studio renders (the standard set, both rows cropped before/after, every face slider at 0 and 1 on who=1 and who=4, all eight skin tones on both frames, "oh", smile and blink on who=1, 3, 4 and 5, flat-shaded debug renders; scratchpad mh5/face1, rows_before_after.png, final_expr.png, tones/, sweep/):

- Masculine face: shorter and broader (`head-scale-vert-decr` 0.75, no head narrowing, inverted triangle 0.15, cheek bones 0.35, chin width 0.4); larger, more open eyes (house eye scale 1.42, lid at 0.5, `eye-height2-incr` 0.3, lower lid 0.2); a fuller lower lip.
- Masculine brows are shaped hair: lifted off the lid (about 1.5-2.5 mm), a defined arch two thirds out, a crisp lower edge with only the top feathered, a clean taper to a fine tail, slimmer (`browPath` radius 0.0031), and the colour follows the hair more (0.58 of it).
- Finish: face smoothing at 24 rounds of positions and normals (was 14), feminine strength 0.85 (was 0.75). The spared jaw-edge patch is gone: with stronger smoothing its edge stood as a crease from each mouth corner to the jaw. The face paint now reaches round the turn of the face (mask from nz -0.15), so its side shade no longer stops in a lighter band down each cheek. The masculine side shade sits further out and lighter, the beard tint beside the mouth is gone (less of a box round the muzzle), and the masculine centre glow is 40% lower.
- Skin: fair and light-mid tones are warmed in `skinTone` (green and blue taken down): the fairest now renders peach (forehead about (233, 200, 165), was (234, 214, 193)). Fair feminine faces keep their modelling (the fair-skin halving is down to 15%) and the bridge carries a soft light. The deepest tone gets stronger lights on brow, cheekbone, bridge, tip and chin and a warm red-brown over the cheeks.
- Eyes at distance: larger iris (reach 0.65 / 0.63), darker whites, a darker masculine lash strip (0.7) and liner, no under-eye lift on men (half on women), the masculine cheek light moved down off the lower lid, and one broad soft shade over each eye and socket.
- Closed eyes: the closed lid is bare skin under the lash strip. A blink fades the face paint off everything it moves (`lidBlink` attribute, `uLidBlink` uniform in materials.ts), the lid's shadow mesh on the ball fades out (it showed through a closed masculine lid as a dark almond), the unrolled lid keeps no fold occlusion, and closed-lid normals are turned part way onto a dome over the ball. Fold line and socket paint are lighter.
- Mouths: the masculine "oh" draws the corners in further (round, not a slot); the lips' inner rim is deeper (no pale crescent); the masculine line between the lips is broader and centred lower; masculine lips are a dusky rose-brown. Cheeks at 1: less bone, more volume (no bend at mid-cheek in the sweep).
- Studio: `?lips=from:to:xweight` tunes the lips' lightly smoothed patch (`FACE_SMOOTH.lips`).

Still wrong (blunt): at game distance the faces are still MakeHuman-real, not face_ref's airbrushed stylisation. The step is clear on the men (broader faces, shaped brows, no pale lid band) but small on the women. A geometric fold from each masculine mouth corner down toward the jaw still shows in flat renders. It is not from the smoothing masks (keep, lips) or the cheek and chin targets tried. The masculine "oh" now drops the chin into a long face. A faint outline of the closed lid's almond still shows close up. Tiny dark dots at the mouth corners at row distance (the mouth interior) are unchanged. who=5's mouth now reads wide and full, not narrow. The feminine mouth corners were not reworked.

## Body, clothes, shoes and speed, twelfth pass, 3 Dec 2026

Seen in studio renders (renders in the scratchpad's mh5/body3) unless marked otherwise:

- Hollow skirts, regression fixed: the raised hem cap is now drawn in toward the skirt's axis as it rises, so it stays inside the shell. The dark flaps down both hips of the orange midi are gone in the lineup, and so is the speckle at the mini's sides. The lining is one plain dark tone with smooth normals, and a flat turned edge about 1 cm wide stays at the hem. From a very low camera, a few pale streaks still show at the back of the orange lining, and the front rim has a small sawtooth.
- Seated minis: the front is let down along the lap, so from above the mini reaches about mid-thigh. The hem stitching is hidden while a skirt is seated or lying. From the side, the seated mini is still a thick slab down to the seat plane, and the black mini's hem is still ragged with skin specks from a low side view.
- Open hand (human.bin re-baked): the fingers keep a soft bend at the knuckles and the middle joints and are less fanned, so the hand no longer reads as a stiff paddle. The rest hand is unchanged.
- Shoes:
  - Skin no longer shows through the flats' or the pumps' heel counter, because skin low inside an open shoe is drawn in 9 mm, up to 1 cm behind the last.
  - The pump's back counter is smooth. The flat's topline is smoother but still has a small notch near the heel.
  - Boots: the shaft laps over the foot, whose top is drawn in under it, so there is no flicker at the join. The shaft's lower part is tilted toward the light and the welt is thin and in the boot's own tone. A lap line at the ankle is still visible, and the upper shaft still reads a little darker.
  - The sneaker's toe rise is smaller.
- Shorts: the hem's dark band is now only inside the opening and is lighter. The masculine crotch bulge is unchanged.
- Necklaces hang lower and fall mostly at the front. The dress's bust is smoothed longer, though a slight point remains.
- Walk (unit test, test/walk.test.ts): the walk's phase rate is now set from the leg length and the swing (`walkRate`), so the planted ankle moves 0.7 cm per step at the game's walking speed (it was 7.9 cm). The studio demo uses the same rate. In the side-view sheet the arm swing looks plausible.
- Speed (game look editor, same script both times; this container renders in software, so wall times are inflated and noisy). When the hair's form is kept, a kept skull field of the same cranium is reused, so a weight change no longer rebuilds the skull field:
  - Weight: 506 ms build (was 986), head space 8 ms (was 191). Shown 9.1 s after the click (was 14.4 s).
  - Jaw: 834 ms (was 1318; noisy). It still rebuilds hair.
  - Lip colour: 202 ms, still mostly the skin pass (134 ms).
  - The earlier "bottom style NOT SEEN" was the script choosing the bottom the player already wore. With shorts it is seen: 471 ms.
- Game, top-down default camera: the sleeper (in jeans) lies along the bed with the head on the pillow, but the shoes reach just past the foot end.

Still open: seated slab and ragged seated hem; the boot's ankle lap line; masculine shorts bulge; hood cord, cardigan edge and tee sleeve rims were not changed; the raised-arm and seated-hip correctives (added in the tenth pass) were not re-checked; lip colour is not a recolour.

## Body, clothes, shoes and speed, eleventh pass, 2 Dec 2026

Seen in studio renders (renders in the scratchpad's mh5/body2) unless marked otherwise:

- Hands (human.bin re-baked): the relaxed fingers curl in a soft cascade toward the thigh, and the forearms turn the palms in. The open hand is flatter and slightly fanned.
- Skirts are hollow from below. The hem is a thin rim with a dark inside instead of a solid slab. Streaks still show inside the orange skirt.
- Seated skirts: the sag between the thighs is limited to the thighs' round tops. From the front this is acceptable. From above, the seated mini covers only the upper third of the thigh.
- Dress straps no longer rise to the collar, and their corners are rounded. Small bumps remain at the strap tops.
- Shorts have more ease in the leg, though a bulge remains at the crotch. Tee sleeve hems flare slightly.
- Shoes:
  - The sneaker midsole is level.
  - The open-shoe edges and the sole sides are smoothed, so the pump and flat sides are smoother.
  - Skin under open shoes is pushed inward.
  - Heel skin still shows on the right flat, the pump's back edge is still wavy, and the boot shaft still reads darker than the foot.
- Sleeper: in the game, a sleeper in a mini or a dress lies along the bed with the feet inside, seen from the top. The pose is still a stiff plank.
- Walk sheet: the cycle looks plausible. Foot sliding was not measured, because the studio has no root motion.
- Speed (game look editor, software rendering, noisy):
  - Weight change: about 986 ms, of which hair is now 22 ms (before: 1009 ms, hair 179 ms). Head space is still about 190 ms.
  - Jaw change: still rebuilds hair and the skull field, about 1318 ms (before: 989 ms; noisy). The MakeHuman jaw targets reshape the temples by about 4 mm.
  - Chin and nose changes keep the hair (covered by a unit test).

Still open: jaw rebuilds hair; head space rebuilds on weight; hood cord, necklace stiffness, cardigan front edge and dress bust were not changed; no joint correctives were added in this pass. A torso hole seen earlier with a raised arm could not be reproduced, and no test covers it.

## Body, clothes, shoes and speed, tenth pass, 2 Dec 2026

Seen in studio renders (renders in the scratchpad's mh5/body1) unless marked otherwise:

- Hands (human.bin re-baked): the fingers are a little shorter. The relaxed thumb lies along the index finger instead of standing off the hand. The open hand curls a little and is less splayed. A slight crease at the thumb root is still visible on the masculine hand.
- Seated skirts: the seated skirt is now the hull of the two thighs, a capsule, instead of a rounded box. Long skirts and dresses ride up to just above the knee when seated, and skirted sitters keep their knees together. In front and low views the pink and black minis show no skin holes, and the long skirt's hem no longer hangs between the knees. Lying skirts and the dress show no skin from above. In the game at the default camera, a sleeper in a mini lies along the bed. A top view in the game was not captured because Vite reloaded the page during the run.
- Shorts read as shorts, not boxers: they close in to the leg at the hem and have a dark opening. Jeans are slimmer, with no knee rings or ankle bunching. The mini's hem rounding is sharper (1.8 mm, down from 4 mm).
- Shoes:
  - The sneaker midsole and the boot sole follow a smoothed lower line, so the wave is gone.
  - The boot shaft's overlap with the foot is smaller, and a welt now covers the join. The welt has not been checked in a render.
  - The pump vamp is a single quarter-ellipse instead of a heart. A small step remains at the vamp corner.
- Joints: there are new corrective shapes for raising the shoulder and for the hip bending forward. The raised shoulder looks round. The hip corrective has not been checked visually because clothes cover it. The hand-on-hip elbow looked fine from behind on who=5.
- Speed (game look editor, software rendering, so the absolute numbers are noisy): a jaw change rebuilds in about 1150 ms and a weight change in about 1020 ms. Both still rebuild hair (about 205-235 ms) and head space. These numbers are from today's run; the last round measured 914 and 919 ms, so there is no improvement. Height takes about 275 ms and lip colour about 333 ms.

Still open:
- A seated or standing mini still reads as a solid slab from below. The skirt is a filled bell, so its hem underside is a full annulus, not a thin rim.
- Tee sleeve rims, hood cord points, the dress bust point, the necklace's stiffness and the cardigan's front edge were not changed in this pass.
- The walk (foot sliding, arm swing, clipping) was not rechecked in this pass.

## Faces and skin on the MakeHuman mesh, ninth pass, 2 Dec 2026

Seen in studio renders (all ten studio people close up, the standard set, both rows cropped and enlarged, all eight skin tones on who=1 and who=4, every face slider at 0 and 1 on who=1 and who=4, "oh", smile and blink on who=1, 3, 4 and 5; renders in the scratchpad's mh4/face3, final close-ups in mh4/face3/final):

- Regression fixed: eyes no longer stare. The upper lid again covers the top of the iris on both frames (`eye-height1-decr` 0.9; feminine `eye-height2-decr` 0.15, masculine `eye-height2-incr` 0.1), and the lower lid is raised over the iris's bottom edge (`eye-height3-decr` 0.25 feminine, 0.5 masculine), which also takes the heavy lower lid off who=5. The iris is back to reach 0.61 / 0.58, the whites are an off-white grey (darker still on deep skin), and the lid's shadow on the ball is deeper and reaches further down.
- Feminine upper lashes taper in the geometry: about 16% of full length at the inner corner, full from about three quarters along, sweeping up and out at the outer corner; the strip's inner fade is stronger (12% at the inner corner).
- Masculine face: narrower nose bridge, tip and wings with the base lifted a little; a firmer, more prominent chin kept at its own width; less fill under the cheekbones and along the jaw, jaw line raised. In profile the chin and jaw line are more defined. The lower lip is fuller than the upper. Lip colour is deeper and rosier than the skin again, and the line between the lips is a soft shadow, not an inked seam.
- Feminine mouth: a touch narrower and less turned up, a fuller and slightly taller lower lip; lip colour is a muted rose-brown instead of coral; the paint melts into the skin at the corners, so they no longer read as hard pinches.
- Brows: never lighter than about a third of the skin's light, so blonde brows (who=2) read as soft taupe at distance. The masculine brow keeps its body to past the arch and tapers only at the tail.
- "Oh": the pucker now thins and shortens the lower lip instead of squeezing the mouth to a point, and carries a little jaw of its own (more on the masculine frame, whose closed rest jaw used to swallow the studio's drop). Both frames show a dark oval framed by thin lips; the long pink lower-lip shape is gone.
- Smile: carried in the cheeks and eyes (cheek fill and lift, the lower lids up a little) with a gentle corner lift; no U-curl and no hard fold.
- Blink: the closed lid is only a few percent darker than the skin (it read as an eyeshadow almond); the masculine lash strip is a fainter warm brown.
- Skin: a broad warm wash over the cheeks, nose and round the mouth with temples slightly deeper, the fair centre toned down, the masculine centre glow halved on fair skin and the under-eye lift weaker on men (less of a pale ring at distance). Deep tones get a brighter, tighter sheen (`skinMaterial`'s new optional skin colour) and darker face sides.

Still wrong: still MakeHuman-real, not the references' airbrushed stylisation; at game distance the change is modest (calmer eyes, darker lips, less goggling on men). Fair faces are still pale; the skin wash changes are hard to see. A closed feminine lid reads slightly paler than the painted socket above it. The masculine brows are heavy blurred blocks rather than shaped hair. The masculine "oh" is wider than an "o". who=5's mouth is still narrow with tucked corners. Cheeks at 1 were not reworked.

## Faces and skin on the MakeHuman mesh, eighth pass, 1 Dec 2026

Seen in studio renders (all ten studio people close up, both full-body rows cropped and enlarged, flat-shaded and normal debug renders at close and game distance, all eight skin tones on both frames, every face slider at 0 and 1 on who=1 and who=4, "oh", smile and blink close up; renders in the scratchpad's mh4/face2):

- The ring round the eyes at game distance (a pale band inside a dark outline, like glasses, worst on who=5 and who=6) was geometry, not paint: it shows in flat grey with shadows off. The house eye scaling (`applyHouseStyle`, person.ts) grew the lower lid's roll back into a bag over a groove after the face smoothing had evened it out. The under-eye is now relaxed after the house style (`relaxUnderEye`, called from person.ts), and over all three axes, not depth only (depth only left the crease and rippled). In flat renders the bag and groove are gone on who=4 and who=5, and in the rows the ring is much fainter. The shading round each eye also gets extra softening rounds (`FACE_SMOOTH.eyeRing`; studio `?eyering=`).
- Feminine eyes: the upper lid now only touches the top of the iris (`eye-height1-decr` 0.65, `eye-height2-decr` 0.06), so they no longer look half-closed and sullen. The resting mouth corners sit level or a touch up (`mouth-angles-up` 1.15).
- Masculine house face: the mouth has a visible upper lip again (fuller upper lip and taller upper lip, a thinner lower lip, the mouth not lifted as far). It is no longer a thin seam. The eyes are larger, open almonds with the lid only over the top of the iris. The nose is narrower at the bridge, the tip and the wings. The lip colour is about a third less saturated.
- Eyes: the iris is larger (reach 0.67 feminine, 0.62 masculine) and the whites are a little darker, so the eyes read at game distance.
- Feminine brows are darker and fuller at the inner end. The feminine painted liner is hair-fine over the inner half and fades to nothing at the inner corner. The upper lash strip fades toward the inner corner (30% there, full from the outer third).
- Skin: a warm flush over the cheeks, the bridge and the nose tip now shows on every feminine tone, not only the fairest. The feminine lid colour is less red, so mid tones show less of a peach band on the lids.
- "Oh": less of the pursing unit, a narrower mouth with a shorter opening over a slightly larger jaw drop (studio 0.28). The inner faces of the lips go dark from nearer the front. The teeth and tongue are hidden behind pursed lips (pucker > 0.6). The feminine "oh" is now a dark opening under the upper lip.
- Masculine smile: part of the corner lift is taken back (`mouth-angles-down` 0.4 in the smile for the masculine frame). The smile is broad and level instead of a U-shaped smirk.
- Closed lids are a shade deeper, so a blink no longer shows a paler almond under the painted socket.
- Smoothing spares the nose tip and wings and the jaw's lower edge a little (`FACE_SMOOTH.keep` 0.6; studio `?keep=`). The difference is hard to see in renders.
- Studio: `?noshadow=1` turns off the sun's shadows, for telling shadow from geometry.

Still wrong: faces are still MakeHuman-real rather than the references' stylised finish. At game distance the eyes are larger and the ring is fainter, but fair feminine faces still read pale with a light centre. The masculine "oh" barely opens (the masculine closed rest jaw takes most of the studio's 0.28). The feminine "oh" still shows the lower lip's rolled front as a long pink shape under the opening. A closed lid now reads slightly darker than the skin round it, like eyeshadow, with a faint pale arc above it. Masculine faces are closer to face_ref_m in the mouth and eyes, but the jaw and chin are still soft. The nose and jaw keep-mask made little visible difference. Cheeks at 1 were not reworked.

## Faces and skin on the MakeHuman mesh, seventh pass, 1 Dec 2026

Seen in studio renders (all ten studio people close up, every face slider at 0 and 1 on a feminine and a masculine face, all eight skin tones on both frames, smile, "oh" and blink close up, the standard set and both full-body rows; renders in the scratchpad's mh4/face1):

- The face smoothing now reaches the face. `faceSkin` (human.ts) took the head weight from the last of the four skin slots that named the head bone, and unused slots are padded with the head's index at weight 0, so all but about 600 vertices had a smoothing mask of 0. The Taubin smoothing, the lower-lid smoothing and the softened shading normals of the fourth to sixth passes did almost nothing on the face. With the weights summed they all apply. Cheeks, the under-eye, the nose-to-cheek turn and the jaw are now smooth planes, and the puffy bags and dark grooves under masculine eyes (who=4, who=5) are gone.
- Under-eye corrective (`flattenUnderEye`, `FACE_SMOOTH.underEye`/`underEyePatch`; studio `?undereye=`, `?uepatch=`): below each eye the skin's depth is relaxed down each column from the lower lid to the cheek (a z-only Laplacian weighted to upright edges, lid margin pinned), which fills the tear trough under the lid roll.
- Masculine house face: open almond eyes (house eye scale 1.32, was 1.2; the upper lid rests over the top of the iris), a natural-length straight nose with a rounded tip and wings (no shortening or flaring cut), a wider mouth with a thinner upper lip and level corners, a lower face that tapers (more inverted triangle, jaw-angle bones, less cheek fill and jowl). Brows are a darker, fuller, defined band.
- Feminine faces: the upper lid comes down over the top of the iris (`eye-height2-decr` in the house face; the blink takes it back so the lids still meet), house eye scale 1.36 (was 1.3); the mouth is wider and the upper lip sits back less far, so the lips rest together instead of pursed; the pale blotch on the lower lip is halved. The upper lashes are fine at the inner corner and longest over the outer third (root line, clumps and painted liner all taper), not an even black bar.
- "Oh": the mouth draws in further and opens taller over the small jaw drop, the upper and lower teeth and the tongue go back into the mouth with the pucker, and the lips' inner faces are darker, so the opening is dark with no strip of teeth. Teeth and tongue moves now update their world matrix in `onBeforeRender` (before, they showed one frame late and never in a still). The tongue is matte (it caught light as a lilac blob).
- Smile: no corner-lift target (with the house's lifted corners it curled the mouth into a U); it widens, rises a little, lifts the cheeks and thins the lower lip. No hard fold.
- Skin: the deepest tones are lifted further (`skinTone`, x1.95 at the deepest), so the deepest face shows its forehead, cheek and nose modelling; lips on deep skin are less red; the under-eye and brow-ridge lights are lighter on mid and deep skin, so there is no pale ring round the eyes. Masculine lower-lid lines are fainter. The cheeks slider reaches a little further, since the smoothing now takes some of it back.

Still wrong: faces are smooth now but still MakeHuman-real in proportion, not the references' stylised look; at game distance (row.png, row2.png) the difference from the sixth pass is modest: pale feminine faces with smallish eyes, and masculine mouths read a little full and pouty. Feminine mouths still turn down slightly at the corners and look a little sullen next to face_ref_f. The "oh" still shows the rolled inner face of the upper lip as a rose band over the dark opening (it is not a clean dark oval), and with full lips it reads a little like a kiss. The masculine smile still curls slightly. Mid tones still carry a faint peach band on the lids. Cheeks at 1 still bend the outline at mid-cheek. The deepest tone is warmer and modelled but the eye whites are still bright against it.

## Body, clothes, shoes and speed, ninth pass, 2 Dec 2026

Seen in studio renders (standard set, feet close-ups of all four shoes, a boot from the front and side, the sit row and seated close-ups, the hand-on-hip elbow from behind, a 12-frame walk sheet), in game renders (the player asleep, the look editor), or measured as stated. Renders are in the scratchpad's mh4/body3 (final_feet.png, final_boot.png, final_sit*.png, elbow_c4.png, walk/walk_sheet.png, game_sleep_a.png, row.png, row2.png).

- Shoes are meshes now, not cut from the foot's field (`shoes.ts`). Each is lofted over a last fitted to the person's own foot: rounded cross-sections from the heel to a toe with room in front of the toes, cut along a smooth topline, so every edge is a clean curve. Soles are the upper's footprint stood up as a wall with a bevelled edge. Sneakers: a dark outsole under a white midsole that rises at the toe into a bumper, a toe cap, a tongue, eyestays either side, five lace cords across, a padded collar. Boots: one leather piece from the toe up to a rolled top below the knee (short under trousers), the shaft lofted round the leg's own outline at each height from the foot's opening, a seam up the back, a thick dark sole; the separate cloth shaft in outfit.ts is gone, and with it the torn line and the skin at the shaft top. Heels: a pump with a fine bound edge, a slim heel flaring into the shoe, an ankle strap and a strip up the back. Flats: a low topline, a thin sole and a small bow. Shoes are skinned to the body like its clothes, so a collar or a shaft goes with the ankle and the shin. Skin inside a shoe (and inside a boot's shaft) is not drawn. A shoe now builds in about 10-30 ms instead of 150-300 ms.
- Seated minis and skirts: below the hips the seated skirt is laid on a rounded box round both thighs (a flat top across the lap, straight sides down to the seat, a flat underside on the seat) instead of wrapping each thigh. From the front it reads as a skirt across the lap with no triangle between the knees; the cushion-like flare at the hips' sides is gone. From below there are still small holes in the underside.
- Joints: correctives at both elbows and knees (`CORRECTIVES`, build.ts). The skin the two bones share is given a bent shape (a point behind the elbow and in front of the knee, the crease drawn in), driven every frame by how far the joint is bent; sleeves and trouser legs take the same shapes. From behind, the hand-on-hip elbow has a point instead of a rubber hose.
- Walk: the arms swing about a third further (opposite the legs) and the forearm follows through more on the forward swing.
- Sleep: the crown lies 9 cm inside the head end (was 6), so the head is on the pillow rather than against the headboard; the feet are about 5 cm inside the foot end.
- Speed. The hair's form (field, locks and meshes) is kept by its own key: the hair keys and the shape of the body from the chest up, from the head's joint, so a change of clothes below the top, shoes, legs, height or paint reuses it. Shoes are kept by the foot's own shape. A garment's built geometry (cut, weights, crease shade, seated and lying shapes) is kept with the garment. Height only scales the figure in the world and no longer rebuilds the body. In the game the body's field is baked in a worker (`fieldworker.ts`, two workers) while the head space and the shoes are worked out; a build waiting on its field lets the next person's build step meanwhile. Measured in the game's look editor (headless Chromium, software GL, load 1-3, main-thread time for the player's rebuild, before → after): lip colour 512 → 217 ms, height 1283 → 174, legs 1238 → 517, weight 1311 → 919, jaw 1522 → 914, shoes 734 → 507, top style 570 → 448, hair colour 916 → 851, bottom style 656 → 732 (noise). In this headless software-GL setup the game draws a frame every 2.5-5 s, so the time until a change shows on screen is dominated by the frames, not the build, and was not improved by this.

Still wrong (blunt):
- Speed: the studio's synchronous builds (no worker) are no faster for shape changes (weight 1.4-2.0 s at load 3, noisy). Hair still rebuilds for any change of the body from the chest up (weight, shoulders) and of the head (jaw), 0.2-0.4 s. The head space stage (skull field) is 0.2-0.3 s on head changes. No coarse editor bake, no placeholder figure at the game's start (people still pop in one at a time).
- Shoes: the sneaker's midsole top line is wavy; the boot's shaft is a little darker than its foot and meets it in a visible line; the pump's vamp is cut in a slight heart shape; heels and flats show a little of the bare foot's top through the opening (intended), and the boots' sole edge waves slightly.
- Seated skirts are now a blocky box from the front at seat height: the black mini still reads as a padded slab with a small hole showing skin at one lower corner, and longer skirts show their hem face hanging between the knees. From below the underside has holes. Skirted sleepers and the dress lying down were not re-checked.
- Hands are unchanged (the thumb stands off the index finger; the open hand is long): that needs a re-bake of human.bin. No correctives at the shoulders or hips.
- Not touched: tee sleeve rims, hood roll points, the dress bust point, the necklace's stiff curve, the shorts hem. Hair over the shoulders in profile still passes into the top a little (hair area).

## Body, clothes, shoes and speed, eighth pass, 2 Dec 2026

Seen in studio renders (standard set, sit row and seated close-ups from the front, side and below with the body hidden, feet close-ups, a 24-frame walk sheet, chest close-ups), in game renders (start, the player asleep on the Ash bed from the game camera and from straight above), or measured as stated. Renders are in the scratchpad's mh4/body2.

- Proportions: the torso is no longer short. `stretchTrunk` (person.ts, `HOUSE_TRUNK`) lengthens the body from the hip joints to the base of the neck by 5 cm (feminine) and 4.5 cm (masculine) before the world scale. The stretch is carried by the skin weights: the arms and head move up whole, and the legs stay as they are. The neck is not stretched, because that squashed the chin. The legs were brought back (`HOUSE_BODY`: feminine 0.95/0.95, masculine 0.35/0.3). Measured at default sliders: feminine 7.32 heads with the crotch at about 0.48, 1.74 m in the world; masculine 7.29 heads with the crotch at 0.478, 1.76 m. Face shape and head scale are untouched. In `proportions.test.ts` the crotch bound is now 0.47-0.50 (it was 0.48-0.52). In `figure.test.ts` the belly slab is now ±2.5 cm deep: on a heavy belly the mesh rows are up to 5 cm apart, and the ±1 cm slab found no front vertex.
- Shorts end 36% of the way from the crotch to the knee, so they no longer sit at the top of the thigh. They come in close at the hem.
- Navy dress: there is no slit of leg at its side any more. Skirted figures roll the pelvis 0.035 rad in contrapposto instead of 0.085; the larger roll swung the hem about 4 cm toward the bearing leg.
- A cuff ring left round the hanging hand by the hoodie sleeve's cut is dropped. `dropCrumbs` now drops islands up to 3% of a garment.
- Sleep in the game: the model's beds are stretched along their length to fill their 1.85 m block (`neighborhood.ts`; they were 1.72 m). The sleeper is placed by the real crown height. The knee is only a little up and neither leg is turned out at the hip. From straight above, the body lies centred along the bed with the head on the pillow and the feet 8 cm inside the foot end. From the game camera it reads as lying along the bed.
- Seated skirts: cloth well behind the hip joints now stays wholly with the hips and is pressed onto the seat. Before, it was half carried by the leg and swung down under the thigh. From the front at seat height the mini reads as a skirt over the lap with a flat bottom on the seat plane; the torn rim and the skin hole are gone. Seen from below in the chair-less studio sit, the seat-level cloth still shows past the thighs at the sides.
- Sneakers: the laces are geometry now, five round cords across the tongue that follow the shoe's surface, so they are no longer stair-stepped painted bars. The ragged painted toe cap and side stripe are removed. Boots: the shaft lies close on the skin inside the boot's collar, so the torn line round the ankle is now a clean collar edge.
- The chain and pendant lie 3.5 mm off the surface under them, from the sides round the front, instead of standing off the chest as a hoop.
- Walk: the knees folded in the wrong half of the stride. The planted leg bent and the swinging foot dragged along the ground, so the low foot moved at 3.8 m/s for a 1.7 m/s walk. With the fold swapped, the planted foot moves at 0.4 m/s and the swinging foot lifts about 20 cm.
- Game start: a name tag is hidden until its person is built, so no tag hangs over nobody.
- Speed: the outside flood of the distance field no longer divides per cell (`floodOutside`), and `smoothField` runs whole rows with no tests in the inner loop. Results are bit-identical. In node the field is about 10-30% faster, but timings were noisy at load 7-16. Browser times (headless, load about 10, one person after one change): same look 0.55 s, hair 0.42 s, hair colour 0.58 s, top style 0.76 s, shoes 0.77 s, legs 1.07 s, jaw 1.35 s, weight 1.43 s. At that load this is not better than the last pass.

Still wrong (blunt):
- Speed target missed. A body-shape change is still 1.1-1.4 s. The body field (2M cells at 8 mm), outfit, hair (0.2-0.35 s, rebuilt on every change) and skin all run again. There is no Worker, no coarse editor bake and no hair cache. Hair belongs to the hair work; caching it needs its lock obstacle keyed on the body and the clothes.
- No corrective shapes at the shoulder, elbow, knee or hip; the hand-on-hip elbow is still a tube. The thumb and the long open hand are unchanged (fixing them needs a re-bake of human.bin, which the other areas also touch).
- Shoes are still cut from the foot field, apart from the lace cords. There is no toe cap now. The heel strap edges are lumpy, and the heel's underside was not checked from below. The boot shaft's top edge shows a little skin at the back.
- Seated: in a chair-less sit the hips' cloth on the seat plane still shows beside and below the thighs. Seated shorts, skirted sleepers and the dress lying down were not re-checked.
- Not changed: tee sleeve rims, the hood roll points, the dress bust point. The chain is still a stiff, even curve with no real sag.

## Body, clothes, shoes and speed, seventh pass, 1 Dec 2026

Seen in studio renders (the standard set, sitting rows and close-ups, a top view of the sleep pose, feet close-ups) and in game renders (start, the player asleep on the Ash bed), or measured as stated. Renders are in the scratchpad's mh4/body1.

- Speed. Build stages are kept for the next build that needs them (`remember` in build.ts). The person is keyed by the look's shape keys, the clothes by those plus the cut keys, and the skull field by the head's own shape in head space (to 0.2 mm). The body field is shared across flat shoes and moved to each shoe's lift. Clothing surfaces are copied per figure because seated skirts rewrite their buffers. The head field measures triangles exactly only within 1.5 cells and takes the rest of its band from neighbours' nearest points (`meshDistanceField`, `exact`). Compared with the old field, 16-40 cells of a 650k-cell grid change sign, inside the open mouth, and 98% of band cells stay within 0.3 mm. That is about twice as fast. The chamfer sweep is unrolled. Studio `?retime` times each kind of rebuild. Measured in headless Chromium (software GL) at load about 2.5, for one person after one change:
  - the same look again: 0.47 s
  - hair: 0.34 s
  - hair colour: 0.38 s
  - top style: 0.73 s
  - shoes: 0.77 s
  - weight: 1.24 s
  - legs: 1.06 s
  - jaw: 1.18 s

  At load 9-10 the same changes took 1.1-2.3 s. Before this pass every change was a full build: 1.5-2.0 s at load 5 and 2.5-3.5 s at load 10.
- No long stop on the main thread for a build. `figureSteps` builds a stage at a time. The game (`character.ts`, `pumpBuilds`) runs about 20 ms of steps per frame across everyone, the player first, and keeps the old figure on screen until the new one is ready. At the game's start people appear one by one; a person is not drawn until built. The longest step is now one stage, 0.25-0.7 s. In headless software GL, the first frames after each new figure still take 1-4 s, for shader compiling and the upload of the morph textures. A real GPU was not measured.
- Proportions: the house body has much longer legs (`HOUSE_BODY`: feminine upper and lower leg 1.1, masculine 0.65/0.6, masculine shoulders 0.6). Measured at default sliders, the feminine figure is 7.22 heads tall with the crotch at 0.507 of the height (was 6.78 and 0.475), and the masculine 7.33 heads with the crotch at 0.505 (was 6.94 and 0.477). Each frame is scaled back to about its old height in the world (`HOUSE_SCALE`, 0.945 and 0.95), so the heads are smaller, not the people taller. Head scale and face shape are unchanged. The tests changed with this: `proportions.test.ts` now asks for more than 7.1 heads and the crotch at 0.48-0.52, with a new test that the world height stays within 1.66-1.76 m (feminine) and 1.72-1.82 m (masculine); `human.test.ts` bounds moved for the longer unscaled body.
- Sleep in the game: the sleeper floated about 24 cm over the duvet. Its height was the floor's plus a bed's, but the beds stand at y 0 through the raised house floor. It now lies at the duvet's own height (`SLEEP_RISE`). The legs no longer both swing to one side: each eases out to its own side. Seen from above in the studio, the legs lie along the body. In the game render the body lies along the bed with the head on the pillow end. With the low game camera it still reads as lying toward the far side, and the feet reach the foot end of the 1.68 m mattress. A top-down game render failed, so placement was not confirmed from above.
- Seated: the seat of the body and of skinned cloth over it is pressed flat onto the plane of the backs of the thighs (`seatPress`, applied on entering and leaving the seated state). Seated skirts below the hips now go fully with the thigh under them (`lapWeigher`). In the studio's chair-less sit, no visible change was seen: the mini still bags below the thighs and bulges at the sides with a ragged lower rim.
- Skirts and the dress are 8 mm wider at the sides below the seat. This did not close the slit of skin on one side of the navy dress (row2).
- Sneakers: a deep white cupsole (drawn crisp by the material) and a painted rubber toe cap.

Still wrong (blunt):
- Speed: a body-shape change is about 1.1-1.2 s at low load, not well under 1 s. Body field 0.3 s, clothes 0.2 s, hair 0.2-0.3 s and skin 0.16 s remain on every shape change. Hair is never kept, because its meshes are GPU objects. The first frames after a new figure are slow in software GL.
- Seated minis: still a bag below the thighs and a flare with a ragged rim at the sides; the underside still shows.
- The navy dress still shows a vertical slit of leg at one side of its hem. The chain necklace still stands off the chest as a ring. Shorts hems and tee sleeve rims were not changed.
- Shoes: no authored sneaker, boot or pump shapes. The painted laces are still jagged, and the boot's collar still shows a torn line where the shaft meets the foot. Heels and flats are unchanged.
- No corrective shapes at the shoulder, elbow or knee. The hand-on-hip elbow is still a tube. The thumb and the long open hand are unchanged.
- The walk was not checked frame by frame.

## Faces and skin on the MakeHuman mesh, sixth pass, 1 Dec 2026

Seen in studio renders (all ten studio people, close-ups of six, every face slider at 0 and 1 on a feminine and a masculine face, all eight skin tones on both frames, blink, smile, talk and "oh"; renders in the scratchpad's mh3/face3):

- Regressions from the fifth pass: masculine eyes are almonds again, not round stares. The house face has a smaller eye scale (0.8), opens the lids less, and lowers the upper lid over the top of the iris (`eye-height1-decr`). The outer corner lifts a little. The under-eye is smoothed closer to the lower lid (`FACE_SMOOTH.lowLid`, studio `?lowlid=`) and the shading normals get more rounds, so the lower-lid roll is softer. A closed masculine lid shows a fainter, lighter lash strip and liner.
- Feminine eyes: the upper lid rests on the top of the iris (`eye-height1-decr` 1), the outer corner lifts more, and the eye scale is a little smaller. The lower liner and lower-lash smudge are lighter. The bob (who=1) has a wider mouth, a broader jaw and a less pointed chin.
- Masculine lower face: less cheek-bone and some head-oval (less bend at mid-cheek), a shorter upper lip (mouth higher, chin shorter). The mouth is a little narrower with more bow, and the lips are rosier.
- "Oh": the jaw opens to 0.2. The pucker uses only 0.3 of MakeHuman's pursing unit, plus thinner lips and the corners drawn well in, so the thick turned-out ring is smaller. Smile: less corner puller and lift and more width, so the folds and the U-curl are softer.
- Skin: feminine faces are smoothed at 0.75 of the masculine strength (was 0.55). The deepest tones are lifted further and keep more warmth. Freckles on mid and deep skin are fainter and browner, not orange, and sit closer to the bridge and the tops of the cheeks.

Still wrong: the "oh" still shows the inner face of the upper lip and a strip of upper teeth; it is smaller but not a dark oval. The feminine smile still has a soft fold from nose to mouth and a U-shaped mouth. At game distance (faces10, row.png) the faces look much as before: they are still MakeHuman-realistic, not the references' stylised look. The deepest tone is warmer but still dark and fairly flat. who=5 still shows a shaded groove under each eye. The masculine faces are calmer but still plain.

## Faces and skin on the MakeHuman mesh, fifth pass, 1 Dec 2026

Seen in studio renders (all ten studio people, every face slider at 0 and 1 on a feminine and a masculine face with no blank cells, all eight skin tones on both frames, blink, smile, talk and "oh" close up):

- Regressions from the fourth pass fixed: the bob's lips no longer carry hard white light spots (the lower lip has one wide, low-contrast light instead); the masculine upper lash line is a soft, half see-through dark-brown band that ends at the outer corner, not a black inked arc; feminine faces are smoothed at 0.55 of the masculine strength (`FACE_SMOOTH.feminine`, studio `?fsmooth=`), so the cheekbone, jaw and nose-to-cheek turn keep more structure.
- "Oh" is a small rounded mouth: the studio's "oh" opens the jaw about a third as far (0.32, was 0.75) and the pucker unit also draws the corners in (`mouth-scale-horiz-decr`), so the lips no longer evert into a ring over both rows of teeth.
- Masculine house face: larger eyes, brows a little higher, a narrower nose (wings and tip), a slightly shorter face and a fuller lower lip. Masculine brows are about a quarter lighter and slimmer. The pale line along a masculine mouth (the top of the lower lip, rolled up against the upper and facing the light) is covered by a broader, slightly higher line between the lips.
- Slider ends: jaw 0 and chin 0 reach about half as far as jaw 1 and chin 1, so jaw 0 no longer falls into a V and chin 0 into a weak lumpy chin; full cheeks take less volume (it bulged).
- Fair feminine faces: the centre lights (brow, nose tip, chin) and the side shading are halved on the fairest tones, and a faint warm flush lies over the cheeks and bridge, so the centre from nose to chin no longer glows white. The blonde (who=2) has a mauve-rose, slightly smaller mouth. Feminine lid shadow is lighter on mid and deep tones.
- Deepest tones: the base is lifted a little more, warm lights sit on the brow, cheekbones, nose and chin, the lips are lighter and redder, and the eye whites and catch-lights are deeper and warmer (no glaring ovals).

Still wrong: faces are still MakeHuman-real rather than the references' stylised finish, and at game distance (faces10, row.png) the change from the fourth pass is small. Masculine faces are still plain and a little long, the masculine nose on who=5 (noseWidth 0.9) is still broad, and the brow raise barely shows (the painted brow follows the sculpted one). A closed masculine lid still shows the lash line as a thin dark-brown line. The darkest tone still reads very dark and flat, and a masculine face there has near-black lips. Masculine cheeks at 1 still show a small bump in the silhouette at mid-cheek (the cheek-bones target; the feminine cheek test needs it). noseSize 1 on a feminine face still gives a big nose. The smile still has a visible (soft) fold beside the mouth, and the "oh" still shows a little of the inner lower lip on full lips.

## Faces and skin on the MakeHuman mesh, fourth pass, 1 Dec 2026

Seen in studio renders (all ten studio people, every face slider at 0 and 1 on a feminine and a masculine face, all eight skin tones, blink, smile and "oh" close up):

- Masculine faces: the eyes are open almonds (a lid-height opener in the house face; the blink takes that opener back per person, so the lids still meet, tested). The jaw tapers to the chin: the jaw-corner and square-head targets are gone, the jaw line is higher and the lower cheek beside the mouth is drawn in. The face is shorter, a little wider at the temples and cheekbones, the upper lip shorter (mouth up), the chin less long in profile. The nose tip and wings are narrower. Lips are a muted rosy brown with soft edges instead of a pale tan slab.
- Feminine faces: no inverted-triangle, cheek hollowing or chin-bone narrowing in the house face, so the lower face no longer pinches into a muzzle round a pushed-out mouth; the lips sit further back in profile and the area beside the mouth is filled. The bob's mouth is wider (the mouth-width slider's narrow end is gentler) and her chin less pointed. Lower lips have a soft satin light; a faint light on the upper lip's middle.
- Finish: the front of the face is smoothed at build time (Taubin smoothing of the morphed positions, lids and ears excluded, lips only lightly) and its shading normals are softened (`FACE_SMOOTH` in human.ts; studio `?smooth=` and `?nsmooth=`). Cheeks, the under-eye and the fold beside the nose are visibly smoother; the features keep their shape. Feminine side and chin paint is lighter. The jaw and cheek sliders reach less far (the cheek slider bulged).
- Mid and deep tones: the paint and the vertex occlusion round the eyes are lighter there; the deepest tone is lifted a little more.
- Expressions: the smile is made partly of the mouth-corner shape target and a little cheek fill, so its fold from nose to mouth is soft. Pursing thins and turns the lips in. A closed lid carries the lid's own warm shade, so no pale band shows between brow paint and lash line.
- Studio: `?units=smile:expr-smile*0.6+mouth-angles-up*0.6` tunes what a face move is made of.

Still wrong: faces are still MakeHuman-real, not the references' stylisation; the smoothing helps the planes but not the overall form. Feminine faces still read slightly heavy-lipped and sullen, and fair faces still show a pale centre (nose to chin) against shaded sides. Masculine faces are still plain and long-ish next to face_ref_m; the masculine upper lash line reads as a thin drawn arc. The "oh" mouth still shows the inside of the upper lip (the jaw unit everts it, not only the pucker). The darkest skin tone still loses its modelling in shade, and the eye whites glare on it. A weak chin (chin slider 0) on a masculine face still shows a slight lump below the mouth corners.

## Clothes, hands, feet and poses, sixth pass, 1 Dec 2026

Seen in studio renders (standard set, hand close-ups, the hip and talk hands, sit rows, sleep from above and from the side, boots, work from the front and side, the bust in three-quarter view) or covered by the tests (62 pass):

- Regressions from the fifth pass, fixed: the dark blob at the centre of a tee's hem was the belt buckle pushed through the cloth; a buckle is now drawn only when the top stops above the belt (crop tops), and the belt's band has no buckle gap otherwise. The torn line round a tall boot's ankle (the shaft and the boot's foot crossing each other at different grid sizes) is gone: the foot's collar now laps over the shaft's lower end with a crisp edge, and both have the same finish. The "second resident sitting on the sleeper" in the game shot was the shot's own doing: the start world has Adele sitting on the Ash House bed, and the shot forced the player into it through the save; in play `use` checks `occupantId` (actions.ts). The shot script now clears other users of the bed.
- Lying down, skirts and the dress fall onto the legs (`lieShape`, build.ts): below the hips the cloth is moved along the body's -z (toward the mattress) onto the fronts of the thighs, bridged across from the top of one thigh to the other with a slight sag, the back pressed under them and the sides in onto the outsides of the thighs; the move is smoothed over the mesh so the rows do not show. The figure picks standing, seated or lying from how far its group is turned off upright, and swaps shapes into the same buffers as the seated lap does. The skirt no longer stands off the legs as a drum. Skirted sleepers still lie with both legs long: a knee eased up even 8 degrees tore the dress over that thigh.
- Contrapposto in every idle: the pelvis rolls about 5 degrees onto the bearing leg (left, or right for manner 3), the body drops so the bearing foot stays down, the free knee eases forward about 11 degrees with its foot turned out, the chest tips back the other way, the head tilts, and the arm on the high hip's side swings out a little.
- Masculine arms hang closer to the thighs (less carrying angle); feminine arms hang a little closer than before.
- Hands, re-baked: the relaxed thumb is turned in toward the palm and bent at its outer joint, and the fingers lie together; the open (talk) hand has a small even flex down each finger and is only a little fanned, and the talk arm now holds it out to the side, palm up and toward the listener, so it reads as a soft gesture, not a claw pointed at the camera; the flat hand curls its fingertips onto the hip, thigh or belly.
- Work: the lean is taken at the hips with the legs kept upright, and the hands are out over a counter at belt height, forearms level, instead of a hunch with the hands clawed at the belly.
- Sleep: the loose arm lies along the side instead of out from it.
- Bust: after the cloth is bridged and falls from the fullest point, the chest region is smoothed again, which rounds off the point that showed at the apex of sweaters and cardigans. The dress keeps a slight point.
- Proportions, measured (`test/proportions.test.ts`, new): head height and crotch height from the built person at default sliders. The house head scale is 1.17 (was 1.22) and the feminine legs are longer (`HOUSE_BODY`: upper leg 0.55, lower leg 0.42). Feminine: 1.71 m, 6.85 heads, crotch at 0.475 of the height (was 1.66 m, 6.44 heads, 0.456). Masculine: 1.77 m, 6.55 heads, crotch 0.475 (was 6.36 heads). The test asks for more than 6.5 heads and a crotch between 0.465 and 0.5. `human.test.ts`'s feminine height bound moved from 1.64 to 1.7 m.

Still wrong (seen):
- Seated minis still flare at the sides with a jagged rim, and the black mini shows its underside; using the new lying shape for sitting was tried and was worse (torn check skirt), so seated skirts still use the old lap shape.
- Lying in the dress, a few small specks of skin show through at the sides near the hem.
- The heads are still larger than the reference's (6.6-6.9 heads against about 7.3); the head scale is shared with the face work and was only cut by 4%.
- Speed is not better: 2.0-3.4 s per person in the headless studio at load 5 (body field 0.4-0.6 s, outfit 0.4-0.6 s, head space 0.5-0.8 s, hair 0.1-0.9 s, skin 0.3-0.5 s). Each skirt now also builds its lying shape at load (about 50 ms). No cache or worker was added.
- No corrective shapes at the shoulder, elbow, knee or hip; the hip-arm elbow is still a smooth tube.
- Shoes are still cut from the foot field: no authored sneaker, boot or pump. The boot reads as an ankle boot with a shaft over it (a crisp 2 mm step at the collar).
- The relaxed hand seen from the front still shows the thumb standing off the index finger a little.
- The hand shadows in the work pose still fall on the thighs (they are real shadows of the hands, now further out and smaller).
- The walk was not looked at in motion.
- In the game sleep shot (bed clear now), the sleeper lies across the Ash bed on a diagonal with the lower legs past its side; the in-game bed placement was not worked on.

## Clothes, hands, feet and poses, fifth pass, 1 Dec 2026

Seen in studio renders (standard set; hand close-ups from three sides plus the hip, talk and raised hands; sit row and seated laps; sleep from above; feet; work) and one game render of the player asleep on the Ash House bed, or covered by the tests (61 pass):

- Hand shapes. human.bin now holds three more hand shapes per side as expression targets (`hand-{open,flat,grip}{L,R}`, baked by `scripts/bake-human.ts` from the MakeHuman finger bones like the relaxed rest; the format is unchanged, 6 more targets). `figure.hands(left, right)` swaps them in on the CPU (only the hand vertices change, made the first time a shape is asked for), and `poseFigure` picks them: talk and manner 2 open the gesturing hand palm up, the hand on the hip and seated hands lie flat, work closes both into a loose grip, sleep lays one hand flat on the belly.
- The relaxed rest hand curls less (index 0.20/0.30/0.10 rad up to little finger 0.39/0.46/0.20), most of it at the knuckles and middle joints, and the thumb sits in front of the index finger with its pad toward it, a little apart, instead of lying flat along the palm (the "ladle").
- Seated, the knees come together (about 1.2 hip joints' width apart, `SIT_KNEES`) and the shins tilt in so the feet stand a little inside the knees, instead of the square, wide box-sit.
- Asleep in the game, the person lies along the bed with the crown on the pillow (`SLEEP_HEAD`), whatever the side the sleeper got in from; before, the head pointed out past the foot of the bed. Sleep draws one knee well up and turned out and lays a hand flat on the belly; in a skirt or dress both legs lie long and the skirt keeps its standing shape (the lap shape tore between the thighs lying down).
- Boots: the boot's foot is drawn in to the skin under the shaft, which now comes down over it, so the step at the ankle is gone; the toe is slimmer and lower, and the sole about 8 mm thinner (`LIFT` boots 0.016). Sneakers: closer upper, a softer toe box that hides the toes, a sole about 5 mm lower, and the broken stitch line across the toe (the "crack") is gone.
- House body (`HOUSE_BODY`, human.ts): the feminine frame has longer legs (about 3 cm), a narrower waist and a little more hip; the masculine frame has broader shoulders and a trimmer waist. The feminine height test bound moved from 1.62 to 1.64 m.
- `weldedNormals` no longer allocates per triangle (it runs once per face move on every build).

Still wrong (seen):

- Hands: the shapes are baked on the default human and added as fixed moves, so very large or small hands bend them slightly off. The open hand still curls a little at the tips from the palm-up view. Fingers between the shapes are not animated.
- Seated minis still flare out at the sides with a jagged rim, and the dark under-side shows between the thighs from some angles. Lying down, a skirt is a smooth drum round the hips, not cloth fallen onto the thighs.
- Sneakers still read as plain red shoes with painted laces; boots still have a thick, square toe; heels unchanged. A faint line remains where the shaft meets the boot's foot.
- No corrective shapes at the shoulder, elbow, knee or hip. The soft point at the bust apex and the hood roll were not touched this pass.
- Speed: builds are still 2.1-2.9 s per person in node at load 9 (hair and head space are the largest parts, body field about 0.35 s, outfit about 0.3 s). No cache or worker was added.
- In the game render a second resident sat on the occupied bed next to the sleeper; that comes from forcing the player into bed for the shot.

## Clothes, hands, feet and poses, fourth pass, 1 Dec 2026

Seen in studio renders (standard set; hand close-ups from three sides; bust close-ups of the sweater, cardigan and dress; jeans front and back; feet; the hood; sit, sleep lying down, walk, talk and work), or covered by the existing tests:

- Hands (re-baked, human.bin format unchanged): the fingers curl about twice as far at each joint (more toward the little finger), and the thumb no longer stands out of the palm. It is turned at its root to lie along the side of the index finger, a little in front of it, its tip by the index finger's middle joint. Hanging at the side, the hand reads as relaxed and closed, not splayed.
- Stance: idle, walk and talk bring the legs in, so the ankles are about a hip joint's width apart (the MakeHuman rest stands with them about twice that), and the feet turn back to stand flat. The weight stays on one leg with the other knee eased (manner 0) or the other way round (manner 3). The arms hang nearly straight down by the waist with the elbow a little bent and the forearm angled out (carrying angle), so the hands clear the hips without the arms held out.
- Sleep is drawn lying on the back (`SLEEP_LIE`, about flat with the head a little raised; the game used a 69 degree tilt), one knee drawn up, the arms loose, the head turned. Skirts lying down take their seated lap shape, so they wrap the thighs instead of standing up as a drum. The studio now lays `?pose=sleep` down too. The game's bed height for this (`SLEEP_RISE` 0.56 m) was not checked in a game render.
- Sweaters, cardigans, tees, hoodies and the dress are stretched across the bust (`bridgeChest`, outfit.ts): the field over the front of the chest is smoothed, the hollow between the breasts is bridged, and the cloth falls from the fullest point instead of tucking under it, coming back to the body by the hips. The under-bust crease and painted-on look are gone; the bust reads as volume under cloth. A soft point at the apex still shows on some.
- Jeans and shorts carry a fly (centre seam and a stitched J), front pocket openings, back patch pockets and a yoke, drawn by the cloth shader from the waistband down (`ClothDetail.jeans`).
- Belts and the dress's sash are drawn by the shader between two heights (`ClothDetail.band`), so their edges are straight; the per-vertex paint left ragged edges. Sneaker and boot soles use the same band, so the sole line is clean (the sneaker's white toe cap paint, which was ragged, is gone).
- Shorts are slimmer down the leg and no longer close in at the hem into a balloon.
- Boots: the shaft is about 5 mm thinner over the calf and the boot's foot stops lower, so it reads less as a wide tube (a step remains where the foot meets the shaft).
- The hood's roll no longer has points where it crosses the shoulders: pieces added over a cut are no longer snapped onto it by `crispEdges`.
- Speed: the body field's band is 1.5 cells (was 2), which cut the triangle pass from about 0.3 s to 0.2 s in node on this machine; cutting a top works out the arm's zone once per cell. Whole-figure times were not re-measured cleanly: the machine was at load 10-20 during this pass and studio builds took 1.6-3.1 s each.

Still wrong (seen):

- No hand shapes: every pose uses the one relaxed hand, so the talk gesture and the hand on the hip are half-closed rather than open or flat. There are still no finger bones.
- Proportions and the default macro mix were not changed.
- Seated, a hoodie's hem is pulled into a V between the thighs (it was so before this pass). Seated minis and shorts are as in the third pass.
- No corrective shapes at the shoulder, elbow, knee or hip.
- Tee sleeve hems still show a slightly uneven darker rim. Sneakers are still plain; boots still have a step at the ankle; heels unchanged.
- The sleeping person was not seen in the game on a bed.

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

Fourth hair pass, 1 Dec 2026 (seen in studio renders: three-quarter, front, profile and back of long, waves, bob, masculine long, crop, curls):

- Long, waves and bob are rebuilt (`ribbons.ts`). Each side of the part is one smooth hair surface: guide columns from the part over the dome, then falling round the head's upright axis, free to move out over the ear, jaw, shoulder or chest but only slowly in, so long hair falls straight from the widest part of the head and spreads a little, while a bob is drawn in to the nape. The columns are smoothed along and across, and waves are laid on the surface as a whole. Every lock is a lens-section strip cut from that surface and lifted by its layer, its along coordinate the arc length and its across coordinate its own width. So neighbours never cross or tear apart, the strand lines run parallel down each lock with no zigzags, and the torn patches, slivers, temple roll and pale end-on facets of the old builder are gone (who=0 and who=2, three-quarter, front and profile). The part is one clean line from the front hairline back to the crown.
- Every point across a lock runs down its own column to the lock's hem height, so ends are cut level, not slanted into a saw. Below the jaw the front of the hair spreads across the chest and the rest goes down the back; locks that would straddle the shoulder end at the jaw.
- The solid "mantle" stamped under hanging hair is no longer used for these styles (it showed as blotches at the neck and shoulder); the locks overlap enough on their own.
- Bob: lies on the skull itself below the crown (not the bridged dome), alternate locks lie at two depths, outer and top layers end above the hem with rounded ends, and the hem is drawn in toward the neck. It is cleaner and shows its layers at the hem, but the profile is still a rounded helmet shape.
- Masculine long hair is cut to the shoulder, flares out as it falls and ends in separate pointed locks clearing the cheeks (checked with `set=hair:long` on who=4).
- Crop and side part: the painted front hairline is softer and no longer a saw edge (scalp paint `soft`/`reach` for short cuts). Curls are held inside one rounded envelope round the head; coils are shorter, more numerous and round off at their ends instead of thinning to wires.
- Fit: long (head size 1, jaw 1) and bob (head size 0, jaw 1) rendered in three-quarter: no gaps, nothing cut into the face.

Still wrong (seen): long hair reads smooth and clean but still more like one combed sheet than the references' distinct layered locks; the ear lobe can show at the side of the face from the front under long hair and waves; in profile, long hair shows a small step where the back meets the top of the shoulder; the bob is still a helmet in profile (round, polished back, layers only visible near the hem, and a near-black underside); masculine long locks read thin and stringy at their tips next to the reference; the crop's sides are not darker than its top and its top still shows scale-like tufts; the buzz was not changed; curls read as a rounded mass of blobs rather than defined springy coils, with a few fine wisps on top; the head-space fit is still per axis (no landmark fit).

Fifth hair pass, 1 Dec 2026 (seen in studio renders: front, three-quarter, close profile and back of long, waves, bob, masculine long, crop, side part, curls, buzz; plus a slider sweep):

- Hanging hair stands off the head (about 1.3 cm at the crown and 1.9 cm at the sides for long, more for waves), so long hair and waves read as a full mass again rather than a thin shell on the skull. Long hair has a gentle wave again, starting at the temple; waves start at the temple too.
- The fall below the dome is now a straight drop with collision (`ribbons.ts`): each guide column falls straight down from where it leaves the head, spreads a little, is pushed out of the ear, earrings, jaw, shoulder or chest, and where a shoulder pushes it up it slides off forward or back. In front the hair falls straight down over the chest beside the face (no band drawn in across the neckline, no "wings" on the shoulders), and in profile the hair at the side hangs down beside the neck to the shoulder, so the slit between the front and back hair behind the jaw is gone (who=0 and who=9, close profile). The two sides overlap down the middle of the back, so no gap shows at the nape.
- The columns nearest the face are drawn in beside the cheek, lying closer over the face than over the skull, so long hair, waves and the bob cover the ear from the front. A test now casts rays from the pinna toward the three-quarter, side and back-three-quarter views and requires them to meet hair, for long, waves and bob on both frames and at head size 0 and 1 with jaw 1. (Not from the front: the test sees only the hair mesh, not the face that hides the ear there.)
- At the part both sides' normals turn toward the round of the head, so the part no longer shows as a light/dark step.
- Bob: rebuilt on the same straight fall. It reaches the jaw all round, a little longer at the front, falls straight beside the face so it frames the cheeks, is drawn in only behind toward the nape, and ends in blunt rounded locks tucked under (no saw teeth). Earrings sit under the hair (the hair clears an earring-shaped space under the lobe). In profile it reads as a bob, not a helmet; from the front, not an updo.
- Masculine long hair: fewer, broader locks whose tips draw in only to about 38% of their width and fade to a soft point by the shader (the sides of a lock's end fade before its middle, on all hanging hair). It falls beside the face rather than in front of it, with more lift at the crown.
- Crop and side part: the masculine sides and back fade (the painted hair thins toward stubble from the round of the head down to the ears and nape); the sideburn edge in front of the ear is softer only a little, so it is no longer a smear down the cheek. The top is brushed in more, longer, narrower tufts, so it reads less as scales.
- Curls: the front edge follows the arch of the hairline (no straight cut across the forehead); coils are finer wire on a tighter, closer-pitched turn, so they read more as spirals; the smallest edge coils are a little thicker.
- Fit: long, bob, crop, masculine long, curls, fair long and waves rendered at head size 0/1 with jaw 0/1 (and cheeks 1, ears 1) in three-quarter and profile: no gaps, nothing cut into the face. The fit is still per axis (no landmark fit).

Still wrong (seen): long hair is fuller and clean but its layers still read faintly; in close profile a few outer-lock edges show as small steps (one square notch behind the ear on the red long hair) and the strands over the ear are a little rough; the bob's back is one dark mass with little visible layering and a faint translucent fringe at its hem; masculine long tips still look a little stringy from the front; the crop's top still shows some tuft shapes and it is not as finely brushed as the reference; curls still have a few coils standing out at the top; the buzz was not changed; the head-space fit is per axis, with no landmark-based fit; hair build time was not measured.

Sixth hair pass, 1 Dec 2026 (seen in studio renders: front, three-quarter, close profile and back of long, waves, bob, masculine long, crop, side part, curls, buzz; plus a labelled slider sweep):

- Long hair and waves: the shelf round the back of the head is gone (the lift off the head now rises smoothly from the crown into the fall, and eases down again below the jaw, instead of stepping). The wave moves the hair in and out from the head as well as round it, so it reads from the front, side and back alike, and its phase drifts round the head so the back shows separate waving locks rather than level ripples. The ear is blended into the head in a broad swell, so the hair over it no longer folds into a flap; the layer under the outer locks is flatter and the outer layer stands clear of it, so the dotted moire over the ear is gone. Hair right over the shoulder parts from below the jaw and falls either side of it, so no lock lands on the shoulder and rolls over it.
- From the front, long hair, waves and the bob now hide the ear: the hair beside the face lies close along the cheek from the temple to below the ear, and the outer layer toward the face stands further off below the temple, so from three-quarter the ear is still covered. New tests: the ear seen from the studio's front camera (feminine long, waves and bob; under 20% of sampled pinna points visible for long and waves, under 8% for the bob), and no hanging-hair vertex over bare skin inside the head across head size, jaw, cheeks and ears sliders on both frames.
- Bob: the hem is opaque (no see-through fringe), every other outer lock is cut a step shorter so the edge shows layers, the hem tucks under more, and near-black hanging hair keeps more of its sheen, so the bob's back shows its locks instead of one black mass.
- Masculine long hair: fewer, broader locks that draw to solid points in the mesh (no fade), more lift, cut to below the jaw, flaring out lower down; it covers the ears and reads as a full mass.
- Crop and side part: the sideburn is a square strip in front of the ear ending about mid-ear instead of a pointed fin; low on the back the tufts settle onto the skin before they stop, so there is no ledge round the back. Buzz: coarser stubble with a little skin between the hairs, so it reads as stubble rather than a painted cap. Curls: smaller coils right at the hairline and held further inside the rounded volume.
- Sweep: fitsheet_three/profile/back3.png in the hair3 render folder, labelled, for long, waves, bob, crop, side part, curls and masculine long at head size 0/1, jaw 0/1, cheeks 0/1, chin 1, ears 1. No gaps or hair through the face seen. The fit is still per axis (no landmark/RBF fit).

Seventh hair pass, 1 Dec 2026 (seen in studio renders: front, three-quarter, close profile, back three-quarter and full body of every style on both frames, plus the full-body rows):

- Long hair and waves: every hanging lock keeps its full width to within a few centimetres of its end (`tipLen` in `ribbons.ts`), and its alpha fades only over its last few centimetres, so at full-body distance long hair reads as one full fall with a slightly uneven hem instead of a fringe of pointed strings. The hem is cut more evenly (less random shortening of the outer layer). The face-framing pieces and the outer layer beside the face lie closer over the hair under them, so in three-quarter view the far side is one mass (no loose strings in front of the far cheek) and the ridge beside the near cheek is softer. Waves wave less at the very front, so the front locks part less.
- Masculine long hair is swept back off the face from the part: its front columns land behind the temple and are drawn in toward the head only while there is air under them, so it frames the face beside the cheekbones (clear cheek in profile, no curtain) and ends above the shoulder in separate pointed locks that flare out. Its side no longer slides off the shoulder (that tore it into crossing locks), and locks cut about the shoulder are no longer shortened as "straddling" ones. A few short locks lie on the skin just in front of each ear, under the fall, so the ear is hidden from the front. The painted sideburn under it ends higher, so no dark wedge shows at the temple.
- Bob: cut the same on both sides (one set of random numbers for both), so the hem and layers mirror. Graduated: shorter behind and drawn in under the skull to the nape, so the back is rounded in profile. The ear is covered by a soft hood rising above it, so the hair rides out over it in one slope: the ear no longer shows as a lump in profile. One tier of shorter, blunt-ended locks over the crown and sides shows a layer in profile.
- Crop and side part: the masculine sideburn ends higher and fades more; the sides fade more toward the ears and nape; more, finer tufts lying flatter on top; the front row is finer and lies flat at the corners, so there is no tuft standing off the corner of the forehead.
- Curls: more coils of a finer wire on a narrower, closer turn, so they read as springy spirals; the mass under them is thinner and rises more slowly from the hairline; coils are held a little closer to the rounded volume and are shorter at the temples.
- Ear tests: the front-camera ear test now covers the masculine frame too (long, waves and bob at the default head, head size 0, and head size 1 with jaw 1), and the threshold for long hair and waves is tightened from 20% to 16% of pinna points visible (bob stays at 8%).
- Clean-up: the unused `sheet` obstacle and `stampMantle` (no lock asked for a mantle any more) are removed. Build time per style in Node (cap field, lock plan, lock mesh): long about 100 + 110-190 + 50-75 ms, bob 40-60 + 95-115 + 30-40 ms, short cuts 45 + 20 + 90-105 ms, curls 45-65 + 15-20 + 80-90 ms, pony and tie 40-60 + 35-40 + 115-230 ms; broad bands (tied styles) are swept with rings every 3 mm instead of 2.1 mm, which cuts their vertex count by about 30%.

Still wrong (seen): long hair in close three-quarter view still shows a thicker rounded edge beside the near cheek; waves can still show one or two thin locks with sky between them past the far cheek; the bob's layering is visible but subtle, its back is still fairly straight-sided from behind, and its sides are a little wider at ear level than before; masculine long hair in three-quarter shows a small dark patch at the temple, and the short locks in front of the ear read as hair tucked in front of the ear, not as part of the fall; the crop's top still shows some tuft shapes and a faint line across the back where the tufts end; curls still have a few loops at the far temple and a hard front edge; the masculine front-ear test passes at up to about 15%, close to its limit; no landmark-based head-space fit; the build is still on the main thread.

Eighth hair pass, 1 Dec 2026 (seen in studio renders: front, three-quarter, profile, back three-quarter and full body of every style on both frames, plus the full-body rows):

- Long hair and waves (feminine): the hair at the side of the head now goes forward over the front of the shoulder and parts only behind it (`splitAz` in `ribbons.ts`), and starts to part only below the top of the shoulder. Locks cut short where the fall parts keep their width almost to their end. In profile the fall is one mass from crown to shoulder, with no seam or slot showing the neck, and the ear stays hidden. From behind, the torn, notched chunks over the shoulder are gone. A slide off the shoulder now moves at most about one step per ring, so the zigzag that showed as stair-stepped ridges low on the fall is gone too.
- Masculine long hair and waves: rebuilt on a centre part that falls over the corners of the forehead and the temples, like a fringe of locks framing the face. It lies closer to the head, so there is no mushroom or helmet outline. It spreads to the side and back, not forward, and below the ear its front sweeps back and out, so the cheek is clear in profile. Five face-framing pieces are cut from the cheekbone to the jaw. Lock lengths vary a good deal, and the outer layer is about as long as the one under it, so the hem is uneven overlapping points with no tier line halfway down. The fall itself is drawn in over the ear, so the short locks tucked in front of the ear are deleted. There is no temple notch.
- Bob: the rows of blunt, separately shaded ends (fish scales) are gone. The outer layer has no alternating short locks, the ends thin over their last 2 cm, and the layer locks thin to nothing. The cut is graduated (`bobHem`): shortest at the middle of the nape, so from behind the hem is a convex curve. It is drawn in more strongly behind, so the back narrows toward the nape instead of hanging as a box.
- Crop and side part: low on the back, each tuft stops at its own height over about 2 cm, so the line where the tufts end is broken up. It is still visible as a change of tone. Curls: coils near the front hairline are smaller, grading into the small edge coils. No coil hangs below the brow-temple line in front of the ear, so the loop on the masculine cheek is gone.
- Ear test from the studio's front camera: the limit for long hair and waves is tightened from 16% to 13% of pinna points visible. Measured: feminine at most 8%, masculine long at most about 11%. The bob limit stays at 8%.
- Hair build time (Node, planLocks plus meshLocks, loaded machine): long 130 to 250 ms, waves 130 to 310 ms, bob 115 to 185 ms.

Still wrong (seen): at full-body distance fair long hair still separates into locks near its ends, and red long hair is still a little streaky. The masculine long hair is close to face_ref_m in arrangement, but it is heavier, darker and straighter-edged beside the face. Its hem tips show a faint see-through fringe, and the crown is a little flat-topped in profile. The bob's layering is now very subtle, and its hem tucks in slightly at the chin on the masculine frame and shows small square steps in masculine profile. On the crop and side part, the tufted area is still darker than the painted fade below it, so a soft band still shows across the back. The feminine crop's front edge is still fairly hard. Curls are still a dense mass of coils with a firm front edge. On feminine curls, a bright painted patch shows at the temple in three-quarter view. Buzz is unchanged. There is still no landmark-based head-space fit, and the build is still on the main thread.

Ninth hair pass, 2 Dec 2026 (seen in studio renders: front, three-quarter, profile, back three-quarter and full body of every style on both frames, the full-body rows, and close-ups of the bob back, crop temple and back, curls temple):

- Bob: the hem is one continuous line. A lock can follow a hem that changes round the head (`cut` in `ribbons.ts`): each point across it ends at the hem's own height, so a sloping, graduated hem is no longer a stair of level cuts. That stair was what showed as square crenellations in profile and a notched nape from behind. No bob lock has a random length of its own. The ends stay about 80% wide to the end and fade over about the last 3 mm, so no torn fringe of sticks. The graduated hem (`bobHem`) still rises across the back and rounds off only at the middle, so from behind it is an arch over the nape. The layer tier is 12 broad locks cut on one line about 5 cm above the hem, which shows as one soft step in three-quarter view. The masculine bob no longer tucks into a V under the chin: below the ear lobe the front columns may not slide in round the jaw, so its sides fall straight.
- Masculine long and waves: the hem is opaque. The locks draw in to points in the mesh over their last 6-7 cm instead of fading in alpha, so the green see-through saw edge is gone. The outer layer is 7 broad clumps per side, each its own length. The ends flick out a little, the crown has a little more lift at the part, and below the ear lobe the very front sweeps out as well as back.
- Feminine long and waves: a backing layer of six broad, slightly darker sheets lies under the locks. These sheets keep their share of the guide columns however far apart the columns spread, and end about 1 cm above the hem, so hair rather than background shows between locks low on the fall. The front and back are filled separately, never across the parting over the shoulder (a sheet across it stretched into loose strands over the shoulder in profile). At full-body distance the gain is small.
- Crop and side part: on the masculine cut, the sideburn ends at about the top of the tragus, and the painted hair over the temple and sideburn thins by up to 55%. It reads as a fade, not a dark block in front of the ear. On the feminine crop, the painted fade starts lower, below where the tufts end, so the lighter band across the back is gone.
- Curls: the layer under the coils sinks under the skin low over the temple, where the coils are held up off the cheek, so the smooth patch is gone. The paint thins there too. Small coils are added over the temple and sideburn. Coil ends close to a rounded point (no open tube ends), and the main coils use a finer wire.
- Ear tests unchanged and passing (front camera: long and waves under 13%, bob under 8%, on both frames).
- Speed: the over-the-dome search in `ribbons.ts` now starts just outside the previous point instead of from far out. Timings in Node on a machine at load 10 were too noisy to show a clear gain: long 310-530 ms plan + 110-230 ms mesh, bob 110-350 + 45-90, masculine long 120-350 + 35-70. `stampMantle` and the sheet obstacle were already gone; `tsc --noUnusedLocals` finds nothing unused in the hair files.

Still wrong (seen): masculine long hair is better at the hem but still a fairly uniform mass with an edge that sits on the cheek contour. It is not yet the lifted, piecey, flicked locks of face_ref_m (moving the front edge outward uncovered the ear in the front-camera test, so that was reverted). The bob's back from three-quarter still shows a step where the longer side meets the shorter nape. Curls still read partly as ribbon pasta rather than springy ringlets, and a smooth dome shows between coils on the feminine crown. The feminine crop's front edge is still fairly hard. Fair long hair at full-body distance still shows some separate lock ends at the hem and a crimped strand texture. Buzz is unchanged. There is no landmark head-space fit, and the build still runs on the main thread.

Tenth hair pass, 2 Dec 2026 (seen in studio renders: front, three-quarter, profile, back three-quarter and full body of every style on both frames, the full-body rows, and close-ups of the bob, curls in a light colour, crop back and buzz):

- Bob: a soft rounded bob. The hem turns under over its last 4 cm (the hair rolls in toward the neck, less at the very front), so from every side its edge is a rounded bevel, not a flat cut. The graduation is gentler (about 2 cm higher at the middle of the nape, rising smoothly from the sides), so back three-quarter shows one arc with no step where the side meets the nape. The front corner rounds up over the first few columns instead of ending in a diagonal point. Both sides are cut from the same numbers and render symmetric from the front.
- Long hair and waves: from across a room the fall reads as one softer mass. Lock-to-lock and layer-to-layer colour variation on hanging hair is much smaller (fair hair most), the strand lines and clump bands are quieter, and the highlight is no longer broken up by the strands. Straight long hair waves only gently on a long period (it read as crimped). Lock ends stay 50-60% wide to the end and fade over a shorter stretch, so the backs show a gently uneven hem of broad ends rather than strings. Each layer rises off the one under it gradually over the first 7 cm from the part. The face-framing pieces lie closer, so the ridge and dark slit beside the temple in three-quarter view are mostly gone.
- Hair and the shoulder: below the neck the hanging hair keeps 1.6 cm further off the body and clothes than the rest-pose field says, because the posed shoulder rises above it. In profile the shoulders of the crop top, cardigan and tee no longer pass through the hair. The wave dies down where the hair lies close over the shoulder, which removes a torn flap of hair lying over the shoulder on waves. A long lock that would straddle the parting over the shoulder now moves to one side.
- Masculine long hair: more lift at the part and crown, rounder outer locks with more of their own sheen, and ends that flick out a little, each at its own length, with blunter points.
- Crop and side part: the top (tufts and the body under them) is lighter and gives back more light, so it no longer reads darker than the faded sides. Where the tufts stop low on the back they fade over a 4.5 cm band, so the hard line across the back is gone. The front row of hairline tufts is broader, flatter and blunt-ended, and fades in over a longer root and a wider band, so the front no longer shows a fringe of spikes.
- Buzz: the stubble dots are lower in contrast and the edge noise is smaller, so the stubble is one even tone (no speckled patch at one temple).
- Curls: more coils of a thicker wire on a tighter pitch and narrower turn, lit as round wire (no longer leaned to the coil's turn, which shaded them as flat ribbons). Coils deep in the mass and the body under them are much darker, so the gaps read as depth.
- Tests unchanged and passing (front-camera ear test, no hair in the face, three-quarter/side/back ear test).

Still wrong (seen): masculine long hair is still mostly a hood. Its front edge still lies on the cheek contour below the temple. Moving that edge out (no hug on the front columns, or the front standing off the cheek) let the front-camera ear test see 16-100% of the far pinna, so it was reverted. Its ends are more piecey but read as a ragged fringe rather than the reference's glossy flicked locks. The bob's layer tier is still barely visible. On the masculine frame the bob's front edge still crosses the jaw corner on a diagonal. Fair long hair still shows faint vertical streaks at full-body distance and a small lump of lock edges over the temple in close profile. The crop's top is a smooth brushed mass, lighter now, but not fine short hair, and its front hairline is still fairly firm. Curls are rounder corkscrews but still show some of the dark body between coils at the front of the crown, and they are not yet the references' defined ringlets. A small notch shows where the fair long hair meets the cardigan front in close profile.

Eleventh hair pass, 2 Dec 2026 (seen in studio renders: front, three-quarter, profile, back three-quarter and full body of the bob and masculine long on both frames, long and waves in close and pulled-back profile and three-quarter, crop, side part, curls and buzz close, the full-body rows):

- Hair and the shoulder: the hair's obstacle now includes each upper arm as it hangs in a standing pose (a rounded capsule from the shoulder joint to the lowered elbow, sleeve included, in build.ts). The body and clothes are measured with the arms out, so the lowered shoulder and sleeve were missing from it. In pulled-back profile and three-quarter, the tee, crop top and cardigan no longer cut triangular notches through long hair and waves.
- Masculine long: the hem is no longer a saw-tooth of spikes. Every lock (under layer, outer clumps, face-framing pieces) ends broad (60-70% of its width) with its corners cut back in an arc (`round` in ribbons.ts), and flicks out off the hair under it. Lengths vary by about 2 cm either way. Below the ear lobe the front sweeps out a little more.
- Bob: the lower third rounds in. From about 7 cm above the hem (never above the ear lobe) it rolls in toward the neck, up to 2 cm, and it rests on the jaw and neck, never in them. Its widest point is about the cheekbone, and from behind it is a rounded bell rather than an A-line. The front corner of the hem rounds up over the first columns, so in profile the front edge ends in a curve instead of a square corner. At the front the ends come a little forward round the jaw. The layer tier is cut about 3.5 cm above the hem, stands further off and rolls in at its end. It shows as a soft band in brown hair, but barely in black.
- Long hair at full-body distance: strand lines and the per-lock tube shading on hanging hair are quieter (fair hair most), and lock ends stay broader (the front framing pieces end at 40% instead of a point). The red hem shows fewer separate strings.
- Side part in black is drawn dark brown-black, so its strand direction and form show; the part is a fine line of scalp with the heavy side lifting off it. Crop and side part: the body under the tufts is drawn a shade lighter, toward the tufts.
- Curls: the dark mass under the coils rises sooner behind the line, so the gaps at the front of the crown show dark hair, not scalp. Its surface is knobbled at about a coil's size, so it reads as more coils in shade rather than a smooth dome. The front row of small coils is thinner and more scattered.
- Tests unchanged and passing (66/66, including the front-camera ear test and no hair in the face); tsc clean.

Still wrong (seen): masculine long hair is still a hood whose edge lies on the cheek in three-quarter view, with no real lift at the part. Its ends are blunt and rounded now, but they read as a choppy hem, not face_ref_m's separate glossy curved locks. A masculine bob with a wider face window failed the front-camera ear test (13-38%), so its front still frames the face as a rectangle. The bob's layer tier is still faint in black hair. In close profile, long hair and waves still show a ridge and dark groove where the hair lying on the cheek meets the hair riding over the ear. Smoothing across more columns opened slits of skin, so it was reverted. Long hair still has separate lock ends at the hem at full-body distance (fewer than before). The crop's front hairline is still a firm band, and from directly above a darker disc shows at the crown whorl. Curls are fuller but still read as individual corkscrews. In a light colour the painted sideburn shows as a flat pale patch in front of the ear. Buzz is unchanged. Sway (?demo) and build time were not checked.

Twelfth hair pass, 2 Dec 2026 (seen in studio renders: front, three-quarter, profile and close back of every style on both frames, the full-body rows, close-ups of the bob hem, the crown of the crop and side part from above, and curls in a light colour):

- Bob: one continuous sheet now lies under the locks on each side, cut on the hem, and the locks end just above it. So the hem is one unbroken rounded line, and the hashed-alpha teeth and loose sticks at the front corners are gone. The front no longer sweeps forward, so the ends stay beside the jaw with no outward flick. The roll-in is gentler, and lighter at the back. The rolled part is lit as the surface before the roll, so from behind there is no dark band and no mushroom. The graduation is steeper and starts sooner, so the back tapers to the nape. A narrow band of shade just under the layer tier shows the layer as a step in brown hair, and faintly in black. Still wrong: the masculine bob is a boxy rectangular face window with a near-vertical front edge in profile, and the layer tier is barely visible in black.
- Long and waves: the wave is back on straight long hair (amplitude 0.95 cm, period 11.5 cm, up from 0.75/15). At full-body distance the shader now fades the strand lines, sub-lock bands and per-lock tube shading by the size of a pixel on the hair (`hairFar` in materials.ts), so the fall reads as one soft mass with broad highlights instead of fine streaks. The broad backing sheets now make the hem: they end at the hem with rounded corners, and the locks over them end a little above it. In close profile, the ear hood used under the bob now also lies under long hair and waves, and the step from lying on the cheek to riding over the ear is spread over half the side. This removes most of the ridge and dark groove over the temple. Still wrong: a faint horizontal fold remains low in the red profile, the hem is still slightly scalloped when seen close, and fair hair still looks a little streaky up close.
- Masculine long: lock ends no longer have broad flaps with cut-back corners. Each lock tapers to about a third of its width over its last 3 cm, fades softly and flicks out. Neighbouring lengths now vary along a smooth wave round the head rather than at random. The part has more lift. Below the cheekbone, the front sweeps out twice as strongly, so in front view the curtain edge arcs away from the cheek. Still wrong: it is still basically a hood. Opening the front window (landing the front columns further back) uncovered 50-90% of the far ear in the front-camera test, and laying the front onto the head behind the cheek uncovered about 30%, so both were reverted.
- Side part: the scalp line is now a fine, darkened line (2 mm, skin darkened to 55%, at most 30% mix). Tufts are rooted 1.6 mm from the part, so no wide orange stripe shows.
- Crop and side part: the dark disc at the crown whorl seen from above is gone. The highlight direction on short cuts no longer flips round the whorl (this is now hanging hair only). The painted front hairline thins over a wider band. Still wrong: the top is still a brushed mass rather than fine short hair.
- Buzz: the stubble now thins over a band at the forehead and the nape, so the hairline and nape edge are soft fades and not hard lines.
- Curls: there are more, fatter and shorter coils (650 roots, radius 5 mm, wire 3.6 mm). They spring out from the head more than down it and are held at the rim of the volume rather than inside it. So the back is covered instead of showing a bare dome with a few coils on it. The painted short hair under light curls takes on some skin tone, and the temple paint thins more. Still wrong: up close they still read as packed rings or corkscrews, not ringlets. In a light colour, a pale painted wedge still shows at the temple in three-quarter view.
- Tests are unchanged and passing (66/66). This includes the front-camera ear test, at most 11.6% for long and waves and 7.7% for the bob, and the no-hair-in-face test. tsc is clean.

Still wrong before the seventh pass (seen): at full-body distance long hair still reads as a bundle of separate pointed strings toward the tips rather than a soft full fall; a little sky can show between two locks at the temple on waves from the front; masculine long hair hangs as a curtain forward of the cheek in profile; the bob in profile is a clean rounded bob but its layering is subtle; crop's top is still tufts rather than fine brushed hair and its back is a little boxy; curls are still blobby coils rather than springy spirals; the front-view ear test allows up to 20% of the pinna for long hair (in renders no ear shows); no landmark-based head-space fit.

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
