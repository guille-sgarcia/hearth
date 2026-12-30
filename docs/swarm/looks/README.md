# Reading the lane

(Since then the sculpted heads and this look are the only ones: `--faces=sculpt`, `--looks=original` and `--head=N` below no longer do anything.) All the game pairs use `--faces=sculpt`. Left: the original presentation (`--looks=original`). Right: the new one. Top: 6.2 m, 50° down. Bottom: 2.9 m, just above eye level. Same cast, garments, colours, camera and weather within each pair; live idles, gaze and rain are not frame-synchronised. These are Medium, 1440 × 810, not retouched. No room lights, world materials or exposure settings changed.

[Noon](day.jpg) · [Evening](evening.jpg) · [Rain](rain.jpg) · [Ash kitchen](kitchen.jpg) · [After dark](lamplight.jpg)

There are twelve people on the lane, ages 6–72. The closer views and kitchen fit six at a time; evening shows the other six. The bench stages render snapshots, not saved people. In the creator, the twelve new everyday presets use existing clothes, colour slots and prints. Existing saves keep their own outfits. The saved `tie` choice now pins the hair up in a bun.

## Shape decisions

- [Head trials](sizes.jpg): 100%, 106%, 112% of the sculpt head, not percentages of a real skull. 106% buys a little more face without the short-neck look of the bottom row. Compare with `--head=100` and `--head=112`.
- [Silhouettes](hair.jpg): the same ten choices seen from above and in profile, with a close colour view. The silhouettes are black masks of Studio renders on a chroma background. A narrow lens enlarges the 6.2 m views for outline inspection; see the lane for actual screen size.
- [Contact checks](contacts.jpg): cap and glasses, weight slider and carrying, a hug, sitting on the bed and getting under the duvet. These are spot checks, not an exhaustive sweep of slider combinations.

## Twelve people, noon, 6.2 m

Apple M4, Metal Forward+, Godot 4.7.2 .NET debug build, 1440 × 810. Three pairs per setting, reversing the order for the middle pair. Values below are medians of the three runs, not a single best frame. Draws and triangles are the main view; shadow draws are separate.

| Picture | Frame p50, ms | Change | Draws | Triangles | Shadow draws | Frame p99, ms |
| --- | --- | ---: | --- | --- | --- | --- |
| Low (0.75×) | 10.68 → 10.40 | −2.6% | 264 → 268 | 269,125 → 269,717 | 89 → 95 | 19.23 → 15.05 |
| Medium (1×) | 20.64 → 20.15 | −2.4% | 267 → 267 | 398,745 → 396,775 | 184 → 184 | 41.06 → 58.38 |

The initial Low median regressed 7.45%. The final version fades microscopic weave to its average mip and omits fine strands in the middle distance cut. Both final **medians** are within the 5% budget. Do not infer a reliable speedup or consistent tail latency: Medium's p99 got worse and individual runs varied substantially on this shared machine. The bench returned zero GPU timings, so these are wall times.

| Setting | Three p50s (ms) | Three p99s (ms) |
| --- | --- | --- |
| Low before | 10.37, 11.18, 10.68 | 16.39, 246.51, 19.23 |
| Low after | 10.68, 10.03, 10.40 | 16.23, 15.05, 12.33 |
| Medium before | 20.24, 21.95, 20.64 | 41.06, 125.02, 36.95 |
| Medium after | 22.53, 20.15, 19.46 | 155.40, 48.82, 58.38 |

Summing the Studio hair and lock meshes across all ten choices at full detail gives 392,276 → 385,195 triangles (−1.8%). Both benchmark variants logged `indexing did not unpair geometries from light` and seven leaked texture RIDs at shutdown.

Full test run: 1,418 passed, 0 failed, 0 skipped. The added tests project all twelve outfits through the catalogue on both frames, check youth substitutions, check the bun at all four distance levels and load `save-seed7-6h.json` to shape its people with sculpt enabled. No save migration.

## What still looks cheap

At 50° the costume often identifies the person before the face does. The bun, pony and curls separate clearly; the crop, quiff and buzz are less distinct looking straight down, and the long centre part still has a hard edge. The child’s bob reads as a solid shape. The sweater yokes and prints carry further than the folds; buttons are flat, trousers still look stiff, and dark hair gets lost in the trees' evening shadow.

## Reproduce

Use a built, imported game and an empty output directory. For the other side of the comparison, add `--looks=original` and use a separate directory. Run one game at a time under the machine's heavy-work lock.

```sh
"$GODOT" --path game --resolution 1440x810 -- \
  --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off \
  --picture=medium --bench="$OUT/results.json" --bench-shots="$OUT" \
  --bench-stops=twelve,day-talk,dusk,dusk-talk,shower,shower-talk,kitchen,kitchen-talk,lamp,lamp-talk \
  --bench-frames=26,7
```

For timings, replace the stops with `--bench-stops=twelve`, use `--bench-frames=80,240` and run both `--picture=low` and `--picture=medium`. The short picture runs are **not** timing samples. For the hair sheet use `res://scenes/Studio.tscn` at 480 × 480 with `--faces=sculpt --row=hair --groom --spacing=4 --light=sun --frames=5 --stages --shot="$OUT/hair.png"`.

All new shapes, print motifs and shading are procedural. No new external art or licences.
