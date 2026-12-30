# The first morning

[Classic](classic.jpg) · [Draw 21](draw21.jpg) · [Draw 42](draw42.jpg)

The camera visits the nine residents at their actual first-morning positions. No one was moved, lined up, turned or posed for these sheets. The classic lane uses `Worlds.CreateLane` without look edits. For the other two, `--bench-cast` draws nine complete looks before the session starts, with `LookRandom.RandomLook` and `PlayWardrobe.Arriving`. The names, homes, ages and actions are still the classic ones. This tests the shared wardrobe, not the separate story generator; `swarm/story` was not merged.

The classic outfits are ordinary editable pieces. Mira has waves, a marigold cardigan and slim jeans; Jonah a side part and a striped tee; Adele a bun, plum collar and skirt; Ren a crop and star hoodie; Nia a ponytail, blue hoodie and work boots; Soren a fade and orchard green cardigan; Maren long hair and a kiln-red knit; Tess curls and a dotted green dress; Hugo a bare head, oat knit and wider jeans.

Each has sleep, party and formal options. Below 8 °C, everyday redressing selects **Cold days**, a knit with trousers and boots. A player's explicit choice still wins. Newcomers, cousins and children entering the lane go through `Lodging.NewPerson`. The clash check compares first everyday top colours, including dresses, at admission; it doesn't police later edits or uniforms.

No golden files or save schema changed. `CreateWorld` remains the base simulation replay. V1 migration keeps the original generated catalogue for filling missing occasions, as does the `look-modules.json` TypeScript comparison. Native catalogue tests cover the two extra hair choices, trouser cuts, new random palettes, cold rotation, admission up to a full lane and save round trips.

## Ash House

[The four light comparisons](ash.jpg) use the same six people and camera throughout. Left: original plaster, boards and indirect light. Right: new room treatment. Both use the second-pass people and have the ceiling fixtures off by day. These are the 1440 × 810 Medium settings on `swarm/looks` (1×), **not** the full `swarm/ship` renderer. The bench overrides the scene's time and weather, not the little simulation calendar in the corner.

The sun still casts the window shadows. Existing room probes supply diffuse light according to window area per square metre of floor, cloud and solar altitude. No extra lights, shadow maps or probe captures. Plaster is less yellow. House floors use staggered boards with a two-millimetre joint filtered to its coverage of the pixel, and small differences in grain, colour and roughness.

New lanes opt into a fair day one in `Worlds.CreateLane`. Clear and cloudy spells stay as drawn; worse weather becomes cloud. The optional `FairStart` marker survives a save; missing means use the old weather, even on day one. Day two goes straight back to the original seed, day and three-hour block. It can rain then, but rain isn't forced. The regression test starts with a seed that used to rain at 11:00 on both days.

| Ash | Mean RGB before → after | Frame p50 (ms) | Draws |
| --- | --- | --- | --- |
| Rain 11:00 | 125,105,86 → 159,144,127 | 25.04 → 20.66 | 169 → 166 |
| Sun 11:00 | 176,151,122 → 187,165,140 | 19.44 → 16.99 | 165 → 166 |
| Dusk 19:00 | 125,93,80 → 152,124,118 | 23.36 → 19.07 | 165 → 164 |
| Night 23:00 | 124,91,76 → 130,101,90 | 25.95 → 21.64 | 164 → 163 |

RGB is the original screenshot crop (200,130)–(1240,660), which excludes the HUD. No channel reached 253 in that crop. These short 90-frame samples had severe outliers (worst after: 511 ms at 11:00 in sun); the medians aren't evidence of a GPU speedup.

## Matched pictures

[Noon](day.jpg) · [Evening](evening.jpg) · [Rain](rain.jpg) · [Kitchen](kitchen.jpg) · [Lamplight](lamplight.jpg) · [Twelve walking](walking.jpg)

Left: `3bb0e3ea`. Right: this pass. Top: 6.2 m, 50° down. Bottom: 2.9 m. These comparisons use the staged cast from the first pass (ages 6–72), with live idles, gaze and weather. [All twelve hairstyles](hair.jpg) show overhead and side masks with a narrow lens, then the portrait. [Trouser cuts](legs.jpg) compare slim, straight and wide on both frames. All new geometry and patterns are procedural; no external assets.

[Skin contrast](tones.jpg): the two figures use the same portrait, bun and clothes with `#3a2418` and `#f6d7c3` skin. Each outlined sample is 16 × 10 original pixels. Take mean linear sRGB luminance in the centre box and the mean of both flanking background boxes, then divide the higher plus 0.05 by the lower plus 0.05. The enlarged crops show where the samples fall; individual poses and eye directions vary. This compares local visibility, not skin albedo or average room brightness.

Darkest / lightest: evening **2.58 / 3.69**, lamplight **1.48 / 2.57**, rain **1.56 / 3.29**, all to one. The darker face still separates less from a warm floor or wet road. The short crop and part now have different tops, but buzz and bald still need colour to tell apart at this angle. The bob still has a heavy fringe.

## Twelve on the road

Apple M4, debug build, Metal, 1440 × 810, passers off, 80 frames to settle. [All trials](frames.csv) include the hitches. `pre` is the first pass, `post` the new people, `last` the shadow trial, `speed` the lighter pieces, `room` the room trial and `verify` the final picture. Before: median of three 240-frame runs. After: one continuous 720-frame run per setting. The runs were at different times on the shared Mac; GPU times were unavailable.

| Picture | Frame p50 ms | Frame p99 ms | Draws | Visible triangles | Shadow triangles |
| --- | --- | --- | --- | --- | --- |
| Low | 10.67 → 16.77 | 27.97 → 132.76 | 266 → 260 | 267,893 → 238,148 | 231,890 → 204,970 |
| Medium | 20.08 → 25.28 | 60.47 → 128.93 | 267 → 263 | 396,775 → 352,876 | 869,955 → 686,225 |

The 41 ms Medium p99 and 5% median budgets were **not met**. Earlier/lighter clothing and shadow cuts reduced geometry, not reliably wall time. All 32 traces had flat pipeline counts, texture and buffer memory and completed builds. The worst four frames on both final runs had unchanged draw and triangle counts and no measured GC pause. The 418 ms Low frame spent 405 ms in render setup, while a 273 ms frame spent 267 ms inside the script bracket. These are elapsed times, not processor time. That variability cuts across stages; no evidence here ties the spikes to distance swaps, late compiles or new textures. It needs a controlled machine and a CPU/GPU timeline to resolve. Both sides logged the existing light-unpairing error at shutdown.

## Reproduce

Use the [first pass command](../README.md#reproduce) with a separate output folder per run. For the three first mornings, replace the stops with `--bench-stops=morning`, once alone and once each with `--bench-cast=21` and `--bench-cast=42`. For motion use `--bench-stops=walking`. For the contrast pair use `--bench-tones --bench-stops=dusk,shower,lamp`. For frame traces use `--bench-trace --bench-stops=twelve --bench-frames=80,240` at Low and Medium. `--looks=original` is not the baseline for this round.

For Ash use `--bench-stops=ash-rain,ash-sun,ash-dusk,ash-night --bench-frames=90,90 --picture=medium`.
