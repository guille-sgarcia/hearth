# Ash, after review

## Street windows

[Birch, Ash and Willow at 20:30 and 23:30](street-windows.jpg) — `766f492a` on the left. At 20:30 Ren and Maren are heading for bed, Mira is making a call and Jonah is watching television. By 23:30 everyone is asleep. The same panes go dark when the house is empty, as checked separately at Ash with seed 7. Porch lights and the actual room lights are unchanged.

The existing glass material takes an awake/empty signal per house, updated once a sim minute. Guests count. Occupied panes vary in warmth and strength across the façade, with curtain folds and a dimmer lower sash. On Birch's first window right of the door, the upper/lower samples at 20:30 went from RGB 219/199/172 and 218/197/169 to 173/114/58 and 145/88/41. At 23:30 they read 45/35/24 and 38/28/20. Samples are 19 × 21 pixels at (926,314) and (926,357) on the original 1440 × 810 PNGs. Glass still catches exterior light. No new textures, lights, draws or passes.

To reproduce, use Medium with `--new --seed=14 --hour=9.5 --sim-minutes=660 --shot-pace=0 --weather=clear --walls=up --hud=off --passers=off --faces=sculpt --frames=78 --at=-12.5,1.4 --yaw=-3.04 --pitch=0.105 --distance=8.1 --views='settle@10,1.4,0.1,3.08,0.1,8.4;ash@10,1.4,0.1,3.08,0.1,8.4;shift@-12.5,-10.5,0.1,0.09,0.1,8.4;willow@-12.5,-10.5,0.1,0.09,0.1,8.4' --shot=PATH.png`. Repeat with 840 minutes. The labels use the sim clock, not the season-adjusted solar hour.

## Interior light and rain

[Lamp and shower samples](tones-lamp.jpg) · [Ash and Birch windows](windows.jpg) · [Rain at two distances](near-rain.jpg)

The 6.2 m dark cheek measured **1.79:1 under the lamp and 1.91:1 in the shower**. A fresh `bb396ae4` baseline gave 1.57 and 1.82. The lamp box remained centred at (629,371): cheek luminance rose from .1595 to .1874 while the floor stayed at .0834 → .0828. The rain box followed the moving head from (639,382) to (630,382). Only the face's existing reflection of local lights was strengthened. The rain and dusk differences include live poses and weather; there is no new sky fill or skin colour.

The white disc was a direct specular highlight on the shared window pane. Changing only that shader's direct specular mode removed it. Godot still uses the original roughness and specular value for sky and probe reflections. This also removes direct sun glints on the panes. Lamps, shadows, glass transparency and window glow are unchanged.

| Window | Pixels with all channels ≥ 250, before → after |
| --- | ---: |
| Ash 12:00 | 1,592 → 0 |
| Ash 19:00 | 1,607 → 0 |
| Ash 21:00 | 1,608 → 0 |
| Birch 21:00 | 182 → 0 |

Window samples exclude the lampshade: Ash (671,255–792,460), Birch (690,145–760,230). Use `--bench-stops=pane-noon,pane-dusk,pane-night,pane-birch,ash-overhead-rain` with the Medium settings below. The rain check uses classic Ash from the furnished reference camera. Streaks stop growing in apparent size on approach, fade to half opacity at 2 m and vanish at 1.5 m. Rain is live, so the pictures show the effect, not matched drops.

Pixel cost versus `a10f10f2`: the walls changed constants only. The face multiply-add and multiply replace a larger palette dot and smoothstep now calculated once per material. Rain fades in the vertex shader and glass drops the direct highlight. No new texture samples, lights, draws or passes. This is a source comparison, not a new timing run.

## Cream plaster at `094a4221`

[Furnished Ash beside the references](furnished.jpg) · [Cream plaster and the kitchen](plaster.jpg)

`094a4221` changes three reflected-light colours, bare plaster and white enamel. No change to the lights, draw calls, passes, floor materials or people. The furnished pictures use a **temporary** merge with `swarm/furnish` at `95ff288f`. Ash now has Mist paint, curtains, parquet, checks and a relocated fridge. The cool paint is intentional; it takes the same light as cream plaster without inheriting its colour. The evening wall is less golden than the reference, especially by the kitchen windows.

The two references are from `sheets/light-target` at `98f13ad6`. Their camera was fitted from the four corners of the house: aim (10, 1.2, 8), yaw −2.9, pitch 1.02, distance 16, simulation residents. Captures: Medium, 1440 × 810, `--hud=off`, 60 settling and 12 sample frames. The classic kitchen uses the original play and conversation stops below.

| Daylight | Classic back wall RGB | Fridge / plaster | Washer / plaster | Furnished fridge / Mist |
| --- | --- | --- | --- | --- |
| 11:00 sun | 174,149,121 | 1.51 | 2.02 | 1.82 |
| 11:00 rain | 151,131,108 | 1.85 | 1.74 | 1.75 |

| Under lamps, red minus blue | Classic back / right | Furnished back / right |
| --- | --- | --- |
| 19:00 | +48 / +46 | +44 / +26 |
| 21:00 | +57 / +40 | +44 / +26 |
| 23:00 | +82 / +42 | +44 / +43 |

Classic daylight uses the boxes below. Evening conversation view: (108,205–200,353) and (1190,210–1280,300). Furnished daylight: fridge (766,503–793,532), back wall (750,183–790,222); lit walls at night (898,218–928,250) and (1041,348–1050,371). The 21:00 furnished back wall reads 164,154,120 by the lamp and 60,47,36 in the far corner. The classic 6.2 m dark cheek sample centred at (629,371) slipped from **1.70 to 1.58** against the brighter floor. No skin adjustment in this pass.

## Earlier comparisons at `c49569f2`

[Four hours at 6.2 m](ash.jpg) · [The same at 2.9 m](ash-talk.jpg) · [Kitchen at noon](kitchen.jpg) · [Lane](lane.jpg) · [Rain](rain.jpg) · [Lamplight](lamplight.jpg) · [Trouser cuts](cuts.jpg)

Left: the presentation from `d9810e20`. Right: `c49569f2`. The cuts sheet runs top to bottom. Same people, cameras, times and weather in each pair. The baseline includes the new camera stops and `--hud=off` fix: the town board used to sit outside the HUD. Poses, gaze and precipitation run live. Medium on `swarm/looks`, 1440 × 810, not the merged renderer or a speed comparison.

## Room

The window fill falls as cloud builds. In twilight the existing probes give a much smaller, warmer return, leaving the lamp pools and cool light at windows visible. Interior plaster is warmer and darker than white enamel. Opening the cutaway shortens the radius and increases the detail and strength of the existing occlusion pass. Closing it restores the outdoor settings. No additional lights, shadow maps or rendering passes.

| Play camera | Back wall mean RGB, before → after | Room mean linear luminance, before → after |
| --- | --- | --- |
| Rain 11:00 | 168,170,170 → 132,127,120 | .312 → .259 |
| Sun 11:00 | 181,174,168 → 153,144,135 | .426 → .410 |
| Dusk 19:00 | 165,158,174 → 121,108,114 | .248 → .172 |
| Night 23:00 | 130,108,101 → 99,75,60 | .174 → .157 |

The refrigerator door against plaster went from **1.27 to 1.95** in rain and **1.04 to 1.59** in sun. The washer top went from **1.24 to 1.95** and **1.55 to 2.25**. The 19:00 floor pool against the dimmer floor within the same room went from **1.61 to 1.81**. These are local measurements, not claims about every surface or the critic's exact sample locations.

Measured on the original PNGs, before resizing. Boxes in pixels from top left, right and bottom excluded: room (200,130–1240,660), plaster (360,105–433,182), fridge (836,241–874,286), washer (666,183–704,210), lamp pool (1002,526–1056,576), dim floor (465,607–519,657). Contrast = (lighter mean linear sRGB luminance + .05) / (darker + .05).

## People

[Facial samples at 6.2 m](tones.jpg). Same face, clothes and hair, `#3a2418` and `#f6d7c3`. Each 16 × 10 box follows the upper cheeks as the head moves. Background is the average of equal boxes 45 pixels either side. Live idles change the readings a little between runs.

| Face to background | Darkest, before → after | Lightest, before → after |
| --- | --- | --- |
| Evening | 2.52 → 2.83 | 3.64 → 3.65 |
| Lamplight | 1.46 → 1.70 | 2.54 → 2.58 |
| Rain | 1.56 → 1.89 | 3.08 → 3.23 |

A broad reflected highlight follows the light and cheek plane without being multiplied by the skin colour. The play rim takes its tint from the surface and fades away at portrait distance. Dark skin still has less contrast against the floor and road. No hair generator or hair shader edits. The trouser silhouette now bridges the hollow at the knee and drops from the shin axis instead of tracking the foot. The three cuts still share the same cloth and skinning system.

[First morning, draw 21](draw21.jpg) · [Draw 42](draw42.jpg). As in [round two](../second/README.md), only the looks are generated; the names, ages, households and activities are the classic lane's. Admission considers projected hair and garment shapes as well as palette, not just the primary shirt colour. Prints and pieces may recur, and a full lane can exhaust the available cuts. Native random looks favour natural shades. Newcomers now use separate streams for appearance and biography.

Cold trousers inherit the everyday cut, defaulting to straight. A coat no longer replaces the last ordinary outfit in rotation. The Everyday button removes it even in the cold and honours the player's lock. Commute and snow history use the lane's fair-start rule, including fractional day one. The actual trip decision was already using world weather. No golden files or save format changes.

## Repeat

Use the [original command](../README.md#reproduce) with `--hud=off --bench-frames=60,12` and separate output directories. Stops:

- `ash-rain,ash-sun,ash-dusk,ash-night,ash-rain-talk,ash-sun-talk,ash-dusk-talk,ash-night-talk,kitchen,kitchen-talk,twelve,day-talk,shower,shower-talk,lamp,lamp-talk`
- `dusk,shower,lamp` with `--bench-tones`
- `morning` with `--bench-cast=21` or `--bench-cast=42`

For the legs use `res://scenes/Studio.tscn` at 1920 × 960, `--faces=sculpt --row=cuts --view=front --light=sun --spacing=0.8 --frames=6 --shot=PATH`. One discarded Studio trial stalled after saving; the final one exited normally. Both game builds logged the existing light-unpairing and texture warnings on shutdown.
