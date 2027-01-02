# The shape of people

## Faces are sculpted (`People/Form/Sculpt.cs`, `tools/faces/sculpt.py`)

Every head is shaped by hand over MakeHuman's base (CC0) and kept in `game/people/heads.bin` as how far each vertex moves: a
woman, a man, a small child, a smile and a grin for either frame, and seventeen characters (the nine first residents and eight more). Order, weights and
UVs are the base's, and every slider still adds its own target on top. `python3 game/tools/faces/sculpt.py --export` writes it.

**Whose face** (`core/Sim/Look/Heads.cs`): a face is put together from five parts (face, eyes, nose, mouth, jaw), each from one
of the characters, along soft borders kept in the same file. It is written as a name (`mira`) or five (`nia.f2.adele.f1.f4`).
- A first resident has their own.
- Someone made in the creator, moved in or passing by is given one from their seed, kept in their saved look (`PersonLook.Head`,
  optional). Shuffling the face gives another; the face and eye locks, reset, undo and saved people all carry it.
- A child has each part from one parent or the other, something from both, and about one time in three a feature of their own.
- In a save from before this, it is worked out once on load from the world's seed, the id and the family tree.
- **Later heads** (`Heads.LATER_*`): each first resident again with a nose and a jaw nobody else has (`mira+`; that is how they are
  drawn), and five more of either frame (`g1`…, `h1`…), at the ends of what bridges, tips, jaws, chins and the space between the
  eyes are like. Whoever is made, moves in or is born from now on (`Heads.New`, `fresh`) has a nose and a jaw from among these, each
  drawn for itself, and wider sliders (`Natural`). The first seventeen shapes are untouched, so nobody a save has made changes; the
  street's passers-by keep theirs too. In `sculpt.py`: `nose()`, `jaw()`, `apart()`.

The blink is worked out on each person's own lids. Teeth are lit by whatever falls on the face (`Parts.Enamel`).

**Smiles** (`Sculpt.Smile`, `Sculpt.Ways`): two face moves. `smile` has the lips together: corners back and up, both lips thin and
flat, cheeks and lower lids up. `grin`, over it, draws the upper lip off the teeth and lets the lower one go; no jaw is dropped for
it. Four ways of it, each a width, the strength of feeling at which the lips part, how far they part, and a lean to one side:
closed, small, broad, lopsided. A resident's is set, anyone else's goes by their face. `Person.Face` works the grin out from the
smile. The upper teeth are a row fitted to that person's own lip edge in their grin (`Sculpt.Teeth`, the edges are kept in
`heads.bin`). The nose-to-mouth fold is `SkinRelief`'s, light on the young; the lids narrow a little too.

**What nature gives** (`core/Sim/Look/Natural.cs`): whoever the game makes up, and whoever the creator shuffles, gets a hair colour
that goes with their skin (about one in fifty is dyed), brows, and freckles only on some fair people. Brows and a beard left to
follow the hair grow in its own tone, darker, and brown under a dye (`Individual.Undyed`). The catalogue's own dice
(`LookRandom`) are as they were. Freckles lie on the nose and cheeks, the shoulders and the forearms (`SkinShader`).

**Years**: a grown-up is drawn for their age to the nearest four years (`LifeStages.Drawn`, "adult:52"; `Individual.Aged`), with
the brows and the shaved scalp going grey behind the hair.

**The hairline** (`Hairline.cs`): each person's own height and recess, from their face. The roots under the skin wander and thin
out into single hairs, a shaved head shows a shade. `HairLocks.Roots` asks for as many tries as give its count: thinning a finer
spiral fell into step with its turn and left bands of the crown bare. `Groom.Turned` turns the normals with `Groom.Shape`. Locs are round ropes (`Lock.Rope`, `HairLocks.Tube`): 65 of them
in two rows either side of a parting and a fan of two layers at the back of the crown, laid back behind the ear and hung over the back of the shoulder (`Groom.LocPaths`).

## How far from life (`People/Style.cs`)

One setting with three steps for the body, the head's size and the finish: 0 near to life, **1 mildly stylised (the default)**, 2
strongly. `--style=0|1|2` for a run, a digit in `user://people-style.txt`, or changed in play: `PeopleView` then has everyone
drawn anew, the played person first, each keeping the old figure until the new one is ready. The step is part of a figure's
identity (`BodyFields.ShapeKey`, `FigureCache`, the portraits, the creator's tiles); a cut under way keeps to the step it began
at (`Style.For`). Every number that differs asks `Style.Of(life, mild, strong)`.

To compare: `godot --path game res://scenes/Studio.tscn -- --shot=out.png --who=mira,jonah,nia,hugo --style=1 --review
--light=sun`. `--who=ID@YEARS` draws a resident at that age, `--made=N[@FROM]` people as the dice make them, `--family=N` two
parents and two of their children, `--faces-sheet` a still of each face from the front and at three quarters, at rest and smiling.

**The rest of this page describes step 0, and the generated faces that came before the sculpted ones.**

People are built from `public/models/human.bin` (MakeHuman, CC0) and code. `person.glb` is not used and
not touched. Nothing else was brought in.

## Proportions (`People/Form/Proportion.cs`)

The drawn style enlarged the head 1.17x and the eyes 1.36x to 1.45x, lengthened the trunk and (for women)
the legs, and gave everyone one strongly shaped house face. All of that is gone:

- `PersonShape.HouseHead`, `HouseEyes` and `HouseFeminineEyes` are 1, `HouseTrunk` is 0.
- `HumanLook`'s house face is about a third (women) or a quarter (men) of what it was, without its eye
  targets; the house body keeps only a slightly narrower waist, a touch of leg (women) and shoulder (men).
- `HumanMorph` no longer smooths the face to an airbrushed mask: 2 rounds instead of 24, and the broad
  shading normals weigh 0.1 instead of 1. The brow, nose, eye sockets and cheeks of the base show.
- `Proportion.Apply` brings the base to life size (the base stands about 150 cm and 164 cm in the world),
  then lengthens women's arms, hands and feet, whose base is short.
- The iris is 11.8 mm across on everyone (`ShapedPerson.IrisReach`); it was about 26 mm.
- The two small raised points of the chest and the front of the hips are smoothed: people are dressed or in
  plain underwear, and nothing under it is drawn.

`WorldScale` is unchanged, because the simulation has its own copy of it.

Measures of the default woman and man, against adult averages. The eye openings were read
from two published studies of South Indian adults (PMC-indexed photographic surveys); the other averages are
the commonly quoted ones, rounded, and were not looked up again row by row:

| | woman before | woman now | average | man before | man now | average |
|---|---|---|---|---|---|---|
| stature, cm | 174.4 | 167.4 | 162 to 168 | 175.9 | 177.6 | 175 to 180 |
| stature / head height | 7.8 | 7.65 | 7.4 to 7.6 | 8.0 | 7.7 | 7.5 to 7.8 |
| head height, cm | 22.4 | 21.9 | 21.5 to 22 | 22.0 | 23.0 | 23.2 |
| head length, cm | 20.4 | 19.1 | 18.7 | 23.0 | 20.6 | 19.9 |
| between the pupils, cm | 6.1 | 6.1 | 6.2 | 6.4 | 6.3 | 6.4 |
| eye opening, mm | 41 x 15 | 28 x 11 | 30 x 11.5 | 43 x 15 | 29 x 10 | 31 x 11 |
| arm, shoulder to wrist / stature | 0.240 | 0.286 | 0.30 | 0.281 | 0.299 | 0.30 |
| hand / stature | not measured alike | 0.097 | 0.105 | not measured alike | 0.103 | 0.108 |
| foot / stature | 0.114 | 0.142 | 0.148 | 0.140 | 0.152 | 0.152 |
| crotch height / stature | 0.486 | 0.460 | 0.46 | 0.479 | 0.476 | 0.475 |

Children (`Growth.cs`) read the look's `years`: `Growth.Shape` runs after `StretchTrunk`, and the head takes the
`grown` factor in `ApplyHouseStyle`.

## Fine form (`ReliefMap.cs`, `SkinRelief.cs`)

The mesh cannot carry a crease a millimetre wide. `ReliefMap` works out, in code, heights over the average
body and lays them on the mesh's own atlas, so a fold follows the flesh it belongs to whatever a person's
shape: forehead, frown and crow's-foot lines, the nose-to-mouth and mouth-to-chin folds, the socket's edge,
the philtrum, lip lines, neck rings, the neck's two long muscles and its notch, collarbones and their
hollows, elbow, wrist, hand cords, knuckles, finger creases, veins, kneecap, shin, and the larger muscles.

Two maps serve everyone, whatever the number of people:

- `relief_fine`, 2048 x 2048 RGBA8: fine lines, age, smile, raised brow.
- `relief_broad`, 1024 x 1024 RGBA half: bone, muscle, frown, vein.

About 33 MB of video memory with their smaller copies, once. They are made on a worker at the first figure
(2 to 4 seconds of work) and kept in `user://skin-relief-*.bin`; until they are ready skin is drawn without.

`SkinRelief.Shares` decides how much of each kind a person shows: age, weight, muscle, frame, and what their
face is doing. The skin shader takes `SkinRelief.Uniforms` and `SkinRelief.Fragment`. Past 7 m
(`relief_far`) nothing is read. Meshes are as they were: 51,404 triangles and 27,029 vertices in the near
cut, and the far copies are untouched.

## Faces that differ (`Individual.cs`)

- Face sliders pull harder near the middle and ease toward the ends (`Pull`). Random looks spread narrowly
  round the middle, so this is what tells eight strangers apart. Saved numbers are not changed.
- Every face is a little uneven: brows, lids, cheeks, mouth corners, nostrils, ears and jaw differ side to
  side by about a millimetre, from the look's own numbers, so it is the same each time and drifts smoothly
  while a slider is dragged.
- The nine first residents name only a few features. `Known` gives each feature they leave exactly at the
  average a value of their own, by id. It is done where a figure is drawn, so the simulation, its saves and
  its goldens do not change, and an old save gets it too.
- An adult's and an elder's years show in skin and flesh (the `aged` key, set by `LookBridge` from the life
  stage).

## Expressions

Each face move now takes cheeks, brow and lids with it (`HumanMorph.MoveUnits`), and drives its own folds
through `SkinRelief.Express`: a smile its cheek folds and the lines at the eyes, a raised brow the forehead,
a drawn one the lines between the brows.

## What fits by measure

`Landmarks.Crown` and `BellyFront` are new. Someone lying down is placed by their own crown, a hand lying on
the belly rests on it, the duvet is laid over feet of the person's own size, and a skirt is held no more than
28 mm down in a seat.

## Known faults

- The near mesh is not subdivided: outlines of ears, fingers and nostrils are the base's, only their shading is
  finer. The mouth's inside, the tear line and the lashes are as they were.
- The painted planes, eye shadow and brows (`FacePaint`) were drawn for the old flat face and lie on top of
  the real one; an elder's brows do not follow grey hair.
- Women with a wide `jaw` or `outlineSquare` can look heavy-jawed.
- The `aged` key comes from the life stage in steps (none, 0.22, 0.8), not from the years.
- Judged in the Studio and `PeopleViewCheck`; not yet seen in the full lane.
