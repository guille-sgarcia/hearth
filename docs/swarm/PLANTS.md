# Plants and small wildlife on the lane

What grows on Cinder Lane, and what lives in it. The rules are in `game/core/View/Flora/` (no engine, tested by `game/tests/View/FloraTests.cs`); the drawing is in `game/src/View/Flora/`.

## What is there

- **Trees (`TreeMaker`).** Linden, maple, birch, oak, cherry and fir, each grown from a seed: a trunk, limbs out to the kind's own outline, twigs, a few dozen sprays, and leaf cards about each spray. They stand where the lane file's trees stand. Those (`tree_*`, `*_shrub_*` and the `hedge` fences) stay in the tree for picking and collision and are only not drawn (`Layers = 0`). A few copses stand in the fields past the walkable ground, clear of the road's bends and the shore.
- **Bushes and hedges.** Box, hydrangea and a loose flowering bush. The green picket fences are drawn as clipped hedges, as long as the sim's hedge walls.
- **Flowers.** Beds under the front windows, along the hedges and down the sides; rings round the street trees; long grass at lamps and walls and wild at the edges. The short grass near the eye is `Tufts`, not this.
- **Climbers.** Ivy and roses on eleven house walls, clear of the windows. Each hangs on its wall's own node, so it comes down with it.
- **Creatures (`Critters`, `BirdFlock`).** Birds sit on lanterns, ridges, hedges and grass and go up when someone comes within about three metres. Butterflies on fair warm days, fireflies on summer nights, leaves coming down and lying in autumn.

## How it is drawn

- **Two texture sheets drawn in code (`LeafSheet`)**, with no colour in them: light, which leaf, petal or wood, and the cut-out. Their smaller levels keep as much leaf as the full one, or crowns thin to nothing down the street.
- **One shader for all that is leafy (`FloraShaders.Leaf`).** The kind is on the vertices and picks colours and time of year from tables (`FloraPalette`), so a year going by changes numbers only: leaves come out, turn spray by spray and drop to bare twigs; cherry blossoms; snow lies on what faces up. Leaves are lit as a mass (normals bent out from the crown) and let light through.
- **Leaves never hide the person.** Crowns are thinned out near the eye and in a tube from the eye to whoever is played. Shadows are not thinned.
- **Three distances.** Trees in full (bark apart), lighter, and far, the last two one surface each. A house's bushes and hedges are one mesh. Shadows are always the lighter copy's, and end at 62 m for trees and 38 m for bushes. `FloraDetail` has the distances and the share of flowers for each picture preset.
- It is grown on worker threads as the lane loads and stood a few milliseconds a frame. Stills and the bench wait for `FloraView.Done`.

## Looking at it

```bash
# The plants alone on a lawn: seconds, not minutes
godot --path . res://scenes/FloraPreview.tscn -- --out=/abs/x --years=0.06,0.3,0.62,0.88 [--tier=0..2] [--snow=1] [--hour=12] [--sheets]
# On the lane (add --flora=off for the lane file's own plants)
godot --path . res://scenes/LookPreview.tscn -- --out=/abs/x --year=0.62
```

`--flora=off` works on the full game too (for the bench), and `--flora=birds` prints where the birds first sit.

## What it costs

Full game, `--bench-stops=street`, High, the same build with and without (`game/bench/plants-off-25dec.json`, `game/bench/plants-25dec.json`):

| street | draws | triangles | shadow draws | shadow triangles | video memory |
|---|---|---|---|---|---|
| `--flora=off` | 405 | 195,423 | 97 | 253,206 | 1,169 MB |
| plants | 424 | 225,814 | 119 | 218,924 | 1,212 MB |

The far firs were filled out after that run, which adds a few thousand triangles. Shadows cost less because the lighter copies cast them, and bushes only near by.

## What is weak

- Not timed on a graphics card. Leaves are cut-out cards, so what they cost is overdraw close to a crown, and that is not in the counts.
- Close to, some cards are seen edge on and look like streaks, and leaves near the eye thin out as a dot pattern.
- The change from one copy of a tree to the next is a jump, not a fade.
- The far firs are plain tiers. Long grass is sparse in the back fields.
- The flowers in the lane file's pots are still its own round ones, and bloom in snow.
- Street trees are taller than the ones they replace. A house's climber can come close about a window.
- How the birds go up, and butterflies on the lane, have been tested as rules and seen in stills only, never watched moving.
