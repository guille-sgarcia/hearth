# Faces, round D: smiles, embraces, hairlines

Before (left, `7e0e67fc`) and after (right): `residents.jpg`, `made-up.jpg`, `family.jpg` (at rest, then smiling), `hug-kiss.jpg`,
`game-near.jpg`, `game-talk.jpg`, `game-play.jpg`. After only: `smiles-three-quarter-side.jpg` (the residents' smiles at three
quarters and from the side), `hair.jpg` (ten styles from four sides: bob, buzz, locs, curls, long; crop, side part, coils, waves,
pony), `hug-child.jpg`. `embrace-depths.txt`: how deep heads, hands and trunks are in each other over 21 kisses and 23 hugs, held and on the way in. `hug-kiss-moments.jpg`: the approach too.

    python3 game/tools/faces/sculpt.py --export
    godot --path game res://scenes/Studio.tscn -- --shot=out.png --who=mira,jonah,nia,hugo,tess@6 --spacing=1.2 --faces-sheet
    ... --who=nia --spacing=1.6 "--variants=hair:bob;hair:buzz;..." --faces-sheet · --who=hugo,tess@7 --view=talk --yaw=0.5 --cols=5 --pair=hug
    godot --path game -- --script=game/scripts/embrace.txt --new --hud=off ... · faces.txt
    HEARTH_REPORT=depths.txt dotnet test game/tests --filter TwoBodiesInAnEmbraceAreTwo
