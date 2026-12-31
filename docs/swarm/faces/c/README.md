# Faces, round C: the sculpted heads are everyone's

There is no switch any more: `--faces=sculpt` and `--looks=original` are gone, with the generated faces they compared against.

| Picture | What |
|---|---|
| `residents.jpg` | Mira, Jonah, Nia, Hugo and a girl of six; Adele, Ren, Soren, Maren and Tess. At rest, then smiling |
| `three-quarter.jpg` | The first five at three quarters |
| `made-up.jpg` | Twelve people as the creator's dice make them, at rest and smiling |
| `family.jpg` | Two made-up parents, their daughter of seven and son of thirteen |
| `ages.jpg` | Mira at 2, 4, 8 and 13, Hugo at 3 and 10; then Hugo and Maren from their prime to very old |
| `beards-glasses-jewellery.jpg` | What is worn on a face |
| `speech-and-blink.jpg` | Eight moments of Mira talking, the last a blink |
| `expressions.jpg` | Asleep, sad, angry, flirty, tired, cheerful |
| `sliders.jpg` | Every face slider at both its ends, in clay (woman, man) |
| `game-near.jpg`, `game-talk.jpg`, `game-play.jpg` | The running game, close, at talking distance and from the play camera |
| `game-hug-kiss.jpg` | A hug and a kiss from both sides |

## Make them

    python3 game/tools/faces/sculpt.py --export
    godot --path game res://scenes/Studio.tscn -- --shot=out.png --who=mira,jonah,nia,hugo,tess@6 --spacing=1.2 --faces-sheet
    ... --made=12 --spacing=1.2 --faces-sheet · --family=3 --spacing=1.2 --faces-sheet
    dotnet run --project game/tools/motion -- faces --of=sliders|ages|mixed --out=clay.png      # no engine
    godot --path game -- --script=game/scripts/faces.txt ... (in the running game) · style.txt (the setting moved in play)
