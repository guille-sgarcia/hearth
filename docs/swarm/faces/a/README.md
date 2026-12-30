# Faces, maker A: sculpted heads (`--faces=sculpt`)

`sheet.jpg` is the test: current beside new, same light and camera. The other pictures are working renders.

## How it is made
- **Source.** MakeHuman's base head (CC0) with *none* of the generated look's piles of targets on it: alone it is a better face than what they made of it. Everything over it is Hearth's own, written in `game/tools/faces/sculpt.py` (numpy and scipy; no Blender, no other source).
- **Tools.** Proportions as smooth curves down the face (breadth, heights, profile); soft brushes for single features; eyes enlarged with the ball drawn *back*, so its front stays where it was and the lids are refitted to it; skin solved as one sheet (bi-Laplacian) wherever parts were moved; and, for the child, cheeks and chin laid on round volumes run together.
- **Shapes** in `game/people/heads.bin` (1.5 MB): a woman, a man, a small child, the smile, and one character for each of the nine residents. Deltas on the base's welded vertices: order, weights, UVs and triangle count are unchanged.
- **In the game** (`People/Form/Sculpt.cs`): laid under the sliders, which all still work. The blink is solved on each person's own eyes and lids.
- **Paint.** No fixed shadows, no pigment noise, no engraved folds: only blood in the cheeks, nose and chin. Lash line down to the ball, a wider pupil shaded by the lid, white teeth in a parted smile, no smile added at rest.
- **Hair.** The hairline turns the forehead's corner softly and rises from the skin slowly; the fringe is whole; no stray loops.

## See it
    python3 game/tools/faces/sculpt.py --them --export     # clay sheet, and heads.bin
    godot --path game res://scenes/Studio.tscn -- --shot=out.png --who=mira,jonah,nia,hugo,tess@6 --faces=sculpt --spacing=1.2 --faces-sheet
