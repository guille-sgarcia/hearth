# Acts: what people's bodies do while they act and talk

What the sim says someone is doing is turned into a body by one table, `game/core/Sim/Live/Acts.cs`. It names clips, things and
faces; the view draws them. It decides nothing for the sim and is not saved.

| Piece | Where |
|---|---|
| The table: a use, a shift, a happening, a tone, a topic, a landing, a mood → an `Act` | `game/core/Sim/Live/Acts.cs` |
| Loops, and one-shots | `game/src/Anim/Acts/ActClips.cs`, `ActShots.cs` |
| Hands that go to places | `game/src/Anim/Acts/HandAim.cs`, solved in `game/src/People/Reaching.cs` |
| Taking the moves in turn, with asides over them | `game/src/Anim/Acts/ActPlayer.cs` |
| Faces, and things in hand or set down | `ActFaces.cs`, `Tools.cs`, drawn by `game/src/People/Acting.cs` |
| The choice each frame | `PeopleView.ActOf`, `LiveGestures` |
| The props | `art/sculta/acts/*.sculta`, `npm run model:acts` |

## How a hand finds the pan

A clip gives a hand places, not joint angles: over the top being worked at, from the lips, the shoulder, the knee or the other
wrist. Each body's own arm is then solved to the place, so the same clip fits a tall person, a broad one and a child. `Tools` sets
the pan, the board, the plate and the paper down in the same frame, so the hand and the thing agree. The height of the top is felt
for with a ray at the piece in use, and is a usual height where nothing is found. After the hands, `ArmRoom` still keeps the
arms out of the body, and the feet are put back where the pose stood them, whatever the hips do.

A loop is held (`OneShots.Hold`) until its act ends; gestures play over it. An act that is `Loose` leaves the hands to talk
gestures. An umbrella, or a baby in arms, keeps its hands whatever the act wants.

## Who does what

| Action | Before | Now |
|---|---|---|
| Cook, cook with care | hands held level over the counter | stirs a pan, chops a carrot; tastes, seasons, wipes the brow |
| Cook angrily | the same | chops hard, huffs, a stern face |
| Grill | the same | opens the lid, turns the food on the grate, waves smoke away, shuts the lid; an open grill has no lid to open |
| Eat at a table | hands on the lap, a bite now and then | fork to plate to mouth, a hand on the table |
| Eat standing, fridge snack | stood idle or hands level | plate on the palm and a fork; a bowl from the fridge |
| Wash, brush teeth | hands level | rubs hands, splashes the face; brushes, leans and spits |
| Shower | hands level, dressed, no water | a towel, the glass door, the tap, washing behind misted glass, out in a towel, hair rubbed dry |
| Bath | sat across it, dressed | in over the rim in swimwear, foam and a running tap, soaks, washes, climbs out |
| Toilet | sat dressed | trousers lowered under a long top and a towel on the lap, up, drawn up, flushed; children stay dressed |
| Washer, dryer, fridge | hands over a shut lid | the door opens in the hand, things go in and come out, it is shut and set going |
| Bed, rug | hands level | smooths the sheet, shakes the rug |
| Training | one arm movement | treadmill, bike, bench, dumbbells, bar, bag, mat, each at its own station |
| Dance, chess, picnic, planting | swayed or stood about | steps, twists and swings; a man moved over the board; sat on the blanket; on the knees at the bed |
| Water plants | hands level | a can that tips and pours |
| Read, browse | one arm out with a book | both hands to a book tipped to the face, turns pages; a hand along the shelf |
| Desk: work, computer, write, study | hands on the lap | types, moves a mouse, writes, pores over a page |
| Lamp | sat down in the air to switch it | stands and reaches for the switch |
| Television | hands on the lap | leans back with the eyes on the picture; laughs, gasps, points, yawns |
| Telephone, music, dance | stood idle | phone to the ear; nods and sways; steps and swings |
| Relax, cuddle, brood, cry | hands on the lap | leans back, leans close, chin on hand, face in hands |
| A shift | hands level in the middle of the room | at the bench of each trade: ledger, dough, wheel, vat, fruit, pot, press, notes, a book |
| A market, music, a fire | hands level or idle | looks over; claps; warms hands |
| Baby in arms, changing | idle; hands level | rocks from foot to foot; works at the cot |
| Talk, by topic | five gestures | twelve: a whisper for gossip, a flick of hair for flirting, counting off work |
| Talk, by how it lands | nod, tilt, rub neck | laughs doubled up, bashful, fidgets, recoils |
| A row | friendly gestures | the speaker squares up and jabs a finger, the other folds their arms |
| Nothing on | one idle, four stances | ten moods, three natures, the cold and the heat, standing and seated |

`sweep` and `strum` have clips and acts but nothing in the sim asks for them yet, and `strum` has no guitar.

## Pieces that answer, and bodies that move about them

| Piece | Where |
|---|---|
| Where the body stands, lies or sits at a piece: metres ahead of its middle, how high, turned or not | `Station` in `game/src/Anim/Acts/Bearing.cs` |
| Hips, feet and hands bound to places a piece has (a saddle, a crank, a bar) | `Bear`, `Space.Mat`, `Space.Floor` in `Bearing.cs`, `HandAim.cs` |
| What moves on a piece: made at its first use, told each frame what is wanted, gone once at rest | `Fittings`, `Fitting` in `game/src/Play/Fittings.cs` |
| The kinds: shower, bath, flush, doors, gym machines, running water with steam, and a picture being painted | `ShowerFitting`, `BathFitting`, `FlushFitting`, `ChoreFitting`, `MachineFitting`, `WorkFitting`, `EaselFitting` |
| How far a door is open at each point of a move | `Answers.cs` |
| The order of things in a shower, a bath, at the toilet, fitted to any length of time | `ShowerWay.cs`, `WashroomWay.cs` |
| Clothes for it, cut off the main thread beforehand | `PeopleView.Costumes.cs` |
| Places the view walks people to and back: a blanket, a planting bed, a bench at work | `Nook` in `PeopleView.Nooks.cs`, `PeopleView.Trades.cs` |

- A move led from outside (`ActPlayer.Led`) is played at the point it is given; `Puppet.Carried` keeps the legs from walking under it.
- `Act.InOrder` plays the moves once each, in turn, in the time there is, and leaves the slightest out when it is short.
- A clip's `Has` and `Lets` say from where to where the thing is in the hand.
- Node names a piece needs: `ShowerDoor` (a folding door's further leaves `ShowerDoor2`, `ShowerDoor3`, ... hang each on the one before); `Lid` (a grill); `Door` or `DoorLow` (hinge at the node's own origin) and `Load`; `Crank`, `PedalL`,
  `PedalR`, `Belt`, `Bar`, `Bag`. A piece without them is used just the same and nothing on it moves.
- For `Grab a dish`, a cupboard with a `DoorLow` or `Door` hinge opens while the hand reaches in, then closes as the plate comes out. Open shelves keep the standing meal.
- A belt's picture runs back under the feet whichever way its V goes (`MachineFitting.Backward`).
- While a part is moved the piece's far copy is held back (`HomeCopies.Moved`): an open door is never shown shut.
- A tap is found in the drawn mesh (`WorkFitting.Spout`), so a new sink needs nothing.
- An easel's picture is the surfaces whose materials `EaselFitting.Parts` names; it is uncovered stroke by stroke, and stays half done if they leave.
- A shower's way in is read from its drawn door (`PeopleView.StallAt`, `ShowerWay.Approach`). The water waits until the door is shut, and whoever
  stands in a door's way steps aside first.
- Nobody is ever drawn undressed: swimwear behind the shower's glass and in the bath, light shorts under the lap towel.

## Looking at them

    dotnet run -c Release --project tools/motion -- sheet --looks=jeans "--motions=act cook;do stir;shot taste" --cols=8 --out=x.png
    dotnet run -c Release --project tools/motion -- contact --looks=jeans "--motions=stir;chop"
    godot --path . res://scenes/Studio.tscn -- --shot=out.png "--motion=act cook;act read" --cols=8

`act ID` is an act as it plays, `do CLIP` one of its loops alone, `shot CLIP` a gesture; `list` names them all.

In the running game, the script step `every WHO [from=N to=N]` has one person do everything their home offers, and fails where the hips sink
below a seat or somebody walks or stands turned away from where they go. Getting up out of a bed, a bath or off the floor is looked at on its own.
`steady SECONDS PIECE FINISH,FINISH` paints a piece over and over while somebody is at it, and fails where a wall or a part of the piece leaps.
`watch on` … `watch off` looks at every frame between them, and fails where something is drawn away from where it is, or somebody is on the way out
of the house in a towel.

`do CLIP+GESTURE` films a gesture over a loop (`do fork and plate+fork bite`). `tips` prints where the working ends of the spoon,
knife, pen, fork, brush and cup go. In the Studio `--emotions=act-focus,act-laugh` shows the faces of the acts.

## Rules worth knowing

- A thing in the fist is placed by the body's own rest arm, so its end lands on the same place on every build. Draw a clip that
  brings a thing to the mouth with `With(t, end, x, y, z, hold)`: it takes the place of the thing's end, not of the wrist.
- `Acts.Fits` keeps an aside from being played with the wrong thing in hand: nobody tastes from a knife.
- Someone short at a grown counter stands up to it instead of bending into it (`Posing.StandUpTo`).
- The feet of anyone standing stay put under the idle's sway (`Posing.Over`); before, both slid with the hips by up to 18 mm.
- The faces set the eyelids and how restless the gaze is (`Lids`, `Saccades`), over the mood's.

## Touch: two bodies on one clock

| Piece | Where |
|---|---|
| Which touch goes with what two people are at, and who may | `game/core/Sim/Live/Touches.cs` |
| The touches: two roles, times, distance, hands and the places they go to | `game/src/Anim/Pairs/PairActs.cs` |
| Playing one on two bodies: where each stands, how it bends, each hand to a place on the other | `game/src/People/Touch.cs` |
| Beginning and ending them in play | `PeopleView.Meet` |

`Touches.Of` only reads the sim: a kiss is the scene the sim stages when one is accepted; "fond" is a long hug or hands held;
"kind" a hug, or a comforting hand for someone low who is not close; "apology" a hug; a joke, a hobby or an event that
lands between friends is now and then a high five; a row now and then a shove; "Cuddle with ..." a cuddle on the bed.
Romance goes through `LifeStages.RomanceFits` (so `Grown`) a second time here, and no grown person shoves a child.

At their own wedding a couple stood together are hand in hand until they are married, then kiss, then dance
(`Touches.AtTheirWedding`: both lingering at the same "wedding" happening, and in no talk).

The two step in to a distance worked out from both bodies' fronts, a little to one side so heads and feet pass; the taller
bends at the knees and hips for the shorter. For a kiss the taller bends the back and the neck instead, and the shorter comes
up on their toes: nobody squats. A place such as "the back at the shoulder blades" is found on the other's own
body as it is posed this frame, and `Posing.ReachTo` brings the wrist there. For a kiss the gap between the lips is
measured each frame and closed.

In a hug (`PairAct.Cheeks`) everything is found on the two bodies as they were last drawn (`Touch.Nestle`, `BodySkin`): they come
together until front meets front, two cloths apart, with the hips back, and step aside until cheek lies against cheek. Hands lie
flat on the skin of the other's back, as far round as the arm goes with a bend in it; arms too short to go round lie on the
other's sides. More than 40 cm apart at the shoulders (a grown person and a child) the small one's cheek is on the other's front
and the tall one bows over them. In a kiss each has an arm round the other's waist and a hand at
their shoulder; the heads tip before they are near, and come no nearer than the two faces are clear (`BodySkin.Ahead`). They step in to a hand's breadth
short, to the side first, and what is measured brings them the rest of the way, so heads and trunks are not in each other on the way
either.
`TouchTests.TwoBodiesInAnEmbraceAreTwo` measures it on 21 kisses and 23 hugs of all sizes (`HEARTH_REPORT=file` writes the numbers).

A held touch lasts as long as the sim has them at that very touch: another kind, a new stamp
or another person ends it (`Touch.Wanted`), and the next begins from where they stand, the old one's arms going as the new come.

Each role runs a little behind the other (`Late`) and has its own faces and eyes as it goes on (`Beats`, `Gaze`): one shuts
their eyes first, the other opens theirs first, one looks up while the other looks down.

Feet (`Puppet.Tread`): from the moment a touch begins until they walk off, each foot stays on the spot it was set down on and
turned as it was; when the body has gone too far from it, it is lifted and set down where it belongs, one at a time. In the
near ones (`Near`) both pairs of feet are set in the gaps between the other's, so no shoe is in another. A dance is the same
thing over a line that turns.

Whoever stands too near two at a touch steps back for them (`Touch.Room`) and watches them (`PeopleView.LookFor`).

The "flat" hand of the baked shapes had its fingers bent over at the knuckle; `HumanMorph.Straighten` lays them out.

    godot --path . res://scenes/Studio.tscn -- --shot=out.png --who=jonah,mira --view=talk --yaw=0 --cols=8 "--pair=hug,kiss,shove"
    godot --path game -- --script=game/scripts/touch.txt --new --day=7 --hour=11 --picture=low --max-people=4 --faces=mira,soren,jonah,tess --passers=off
    ... --script=game/scripts/holds.txt (each hold, filmed) · moods.txt (sad beside tired) · wedding.txt (two with six round them)

## Small children

`People/Little.cs` is how a two- to four-year-old moves: a wide rolling walk, hands and knees, a fall, sat with blocks, arms
up, a tantrum. `LittleOnes` decides which, within a few steps of the cot, over ground a ray finds clear; the sim still has
them by the cot. Crying starts the tantrum; whoever is near is reached up to; whoever has them carries them (the "pick
up" touch). A resident child with nothing on hops and plays aeroplanes (`at play` in the table), and walks with a bounce.

    godot --path . res://scenes/Studio.tscn -- --shot=out.png --who=ren@2 --view=talk --cols=9 "--motion=little toddle,little crawl,little tantrum"

## Mood at play distance

Posture and walk come first (`Animator.Posture`, `Animator.Gaits`): sorrow is folded in, the head bowed over clasped hands,
the arms kept near; the tired (`Weary`, by the lids) hang loose, the head sinks to one side and starts up, and they walk tipped
forward, reeling, the arms dangling; cheerful ones
spring, angry ones lead with the forehead. `Person.Afar` (0 at a talk's distance, 1 where a face is last drawn) turns the
face and the posture up with distance.

## Known faults

- Studio, seen once: `Bus error: 10` on 2026-12-30 at 13:00, commit `07bc357e` with the round's edits, command `--shot=a.png
  --who=mira,jonah,nia,hugo,tess@6 --spacing=1.2 --faces-sheet` at 600x600, before the first still (no picture). The crash report
  (`Godot-2026-12-30-130126.ips`) has the .NET runtime's background garbage collector running off the end of its own stack
  (`WKS::gc_heap::background_mark_simple1` from `Ref_TraceNormalRoots`), no frame of ours. The same command worked on the next run.
- The sim offers no hug, high five or cuddle of its own to choose: they come out of the offers there are.
- A touch does not look for walls or furniture between or behind the two.
- Couples do not hold hands as they walk.
- Cloth, sleeves and long hair do not feel the other body: an arm lies over the other's hair, and may go through a wide sleeve.
- The CPU mannequin draws open hands; only the engine closes them round things.
- Children do the grown acts at a grown counter, on tiptoe in all but name: there is no step for them.
