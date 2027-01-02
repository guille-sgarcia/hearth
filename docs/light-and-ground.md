# Light, sky, ground and materials of the lane

What draws the street's look since this round. New files are in `game/src/View/Look/`; the vertex maths is in `game/core/View/Creases.cs`.

## What it does

- **Hard edges back (`Creases`, `CrispMeshes`).** The lane file's boxes share each corner's normal between three faces, so flat walls, sills and slabs were lit as swollen shapes and read as metal, and gables went black. As the lane loads, each mesh is split wherever its faces turn more than 14 degrees (walls and roofs) or 46 degrees (the rest) apart. Leaves are left soft.
- **Colours as picked.** The file's plain colours were screen colours written down as linear light, so everything was pale. `LaneMaterials` reads them as picked (`SrgbToLinear` once, for materials without a texture).
- **Finishes (`Finish`, `FinishShader`).** Clapboard, upright boards, clay tile, slate, plaster, brick, pavement slabs, flagstones, mown grass and painted room walls are worked out in the shader from the point's place in the world. The finish rides on the vertices (`CUSTOM1.b`), so `LanePaint` still draws them all in one batch per structure. The 28 siding and roof textures are only read once, for their colour. Each line is drawn as the share of the pixel it covers, so nothing shimmers far away. The same shader with uniforms in place of vertex data (`LanePaint.Lone`) is on the lane's own nodes, for when a batch stands aside.
- **One glass (`WindowGlass`).** All panes share a material: dark and clear by day, sky at a slant, lit rooms at night in different warm shades, some curtained, some dark.
- **The land (`Land`).** One mesh and one material for the ground: the road (wheel runs, patches, cracks, gutters, worn dashes, puddles in rain), the green's flags and front paths, grass, then fields, hedges and wooded hills, and a beach and the sea past the street's end. The file's `ground` and `field` sheets stay for collision and footstep sounds only. It takes snow itself, so it needs no second pass: thin and grey along the wheel runs and down the middle of the paths, white between them and at the gutters, evening out with distance; far off the drifts are read at two scales and angles, so they do not repeat.
- **Grass near the eye (`Tufts`).** One draw call of small tufts round the camera on High (15 m) and Medium (8 m), none on Low or from higher than 11 m.
- **The sky and the hour (`SkyLight`, `LaneSky`, `Atmosphere`).** One table keyed on the sun's height gives the sky's colours, the sun's colour and strength, clouds, haze and exposure; a weather greys it. The haze takes the horizon's own colour, so the hills and sea go into it. The drawn sun leans off the vertical so walls catch light at noon; its rising and setting are still the sim's.
- **Gable ends.** Most are the end faces of a roof's own mesh, so they were tiled and dark; upright faces of a roof are now painted boards. Ash House's are real shingles and stay.
- **The shade is not blue.** The sky's light pass (`AT_CUBEMAP_PASS` in `LaneSky`) gives a paler, warmer light than the sky one sees. Lit by the full blue, every wall out of the sun and every room with its roof off went the colour of ice. `InteriorProbes` give reflections only: asked for a room's light too, a probe drawn with the roof cut away lit every table top with open sky.
- **Room for twenty.** Every house and workplace with a floor plan takes one reflection probe, and `reflection_count` in `project.godot` holds 20 for the whole lane. With more in view at once than it holds, the renderer stops and the game with it; `InteriorProbes` therefore makes no more than that and warns. A new building needs no probe of its own, and none is added inside one. When the lane has more than twenty such buildings, raise the number first.
- **Rooms.** Wall paint is warmed and taken down from near white, a shade deeper toward the floor. The open house's panes are dark seen from inside at night (`WindowGlass.Open`).
- **No rain in an open room (`RainShelter`).** Drops stopped by the shelter box over a house splashed at its wall tops; with the roof cut away that was white dots in mid-air over the room, as only the drops, not the splashes, were tested for shelter. Drops, splashes and flakes now share one rule: none under a roof, none over the open house, and none between the eye and its floor.
- **Snow on leaves.** `LanePaint`'s leaf shaders whiten what of a tree or a bush faces the sky.
- **Fog and storm.** The haze by distance does the hiding and takes the hills and the sky's foot into one colour. The mist that light shines through is thin: laid on thick, it went to slate far off under a white sky, as only the lamps and the sun light it.
- **Shadows on Low.** One undivided map for the sun. Halved between near and far, the 2048 atlas gave texels so coarse that shadows had teeth, and with the bias they needed the sun got in under worktops and along the foot of the walls as rows of dashes.
- **The noise (`Grain`).** One 256-pixel, four-channel texture made in code; every shader above reads it.

## Looking at it

`scenes/LookPreview.tscn` is the lane with nobody on it:

```bash
godot --path . res://scenes/LookPreview.tscn -- --out=/abs/look [--views="NAME@HOUR,SKY,X,Z,Y,YAW,PITCH,DISTANCE;..."] \
  [--picture=low|medium|high] [--scale=0.7] [--frames=40] [--snow=0..1] [--year=0..1] [--in=X,Z] [--batches=off]
```

It prints each still's draw calls and triangles.

`--picture=` and a sky such as `rain-sun`, `rain-shadow`, `rain-ssao` or `rain-sdfgi` leave one thing out, to find what a fault comes from. Give each still at least 12 frames: the sky's light takes about nine to come through, and with 8 a night still was lit by the noon before it.

## What it costs

Full game, High, 1280x720, against `game/bench/now.json` (counts; the times there and here are a loaded software renderer's and say nothing about a graphics card):

| stop | draws | triangles | shadow draws | shadow triangles | video memory |
|---|---|---|---|---|---|
| street, before | 440 | 253,923 | 196 | 313,551 | 1704 MB |
| street, now | 423 | 271,661 | 200 | 350,031 | 1843 MB |
| ash, before | 152 | 156,989 | 368 | 1,003,930 | 1776 MB |
| ash, now | not measured | | | | |

The Ash House stop ran out of time twice while the people were being cut. The lane alone there, with nobody in it (`LookPreview`, High): 72 draws, 75,932 triangles, 129 shadow draws.

The people changed between the two as well, so not all of the difference is the lane's. The lane alone (`LookPreview`, noon view): 201 draws and 113,452 triangles with 4 cascades on High, 201 and 105,624 on Medium, 201 and 92,198 on Low.

### What each piece costs

`--cost=full,plain,land,... --lean --rounds=N` (`LookCost`) draws one view over and over with one piece at a time left out, in another order each round. `plain` is the baseline: flat ground, no finishes, a two-colour sky, plain glass, no tufts. Read each run against its own `plain`: this is a shared software renderer, and the same frame took twice as long from one run to the next. Figures are the 20th percentile of GPU ms at 640x360 with the screen effects off, "before" being the first version of these shaders and "now" the lean one.

| view, preset | before: whole / plain | now: whole / plain | samples of each, before / now |
|---|---|---|---|
| street, High | 415 / 352 = 1.18 | 417 / 398 = 1.05 | 36 / 36 |
| rain, High | 689 / 583 = 1.18 | 676 / 649 = 1.04 | 28 / 30 |
| street, Medium | 426 / 397 = 1.07 | 310 / 299 = 1.04 | 54 / 72 |
| street, Low | 819 / 726 = 1.13 (rough) | 194 / 189 = 1.03 | 12 / 64 |

What leaving one piece out saves, in ms, before and now: the land 62 and 0 (street, High), 30 and 46 (rain, High), 15 and 6 (Medium); the finishes 14 and 9, 14 and 40, 12 and 11; the sky -11 and 3 (street, High), -8 and 8 (Medium); the tufts 18 and 20 (High); puddles -6 and 60. Differences under some 20 ms, and the rain column, are within the noise: only the totals and the land's drop on the street are sure.

What made it leaner: grass, paving and road each work only where they are; fine detail is skipped, not just faded, past where it shows; the bump is one read of a baked slope in place of four; one mip is worked out by hand in place of 16x anisotropic reads; clouds are drawn at half width and height.

## What is weak

- The cost has only been timed on a software renderer, never on a graphics card.
- The video memory's rise has not been split between the lane and the people.
- Low's shadow edges are finer than they were but still stepped close to, and a few dashes are left under the worktop.
- The trees and bushes are still smooth balls and now stand out against the ground (not this area's).
- The fields' edges are hard and a little like a map from high up.
- The line of the eaves' shadow on lapped boards is ragged at night at a low render scale.
- A roof of clay tile a long way off shows faint moire at a low render scale.
