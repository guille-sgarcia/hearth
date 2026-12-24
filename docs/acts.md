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
| Grill | the same | turns the food, waves smoke away |
| Eat at a table | hands on the lap, a bite now and then | fork to plate to mouth, a hand on the table |
| Eat standing, fridge snack | stood idle or hands level | plate on the palm and a fork; a bowl from the fridge |
| Wash, brush teeth | hands level | rubs hands, splashes the face; brushes, leans and spits |
| Shower, bath | hands level; hands on the lap | washes hair and arms, face to the water; lies back |
| Laundry, bed, rug | hands level | loads, folds, smooths the sheet, shakes the rug |
| Water plants | hands level | a can that tips and pours |
| Read, browse | one arm out with a book | both hands to a book tipped to the face, turns pages; a hand along the shelf |
| Desk: work, computer, write, study | hands on the lap | types, moves a mouse, writes, pores over a page |
| Lamp | sat down in the air to switch it | stands and reaches for the switch |
| Television | hands on the lap | leans back; laughs, gasps, points, yawns |
| Telephone, music, dance | stood idle | phone to the ear; nods and sways; steps and swings |
| Relax, cuddle, brood, cry | hands on the lap | leans back, leans close, chin on hand, face in hands |
| A shift, a market, music, a fire, planting, a picnic | hands level or idle | sorts and writes; looks over; claps; warms hands; digs; sips |
| Baby in arms, changing | idle; hands level | rocks from foot to foot; works at the cot |
| Talk, by topic | five gestures | twelve: a whisper for gossip, a flick of hair for flirting, counting off work |
| Talk, by how it lands | nod, tilt, rub neck | laughs doubled up, bashful, fidgets, recoils |
| A row | friendly gestures | the speaker squares up and jabs a finger, the other folds their arms |
| Nothing on | one idle, four stances | ten moods, three natures, the cold and the heat, standing and seated |

`sweep`, `exercise` and `strum` have clips and acts but nothing in the sim asks for them yet, and `strum` has no guitar.

## Looking at them

    dotnet run -c Release --project tools/motion -- sheet --looks=jeans "--motions=act cook;do stir;shot taste" --cols=8 --out=x.png
    dotnet run -c Release --project tools/motion -- contact --looks=jeans "--motions=stir;chop"
    godot --path . res://scenes/Studio.tscn -- --shot=out.png "--motion=act cook;act read" --cols=8

`act ID` is an act as it plays, `do CLIP` one of its loops alone, `shot CLIP` a gesture; `list` names them all.

`do CLIP+GESTURE` films a gesture over a loop (`do fork and plate+fork bite`). `tips` prints where the working ends of the spoon,
knife, pen, fork, brush and cup go. In the Studio `--emotions=act-focus,act-laugh` shows the faces of the acts.

## Rules worth knowing

- A thing in the fist is placed by the body's own rest arm, so its end lands on the same place on every build. Draw a clip that
  brings a thing to the mouth with `With(t, end, x, y, z, hold)`: it takes the place of the thing's end, not of the wrist.
- `Acts.Fits` keeps an aside from being played with the wrong thing in hand: nobody tastes from a knife.
- Someone short at a grown counter stands up to it instead of bending into it (`Posing.StandUpTo`).
- The feet of anyone standing stay put under the idle's sway (`Posing.Over`); before, both slid with the hips by up to 18 mm.
- The faces set the eyelids and how restless the gaze is (`Lids`, `Saccades`), over the mood's.

## Known faults

- Nobody touches anybody: a hand held out to comfort stops in the air, and there is no hug. The two would have to be moved to fit.
- Focus and a small smile hardly show at play distance; the body has to say it.
- The CPU mannequin draws open hands; only the engine closes them round things.
- Children do the grown acts at a grown counter, on tiptoe in all but name: there is no step for them.
