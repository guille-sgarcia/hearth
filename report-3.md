# Last look: `swarm/terrain-in` 18221116 against `swarm/glass-in` f1ab9578

**MERGE.** All six points hold. Three small remarks at the end, none blocks.

## 1. Close view over the ten hills straight after loading: passes
Build opened 20 frames after the start, ten hills laid at once, then the turn. Window 3840x2160 (drawn 2940x1658), Medium, scale held, six times 230 frames a run, order glass, join, join, glass, glass, join.

| pair | glass-in | terrain-in | |
|---|---|---|---|
| 1 | 17.67 ms | 17.37 | -1.7 % |
| 2 | 17.20 | 17.35 | +0.9 % |
| 3 | 17.16 | 17.09 | -0.4 % |

960 draws against 983, in every run. The low view, accepted already: +5.3, +7.2, +5.9 %.

## 2. Edit frames: passes, a little over the last time
Longest frame after an edit, 1280x720, medians of a run:

| | terrain-in | glass-in | last time's terrain |
|---|---|---|---|
| edits 4 to 10 | 14.4 and 18.8 ms | 18.5 and 17.6 | 11.5 and 11.0 |
| undo | 10.0 and 9.5 | 12.1 and 12.1 | 11.4 and 11.3 |
| redo | 9.4 and 10.2 | 11.8 and 12.4 | 11.4 and 15.3 |

- No edit from the second to the tenth took over 21.2 ms. The first takes 61 and 62 (glass-in 46 and 32).
- By the tenth edit it is 9 ms, and it stays there through undo and redo. That fits the lane merging its waiting batches during the first edits; inferred, not measured apart.

## 3. The first turn to a view: short here, once only
| | terrain-in | glass-in |
|---|---|---|
| after the ten hills and the undos | 46 and 36 ms | 45 and 42 |
| after the ten hills, large window | 50, 48, 48 | 46, 48, 48 |
| no hills, straight after opening Build | 79 and 59 | 38 and 42 |
| no hills, Build opened 900 frames later | 59 | 25 |

- Nothing near 219 to 467 ms on the Air.
- It is two or three long frames. The same turn again takes 25 to 38 ms, with one of 73 on each side later on, so it mostly comes once.
- glass-in, which holds `swarm/next` and no terrain, has frames as long or longer at another moment: the turn to the other side of the lane took 31 to 41 ms the first time and 48, 58 and 112 ms the second. terrain-in: 27 to 40, then 50, 74 and 98. So this is not the terrain's.
- Without hills the first turn is 17 to 41 ms longer than on glass-in, in all three pairs. Probably the meshes merged meanwhile being drawn for the first time; not proved. I did not time bare `swarm/next` itself.

## 4. Roof edits with 80 pieces
The game's own `--verify-gate`, 14 edits a run, three runs a side:

| | median | worst |
|---|---|---|
| glass-in | 32.5, 31.5, 35.6 ms | 53.7, 54.9, 56.2 |
| terrain-in | 18.9, 18.2, 18.8 ms | 23.1, 22.4, 22.1 |

The 579 to 1017 ms do not appear on the Air. glass-in fails its own 50 ms limit in all three runs by 4 to 6 ms, and nothing else; terrain-in passes everything.

## 5. Footings: mended
- 2772 benches at random behind the seven houses: the lawn is over the stone by 0.08 cm at most (before: 5.6 cm, more than 2 cm under 681).
- `ReviewFootings`, the branch's `FootingTests` and `TerrainTests` pass: 44 with my own two.
- Behind Ash House: `3-seen-behind-ash-and-old-save.jpg`. Four benches, clean stone, no blades on it.

## 6. The join in the running game: good
- **Ground card** in the glass tray with Rise, Dip and Terrace; a hill over the line says "Stay within your own lot". Ghosts of bench and rug lie on the hill and in the dip, and the price card stands beside them.
- **Bench, rug, fence, dragging:** placed over hill and dip, all follow the ground. Stones appear and go with the bench.
- **Undo and redo** through ground, bench, rug, fence and a drag, then Done, save, load: the same yard each time. Cancel takes everything back.
- **People:** over the hill, through the dip and across the slope the lower ankle stays 8 to 13 cm over the lawn (8.5 on level ground). The mended `Puppet.cs` walks as before.
- **Old save** with hills at the gate: as before, road and pavement level.
- No error in the logs. Merges without conflict with `swarm/next` 5c790e38.

## Remarks, none blocks
1. After Cancel the house drawn for Build is only hidden, and its stones still count (`Footstone.All`, `Tufts.cs` `_Process`). Blades stay away from a spot where no bench is, until Build is opened again. Seen in the count; I could not tell it in a picture. Skipping stones that are not visible would mend it.
2. The Ground tool's ghost says whether it fits, but does not show the hill it will make.
3. In a 1280x720 window the tray covers the lower third. My first rug click fell on it and did nothing. That is the HUD's, not the terrain's.

## Not checked
Windows; rain, snow and night; children on slopes; the keyboard and pad on the ground tools; a built house on a raised foundation with the new HUD; the full test run here (GitHub's is green); bare `swarm/next` by itself; why GitHub's Mac is so slow at the roof edits and the first turn.
