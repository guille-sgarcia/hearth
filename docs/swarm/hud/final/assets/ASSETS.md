# HUD assets

PNGs are drawn at **2 pixels per HUD unit** (hoops 4, scenes 5.12), so they stay sharp up to 4K. Greyscale pieces are tinted with `modulate`. An `.svg` of the same name exists where the list says so.

Godot draws nine-patch margins 1:1 in texture pixels. To draw a 2x texture at unit size, set the `StyleBoxTexture` texture margins to the **px** column and draw it at half scale: `DrawSetTransform(Vector2.Zero, 0, new Vector2(.5f, .5f)); DrawStyleBox(box, new Rect2(Vector2.Zero, Size * 2));`. "Tile fit" is `AXIS_STRETCH_MODE_TILE_FIT` on both axes. Import with mipmaps on and lossless compression; set texture repeat on for everything in `thread/` and `marks/hatch`.

| File | Pixels | Units | Margins l, t, r, b (px) | Tint | Use | SVG |
|---|---|---|---|---|---|---|
| `cloth/label_weave.png` | 104 x 96 | 52 x 48 | 28, 12, 28, 12 | wool | tile fit both ways |  |
| `cloth/label_hem.png` | 104 x 96 | 52 x 48 | 28, 12, 28, 12 | cream 80 % on wool; #8a5a3a 80 % on undyed and butter | tile fit |  |
| `cloth/label_warn_hem.png` | 104 x 96 | 52 x 48 | 28, 12, 28, 12 | ink | tile fit; replaces label_hem on warnings |  |
| `cloth/cut_edge.png` | 116 x 116 | 58 x 58 | 34, 34, 34, 34 | #cbb39b | tile fit; over a flat #2a1820 at 94 %. "Not now" and captions |  |
| `cloth/linen.png` | 232 x 232 | 116 x 116 | 64, 64, 64, 64 | linen #f2e4ca, board #dcc8a2, or any felt | tile fit; centre is 4 pinked teeth of 13 |  |
| `cloth/linen_seam.png` | 232 x 232 | 116 x 116 | 64, 64, 64, 64 | #b98f62 | tile fit; over linen |  |
| `cloth/shadow_label.png` | 96 x 96 | 48 x 48 | 40, 40, 40, 40 | none | stretch; draw 10 out on every side, 6 down, plus a flat #12060c 53 % copy of the label 2 down |  |
| `cloth/shadow_sheet.png` | 192 x 192 | 96 x 96 | 84, 84, 84, 84 | none | stretch; draw 20 out, 12 down |  |
| `cloth/tape.png` | 168 x 80 | 84 x 40 | 36, 0, 36, 0 | undyed #ecd9b4 | tile fit across, stretch down (28 to 44 high) |  |
| `cloth/tape_ticks.png` | 168 x 80 | 84 x 40 | 36, 0, 36, 0 | #8a5a3a 33 % | tile; needs tape only |  |
| `cloth/focus.png` | 116 x 116 | 58 x 58 | 32, 32, 32, 32 | butter, over the same drawn 1.5 lower in ink | tile fit; draw 6 out from the control |  |
| `button/button.png` | 128 x 128 | 64 x 64 | none | #e6d2ab; butter when on | TextureRect; 46 to 58 | yes |
| `button/button_shadow.png` | 168 x 168 | 84 x 84 | none | none | under button, same centre, 84/64 of its size | yes |
| `button/focus_round.png` | 152 x 152 | 76 x 76 | none | butter over ink | 76/64 of the button | yes |
| `hoop/hoop.png` | 472 x 488 | 118 x 122 | none | none (wood) | TextureRect over the portrait; opening is a circle, radius 45.5 at 59, 63 | yes |
| `hoop/hoop_plain.png` | 472 x 488 | 118 x 122 | none | none | under 90 in size, no screw | yes |
| `hoop/hoop_mask.png` | 472 x 488 | 118 x 122 | none | none | clip for the portrait (CanvasGroup or shader) | yes |
| `hoop/hoop_ground.png` | 472 x 488 | 118 x 122 | none | #ead9bd | cloth behind the bust | yes |
| `hoop/hoop_ring_on.png` | 260 x 268 | 130 x 134 | none | butter | chosen person; drawn 6 out, under the hoop | yes |
| `hoop/hoop_shadow.png` | 276 x 284 | 138 x 142 | none | none | 10 out |  |
| `thread/yarn.png` | 52 x 24 | 26 x 12 | none | wool, or why-red #e0402f | Line2D width = 1.2 x yarn width, tile, round caps and joints |  |
| `thread/yarn_shadow.png` | 52 x 24 | 26 x 12 | none | none | second Line2D under it, 2 right, 5 down |  |
| `thread/stitch.png` | 52 x 16 | 26 x 8 | none | any | Line2D tile: journal line, build outline (width 5) |  |
| `thread/basting.png` | 36 x 12 | 18 x 6 | none | #cbb9a8 | Line2D tile: strand to "Not now" |  |
| `thread/dots.png` | 32 x 12 | 16 x 6 | none | wool | Line2D tile: a bond that is New |  |
| `thread/cord_a.png` | 104 x 32 | 52 x 16 | none | the player's wool | two Line2D on the same points, tile, width 16 (Warm) or 22 (Dear); shadow = yarn_shadow |  |
| `thread/cord_b.png` | 104 x 32 | 52 x 16 | none | the other person's wool | two Line2D on the same points, tile, width 16 (Warm) or 22 (Dear); shadow = yarn_shadow |  |
| `thread/knot.png` | 96 x 96 | 48 x 48 | none | both wools mixed half and half | Sore: at 0.68 of the bond |  |
| `thread/fray_a.png` | 80 x 88 | 40 x 44 | none | one per wool | Guarded: at 0.56 and, turned round, 0.75 of the bond; a thread end; origin 4, 22 |  |
| `thread/fray_b.png` | 80 x 88 | 40 x 44 | none | one per wool | Guarded: at 0.56 and, turned round, 0.75 of the bond; a thread end; origin 4, 22 |  |
| `thread/tangle.png` | 168 x 120 | 84 x 60 | none | warning #f0822a | over the head when the mood is below −25 |  |
| `thread/needle.png` | 216 x 40 | 108 x 20 | none | none | leads the red thread; eye at 14, 9 | yes |
| `paper/tag.png` | 128 x 72 | 64 x 36 | 56, 8, 12, 8 | #fff6e0 | stretch; price tags (32 high) |  |
| `paper/purse.png` | 128 x 76 | 64 x 38 | 64, 8, 16, 8 | none | stretch; marks beside the name |  |
| `paper/envelope.png` | 744 x 452 | 372 x 226 | none | none | fixed size; bill or letter | yes |
| `paper/seal.png` | 100 x 100 | 50 x 50 | none | indigo #2b2f4d for rent; wool for a letter | icon 24 on top | yes |
| `paper/journal.png` | 240 x 240 | 120 x 120 | 124, 24, 48, 56 | none | stretch |  |
| `paper/ribbon.png` | 80 x 96 | 40 x 48 | 8, 8, 8, 24 | wool, plum for Everyone | journal tabs |  |
| `paper/shelf.png` | 240 x 192 | 120 x 96 | 0, 76, 0, 20 | none | tile across and down; build shelf (centre 48 high = 2 squares) |  |
| `paper/furniture_ground.png` | 292 x 268 | 146 x 134 | none | none | stretch; behind every thumbnail |  |
| `paper/pennant.png` | 116 x 120 | 58 x 60 | none | wools and linen in turn, never red or orange | one every 56 along the cord | yes |
| `marks/plus.png` | 48 x 48 | 24 x 24 | none | none | good memory or cause | yes |
| `marks/minus.png` | 48 x 48 | 24 x 24 | none | none | bad memory or cause | yes |
| `marks/hatch.png` | 44 x 44 | 22 x 22 | none | warning 55 % | tile both ways; a spot that will not do (floor decal) |  |
| `marks/spot.png` | 256 x 256 | 128 x 128 | none | #1a0c16 78 % | soft hole in the dimmer (or a small shader with the same curve) |  |
| `scenes/door.png` | 512 x 512 | 100 x 100 | none | none | ground of a why-medallion; two busts go over it | yes |
| `scenes/home.png` | 512 x 512 | 100 x 100 | none | none | ground of a why-medallion; two busts go over it | yes |
| `scenes/street.png` | 512 x 512 | 100 x 100 | none | none | ground of a why-medallion; two busts go over it | yes |
| `scenes/work.png` | 512 x 512 | 100 x 100 | none | none | ground of a why-medallion; two busts go over it | yes |
| `scenes/pavilion.png` | 512 x 512 | 100 x 100 | none | none | ground of a why-medallion; two busts go over it | yes |
| `scenes/garden.png` | 512 x 512 | 100 x 100 | none | none | ground of a why-medallion; two busts go over it | yes |

## New icons (`icons/*.svg`, white fill, 256 box, same import settings as `game/ui/icons`)

window, roof, foundation, garden-path, fence, upstairs, stop, needle.

They are drawn to sit beside the Phosphor set and are new work, not Phosphor files. Everything else comes from `game/ui/icons` as it is; design.md section 13 lists which.

[tests/assets-proof.png](../tests/assets-proof.png) shows these files stretched, tiled, bent and tinted by the rules above.
